using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

namespace Mountain
{
    /// <summary>One active ping placed in the world or on the resort map.</summary>
    public readonly struct PingEntry
    {
        public readonly ulong Sender;
        public readonly string Map;
        public readonly Vector3 Position;
        public readonly float PlacedAt;
        public readonly float ExpiresAt;

        public PingEntry(ulong sender, string map, Vector3 position, float placedAt, float expiresAt)
        {
            Sender = sender;
            Map = map;
            Position = position;
            PlacedAt = placedAt;
            ExpiresAt = expiresAt;
        }
    }

    /// <summary>
    /// Tracks active pings per player (one active ping per sender, 8 seconds lifetime).
    /// Pure logic with no Unity scene dependency so it is tested directly in EditMode.
    /// </summary>
    public class PingBoard
    {
        public const float Lifetime = 8f;

        readonly List<PingEntry> entries = new(NetSession.MaxPlayers);

        public int Count => entries.Count;

        /// <summary>Places or replaces this sender's ping for <see cref="Lifetime"/> seconds.</summary>
        public void Place(ulong sender, string map, Vector3 position, float now)
        {
            string safeMap = map ?? "";
            var entry = new PingEntry(sender, safeMap, position, now, now + Lifetime);
            for (int i = 0; i < entries.Count; i++)
            {
                if (entries[i].Sender != sender) continue;
                entries[i] = entry;
                return;
            }
            entries.Add(entry);
        }

        /// <summary>Removes any active ping belonging to this sender.</summary>
        public void Remove(ulong sender)
        {
            for (int i = entries.Count - 1; i >= 0; i--)
                if (entries[i].Sender == sender) entries.RemoveAt(i);
        }

        /// <summary>Clears every ping.</summary>
        public void Clear() => entries.Clear();

        /// <summary>Drops all pings whose lifetime has elapsed.</summary>
        public void Prune(float now)
        {
            for (int i = entries.Count - 1; i >= 0; i--)
                if (entries[i].ExpiresAt <= now) entries.RemoveAt(i);
        }

        /// <summary>Copies all live pings on the given map into <paramref name="into"/> without allocating.</summary>
        public int GetActive(string map, float now, List<PingEntry> into)
        {
            into.Clear();
            string safeMap = map ?? "";
            for (int i = 0; i < entries.Count; i++)
            {
                var entry = entries[i];
                if (entry.ExpiresAt <= now) continue;
                if (!string.Equals(entry.Map, safeMap, StringComparison.Ordinal)) continue;
                into.Add(entry);
            }
            return into.Count;
        }

        /// <summary>Seconds left before this ping fades away.</summary>
        public static float Remaining(in PingEntry entry, float now) => Mathf.Max(0f, entry.ExpiresAt - now);
    }

    /// <summary>
    /// Lets players mark a spot in the world (Tab / right-stick click) or on the big map so
    /// friends see a distance beacon for 8 seconds. Auto-spawns at startup so existing built
    /// scenes need no rebuild.
    /// </summary>
    public class PingSystem : MonoBehaviour
    {
        const float MaxRayDistance = 1200f;
        const float FallbackAhead = 45f;
        const float EdgeMarginX = 96f;
        const float EdgeMarginY = 58f;

        struct SlotCache
        {
            public bool Used;
            public ulong Sender;
            public bool Online;
            public int NamesVersion;
            public GameSettings.Language Lang;
            public string Title;
            public CachedText<int> Distance;
        }

        static PingSystem instance;
        static readonly PingBoard board = new();
        static readonly UiKit ui = new();
        static readonly List<PingEntry> drawBuffer = new(NetSession.MaxPlayers);
        static Scene cachedScene;
        static bool hasCachedScene;
        static string cachedMapName = "";

        readonly RaycastHit[] hitBuffer = new RaycastHit[16];
        readonly SlotCache[] slots = new SlotCache[NetSession.MaxPlayers];
        RiderMotor rider;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            instance = null;
            board.Clear();
            drawBuffer.Clear();
            hasCachedScene = false;
            cachedMapName = "";
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Spawn()
        {
            if (instance) return;
            var go = new GameObject("Ping System");
            DontDestroyOnLoad(go);
            instance = go.AddComponent<PingSystem>();
        }

        /// <summary>Places a local ping at a world position and broadcasts it when online.</summary>
        public static void PlaceAt(Vector3 position)
        {
            string map = ActiveMap();
            board.Place(NetSession.LocalId, map, position, Time.unscaledTime);
            if (NetSession.Online) NetSession.Instance.SendPing(map, position);
        }

        /// <summary>Records a ping received from a friend over the network.</summary>
        public static void ReceiveRemote(ulong sender, string map, Vector3 position) =>
            board.Place(sender, map, position, Time.unscaledTime);

        /// <summary>Removes a disconnected player's ping.</summary>
        public static void Gone(ulong who)
        {
            board.Remove(who);
            if (!instance) return;
            for (int i = 0; i < instance.slots.Length; i++)
                if (instance.slots[i].Used && instance.slots[i].Sender == who)
                    instance.slots[i] = default;
        }

        /// <summary>Clears all pings when leaving an online session.</summary>
        public static void Forget()
        {
            board.Clear();
            if (instance) Array.Clear(instance.slots, 0, instance.slots.Length);
        }

        /// <summary>Fills <paramref name="into"/> with active pings on the current map.</summary>
        public static int GetActiveForCurrentMap(List<PingEntry> into) =>
            board.GetActive(ActiveMap(), Time.unscaledTime, into);

        static string ActiveMap()
        {
            var scene = SceneManager.GetActiveScene();
            if (!hasCachedScene || scene != cachedScene)
            {
                cachedScene = scene;
                hasCachedScene = true;
                cachedMapName = scene.name ?? "";
            }
            return cachedMapName;
        }

        void Awake() => useGUILayout = false;

        void OnDestroy()
        {
            if (instance == this) instance = null;
        }

        RiderMotor FindRider()
        {
            if (!rider) rider = FindAnyObjectByType<RiderMotor>();
            return rider;
        }

        void Update()
        {
            board.Prune(Time.unscaledTime);

            bool menuBusy = GameMenu.IsOpen || GameMenu.ClosedFrame == Time.frameCount
                            || MapView.IsOpen || PrototypeHud.HelpOpen || InteractionSystem.MenuOpen
                            || RadialWheel.Busy;     // the right stick aims the pad wheel
            if (menuBusy) return;

            bool pressed = (Keyboard.current != null && Keyboard.current.tabKey.wasPressedThisFrame)
                           || (Gamepad.current != null && Gamepad.current.rightStickButton.wasPressedThisFrame);
            if (pressed) PlaceFromView();
        }

        void PlaceFromView()
        {
            var eye = Camera.main;
            var own = FindRider();
            if (!eye)
            {
                if (own) PlaceAt(own.transform.position);
                return;
            }

            var ray = new Ray(eye.transform.position, eye.transform.forward);
            int hits = Physics.RaycastNonAlloc(ray, hitBuffer, MaxRayDistance, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            float nearest = float.MaxValue;
            Vector3 target = Vector3.zero;
            bool found = false;
            var ownRoot = own ? own.transform : null;

            for (int i = 0; i < hits; i++)
            {
                var hit = hitBuffer[i];
                if (!hit.collider) continue;
                if (ownRoot && hit.collider.transform.IsChildOf(ownRoot)) continue;
                if (hit.distance < nearest)
                {
                    nearest = hit.distance;
                    target = hit.point;
                    found = true;
                }
            }

            if (!found)
            {
                var origin = own ? own.transform.position : eye.transform.position;
                var flat = new Vector3(eye.transform.forward.x, 0f, eye.transform.forward.z);
                if (flat.sqrMagnitude < 1e-4f) flat = Vector3.forward;
                flat.Normalize();
                var ahead = origin + flat * FallbackAhead;
                target = SnowSurface.OnSnow(new Vector2(ahead.x, ahead.z));
            }
            PlaceAt(target);
        }

        int SlotFor(ulong sender)
        {
            int free = -1;
            for (int i = 0; i < slots.Length; i++)
            {
                if (slots[i].Used && slots[i].Sender == sender) return i;
                if (!slots[i].Used && free < 0) free = i;
            }
            int idx = free >= 0 ? free : 0;
            slots[idx] = new SlotCache { Used = true, Sender = sender };
            return idx;
        }

        string LabelFor(int slotIndex, ulong sender)
        {
            ref var slot = ref slots[slotIndex];
            bool online = NetSession.Online;
            int version = NetSession.NamesVersion;
            var lang = GameSettings.Lang;
            if (slot.Title == null || slot.Online != online || slot.NamesVersion != version || slot.Lang != lang)
            {
                slot.Online = online;
                slot.NamesVersion = version;
                slot.Lang = lang;
                slot.Title = online || !string.IsNullOrEmpty(NetSession.OwnName)
                    ? NetSession.NameOf(sender)
                    : GameSettings.T("İşaret", "Ping");
            }
            return slot.Title;
        }

        /// <summary>
        /// Projects a screen point into the UI rect, clamping off-screen or behind-camera markers to the edge.
        /// Mirrors coordinates only when z &lt; 0 (where perspective divide flips them), never for small positive z.
        /// </summary>
        public static bool ProjectIndicator(Vector3 screen, float screenHeight, float uiWidth, float uiHeight,
                                            out float x, out float y, out string arrow)
        {
            float scale = screenHeight / uiHeight;
            x = screen.x / scale;
            y = (screenHeight - screen.y) / scale;
            bool behind = screen.z < 0f;
            bool offScreen = screen.z <= 0.05f || x < EdgeMarginX || x > uiWidth - EdgeMarginX
                             || y < EdgeMarginY || y > uiHeight - EdgeMarginY;
            arrow = null;
            if (!offScreen) return false;
            if (behind)
            {
                x = uiWidth - x;
                y = uiHeight - y;
            }
            var center = new Vector2(uiWidth * 0.5f, uiHeight * 0.5f);
            var dir = new Vector2(x - center.x, y - center.y);
            if (dir.sqrMagnitude < 1e-4f) dir = Vector2.down;
            float halfW = Mathf.Max(40f, uiWidth * 0.5f - EdgeMarginX);
            float halfH = Mathf.Max(40f, uiHeight * 0.5f - EdgeMarginY);
            float tx = Mathf.Abs(dir.x) > 1e-4f ? halfW / Mathf.Abs(dir.x) : float.MaxValue;
            float ty = Mathf.Abs(dir.y) > 1e-4f ? halfH / Mathf.Abs(dir.y) : float.MaxValue;
            float t = Mathf.Min(tx, ty);
            x = center.x + dir.x * t;
            y = center.y + dir.y * t;
            arrow = Mathf.Abs(dir.x) >= Mathf.Abs(dir.y)
                ? (dir.x < 0f ? "<" : ">")
                : (dir.y < 0f ? "^" : "v");
            return true;
        }

        void OnGUI()
        {
            if (Event.current.type != EventType.Repaint) return;
            if (GameMenu.IsOpen || MapView.IsOpen || InteractionSystem.MenuOpen || PrototypeHud.HelpOpen) return;
            if (GameSettings.Hud == GameSettings.HudMode.Off) return;

            float now = Time.unscaledTime;
            int count = board.GetActive(ActiveMap(), now, drawBuffer);
            if (count == 0) return;

            var eye = Camera.main;
            if (!eye) return;

            GUI.depth = 1;
            ui.Begin();
            var own = FindRider();
            var measureFrom = own ? own.transform.position : eye.transform.position;

            for (int i = 0; i < count; i++)
            {
                var entry = drawBuffer[i];
                float remaining = PingBoard.Remaining(entry, now);
                float age = now - entry.PlacedAt;
                float fade = Mathf.Clamp01(Mathf.Min(age / 0.15f, remaining / 0.7f));
                if (fade <= 0.01f) continue;

                var beacon = entry.Position + Vector3.up * 1.4f;
                var screen = eye.WorldToScreenPoint(beacon);
                bool offScreen = ProjectIndicator(screen, Screen.height, ui.Width, ui.Height, out float x, out float y, out string arrow);

                float distance = Vector3.Distance(measureFrom, entry.Position);
                int metres = distance < 100f ? Mathf.RoundToInt(distance) : Mathf.RoundToInt(distance / 10f) * 10;
                int slotIdx = SlotFor(entry.Sender);
                string title = LabelFor(slotIdx, entry.Sender);
                if (slots[slotIdx].Distance.Stale(metres)) slots[slotIdx].Distance.Text = metres + " m";
                string distText = slots[slotIdx].Distance.Text;

                var colour = NameTag.ColourOf(entry.Sender);
                float titleW = ui.Measure(title, 19, true);
                float distW = ui.Measure(distText, 17, false);
                float arrowW = arrow != null ? 20f : 0f;
                float cardW = 12f + arrowW + 14f + 8f + titleW + 18f + distW + 14f;
                float cardH = 38f;
                float cardY = offScreen ? y - cardH * 0.5f : y - cardH - 22f;
                var card = new Rect(Mathf.Clamp(x - cardW * 0.5f, 12f, ui.Width - cardW - 12f),
                                    Mathf.Clamp(cardY, 12f, ui.Height - cardH - 12f), cardW, cardH);

                ui.Alpha = fade;
                ui.Sheet(card, UiKit.Card);

                float cursor = card.x + 10f;
                if (arrow != null)
                {
                    ui.Label(new Rect(cursor, card.y, 16f, cardH - 3f), arrow, 18, colour, TextAnchor.MiddleCenter, true);
                    cursor += arrowW;
                }
                ui.Dot(new Rect(cursor, card.y + (cardH - 12f) * 0.5f - 1f, 12f, 12f), colour);
                cursor += 20f;
                ui.Label(new Rect(cursor, card.y, titleW + 4f, cardH - 3f), title, 19, Color.white, TextAnchor.MiddleLeft, true);
                cursor += titleW + 9f;
                ui.Flat(new Rect(cursor, card.y + 10f, 1.5f, 16f), new Color(1f, 1f, 1f, 0.25f));
                cursor += 9f;
                ui.Label(new Rect(cursor, card.y, distW + 4f, cardH - 3f), distText, 17, UiKit.Soft, TextAnchor.MiddleLeft);

                // Remaining-time bar along the bottom edge of the pill.
                float frac = Mathf.Clamp01(remaining / PingBoard.Lifetime);
                ui.Flat(new Rect(card.x + 6f, card.yMax - 4f, (card.width - 12f) * frac, 2.5f), colour);

                if (!offScreen)
                {
                    // Vertical pin stem and pulsing beacon on the world spot.
                    float pulse = (now * 1.4f + entry.Sender * 0.37f) % 1f;
                    float ringSize = Mathf.Lerp(14f, 40f, pulse);
                    var prev = GUI.color;
                    GUI.color = new Color(colour.r, colour.g, colour.b, (1f - pulse) * 0.85f * fade);
                    GUI.DrawTexture(new Rect(x - ringSize * 0.5f, y - ringSize * 0.5f, ringSize, ringSize), MapIcons.Ring, ScaleMode.StretchToFill, true);
                    GUI.color = prev;

                    ui.Flat(new Rect(x - 1f, card.yMax + 1f, 2f, Mathf.Max(4f, y - card.yMax - 6f)), new Color(colour.r, colour.g, colour.b, 0.9f));
                    ui.Dot(new Rect(x - 5f, y - 5f, 10f, 10f), colour);
                }
            }
            ui.Alpha = 1f;
        }
    }
}
