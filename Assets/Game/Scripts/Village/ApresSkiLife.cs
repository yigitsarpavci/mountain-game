using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace Mountain
{
    /// <summary>
    /// Resort apres-ski atmosphere in the village and at the mountain hub:
    /// - Upbeat procedural alpine apres-ski music from the bar speakers (louder in afternoon/evening)
    /// - GPU-instanced ski & snowboard racks packed outside bars, cafe terrace and base hub
    /// - Sunny wooden/canvas reclining deck chairs (usable with F via InteractionSystem)
    /// - Skiers stomping snow off their ski boots on steps outside the bar/terrace (audio + animation)
    /// </summary>
    public class ApresSkiLife : MonoBehaviour
    {
        const float StomperSeen = 160f;

        class BootStomper
        {
            public ResortFigures.Figure figure;
            public Vector3 position;
            public float timer, stompProgress;
            public bool stomping, soundPlayed;
            public float phase;
        }

        readonly List<Voice3D> musicVoices = new();
        readonly List<BootStomper> stompers = new();
        readonly List<Vector3> stepSpots = new();

        MapDefinition builtFor;
        VillageSite site;       // the village being dressed
        EnvironmentController env;
        RiderMotor rider;
        InteractionSystem interactions;
        Camera cachedCam;
        InstancedPropBatcher batcher;
        Voice3D stompVoice;
        float playerStompCooldown;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Watch()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (!FindAnyObjectByType<RiderMotor>() || FindAnyObjectByType<ApresSkiLife>()) return;
            var go = new GameObject("Apres-Ski Life", typeof(ApresSkiLife));
            SceneManager.MoveGameObjectToScene(go, scene);
        }

        void Start()
        {
            builtFor = MountainShape.Map;
            env = FindAnyObjectByType<EnvironmentController>();
            rider = FindAnyObjectByType<RiderMotor>();
            interactions = FindAnyObjectByType<InteractionSystem>();

            batcher = gameObject.AddComponent<InstancedPropBatcher>();
            batcher.BindMap(builtFor);

            stompVoice = Voice3D.Make("Boot Stomp", transform, Vector3.zero, null, 72f, loop: false, ambience: true);

            foreach (var each in builtFor.Sites) { site = each; BuildVillageApresSki(); }
            BuildMountainHubTerrace();
            batcher.Bake(140f);
        }

        Vector3 VillageWorld(Vector3 local)
        {
            var flat = site.ToWorld(new Vector2(local.x, local.z));
            var w = new Vector3(flat.x, 0f, flat.y);
            w.y = SnowSurface.HeightAt(w.x, w.z);
            return w;
        }

        Quaternion VillageRot(float localYaw) => Quaternion.Euler(0f, site.Yaw + localYaw, 0f);

        void BuildVillageApresSki()
        {
            var musicClip = ResortAudioKit.ApresSkiMusic();

            var plan = VillagePlan.Of(site);
            VillagePlan.House bar = plan.Bar, club = plan.Club, cafe = plan.Cafe;
            Vector3 Before(VillagePlan.House house, float x, float outward)
            {
                var at = house.Out(x, house.Depth * 0.5f + outward);
                return VillageWorld(new Vector3(at.x, 0f, at.y));
            }
            Vector3 On(VillagePlan.Spot spot) => VillageWorld(new Vector3(spot.At.x, 0f, spot.At.y));

            // 1. Music from the fronts of the two bars.
            float high = plan.OldTown ? 2.45f : 3.4f, outThere = plan.OldTown ? 0.62f : 0.45f;
            AddBarSpeaker("Bar Speaker", Before(bar, 2.6f, outThere) + Vector3.up * high, VillageRot(bar.Yaw), musicClip, 84f);
            AddBarSpeaker("Flamingo Speaker", Before(club, 2.6f, outThere) + Vector3.up * high, VillageRot(club.Yaw), musicClip, 79f);

            // 2. Racks packed with skis and boards before the bar, the cafe and the shops.
            for (int i = 0; i < plan.Racks.Length; i++) BuildSkiRack(On(plan.Racks[i]), VillageRot(plan.Racks[i].Yaw), 8 - i % 3);

            // 3. Deck chairs in the sun.
            string villageChairTitle = site.OldTown ? "Ocakbaşı Güneş Şezlongu" : "Köy Güneş Şezlongu";
            BuildDeckChairRow(On(plan.DeckRows[0]), VillageRot(plan.DeckRows[0].Yaw), 3, villageChairTitle, true);
            BuildDeckChairRow(On(plan.DeckRows[1]), VillageRot(plan.DeckRows[1].Yaw), 3, "Kar Kafe Şezlongu", false);

            // 4. People stamping the snow off their boots by the steps.
            Vector3 stompA = Before(bar, -1.6f, 2.4f), stompB = Before(cafe, 3.8f, 7.4f), stompC = Before(club, -1.6f, 2.4f);
            stepSpots.Add(stompA);
            stepSpots.Add(stompB);
            stepSpots.Add(stompC);

            stompers.Add(BuildBootStomper("BarStomper", stompA, VillageRot(bar.Yaw + 180f), 0));
            stompers.Add(BuildBootStomper("CafeStomper", stompB, VillageRot(cafe.Yaw + 180f), 1));
        }

        /// <summary>
        /// Adds a sunny alpine sun-terrace with reclining deck chairs, ski racks and gentle
        /// outdoor terrace music up at the gondola top hub .
        /// </summary>
        void BuildMountainHubTerrace()
        {
            int gondola = -1;
            for (int l = 0; l < MountainShape.Lifts.Length; l++)
                if (MountainShape.Lifts[l].Kind == LiftKind.Gondola) { gondola = l; break; }
            if (gondola < 0) return;

            var loop = new LiftLoop(gondola);
            var down = LiftLayout.Direction(gondola);
            var side = Vector3.Cross(Vector3.up, down).normalized;
            var fences = LiftFence.All();

            // Choose a sunny open snow apron beside the gondola top station, well clear of the fence
            var anchor = LiftLayout.TopStation(gondola) - side * 13.5f + down * 6.5f;
            var anchor2D = new Vector2(anchor.x, anchor.z);
            if (LiftFence.Fenced(fences, anchor2D, 4f))
                anchor2D -= new Vector2(side.x, side.z) * 5f;
            var worldAt = SnowSurface.OnSnow(anchor2D);
            var facing = Quaternion.LookRotation(new Vector3(down.x, 0f, down.z));

            string chairTitle = "Zirve Şezlongu";
            BuildDeckChairRow(worldAt, facing, 4, chairTitle, true);

            var rackAt = worldAt + (facing * new Vector3(4.2f, 0f, -1.2f));
            rackAt.y = SnowSurface.HeightAt(rackAt.x, rackAt.z);
            BuildSkiRack(rackAt, facing * Quaternion.Euler(0f, -25f, 0f), 7);

            // Soft outdoor alpine terrace music box at the mountain hub
            AddBarSpeaker("Hub Terrace Speaker", worldAt + (facing * new Vector3(-3.8f, 2.2f, -1.6f)), facing,
                          ResortAudioKit.ApresSkiMusic(), 76f, onPole: true);

            var hubStomp = worldAt + (facing * new Vector3(2.8f, 0f, 1.4f));
            hubStomp.y = SnowSurface.HeightAt(hubStomp.x, hubStomp.z);
            stepSpots.Add(hubStomp);
            stompers.Add(BuildBootStomper("HubStomper", hubStomp, facing * Quaternion.Euler(0f, 180f, 0f), 2));
        }

        void AddBarSpeaker(string name, Vector3 worldPos, Quaternion rot, AudioClip clip, float decibels, bool onPole = false)
        {
            var box = new GameObject(name).transform;
            box.SetParent(transform, false);
            box.SetPositionAndRotation(worldPos, rot);

            var dark = ResortProps.Surface("SpeakerDark", new Color(0.08f, 0.09f, 0.11f), 0.3f);
            var warmLed = ResortProps.Lamp("SpeakerLed", new Color(0.95f, 0.65f, 0.2f), new Color(2.6f, 1.4f, 0.35f));
            ResortProps.Part(box, PrimitiveType.Cube, dark, Vector3.zero, new Vector3(0.36f, 0.52f, 0.28f), shadows: ShadowCastingMode.Off);
            ResortProps.Part(box, PrimitiveType.Cube, warmLed, new Vector3(0f, 0.18f, 0.145f), new Vector3(0.28f, 0.015f, 0.012f), shadows: ShadowCastingMode.Off);
            // Woofer and tweeter behind a rubber ring each.
            var rubber = ResortProps.Surface("SpeakerRubber", new Color(0.20f, 0.21f, 0.23f), 0.25f);
            var ahead = Quaternion.Euler(90f, 0f, 0f);
            ResortProps.Part(box, PrimitiveType.Cylinder, rubber, new Vector3(0f, -0.08f, 0.142f), new Vector3(0.28f, 0.008f, 0.28f), ahead, ShadowCastingMode.Off);
            ResortProps.Part(box, PrimitiveType.Cylinder, dark, new Vector3(0f, -0.08f, 0.148f), new Vector3(0.21f, 0.008f, 0.21f), ahead, ShadowCastingMode.Off);
            ResortProps.Part(box, PrimitiveType.Cylinder, rubber, new Vector3(0f, 0.11f, 0.142f), new Vector3(0.09f, 0.008f, 0.09f), ahead, ShadowCastingMode.Off);
            var iron = ResortProps.Surface("SpeakerIron", new Color(0.12f, 0.13f, 0.14f), 0.4f, 0.5f);
            if (onPole)
            {
                // Out on the terrace it stands on a post in the snow.
                float down = worldPos.y - SnowSurface.HeightAt(worldPos.x, worldPos.z) + 0.25f;
                ResortProps.Part(box, PrimitiveType.Cylinder, iron, new Vector3(0f, -down * 0.5f, -0.02f), new Vector3(0.07f, down * 0.5f, 0.07f), shadows: ShadowCastingMode.On);
                ResortProps.Part(box, PrimitiveType.Cylinder, iron, new Vector3(0f, -0.27f, -0.02f), new Vector3(0.2f, 0.012f, 0.2f), shadows: ShadowCastingMode.Off);
            }
            else
            {
                // On a front it hangs from an arm that reaches into the wall.
                ResortProps.Part(box, PrimitiveType.Cube, iron, new Vector3(0f, 0f, -0.42f), new Vector3(0.05f, 0.05f, 0.64f), shadows: ShadowCastingMode.Off);
            }

            var voice = Voice3D.Make(name + " Music", box, Vector3.zero, clip, decibels, loop: true, ambience: true);
            voice.level = 0.55f;
            musicVoices.Add(voice);
        }

        /// <summary>
        /// Builds a timber A-frame ski rack packed with GPU-instanced colourful skis, bindings,
        /// poles and snowboards.
        /// </summary>
        void BuildSkiRack(Vector3 origin, Quaternion rot, int pairs)
        {
            var cube = ResortProps.PrimitiveMesh(PrimitiveType.Cube);
            var cyl = ResortProps.PrimitiveMesh(PrimitiveType.Cylinder);
            var wood = ResortProps.Surface("RackWood", new Color(0.38f, 0.23f, 0.12f), 0.12f);
            var iron = ResortProps.Surface("RackBinding", new Color(0.05f, 0.053f, 0.06f), 0.42f);
            var print = ResortProps.Surface("RackPrint", new Color(0.9f, 0.92f, 0.94f), 0.45f);
            var props = RackProps.Load();
            Material[] skiMats =
            {
                ResortProps.Surface("SkiRackRed", new Color(0.82f, 0.14f, 0.12f), 0.45f),
                ResortProps.Surface("SkiRackBlue", new Color(0.10f, 0.42f, 0.84f), 0.45f),
                ResortProps.Surface("SkiRackYellow", new Color(0.92f, 0.72f, 0.08f), 0.45f),
                ResortProps.Surface("SkiRackTeal", new Color(0.08f, 0.58f, 0.56f), 0.45f),
                ResortProps.Surface("SkiRackOrange", new Color(0.92f, 0.40f, 0.08f), 0.45f)
            };

            float width = Mathf.Max(2.2f, pairs * 0.34f + 0.6f);
            void Inst(Mesh m, Material mat, Vector3 localP, Quaternion localR, Vector3 localS)
            {
                var wp = origin + rot * localP;
                var wr = rot * localR;
                batcher.Add(m, mat, Matrix4x4.TRS(wp, wr, localS), 220f, ShadowCastingMode.Off);
            }

            // Timber A-frame rack structure
            foreach (float sx in new[] { -width * 0.5f, width * 0.5f })
            {
                Inst(cube, wood, new Vector3(sx, 0.55f, -0.22f), Quaternion.Euler(14f, 0f, 0f), new Vector3(0.09f, 1.15f, 0.09f));
                Inst(cube, wood, new Vector3(sx, 0.55f, 0.22f), Quaternion.Euler(-14f, 0f, 0f), new Vector3(0.09f, 1.15f, 0.09f));
            }
            Inst(cube, wood, new Vector3(0f, 1.02f, 0f), Quaternion.identity, new Vector3(width + 0.16f, 0.09f, 0.14f));
            Inst(cube, wood, new Vector3(0f, 0.25f, 0f), Quaternion.identity, new Vector3(width + 0.1f, 0.08f, 0.56f));

            // Colourful skis leaning in pairs + poles + one snowboard on the end
            for (int i = 0; i < pairs; i++)
            {
                float x = -width * 0.44f + (i / (float)Mathf.Max(1, pairs - 1)) * (width * 0.88f);
                var col = skiMats[i % skiMats.Length];
                float side = (i % 2 == 0) ? 1f : -1f;
                var lean = Quaternion.Euler(-side * 11f, 0f, (i % 3 - 1) * 1.8f);
                Vector3 at = new(x, 0.88f, side * 0.18f);

                // A pair standing base to base, as skis are carried and left.
                var away = lean * Quaternion.Euler(0f, side < 0f ? 180f : 0f, 0f);
                for (int k = 0; k < 2; k++)
                {
                    var turn = away * Quaternion.Euler(0f, k * 180f, 0f);
                    var foot = at + away * new Vector3(0.012f * (i % 3 - 1), 0f, k == 0 ? 0.012f : -0.012f);
                    var one = new Vector3(1f, 0.95f + 0.05f * (i % 3), 1f);
                    Inst(props.skiPaint, col, foot, turn, one);
                    Inst(props.skiDark, iron, foot, turn, one);
                    Inst(props.skiMark, i % 3 == 1 ? iron : print, foot, turn, one);
                }

                // Matching ski pole leaned beside every second pair
                if (i % 2 == 0)
                    Inst(cyl, iron, at + new Vector3(0.11f, -0.22f, side * 0.04f), lean, new Vector3(0.018f, 0.58f, 0.018f));
            }

            // A snowboard propped at the end of the rack.
            var sbRot = Quaternion.Euler(-12f, 8f, 0f) * Quaternion.Euler(0f, 180f, 0f);
            var sbAt = new Vector3(width * 0.5f + 0.26f, 0.8f, 0.14f);
            Inst(props.boardPaint, skiMats[(pairs + 2) % skiMats.Length], sbAt, sbRot, Vector3.one);
            Inst(props.boardDark, iron, sbAt, sbRot, Vector3.one);
            Inst(props.boardMark, print, sbAt, sbRot, Vector3.one);
        }

        /// <summary>
        /// Builds a sunny row of wooden-framed striped reclining deck chairs (şezlong) with a side
        /// barrel table and registers each chair as a usable Interactable seat!
        /// </summary>
        /// <summary>Tilts a yaw-only prop to the ground under its four feet (a plane through the corners' snow heights)
        /// and sets its origin to the average height, so the legs on every side rest on the slope.</summary>
        public static Quaternion TiltToGround(ref Vector3 pos, Quaternion yaw, float halfWidth, float halfLength)
        {
            var centre = pos;
            float H(float sx, float sz)
            {
                var p = centre + yaw * new Vector3(sx, 0f, sz);
                return SnowSurface.HeightAt(p.x, p.z);
            }
            float hFL = H(-halfWidth, halfLength), hFR = H(halfWidth, halfLength);
            float hBL = H(-halfWidth, -halfLength), hBR = H(halfWidth, -halfLength);
            // Local-space gradients of the plane: rise per metre across (x) and along (z).
            float dx = ((hFR + hBR) - (hFL + hBL)) / (4f * halfWidth);
            float dz = ((hFL + hFR) - (hBL + hBR)) / (4f * halfLength);
            pos.y = (hFL + hFR + hBL + hBR) * 0.25f;
            var normalLocal = new Vector3(-dx, 1f, -dz).normalized;
            return yaw * Quaternion.FromToRotation(Vector3.up, normalLocal);
        }

        void BuildDeckChairRow(Vector3 origin, Quaternion rot, int count, string seatTitle, bool redStripe)
        {
            var wood = ResortProps.Surface("DeckChairWood", new Color(0.54f, 0.34f, 0.17f), 0.18f);
            var canvasA = ResortProps.Surface(redStripe ? "DeckRed" : "DeckBlue",
                redStripe ? new Color(0.80f, 0.14f, 0.14f) : new Color(0.12f, 0.38f, 0.76f), 0.08f);
            var canvasB = ResortProps.Surface("DeckCream", new Color(0.95f, 0.93f, 0.87f), 0.08f);
            var mugMat = ResortProps.Surface("DeckMug", new Color(0.85f, 0.22f, 0.12f), 0.35f);

            float spacing = 1.28f;
            float startX = -(count - 1) * spacing * 0.5f;

            for (int i = 0; i < count; i++)
            {
                var pos = origin + rot * new Vector3(startX + i * spacing, 0f, 0f);
                var chairRot = TiltToGround(ref pos, rot, 0.34f, 0.6f);
                var chair = new GameObject($"DeckChair_{i}").transform;
                chair.SetParent(transform, false);
                chair.SetPositionAndRotation(pos, chairRot);

                // Folding wooden X-frame legs and side armrests
                foreach (float sx in new[] { -0.34f, 0.34f })
                {
                    ResortProps.Rod(chair, wood, new Vector3(sx, 0.02f, -0.58f), new Vector3(sx, 0.88f, 0.28f), 0.048f, ShadowCastingMode.On);
                    ResortProps.Rod(chair, wood, new Vector3(sx, 0.02f, 0.48f), new Vector3(sx, 0.78f, -0.38f), 0.048f, ShadowCastingMode.Off);
                    ResortProps.Part(chair, PrimitiveType.Cube, wood, new Vector3(sx, 0.54f, -0.05f), new Vector3(0.06f, 0.045f, 0.68f), shadows: ShadowCastingMode.Off);
                }
                // Crossbars
                ResortProps.Part(chair, PrimitiveType.Cube, wood, new Vector3(0f, 0.84f, -0.34f), new Vector3(0.72f, 0.05f, 0.05f), shadows: ShadowCastingMode.Off);
                ResortProps.Part(chair, PrimitiveType.Cube, wood, new Vector3(0f, 0.28f, 0.36f), new Vector3(0.72f, 0.05f, 0.05f), shadows: ShadowCastingMode.Off);

                // Striped reclined canvas sling (5 longitudinal stripes)
                var slingRot = Quaternion.Euler(34f, 0f, 0f);
                for (int s = 0; s < 5; s++)
                {
                    float sx = -0.24f + s * 0.12f;
                    var stripeMat = s % 2 == 0 ? canvasA : canvasB;
                    ResortProps.Part(chair, PrimitiveType.Cube, stripeMat, new Vector3(sx, 0.52f, -0.02f), new Vector3(0.118f, 0.022f, 1.12f), slingRot, ShadowCastingMode.On);
                }

                // Make the deck chair genuinely usable with F!
                var seatObj = new GameObject("DeckChairSeat");
                seatObj.transform.SetParent(chair, false);
                seatObj.transform.localPosition = new Vector3(0f, 0.05f, 0.16f);
                seatObj.transform.localRotation = Quaternion.identity;
                var inter = seatObj.AddComponent<Interactable>();
                inter.kind = PlaceKind.Seat;
                inter.title = seatTitle;
                inter.reach = 2.1f;
                if (interactions) interactions.Register(inter);

                // Small wooden side table + hot drink mug between pairs of chairs
                if (i % 2 == 0 && i + 1 < count)
                {
                    var tbl = origin + rot * new Vector3(startX + (i + 0.5f) * spacing, 0f, 0.15f);
                    tbl.y = SnowSurface.HeightAt(tbl.x, tbl.z);
                    var tGo = new GameObject("DeckSideTable").transform;
                    tGo.SetParent(transform, false);
                    tGo.SetPositionAndRotation(tbl, rot);
                    ResortProps.Part(tGo, PrimitiveType.Cylinder, wood, new Vector3(0f, 0.28f, 0f), new Vector3(0.38f, 0.28f, 0.38f), shadows: ShadowCastingMode.Off);
                    ResortProps.Part(tGo, PrimitiveType.Cylinder, mugMat, new Vector3(0.06f, 0.61f, 0.02f), new Vector3(0.09f, 0.06f, 0.09f), shadows: ShadowCastingMode.Off);
                }
            }
        }

        /// <summary>A person in ski boots, made with the crowd's own figure (live puppet near, frozen mesh far).</summary>
        BootStomper BuildBootStomper(string name, Vector3 pos, Quaternion rot, int palette)
        {
            // Wardrobe colours 0 blue, 1 red, 2 green: jackets as the old stompers wore.
            var figure = ResortFigures.Make(transform, name, palette * 2 + palette % 2);
            figure.root.SetPositionAndRotation(pos, rot);
            return new BootStomper
            {
                figure = figure,
                position = pos,
                timer = 2.5f + palette * 3.1f,
                phase = palette * 2.1f
            };
        }

        void Update()
        {
            if (builtFor != null && !ReferenceEquals(MountainShape.Map, builtFor)) return;
            if (!cachedCam) cachedCam = Camera.main;
            float dt = Mathf.Min(Time.deltaTime, 0.05f);
            float now = Time.time;
            Vector3 eye = cachedCam ? cachedCam.transform.position : (rider ? rider.transform.position : Vector3.zero);

            // 1. Apres-ski bar music level modulated by time of day
            float hours = env ? env.Hours : SkyState.DayHour;
            float musicLevel = ResortCatalog.ApresSkiLevel(hours) * 0.78f;
            for (int i = 0; i < musicVoices.Count; i++)
                if (musicVoices[i]) musicVoices[i].level = musicLevel;

            // 2. Animated ski-boot stompers outside bar/terrace doorways
            float cullSq = StomperSeen * StomperSeen * DistanceCuller.DetailScale * DistanceCuller.DetailScale;
            for (int i = 0; i < stompers.Count; i++)
            {
                var s = stompers[i];
                if (!s.figure.root) continue;
                float dSq = (s.position - eye).sqrMagnitude;
                var pose = new PoseInput { SkiBoots = 1f };
                if (dSq <= cullSq)
                {
                    if (!s.stomping)
                    {
                        s.timer -= dt;
                        if (s.timer <= 0f)
                        {
                            s.stomping = true;
                            s.stompProgress = 0f;
                            s.soundPlayed = false;
                        }
                        // Chatting and warming up their hands while they wait
                        pose.Look = Mathf.Sin(now * 0.9f + s.phase) * 40f;
                        pose.Gesture = Gesture.Warm;
                        pose.Act = Mathf.Clamp01(Mathf.Sin(now * 0.35f + s.phase) * 2f);
                    }
                    else
                    {
                        s.stompProgress += dt;
                        // Quick double stomp: left boot, then right boot, as one marching step in place
                        float k = Mathf.Clamp01(s.stompProgress / 1.1f);
                        pose.Walk = 0.55f * Mathf.Sin(k * Mathf.PI);
                        pose.WalkPhase = k * Mathf.PI * 2f;

                        if (!s.soundPlayed && s.stompProgress >= 0.22f)
                        {
                            s.soundPlayed = true;
                            if (stompVoice && dSq < 32f * 32f)
                            {
                                stompVoice.transform.position = s.position + Vector3.up * 0.2f;
                                stompVoice.Once(ResortAudioKit.BootStomp(), 0.72f, Random.Range(0.93f, 1.07f));
                            }
                        }

                        if (s.stompProgress >= 1.1f)
                        {
                            s.stomping = false;
                            s.timer = Random.Range(5.5f, 12.5f);
                        }
                    }
                }
                s.figure.Tick(dSq, cullSq, pose, MoveKind.Walk, dt, pose.Walk > 0.05f ? ResortFigures.Far.Walk : ResortFigures.Far.Stand);
            }

            // 3. Subtle player boot-stomp audio cue when arriving on foot at bar/terrace steps
            if (playerStompCooldown > 0f) playerStompCooldown -= dt;
            if (rider && rider.Kind == MoveKind.Walk && playerStompCooldown <= 0f && stompVoice)
            {
                var pPos = rider.transform.position;
                for (int i = 0; i < stepSpots.Count; i++)
                {
                    if ((pPos - stepSpots[i]).sqrMagnitude < 3.2f * 3.2f)
                    {
                        playerStompCooldown = 14f;
                        stompVoice.transform.position = pPos;
                        stompVoice.Once(ResortAudioKit.BootStomp(), 0.65f, 1f);
                        break;
                    }
                }
            }
        }
    }
}
