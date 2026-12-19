using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Unity.Collections;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using Unity.Services.Authentication;
using Unity.Services.Core;
using Unity.Services.Multiplayer;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Mountain
{
    /// <summary>
    /// Playing with friends: one player hosts from their own computer and gets a short invite
    /// code; friends type the code in and join. Unity Relay carries the traffic, so nobody opens
    /// ports or installs anything besides the game.
    ///
    /// Nothing is spawned over the network: each player sends their own state (map, place,
    /// heading, sport, pose) about 20 times a second, the host passes it on to everyone, and
    /// each game draws the others as local puppets. Physics stays on each player's own machine.
    /// </summary>
    public class NetSession : MonoBehaviour
    {
        public const int MaxPlayers = 16;
        public const int MaxNameLength = 12;
        const string StateMessage = "mtn.state", LeftMessage = "mtn.left", PokerMessage = "mtn.poker",
                     SkyMessage = "mtn.sky", NameMessage = "mtn.name", PingMessage = "mtn.ping", RaceMessage = "mtn.race";
        const string NamePrefKey = "online.playerName";
        const float SendEvery = 0.033f;

        public enum Phase { Offline, Starting, Hosting, Joined, Failed }

        static NetSession instance;
        static string ownName;
        static bool ownNameLoaded;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            instance = null;
            ownName = null;
            ownNameLoaded = false;
            PeerHere = null;
        }

        public static NetSession Instance
        {
            get
            {
                if (instance) return instance;
                var go = new GameObject("Net Session");
                DontDestroyOnLoad(go);
                return instance = go.AddComponent<NetSession>();
            }
        }

        public static bool Online => instance && (instance.phase == Phase.Hosting || instance.phase == Phase.Joined);
        /// <summary>True when hosting an active online session.</summary>
        public static bool IsHost => Online && instance.phase == Phase.Hosting;
        public Phase State => phase;
        public string Code { get; private set; } = "";
        public string Status { get; private set; } = "";
        public int Players => remotes.Count + 1;

        /// <summary>Raised when a friend joins the session or enters the local player's active map.</summary>
        public static event Action PeerHere;

        Phase phase = Phase.Offline;
        ISession session;
        Task stopTask;
        NetworkManager manager;
        bool handlersOn, warnedVersion, nameSent;
        float sendDue;
        int sessionGen;
        readonly Dictionary<ulong, RemoteRider> remotes = new();
        readonly Dictionary<ulong, string> names = new();
        readonly HashSet<ulong> greeted = new();
        readonly List<ulong> staleBuffer = new();
        int namesVersion;

        /// <summary>Changes whenever any player's display name is updated.</summary>
        public static int NamesVersion => instance ? instance.namesVersion : 0;

        /// <summary>This player's network client id while online, or 0 alone.</summary>
        public static ulong LocalId => Online && instance.manager && instance.manager.IsListening ? instance.manager.LocalClientId : 0;

        /// <summary>Trims whitespace, removes control characters and caps length at MaxNameLength.</summary>
        public static string CleanName(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return "";
            var sb = new System.Text.StringBuilder(MaxNameLength);
            bool prevSpace = true;
            for (int i = 0; i < raw.Length && sb.Length < MaxNameLength; i++)
            {
                char c = raw[i];
                if (char.IsControl(c)) continue;
                if (char.IsWhiteSpace(c))
                {
                    if (prevSpace) continue;
                    sb.Append(' ');
                    prevSpace = true;
                }
                else
                {
                    sb.Append(c);
                    prevSpace = false;
                }
            }
            return sb.ToString().TrimEnd();
        }

        /// <summary>The player's chosen display name (empty for the default "Oyuncu N"), saved in PlayerPrefs.</summary>
        public static string OwnName
        {
            get
            {
                if (!ownNameLoaded)
                {
                    ownNameLoaded = true;
                    ownName = CleanName(PlayerPrefs.GetString(NamePrefKey, ""));
                }
                return ownName;
            }
            set
            {
                string clean = CleanName(value);
                if (ownNameLoaded && ownName == clean) return;
                ownNameLoaded = true;
                ownName = clean;
                if (clean.Length > 0) PlayerPrefs.SetString(NamePrefKey, clean);
                else PlayerPrefs.DeleteKey(NamePrefKey);
                PlayerPrefs.Save();
                if (instance)
                {
                    instance.namesVersion++;
                    if (Online) instance.SendOwnName(NameModeRename);
                }
            }
        }

        /// <summary>The custom name chosen by a player, or empty if they kept the default.</summary>
        public static string CustomNameOf(ulong id)
        {
            if (!Online) return id == 0 ? OwnName : "";
            if (instance.manager && instance.manager.IsListening && id == instance.manager.LocalClientId)
                return OwnName;
            return instance.names.TryGetValue(id, out var name) ? name : "";
        }

        /// <summary>What a player is called: their chosen name, or "Oyuncu N" / "Player N".</summary>
        public static string NameOf(ulong id)
        {
            string custom = CustomNameOf(id);
            if (!string.IsNullOrEmpty(custom)) return custom;
            string n = (id + 1).ToString();
            return GameSettings.T("Oyuncu " + n, "Player " + n);
        }

        /// <summary>This player's number in the game being played together (0 the host), or -1 alone.</summary>
        public static int Slot
        {
            get
            {
                if (!Online || !instance.manager || !instance.manager.IsListening) return -1;
                // A compact number: ids only grow as people come and go, ranks do not.
                ulong mine = instance.manager.LocalClientId;
                int rank = 0;
                foreach (var id in instance.remotes.Keys) if (id < mine) rank++;
                // Guests always rank after the host even before the host's first state packet arrives.
                if (!instance.manager.IsServer && NetworkManager.ServerClientId < mine
                    && !instance.remotes.ContainsKey(NetworkManager.ServerClientId))
                    rank++;
                return rank;
            }
        }
        public static int Count => Online ? instance.Players : 1;

        /// <summary>Whether another player sits or stands within reach of a place here.</summary>
        public static bool SomeoneAt(Vector3 place, float reach)
        {
            if (!instance) return false;
            foreach (var other in instance.remotes.Values)
                if (other.Figure && (other.Figure.transform.position - place).sqrMagnitude < reach * reach) return true;
            return false;
        }

        /// <summary>Whether a friend with a lower slot is already seated at this place.</summary>
        public static bool SomeoneSeatedEarlierAt(Vector3 place, float reach) =>
            SomeoneSeatedEarlierAt(place, reach, out _);

        /// <summary>Whether a friend with a lower slot is already seated at this place, and who they are.</summary>
        public static bool SomeoneSeatedEarlierAt(Vector3 place, float reach, out ulong who)
        {
            who = 0;
            if (!Online || !instance.manager || !instance.manager.IsListening) return false;
            ulong mine = instance.manager.LocalClientId;
            float reachSq = reach * reach;
            foreach (var other in instance.remotes.Values)
                if (other.Id < mine && other.Figure && !other.Last.Carried && !other.Last.Crashed
                    && other.Last.Pose.Sit > 0.5f && (other.Figure.transform.position - place).sqrMagnitude < reachSq)
                {
                    who = other.Id;
                    return true;
                }
            return false;
        }

        /// <summary>The other players as drawn here.</summary>
        // The concrete type, so callers that walk .Values every frame (crowd, helicopter) get the struct
        // enumerator instead of a boxed IEnumerator allocated on each foreach.
        public Dictionary<ulong, RemoteRider> Others => remotes;

        /// <summary>Who is where, for logs and tests.</summary>
        public string Describe()
        {
            var text = new System.Text.StringBuilder();
            var own = FindRider();
            if (own) text.Append($"me={own.transform.position:F1}");
            foreach (var pair in remotes) text.Append($" | {NameOf(pair.Key)}: {pair.Value.Describe()}");
            return text.ToString();
        }

        // ---------- starting and stopping ----------

        public async void Host()
        {
            if (phase == Phase.Starting) return;
            await Begin(GameSettings.T("Oyun kuruluyor…", "Setting up the game…"),
                        Phase.Hosting,
                        GameSettings.T("Kodu arkadaşlarına gönder", "Send this code to your friends"),
                        async () => await MultiplayerService.Instance.CreateSessionAsync(
                            new SessionOptions { MaxPlayers = MaxPlayers, IsPrivate = true }.WithRelayNetwork()));
        }

        public async void Join(string code)
        {
            if (phase == Phase.Starting) return;
            code = (code ?? "").Trim().ToUpperInvariant();
            if (code.Length < 4) { Status = GameSettings.T("Davet kodunu yaz", "Enter the invite code"); return; }
            await Begin(GameSettings.T("Bağlanılıyor…", "Connecting…"),
                        Phase.Joined,
                        GameSettings.T("Bağlantı kuruldu", "Connected"),
                        () => MultiplayerService.Instance.JoinSessionByCodeAsync(code));
        }

        async Task Begin(string status, Phase connectedPhase, string connectedStatus, Func<Task<ISession>> start)
        {
            int gen = ++sessionGen;
            phase = Phase.Starting;
            warnedVersion = false;
            nameSent = false;
            steppedAside = false;
            lostFor = 0f;
            skyDue = 0f;
            sendDue = 0f;
            Status = status;
            Application.runInBackground = true;     // others must keep seeing you when you switch windows
            try
            {
                if (stopTask != null) await stopTask;
                if (!this || gen != sessionGen) return;
                if (session != null || (manager && (manager.IsListening || manager.ShutdownInProgress))) await StopSession();
                if (!this || gen != sessionGen) return;
                ClearPeers();
                EnsureManager();
                await SignIn();
                if (!this || gen != sessionGen) return;
                var created = await start();
                if (!this || gen != sessionGen)
                {
                    try { if (created != null) await created.LeaveAsync(); }
                    catch (Exception e) { Debug.LogWarning("Online leave: " + e.Message); }
                    if (manager && (!this || phase == Phase.Offline) && manager.IsListening) manager.Shutdown();
                    return;
                }
                session = created;
                Code = session.Code;
                phase = connectedPhase;
                Status = connectedStatus;
            }
            catch (Exception e)
            {
                if (!this || gen != sessionGen) return;
                phase = Phase.Failed;
                Status = Explain(e);
                Debug.LogWarning("Online: " + e);
                await StopSession();
            }
        }

        public void Leave() => LeaveSaying(GameSettings.T("Çevrimdışı", "Offline"));

        /// <summary>Leaves immediately on our side so no stale packets or UI linger while Relay closes.</summary>
        async void LeaveSaying(string status)
        {
            sessionGen++;
            phase = Phase.Offline;
            Code = "";
            Status = status;
            try { await StopSession(); }
            catch (Exception e) { Debug.LogWarning("Online stop: " + e.Message); }
            if (this && phase == Phase.Offline) Status = status;
        }

        Task StopSession()
        {
            if (stopTask != null && !stopTask.IsCompleted) return stopTask;
            return stopTask = StopSessionNow();
        }

        async Task StopSessionNow()
        {
            UnregisterHandlers();
            LiftLine.SharedTime = -1d;
            warnedVersion = false;
            nameSent = false;
            steppedAside = false;
            lostFor = 0f;
            skyDue = 0f;
            sendDue = 0f;
            ClearPeers();
            var active = session;
            session = null;
            try { if (active != null) await active.LeaveAsync(); } catch (Exception e) { Debug.LogWarning("Online leave: " + e.Message); }
            if (manager && manager.IsListening) manager.Shutdown();
            while (manager && manager.ShutdownInProgress) await Task.Yield();
            ClearPeers();
        }

        void ClearPeers()
        {
            foreach (var pair in remotes) pair.Value.Destroy();
            remotes.Clear();
            names.Clear();
            greeted.Clear();
            leftAt.Clear();
            namesVersion++;
            PokerNet.Forget();
            PingSystem.Forget();
            FriendRace.Forget();
        }

        void UnregisterHandlers()
        {
            if (handlersOn && manager && manager.CustomMessagingManager != null)
            {
                manager.CustomMessagingManager.UnregisterNamedMessageHandler(StateMessage);
                manager.CustomMessagingManager.UnregisterNamedMessageHandler(LeftMessage);
                manager.CustomMessagingManager.UnregisterNamedMessageHandler(PokerMessage);
                manager.CustomMessagingManager.UnregisterNamedMessageHandler(SkyMessage);
                manager.CustomMessagingManager.UnregisterNamedMessageHandler(NameMessage);
                manager.CustomMessagingManager.UnregisterNamedMessageHandler(PingMessage);
                manager.CustomMessagingManager.UnregisterNamedMessageHandler(RaceMessage);
            }
            handlersOn = false;
        }

        void OnDestroy()
        {
            if (instance != this) return;
            sessionGen++;
            UnregisterHandlers();
            LiftLine.SharedTime = -1d;
            if (manager)
            {
                manager.OnClientDisconnectCallback -= OnDisconnected;
                if (manager.IsListening) manager.Shutdown();
            }
            ClearPeers();
            instance = null;
        }

        void OnApplicationQuit()
        {
            if (manager && manager.IsListening) manager.Shutdown();
        }

        static string Explain(Exception e)
        {
            // Services wrap the real reason in inner exceptions: read them all.
            var all = new System.Text.StringBuilder();
            void Walk(Exception x)
            {
                if (x == null) return;
                all.Append(x.Message).Append(' ');
                if (x is AggregateException many) foreach (var inner in many.InnerExceptions) Walk(inner);
                else Walk(x.InnerException);
            }
            Walk(e);
            string text = all.ToString();
            Debug.LogWarning("Online reason: " + text);
            if (text.Contains("project", StringComparison.OrdinalIgnoreCase) && text.Contains("id", StringComparison.OrdinalIgnoreCase))
                return GameSettings.T("Çevrimiçi oyun şu an kapalı", "Online play is unavailable");
            if (e is SessionException) return GameSettings.T("Oyun bulunamadı ya da dolu", "Game not found or full");
            return GameSettings.T("Bağlanamadı: ", "Could not connect: ") + (e.InnerException ?? e).Message;
        }

        static async Task SignIn()
        {
            if (UnityServices.State != ServicesInitializationState.Initialized)
            {
                // Each running copy signs in as its own anonymous player, so two copies on one
                // computer (for testing) are two different people.
                var options = new InitializationOptions();
                options.SetProfile("p" + UnityEngine.Random.Range(0, int.MaxValue).ToString("x"));
                await UnityServices.InitializeAsync(options);
            }
            if (!AuthenticationService.Instance.IsSignedIn) await AuthenticationService.Instance.SignInAnonymouslyAsync();
        }

        /// <summary>The network manager the session drives, made once and kept across maps.</summary>
        void EnsureManager()
        {
            if (manager) return;
            if (NetworkManager.Singleton)
            {
                manager = NetworkManager.Singleton;
                manager.OnClientDisconnectCallback -= OnDisconnected;
                manager.OnClientDisconnectCallback += OnDisconnected;
                return;
            }
            var go = new GameObject("Network Manager");
            go.SetActive(false);
            DontDestroyOnLoad(go);
            var transport = go.AddComponent<UnityTransport>();
            manager = go.AddComponent<NetworkManager>();
            manager.NetworkConfig = new NetworkConfig
            {
                NetworkTransport = transport,
                EnableSceneManagement = false,      // each player is on whichever map they chose
                ConnectionApproval = false,
                TickRate = 30
            };
            go.SetActive(true);
            manager.OnClientDisconnectCallback += OnDisconnected;
        }

        void OnDisconnected(ulong client)
        {
            if (!Online || !manager) return;
            if (manager.IsServer)
            {
                if (manager.ShutdownInProgress) return;
                if (client == manager.LocalClientId)
                {
                    LeaveSaying(GameSettings.T("Bağlantı koptu", "Connection lost"));
                    return;
                }
                Drop(client);
                // Tell everyone else this one has gone.
                if (manager.CustomMessagingManager != null)
                {
                    using var writer = new FastBufferWriter(16, Allocator.Temp);
                    writer.WriteValueSafe(client);
                    var clients = manager.ConnectedClientsIds;
                    for (int i = 0; i < clients.Count; i++)
                        if (clients[i] != manager.LocalClientId && clients[i] != client)
                            manager.CustomMessagingManager.SendNamedMessage(LeftMessage, clients[i], writer, NetworkDelivery.Reliable);
                }
            }
            else if (phase == Phase.Joined && (client == manager.LocalClientId || client == NetworkManager.ServerClientId))
            {
                // Lost the host.
                LeaveSaying(GameSettings.T("Bağlantı koptu", "Connection lost"));
            }
        }

        /// <summary>Sends the host's current time and weather right away (e.g. when toggled or a friend joins).</summary>
        public static void BroadcastSky()
        {
            if (IsHost && instance.handlersOn) instance.SendSkyToAll();
        }

        // ---------- every frame ----------

        void Update()
        {
            bool synced = manager && manager.IsListening && Online && (manager.IsServer || manager.IsConnectedClient);
            LiftLine.SharedTime = synced ? manager.ServerTime.Time : -1d;
            // A host or transport that vanishes without a goodbye is noticed too, a moment later.
            bool lost = (phase == Phase.Joined && (!manager || !manager.IsListening || !manager.IsConnectedClient))
                        || (phase == Phase.Hosting && (!manager || !manager.IsListening));
            if (lost) lostFor += Time.unscaledDeltaTime;
            else lostFor = 0f;
            if (lostFor > 4f)
            {
                lostFor = 0f;
                LeaveSaying(GameSettings.T("Bağlantı koptu", "Connection lost"));
                return;
            }
            if (!Online || !manager || !manager.IsListening) return;
            if (!handlersOn && manager.CustomMessagingManager != null)
            {
                manager.CustomMessagingManager.RegisterNamedMessageHandler(StateMessage, OnState);
                manager.CustomMessagingManager.RegisterNamedMessageHandler(LeftMessage, OnLeft);
                manager.CustomMessagingManager.RegisterNamedMessageHandler(PokerMessage, OnPoker);
                manager.CustomMessagingManager.RegisterNamedMessageHandler(SkyMessage, OnSky);
                manager.CustomMessagingManager.RegisterNamedMessageHandler(NameMessage, OnName);
                manager.CustomMessagingManager.RegisterNamedMessageHandler(PingMessage, OnPing);
                manager.CustomMessagingManager.RegisterNamedMessageHandler(RaceMessage, OnRace);
                handlersOn = true;
            }
            if (!handlersOn) return;
            if (!nameSent)
            {
                if (manager.IsServer) nameSent = true;
                else if (manager.IsConnectedClient) { nameSent = true; SendOwnName(NameModeHello); }
            }

            // The host's hour and weather are everyone's.
            skyDue -= Time.unscaledDeltaTime;
            if (skyDue <= 0f && manager.IsServer)
            {
                skyDue = 2f;
                SendSkyToAll();
            }
            sendDue -= Time.unscaledDeltaTime;
            if (sendDue <= 0f)
            {
                sendDue = SendEvery;
                SendOwn();
            }

            float now = Time.unscaledTime;
            staleBuffer.Clear();
            string map = remotes.Count > 0 ? ActiveMap() : null;
            // After a long freeze (a map loading) nobody has really been silent: wait for fresh packets.
            bool froze = Time.unscaledDeltaTime > 1f;
            if (froze) foreach (var pair in remotes) pair.Value.Touch(now);
            foreach (var pair in remotes)
            {
                pair.Value.Tick(Mathf.Min(Time.unscaledDeltaTime, 0.1f), map);     // others move on behind our menus
                if (now - pair.Value.HeardAt > 6f) staleBuffer.Add(pair.Key);
            }
            for (int i = 0; i < staleBuffer.Count; i++) HideStale(staleBuffer[i]);
            StepAside();
        }

        void SendSkyToAll()
        {
            if (!manager || !manager.IsListening || !manager.IsServer || manager.CustomMessagingManager == null) return;
            var clients = manager.ConnectedClientsIds;
            if (clients.Count <= 1) return;
            var sky = FindEnvironment();
            if (!sky) return;
            using var writer = new FastBufferWriter(8, Allocator.Temp);
            writer.WriteValueSafe((byte)sky.time);
            writer.WriteValueSafe((byte)sky.weather);
            for (int i = 0; i < clients.Count; i++)
                if (clients[i] != manager.LocalClientId)
                    manager.CustomMessagingManager.SendNamedMessage(SkyMessage, clients[i], writer, NetworkDelivery.Reliable);
        }

        void SendSkyTo(ulong target)
        {
            if (!manager || !manager.IsListening || !manager.IsServer || manager.CustomMessagingManager == null) return;
            var sky = FindEnvironment();
            if (!sky) return;
            using var writer = new FastBufferWriter(8, Allocator.Temp);
            writer.WriteValueSafe((byte)sky.time);
            writer.WriteValueSafe((byte)sky.weather);
            manager.CustomMessagingManager.SendNamedMessage(SkyMessage, target, writer, NetworkDelivery.Reliable);
        }

        bool steppedAside;

        /// <summary>Everyone starts at the same spot: whoever joined moves one step along, once.</summary>
        void StepAside()
        {
            if (!Online) { steppedAside = false; return; }
            if (steppedAside || remotes.Count == 0) return;
            var own = FindRider();
            if (!own || Slot <= 0) return;
            steppedAside = true;
            // Only nudge a standing newcomer at spawn: never stop or push a moving player.
            if (own.Carried || own.Crashed || own.Sitting || !own.Grounded || own.IsDriving) return;
            if (own.Body && own.Body.linearVelocity.sqrMagnitude > 0.25f) return;
            if (!SomeoneAt(own.transform.position, 1.2f)) return;
            var at = own.transform.position + own.transform.right * Party.Beside();
            at.y = Mathf.Max(SnowSurface.HeightAt(at.x, at.z), own.transform.position.y) + 0.1f;
            own.PlaceAt(at, own.Heading);
        }

        bool CanSend => manager && manager.IsListening && manager.CustomMessagingManager != null
                        && (manager.IsServer || manager.IsConnectedClient);

        void SendOwn()
        {
            if (!CanSend) return;
            if (manager.IsServer && manager.ConnectedClientsIds.Count <= 1) return;
            var rider = FindRider();
            if (!rider) return;
            var state = RiderState.From(rider, ActiveMap());
            using var writer = new FastBufferWriter(RiderState.MaxBytes, Allocator.Temp);
            writer.WriteValueSafe(manager.LocalClientId);
            state.Write(writer);
            if (manager.IsServer)
                manager.CustomMessagingManager.SendNamedMessageToAll(StateMessage, writer, NetworkDelivery.UnreliableSequenced);
            else
                manager.CustomMessagingManager.SendNamedMessage(StateMessage, NetworkManager.ServerClientId, writer, NetworkDelivery.UnreliableSequenced);
        }

        Scene mapScene;
        bool hasMap;
        string mapName;
        FixedString64Bytes mapFixed;

        /// <summary>The map being played here. A scene's name is a new string each time it is asked for: kept until the map changes.</summary>
        string ActiveMap()
        {
            var scene = SceneManager.GetActiveScene();
            if (!hasMap || scene != mapScene)
            {
                mapScene = scene;
                hasMap = true;
                mapName = scene.name;
                mapFixed = mapName;
            }
            return mapName;
        }

        RiderMotor rider;
        RiderMotor FindRider()
        {
            if (!rider) rider = FindAnyObjectByType<RiderMotor>();
            return rider;
        }

        EnvironmentController environment;
        EnvironmentController FindEnvironment()
        {
            if (!environment) environment = FindAnyObjectByType<EnvironmentController>();
            return environment;
        }

        void WarnVersionMismatch(ulong who = ulong.MaxValue)
        {
            if (warnedVersion) return;
            warnedVersion = true;
            string message = who == ulong.MaxValue
                ? GameSettings.T("Arkadaşının sürümü farklı", "A friend is on a different version")
                : GameSettings.T($"{NameOf(who)} farklı bir sürümde", $"{NameOf(who)} is on a different version");
            Status = message;
            FindAnyObjectByType<InteractionSystem>()?.Say(message);
        }

        void OnState(ulong sender, FastBufferReader reader)
        {
            if (!handlersOn || !manager || !manager.IsListening || !reader.TryBeginRead(sizeof(ulong))) return;
            reader.ReadValueSafe(out ulong who);
            if (manager.IsServer)
            {
                // "Send to all" from the host comes back to the host too: never draw yourself.
                if (sender == manager.LocalClientId) return;
                who = sender;      // the host trusts the connection, not what the packet says
                // A player on another build of the game: their packets cannot be read.
                if (!RiderState.TryRead(reader, out var state)) { WarnVersionMismatch(who); return; }
                // Pass it on to everyone else, with who it is from.
                using var writer = new FastBufferWriter(RiderState.MaxBytes, Allocator.Temp);
                writer.WriteValueSafe(who);
                state.Write(writer);
                var clients = manager.ConnectedClientsIds;
                for (int i = 0; i < clients.Count; i++)
                    if (clients[i] != sender && clients[i] != manager.LocalClientId)
                        manager.CustomMessagingManager.SendNamedMessage(StateMessage, clients[i], writer, NetworkDelivery.UnreliableSequenced);
                Heard(who, state);
                return;
            }
            if (who == manager.LocalClientId) return;
            if (!RiderState.TryRead(reader, out var heard)) { WarnVersionMismatch(who); return; }
            Heard(who, heard);
        }

        // ---------- poker words ----------

        static void WriteMsg(FastBufferWriter w, in PokerMsg m)
        {
            w.WriteValueSafe(PokerFormat);
            w.WriteValueSafe((byte)m.Kind);
            w.WriteValueSafe(m.From);
            w.WriteValueSafe(m.Table);
            w.WriteValueSafe(m.A);
            w.WriteValueSafe(m.B);
            for (int i = 0; i < 4; i++)
            {
                w.WriteValueSafe(m.Ids != null && i < m.Ids.Length ? m.Ids[i] : -1L);
                w.WriteValueSafe(m.Chips != null && i < m.Chips.Length ? m.Chips[i] : 0);
            }
        }

        static PokerMsg ReadMsg(FastBufferReader r)
        {
            var m = new PokerMsg { Ids = new long[4], Chips = new int[4] };
            r.ReadValueSafe(out byte kind);
            m.Kind = (PokerMsg.Kinds)kind;
            r.ReadValueSafe(out m.From);
            r.ReadValueSafe(out m.Table);
            r.ReadValueSafe(out m.A);
            r.ReadValueSafe(out m.B);
            for (int i = 0; i < 4; i++)
            {
                r.ReadValueSafe(out m.Ids[i]);
                r.ReadValueSafe(out m.Chips[i]);
            }
            return m;
        }

        /// <summary>Tells every friend (through the host) something about the poker table.</summary>
        public void SendPoker(PokerMsg msg)
        {
            if (!CanSend) return;
            using var writer = new FastBufferWriter(160, Allocator.Temp);
            WriteMsg(writer, msg);
            if (manager.IsServer) manager.CustomMessagingManager.SendNamedMessageToAll(PokerMessage, writer, NetworkDelivery.ReliableSequenced);
            else manager.CustomMessagingManager.SendNamedMessage(PokerMessage, NetworkManager.ServerClientId, writer, NetworkDelivery.ReliableSequenced);
        }

        float skyDue, lostFor;
        // Raised when the poker, name, ping or race words change shape: an older build's words are then ignored.
        const byte PokerFormat = 2, NameFormat = 1, PingFormat = 1, RaceFormat = 1;
        const byte NameModeHello = 0, NameModeRoster = 1, NameModeAnnounce = 2, NameModeRename = 3;

        void SendOwnName(byte mode)
        {
            if (!CanSend) return;
            using var writer = new FastBufferWriter(96, Allocator.Temp);
            writer.WriteValueSafe(NameFormat);
            writer.WriteValueSafe(mode);
            writer.WriteValueSafe((byte)1);
            writer.WriteValueSafe(manager.LocalClientId);
            writer.WriteValueSafe(new FixedString64Bytes(OwnName));
            if (manager.IsServer)
                manager.CustomMessagingManager.SendNamedMessageToAll(NameMessage, writer, NetworkDelivery.Reliable);
            else
                manager.CustomMessagingManager.SendNamedMessage(NameMessage, NetworkManager.ServerClientId, writer, NetworkDelivery.Reliable);
        }

        void SendRosterTo(ulong target)
        {
            if (!manager || !manager.IsListening || manager.CustomMessagingManager == null) return;
            var entries = new List<(ulong id, string name)> { (manager.LocalClientId, OwnName) };
            foreach (var pair in names)
                if (pair.Key != target && pair.Key != manager.LocalClientId)
                    entries.Add((pair.Key, pair.Value));
            int count = Mathf.Min(entries.Count, byte.MaxValue);
            using var writer = new FastBufferWriter(16 + count * 80, Allocator.Temp);
            writer.WriteValueSafe(NameFormat);
            writer.WriteValueSafe(NameModeRoster);
            writer.WriteValueSafe((byte)count);
            for (int i = 0; i < count; i++)
            {
                writer.WriteValueSafe(entries[i].id);
                writer.WriteValueSafe(new FixedString64Bytes(entries[i].name ?? ""));
            }
            manager.CustomMessagingManager.SendNamedMessage(NameMessage, target, writer, NetworkDelivery.Reliable);
        }

        void Announce(string text) => FindAnyObjectByType<InteractionSystem>()?.Say(text);

        void OnName(ulong sender, FastBufferReader reader)
        {
            if (!handlersOn || !manager || !manager.IsListening || !reader.TryBeginRead(3)) return;
            reader.ReadValueSafe(out byte format);
            if (format != NameFormat) { WarnVersionMismatch(sender); return; }
            reader.ReadValueSafe(out byte mode);
            reader.ReadValueSafe(out byte count);
            if (manager.IsServer)
            {
                if (sender == manager.LocalClientId || count == 0 || !reader.TryBeginRead(sizeof(ulong) + 2)) return;
                reader.ReadValueSafe(out ulong _);
                reader.ReadValueSafe(out FixedString64Bytes raw);
                string clean = CleanName(raw.ToString());
                bool newcomer = !names.ContainsKey(sender);
                names[sender] = clean;
                namesVersion++;
                // Tell all other clients about this player's name (joining or renaming).
                byte forwardMode = mode == NameModeHello || newcomer ? NameModeAnnounce : NameModeRename;
                using var writer = new FastBufferWriter(96, Allocator.Temp);
                writer.WriteValueSafe(NameFormat);
                writer.WriteValueSafe(forwardMode);
                writer.WriteValueSafe((byte)1);
                writer.WriteValueSafe(sender);
                writer.WriteValueSafe(new FixedString64Bytes(clean));
                var clients = manager.ConnectedClientsIds;
                for (int i = 0; i < clients.Count; i++)
                    if (clients[i] != sender && clients[i] != manager.LocalClientId)
                        manager.CustomMessagingManager.SendNamedMessage(NameMessage, clients[i], writer, NetworkDelivery.Reliable);
                if (mode == NameModeHello || newcomer)
                {
                    SendRosterTo(sender);
                    SendSkyTo(sender);
                    PeerHere?.Invoke();
                }
                if ((mode == NameModeHello || newcomer) && greeted.Add(sender))
                    Announce(GameSettings.T($"{NameOf(sender)} oyuna katıldı", $"{NameOf(sender)} joined the game"));
                return;
            }
            bool announced = false;
            for (int i = 0; i < count; i++)
            {
                if (!reader.TryBeginRead(sizeof(ulong) + 2)) break;
                reader.ReadValueSafe(out ulong id);
                reader.ReadValueSafe(out FixedString64Bytes raw);
                if (id == manager.LocalClientId) continue;
                names[id] = CleanName(raw.ToString());
                namesVersion++;
                if (mode == NameModeRoster) greeted.Add(id);
                else if (mode == NameModeAnnounce && greeted.Add(id))
                {
                    announced = true;
                    Announce(GameSettings.T($"{NameOf(id)} oyuna katıldı", $"{NameOf(id)} joined the game"));
                }
            }
            if (announced || mode == NameModeRoster) PeerHere?.Invoke();
        }

        void OnSky(ulong sender, FastBufferReader reader)
        {
            if (!handlersOn || !manager || !manager.IsListening || sender == manager.LocalClientId || !reader.TryBeginRead(2)) return;
            reader.ReadValueSafe(out byte hour);
            reader.ReadValueSafe(out byte sky);
            var env = FindEnvironment();
            if (env)
            {
                env.time = (TimeOfDay)Mathf.Clamp(hour, 0, 3);
                env.weather = (Weather)Mathf.Clamp(sky, 0, 4);
            }
        }

        void OnPoker(ulong sender, FastBufferReader reader)
        {
            if (!handlersOn || !manager || !manager.IsListening || !reader.TryBeginRead(1)) return;
            reader.ReadValueSafe(out byte format);
            if (format != PokerFormat) { WarnVersionMismatch(sender); return; }
            if (!reader.TryBeginRead(69)) return;
            var msg = ReadMsg(reader);
            if (manager.IsServer)
            {
                if (sender == manager.LocalClientId) return;
                msg.From = sender;      // the host trusts the connection, not what the packet says
                using var writer = new FastBufferWriter(160, Allocator.Temp);
                WriteMsg(writer, msg);
                var clients = manager.ConnectedClientsIds;
                for (int i = 0; i < clients.Count; i++)
                    if (clients[i] != sender && clients[i] != manager.LocalClientId)
                        manager.CustomMessagingManager.SendNamedMessage(PokerMessage, clients[i], writer, NetworkDelivery.ReliableSequenced);
            }
            else if (msg.From == manager.LocalClientId) return;
            PokerNet.Receive(msg);
        }

        /// <summary>Sends a placed ping to every friend on the session.</summary>
        public void SendPing(string map, Vector3 position)
        {
            if (!CanSend) return;
            using var writer = new FastBufferWriter(128, Allocator.Temp);
            writer.WriteValueSafe(PingFormat);
            writer.WriteValueSafe(manager.LocalClientId);
            writer.WriteValueSafe(new FixedString64Bytes(map ?? ""));
            writer.WriteValueSafe(position);
            if (manager.IsServer)
                manager.CustomMessagingManager.SendNamedMessageToAll(PingMessage, writer, NetworkDelivery.Reliable);
            else
                manager.CustomMessagingManager.SendNamedMessage(PingMessage, NetworkManager.ServerClientId, writer, NetworkDelivery.Reliable);
        }

        void OnPing(ulong sender, FastBufferReader reader)
        {
            if (!handlersOn || !manager || !manager.IsListening || !reader.TryBeginRead(1 + sizeof(ulong) + 2)) return;
            reader.ReadValueSafe(out byte format);
            if (format != PingFormat) { WarnVersionMismatch(sender); return; }
            reader.ReadValueSafe(out ulong who);
            reader.ReadValueSafe(out FixedString64Bytes map);
            if (!reader.TryBeginRead(sizeof(float) * 3)) return;
            reader.ReadValueSafe(out Vector3 position);
            if (manager.IsServer)
            {
                if (sender == manager.LocalClientId) return;
                who = sender;      // the host trusts the connection, not what the packet says
                using var writer = new FastBufferWriter(128, Allocator.Temp);
                writer.WriteValueSafe(PingFormat);
                writer.WriteValueSafe(who);
                writer.WriteValueSafe(map);
                writer.WriteValueSafe(position);
                var clients = manager.ConnectedClientsIds;
                for (int i = 0; i < clients.Count; i++)
                    if (clients[i] != sender && clients[i] != manager.LocalClientId)
                        manager.CustomMessagingManager.SendNamedMessage(PingMessage, clients[i], writer, NetworkDelivery.Reliable);
            }
            else if (who == manager.LocalClientId) return;
            PingSystem.ReceiveRemote(who, map.ToString(), position);
        }

        static void WriteRace(FastBufferWriter writer, in RacePacket packet)
        {
            writer.WriteValueSafe(RaceFormat);
            writer.WriteValueSafe((byte)packet.Kind);
            writer.WriteValueSafe(packet.Sender);
            writer.WriteValueSafe(packet.Map);
            writer.WriteValueSafe((byte)Mathf.Clamp(packet.CourseIndex, 0, byte.MaxValue));
            writer.WriteValueSafe(packet.StartTime);
            writer.WriteValueSafe((ushort)Mathf.Clamp(packet.Missed, 0, ushort.MaxValue));
            writer.WriteValueSafe(packet.FinalTotal);
        }

        /// <summary>Sends a race start, gate miss, finish or abandon event to friends.</summary>
        public void SendRace(in RacePacket packet)
        {
            if (!CanSend) return;
            using var writer = new FastBufferWriter(128, Allocator.Temp);
            WriteRace(writer, packet);
            if (manager.IsServer)
                manager.CustomMessagingManager.SendNamedMessageToAll(RaceMessage, writer, NetworkDelivery.ReliableSequenced);
            else
                manager.CustomMessagingManager.SendNamedMessage(RaceMessage, NetworkManager.ServerClientId, writer, NetworkDelivery.ReliableSequenced);
        }

        void OnRace(ulong sender, FastBufferReader reader)
        {
            if (!handlersOn || !manager || !manager.IsListening || !reader.TryBeginRead(2 + sizeof(ulong) + 2)) return;
            reader.ReadValueSafe(out byte format);
            if (format != RaceFormat) { WarnVersionMismatch(sender); return; }
            reader.ReadValueSafe(out byte kind);
            reader.ReadValueSafe(out ulong who);
            reader.ReadValueSafe(out FixedString64Bytes map);
            if (!reader.TryBeginRead(1 + sizeof(double) + sizeof(ushort) + sizeof(float))) return;
            reader.ReadValueSafe(out byte courseIndex);
            reader.ReadValueSafe(out double startTime);
            reader.ReadValueSafe(out ushort missed);
            reader.ReadValueSafe(out float finalTotal);
            var packet = new RacePacket
            {
                Kind = (RaceEventKind)kind,
                Sender = who,
                Map = map,
                CourseIndex = courseIndex,
                StartTime = startTime,
                Missed = missed,
                FinalTotal = finalTotal
            };
            if (manager.IsServer)
            {
                if (sender == manager.LocalClientId) return;
                packet.Sender = sender;      // the host trusts the connection, not what the packet says
                using var writer = new FastBufferWriter(128, Allocator.Temp);
                WriteRace(writer, packet);
                var clients = manager.ConnectedClientsIds;
                for (int i = 0; i < clients.Count; i++)
                    if (clients[i] != sender && clients[i] != manager.LocalClientId)
                        manager.CustomMessagingManager.SendNamedMessage(RaceMessage, clients[i], writer, NetworkDelivery.ReliableSequenced);
            }
            else if (packet.Sender == manager.LocalClientId) return;
            FriendRace.Receive(packet);
        }

        void OnLeft(ulong sender, FastBufferReader reader)
        {
            if (!handlersOn || !manager || !manager.IsListening || !reader.TryBeginRead(sizeof(ulong))) return;
            reader.ReadValueSafe(out ulong who);
            if (who == manager.LocalClientId) return;
            Drop(who);
        }

        readonly Dictionary<ulong, float> leftAt = new();

        void Heard(ulong who, in RiderState state)
        {
            // A late packet from someone who has just gone must not bring them back.
            if (leftAt.TryGetValue(who, out float gone) && Time.unscaledTime - gone < 2.5f) return;
            ActiveMap();
            bool mapChanged = false, arrivedHere = false;
            if (!remotes.TryGetValue(who, out var remote))
            {
                remote = new RemoteRider(who);
                remotes[who] = remote;
                mapChanged = true;
                arrivedHere = state.Map == mapFixed;
            }
            else if (remote.Newest.Map != state.Map)
            {
                mapChanged = true;
                arrivedHere = state.Map == mapFixed;
            }
            remote.Take(state);
            if (mapChanged && manager && manager.IsServer) SendSkyTo(who);
            if (arrivedHere) PeerHere?.Invoke();
        }

        /// <summary>Hides a peer whose state packets paused (e.g. scene load) without dropping their name or active poker hand.</summary>
        void HideStale(ulong who)
        {
            if (!remotes.TryGetValue(who, out var remote)) return;
            remote.Destroy();
            remotes.Remove(who);
        }

        void Drop(ulong who)
        {
            bool had = remotes.TryGetValue(who, out var remote);
            bool named = names.ContainsKey(who);
            bool wasGreeted = greeted.Remove(who);
            string leftName = had || named || wasGreeted ? NameOf(who) : null;
            if (had)
            {
                remote.Destroy();
                remotes.Remove(who);
            }
            if (named) names.Remove(who);
            if (had || named || wasGreeted) namesVersion++;
            leftAt[who] = Time.unscaledTime;
            PokerNet.Gone(who);
            PingSystem.Gone(who);
            FriendRace.Gone(who);
            if (Online && (had || wasGreeted))
                Announce(GameSettings.T($"{leftName} oyundan ayrıldı", $"{leftName} left the game"));
        }
    }
}
