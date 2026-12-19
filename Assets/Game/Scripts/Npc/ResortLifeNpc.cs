using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace Mountain
{
    /// <summary>
    /// Specialty resort NPCs that give the mountain unmistakable real-life character:
    /// - Ski Patrol in rescue-red jackets with white patrol cross, towing akja rescue sleds (+ hub patrol post)
    /// - Ski School groups: uniformed instructor leading 4–5 kids in a snowplough snake line on blue runs
    /// - People sitting on the snow (snowboarders strapping in & skiers resting on sunny verges)
    /// - Scenic photo stops (photographer holding up camera with flash + friends posing & waving)
    /// Zero per-frame allocations, strict distance culling, and builtFor map guard.
    /// </summary>
    public class ResortLifeNpc : MonoBehaviour
    {
        const float DynamicSeen = 360f;
        const float StaticGroupSeen = 220f;

        class PatrolUnit
        {
            public int pisteIndex;
            public float distance, speed, phase;
            public Transform patroller, sled;
            public ResortFigures.Figure figure;
            public Renderer[] renderers;        // the rescue sled's parts
            public bool stationed;
            public bool hidden;
        }

        class SchoolMember
        {
            public ResortFigures.Figure figure;
            public float scale;
            public bool instructor;
        }

        class SkiSchoolGroup
        {
            public int pisteIndex;
            public float leaderDistance, speed, amplitude, wavelength;
            public float laughCooldown;
            public SchoolMember[] members;
        }

        class SnowSitterGroup
        {
            public Vector3 anchor;
            public ResortFigures.Figure[] figures;
            public Renderer[] renderers;        // skis and boards beside them
            public float phase;
            public bool hidden;
        }

        class PhotoStopGroup
        {
            public Vector3 anchor;
            public ResortFigures.Figure photographer, posingA, posingB;
            public MeshRenderer flashDot;
            public Renderer[] renderers;        // planted skis
            public float flashTimer, phase;
            public bool hidden;
        }

        readonly List<PatrolUnit> patrols = new();
        readonly List<SkiSchoolGroup> schools = new();
        readonly List<SnowSitterGroup> snowSitters = new();
        readonly List<PhotoStopGroup> photoStops = new();

        MapDefinition builtFor;
        RiderMotor rider;
        Camera cachedCam;
        Voice3D kidsVoice;
        Material flashOn, flashOff;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Watch()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (!FindAnyObjectByType<RiderMotor>() || FindAnyObjectByType<ResortLifeNpc>()) return;
            var go = new GameObject("Resort Life NPCs", typeof(ResortLifeNpc));
            SceneManager.MoveGameObjectToScene(go, scene);
        }

        /// <summary>
        /// Pure sinusoidal snake-line math for ski school groups (unit-tested in EditMode):
        /// every child follows the exact same S-curve behind the instructor with fixed spacing.
        /// </summary>
        public static void SnakePosition(float leaderDistance, int slotIndex, float spacing,
                                         float amplitude, float wavelength, float maxLength,
                                         out float along, out float side, out float turnSlope)
        {
            float raw = leaderDistance - slotIndex * spacing;
            float span = Mathf.Max(40f, maxLength - 40f);
            along = 20f + Mathf.Repeat(raw - 20f, span);
            float k = (Mathf.PI * 2f) / Mathf.Max(12f, wavelength);
            side = Mathf.Sin(along * k) * amplitude;
            turnSlope = Mathf.Cos(along * k) * amplitude * k;
        }

        void Start()
        {
            builtFor = MountainShape.Map;
            rider = FindAnyObjectByType<RiderMotor>();

            flashOn = ResortProps.Lamp("PhotoFlashOn", new Color(1f, 1f, 0.95f), new Color(6f, 6f, 5.5f));
            flashOff = ResortProps.Surface("PhotoFlashOff", new Color(0.10f, 0.10f, 0.12f), 0.5f);
            kidsVoice = Voice3D.Make("Ski School Kids", transform, Vector3.zero, null, 74f, loop: false, ambience: true);

            var fences = LiftFence.All();
            SpawnSkiPatrols(fences);
            SpawnSkiSchools();
            SpawnSnowSitters(fences);
            SpawnPhotoStops(fences);
        }

        // ========================================================================= 1. SKI PATROL + AKJA

        void SpawnSkiPatrols(List<Vector2[]> fences)
        {
            var pistes = MountainShape.Pistes;
            if (pistes == null) return;

            string[] preferred = { "Kartal", "Uçurum", "Güneş", "Kurt Boğazı", "Dereboyu", "Çamlık 1" };

            int spawned = 0;
            for (int k = 0; k < preferred.Length && spawned < 5; k++)
            {
                for (int i = 0; i < pistes.Length; i++)
                {
                    if (pistes[i].Name != preferred[k] || pistes[i].Length < 180f) continue;
                    var unit = BuildPatrolUnit($"SkiPatrol_{pistes[i].Name}", false);
                    unit.pisteIndex = i;
                    unit.distance = pistes[i].Length * (0.2f + spawned * 0.25f);
                    unit.speed = 5.4f + spawned * 0.4f;
                    unit.phase = spawned * 2.1f;
                    patrols.Add(unit);
                    spawned++;
                    break;
                }
            }

            // Stationed Ski Patrol checkpoint right beside the gondola top station 
            int gondola = -1;
            for (int l = 0; l < MountainShape.Lifts.Length; l++)
                if (MountainShape.Lifts[l].Kind == LiftKind.Gondola) { gondola = l; break; }
            if (gondola >= 0)
            {
                var down = LiftLayout.Direction(gondola);
                var side = Vector3.Cross(Vector3.up, down).normalized;
                var spot = LiftLayout.TopStation(gondola) + side * 10.5f + down * 4.5f;
                var spot2D = new Vector2(spot.x, spot.z);
                if (LiftFence.Fenced(fences, spot2D, 3f)) spot2D += new Vector2(side.x, side.z) * 4f;
                var unit = BuildPatrolUnit("SkiPatrol_HubStation", true);
                unit.stationed = true;
                unit.phase = 5.4f;
                ResortProps.PlaceOnSnow(unit.patroller, spot2D, new Vector2(down.x, down.z), alignNormal: true);
                var sledAt = spot2D - new Vector2(down.x, down.z).normalized * 2.2f;
                ResortProps.PlaceOnSnow(unit.sled, sledAt, new Vector2(down.x, down.z), alignNormal: true);
                patrols.Add(unit);
            }
        }

        PatrolUnit BuildPatrolUnit(string name, bool stationed)
        {
            var holder = new GameObject(name).transform;
            holder.SetParent(transform, false);

            var patrolRed = ResortProps.Surface("PatrolRed", new Color(0.84f, 0.08f, 0.08f), 0.2f);
            var crossWhite = ResortProps.Surface("PatrolCrossWhite", new Color(0.97f, 0.97f, 0.98f), 0.15f);
            var pantsBlack = ResortProps.Surface("PatrolPants", new Color(0.09f, 0.10f, 0.12f), 0.22f);
            var steel = ResortProps.Surface("AkjaSteel", new Color(0.72f, 0.75f, 0.78f), 0.55f, 0.45f);
            var akjaOrange = ResortProps.Surface("AkjaBlanket", new Color(0.95f, 0.44f, 0.06f), 0.15f);

            // Patroller: the crowd's own figure in red (wardrobe colour 1), wearing a pack that carries
            // the white patrol cross on its back and, in front, on the chest.
            var figure = ResortFigures.Make(holder, "Patroller", 2);
            figure.patrolPack = true;
            foreach (float z in new[] { -0.13f, 0.27f })
            {
                var cross = new GameObject("PatrolCross").transform;
                cross.localPosition = new Vector3(0f, z > 0f ? 0.06f : 0.02f, z);
                ResortProps.Part(cross, PrimitiveType.Cube, crossWhite, Vector3.zero, new Vector3(0.20f, 0.06f, 0.012f), shadows: ShadowCastingMode.Off);
                ResortProps.Part(cross, PrimitiveType.Cube, crossWhite, Vector3.zero, new Vector3(0.06f, 0.20f, 0.012f), shadows: ShadowCastingMode.Off);
                figure.AddExtra(cross, ResortFigures.Socket.Back);
            }
            var pat = figure.root;

            // Rescue Sled (Akja): red boat-like toboggan hull, twin aluminum shafts, rescue blanket & cross
            var sled = new GameObject("RescueAkja").transform;
            sled.SetParent(holder, false);
            ResortProps.Part(sled, PrimitiveType.Cube, patrolRed, new Vector3(0f, 0.15f, 0f), new Vector3(0.76f, 0.22f, 2.05f), shadows: ShadowCastingMode.On);
            // Tapered prow & stern rails
            ResortProps.Part(sled, PrimitiveType.Cube, patrolRed, new Vector3(0f, 0.20f, 1.12f), new Vector3(0.54f, 0.18f, 0.34f), Quaternion.Euler(-16f, 0f, 0f), ShadowCastingMode.Off);
            ResortProps.Part(sled, PrimitiveType.Cube, patrolRed, new Vector3(0f, 0.20f, -1.12f), new Vector3(0.54f, 0.18f, 0.34f), Quaternion.Euler(16f, 0f, 0f), ShadowCastingMode.Off);
            // Rolled orange rescue blanket + black straps + white medical cross on cover
            ResortProps.Part(sled, PrimitiveType.Capsule, akjaOrange, new Vector3(0f, 0.30f, -0.05f), new Vector3(0.54f, 0.75f, 0.28f), Quaternion.Euler(90f, 0f, 0f), ShadowCastingMode.Off);
            foreach (float sz in new[] { -0.42f, 0.32f })
                ResortProps.Part(sled, PrimitiveType.Cube, pantsBlack, new Vector3(0f, 0.32f, sz), new Vector3(0.68f, 0.06f, 0.08f), shadows: ShadowCastingMode.Off);
            ResortProps.Part(sled, PrimitiveType.Cube, crossWhite, new Vector3(0f, 0.44f, -0.05f), new Vector3(0.24f, 0.025f, 0.08f), shadows: ShadowCastingMode.Off);
            ResortProps.Part(sled, PrimitiveType.Cube, crossWhite, new Vector3(0f, 0.44f, -0.05f), new Vector3(0.08f, 0.025f, 0.24f), shadows: ShadowCastingMode.Off);
            // Twin aluminum pull shafts reaching forward to the patroller + rear guide handles
            foreach (float sx in new[] { -0.32f, 0.32f })
            {
                ResortProps.Rod(sled, steel, new Vector3(sx, 0.24f, 0.95f), new Vector3(sx * 0.9f, 0.88f, 2.25f), 0.036f);
                ResortProps.Rod(sled, steel, new Vector3(sx, 0.24f, -0.95f), new Vector3(sx * 0.95f, 0.85f, -1.75f), 0.034f);
            }

            return new PatrolUnit
            {
                patroller = pat,
                sled = sled,
                figure = figure,
                renderers = sled.GetComponentsInChildren<Renderer>(true)
            };
        }

        // ========================================================================= 2. SKI SCHOOL GROUPS

        void SpawnSkiSchools()
        {
            var pistes = MountainShape.Pistes;
            if (pistes == null) return;

            string[] preferred = { "Güneş", "Vadi", "Yayla 1" };

            int spawned = 0;
            for (int k = 0; k < preferred.Length && spawned < 3; k++)
            {
                for (int i = 0; i < pistes.Length; i++)
                {
                    if (pistes[i].Name != preferred[k] || pistes[i].Length < 180f) continue;
                    var group = BuildSkiSchoolGroup(i, pistes[i], spawned);
                    schools.Add(group);
                    spawned++;
                    break;
                }
            }
        }

        SkiSchoolGroup BuildSkiSchoolGroup(int pisteIndex, Piste run, int groupIndex)
        {
            var holder = new GameObject($"SkiSchool_{run.Name}").transform;
            holder.SetParent(transform, false);

            const int kidCount = 5;
            var members = new SchoolMember[1 + kidCount];
            // Wardrobe clothes: instructor blue; kids green, yellow, purple, pink, white (figure alternates).
            int[] kidClothes = { 2, 3, 4, 9, 5 };

            for (int m = 0; m < members.Length; m++)
            {
                bool inst = m == 0;
                float sc = inst ? 1.02f : 0.65f + (m % 3) * 0.035f;
                int colour = inst ? 0 : kidClothes[(m - 1) % kidClothes.Length] * 2 + m % 2;
                members[m] = new SchoolMember
                {
                    figure = ResortFigures.Make(holder, inst ? "Instructor" : $"Kid_{m}", colour, sc),
                    scale = sc,
                    instructor = inst
                };
            }

            return new SkiSchoolGroup
            {
                pisteIndex = pisteIndex,
                leaderDistance = Mathf.Clamp(run.Length * (0.28f + groupIndex * 0.22f), 60f, run.Length - 40f),
                speed = 2.85f,       // slow, controlled beginner snowplough pace
                amplitude = Mathf.Min(run.HalfWidth * 0.45f, 7.5f),
                wavelength = 48f,
                laughCooldown = 8f + groupIndex * 5f,
                members = members
            };
        }

        // ========================================================================= 3. PEOPLE SITTING ON THE SNOW

        /// <summary>How far the seat of the sledge-sit pose is lowered so the pelvis rests on the snow, m.</summary>
        const float SitDrop = 0.36f;

        void SpawnSnowSitters(List<Vector2[]> fences)
        {
            var pistes = MountainShape.Pistes;
            if (pistes == null) return;

            int spawned = 0;
            for (int p = 0; p < pistes.Length && spawned < 8; p++)
            {
                var run = pistes[p];
                if (run.Grade == Grade.Road || run.Length < 140f) continue;

                // Natural rest spots: just below run crests or near mid-slope sunny verges
                float d = run.Length * (spawned % 2 == 0 ? 0.14f : 0.62f);
                var dir = run.DirectionAt(d);
                int side = spawned % 2 == 0 ? 1 : -1;
                var across = new Vector2(dir.y, -dir.x) * side;
                var at2D = run.PointAt(d) + across * (run.HalfWidthAt(d) - 1.2f);
                if (LiftFence.Fenced(fences, at2D, 3f) || PisteLighting.NearLift(at2D, 6f)) continue;

                snowSitters.Add(BuildSnowSitterCluster(at2D, -across, 1 + (spawned % 2), spawned));
                spawned++;
            }
        }

        /// <summary>
        /// How far the real snow lies above (+) or below (-) the origin of a group root at a spot of the
        /// group's own flat layout. A group built on a slope would otherwise float or sink away from the root.
        /// </summary>
        static float SnowDrop(Transform root, float x, float z)
        {
            var at = root.TransformPoint(new Vector3(x, 0f, z));
            return SnowSurface.HeightAt(at.x, at.z) - root.position.y;
        }

        SnowSitterGroup BuildSnowSitterCluster(Vector2 at2D, Vector2 face2D, int count, int seed)
        {
            var root = new GameObject($"SnowSitters_{seed}").transform;
            root.SetParent(transform, false);
            ResortProps.PlaceOnSnow(root, at2D, face2D);

            var figures = new ResortFigures.Figure[count];
            var dark = ResortProps.Surface("SitDark", new Color(0.11f, 0.12f, 0.14f), 0.22f);
            Color[] palette = { new(0.16f, 0.52f, 0.76f), new(0.82f, 0.34f, 0.14f), new(0.22f, 0.62f, 0.42f), new(0.68f, 0.22f, 0.46f) };
            var propRenderers = new List<Renderer>();
            var made = new (Vector3 at, Quaternion rot, int colour)[count];

            for (int i = 0; i < count; i++)
            {
                float sx0 = (i - (count - 1) * 0.5f) * 1.15f, sz0 = (i % 2) * 0.18f;
                var at = new Vector3(sx0, SnowDrop(root, sx0, sz0) - 0.035f, sz0);
                var rot = Quaternion.Euler(0f, (i == 0 ? -14f : 18f), 0f);

                // Snowboard strapped across their boots OR skis planted upright beside them (props stay simple)
                var p = new GameObject($"SitterProps_{i}").transform;
                p.SetParent(root, false);
                p.localPosition = at;
                p.localRotation = rot;
                var boardMat = ResortProps.Surface("SitBoard_" + ((seed + i + 1) % palette.Length), palette[(seed + i + 1) % palette.Length], 0.45f);
                if ((seed + i) % 2 == 0)
                    ResortProps.Part(p, PrimitiveType.Cube, boardMat, new Vector3(0f, 0.12f, 0.62f), new Vector3(1.48f, 0.28f, 0.035f), Quaternion.Euler(14f, 0f, 0f), ShadowCastingMode.Off);
                else
                {
                    ResortProps.Part(p, PrimitiveType.Cube, boardMat, new Vector3(0.42f, 0.72f, 0.05f), new Vector3(0.08f, 1.55f, 0.025f), Quaternion.Euler(0f, 0f, -6f), ShadowCastingMode.Off);
                    ResortProps.Part(p, PrimitiveType.Cube, boardMat, new Vector3(0.52f, 0.72f, 0.08f), new Vector3(0.08f, 1.55f, 0.025f), Quaternion.Euler(0f, 0f, -4f), ShadowCastingMode.Off);
                }
                propRenderers.AddRange(p.GetComponentsInChildren<Renderer>(true));
                made[i] = (at, rot, ((seed + i) % 5 + 2) * 2 + i % 2);
            }
            for (int i = 0; i < count; i++)
            {
                var f = ResortFigures.Make(root, $"Sitter_{i}", made[i].colour);
                // Sitting on the snow: the sledge pose (legs out in front) with the seat lowered onto it.
                f.root.localPosition = made[i].at - new Vector3(0f, SitDrop, 0f);
                f.root.localRotation = made[i].rot;
                figures[i] = f;
            }

            return new SnowSitterGroup
            {
                anchor = root.position,
                figures = figures,
                renderers = propRenderers.ToArray(),
                phase = seed * 1.43f
            };
        }

        // ========================================================================= 4. PHOTO STOPS

        void SpawnPhotoStops(List<Vector2[]> fences)
        {
            var spots = new List<(Vector2 at, Vector2 viewDir)>();
            // Just inside the village's way in, looking out at the mountain.
            (Vector2, Vector2) ByTheArch(VillageSite site) => (site.ToWorld(new Vector2(-5f, 46f)), VillagePlan.Turn(new Vector2(0.2f, 1f), site.Yaw));

            {
                // Zirve: Summit rim + Village welcome arch + Güneş upper vista
                spots.Add((new Vector2(-9.5f, 18.5f), new Vector2(0f, 1f)));
                foreach (var site in builtFor.Sites) spots.Add(ByTheArch(site));
                if (MountainShape.Pistes.Length > 0)
                {
                    var gunes = MountainShape.Pistes[0];
                    var d = gunes.DirectionAt(140f);
                    spots.Add((gunes.PointAt(140f) + new Vector2(d.y, -d.x) * (gunes.HalfWidth + 3.2f), d));
                }
            }

            for (int i = 0; i < spots.Count; i++)
            {
                var (at2D, dir2D) = spots[i];
                if (LiftFence.Fenced(fences, at2D, 3f)) continue;
                photoStops.Add(BuildPhotoStop(at2D, dir2D.normalized, i));
            }
        }

        PhotoStopGroup BuildPhotoStop(Vector2 at2D, Vector2 backdropDir, int idx)
        {
            var root = new GameObject($"PhotoStop_{idx}").transform;
            root.SetParent(transform, false);
            ResortProps.PlaceOnSnow(root, at2D, backdropDir);

            var dark = ResortProps.Surface("PhotoDark", new Color(0.10f, 0.11f, 0.13f), 0.25f);
            var jA = ResortProps.Surface("PhotoJacketA_" + idx, idx % 2 == 0 ? new Color(0.86f, 0.18f, 0.24f) : new Color(0.14f, 0.56f, 0.72f), 0.2f);
            var jB = ResortProps.Surface("PhotoJacketB_" + idx, idx % 2 == 0 ? new Color(0.94f, 0.74f, 0.12f) : new Color(0.76f, 0.24f, 0.52f), 0.2f);

            // Skis planted beside the posers (props stay simple)
            ResortProps.Part(root, PrimitiveType.Cube, jA, new Vector3(-0.88f, 0.80f + SnowDrop(root, -0.88f, 1.1f), 1.1f), new Vector3(0.08f, 1.60f, 0.025f), Quaternion.Euler(0f, 0f, 6f), ShadowCastingMode.Off);
            ResortProps.Part(root, PrimitiveType.Cube, jB, new Vector3(0.88f, 0.80f + SnowDrop(root, 0.88f, 1.05f), 1.05f), new Vector3(0.08f, 1.60f, 0.025f), Quaternion.Euler(0f, 0f, -5f), ShadowCastingMode.Off);
            var skiRenderers = root.GetComponentsInChildren<Renderer>(true);

            ResortFigures.Figure Person(string who, Vector3 localPos, float yaw, int colour)
            {
                var f = ResortFigures.Make(root, who, colour);
                localPos.y = SnowDrop(root, localPos.x, localPos.z);
                f.root.localPosition = localPos;
                f.root.localRotation = Quaternion.Euler(0f, yaw, 0f);
                return f;
            }

            // Two friends posing side by side facing the photographer (with mountain vista behind them)
            var posingA = Person("PoserA", new Vector3(-0.36f, 0f, 1.1f), 180f, (idx % 2 == 0 ? 1 : 0) * 2 + 1);
            var posingB = Person("PoserB", new Vector3(0.36f, 0f, 1.05f), 172f, (idx % 2 == 0 ? 3 : 4) * 2);
            // Photographer standing 2.4 m back, holding a phone up to her face, with a tiny flash emitter
            var photographer = Person("Photographer", new Vector3(0f, 0f, -1.25f), 0f, 8 * 2 + 1);
            var phone = new GameObject("PhotoPhone").transform;
            ResortProps.Part(phone, PrimitiveType.Cube, dark, new Vector3(0f, 0.04f, 0.05f), new Vector3(0.12f, 0.18f, 0.03f), shadows: ShadowCastingMode.Off);
            var flash = ResortProps.Part(phone, PrimitiveType.Sphere, flashOff, new Vector3(0f, 0.11f, 0.07f), Vector3.one * 0.075f, shadows: ShadowCastingMode.Off).GetComponent<MeshRenderer>();
            photographer.AddExtra(phone, ResortFigures.Socket.RightHand);

            return new PhotoStopGroup
            {
                anchor = root.position,
                photographer = photographer,
                posingA = posingA,
                posingB = posingB,
                flashDot = flash,
                renderers = skiRenderers,
                flashTimer = 2.0f + idx * 1.3f,
                phase = idx * 1.9f
            };
        }

        // ========================================================================= UPDATE LOOP (ZERO ALLOC)

        void Update()
        {
            if (builtFor != null && !ReferenceEquals(MountainShape.Map, builtFor)) return;
            if (!cachedCam) cachedCam = Camera.main;
            float dt = Mathf.Min(Time.deltaTime, 0.05f);
            float now = Time.time;
            Vector3 eye = cachedCam ? cachedCam.transform.position : (rider ? rider.transform.position : Vector3.zero);

            UpdatePatrols(dt, now, eye);
            UpdateSkiSchools(dt, now, eye);
            UpdateSnowSitters(dt, now, eye);
            UpdatePhotoStops(dt, now, eye);
        }

        void UpdatePatrols(float dt, float now, Vector3 eye)
        {
            var pistes = MountainShape.Pistes;
            float seenSq = DynamicSeen * DynamicSeen * DistanceCuller.DetailScale * DistanceCuller.DetailScale;

            for (int i = 0; i < patrols.Count; i++)
            {
                var u = patrols[i];
                if (!u.patroller) continue;

                if (!u.stationed && u.pisteIndex < pistes.Length)
                {
                    var run = pistes[u.pisteIndex];
                    u.distance += u.speed * dt;
                    if (u.distance > run.Length - 28f) u.distance = 26f;

                    float weave = Mathf.Sin(u.distance * 0.075f + u.phase) * Mathf.Min(run.HalfWidth * 0.42f, 6.2f);
                    var dir = run.DirectionAt(u.distance);
                    var across = new Vector2(dir.y, -dir.x);
                    var at2D = run.PointAt(u.distance) + across * weave;

                    float sledDist = Mathf.Max(4f, u.distance - 2.35f);
                    float sledWeave = Mathf.Sin(sledDist * 0.075f + u.phase) * Mathf.Min(run.HalfWidth * 0.42f, 6.2f);
                    var sledDir = run.DirectionAt(sledDist);
                    var sledAcross = new Vector2(sledDir.y, -sledDir.x);
                    var sled2D = run.PointAt(sledDist) + sledAcross * sledWeave;

                    var patPos = SnowSurface.OnSnow(at2D);
                    float rangeSq = (patPos - eye).sqrMagnitude;
                    bool hide = rangeSq > seenSq;
                    SetSledHidden(u, hide);
                    if (hide) { u.figure.Hide(); continue; }

                    var travel = (at2D - sled2D).normalized;
                    if (travel.sqrMagnitude < 1e-4f) travel = dir;
                    var patNorm = MountainShape.Normal(at2D.x, at2D.y, 1f);
                    var patFwd = Vector3.ProjectOnPlane(new Vector3(travel.x, 0f, travel.y), patNorm);
                    u.patroller.SetPositionAndRotation(patPos, Quaternion.LookRotation(patFwd.sqrMagnitude > 1e-4f ? patFwd.normalized : Vector3.forward, patNorm));

                    var sledPos = SnowSurface.OnSnow(sled2D);
                    var sledNorm = MountainShape.Normal(sled2D.x, sled2D.y, 1f);
                    var sledFwd = Vector3.ProjectOnPlane(patPos - sledPos, sledNorm);
                    u.sled.SetPositionAndRotation(sledPos, Quaternion.LookRotation(sledFwd.sqrMagnitude > 1e-4f ? sledFwd.normalized : Vector3.forward, sledNorm));

                    // Skiing steadily down the run, towing the akja, glancing about.
                    var pose = new PoseInput { Skiing = true, Tuck = 0.2f, Look = Mathf.Sin(now * 0.9f + u.phase) * 28f };
                    u.figure.Tick(rangeSq, seenSq, pose, MoveKind.Ski, dt, ResortFigures.Far.Ski, 7f);
                }
                else
                {
                    float rangeSq = (u.patroller.position - eye).sqrMagnitude;
                    bool hide = rangeSq > seenSq;
                    SetSledHidden(u, hide);
                    // On duty at the post: standing, looking about, now and then checking the time.
                    var pose = new PoseInput { Look = Mathf.Sin(now * 0.65f + u.phase) * 35f };
                    float beat = Mathf.Sin(now * 0.21f + u.phase);
                    if (beat > 0.55f) { pose.Gesture = Gesture.Watch; pose.Act = Mathf.Clamp01((beat - 0.55f) * 6f); }
                    u.figure.Tick(rangeSq, seenSq, pose, MoveKind.Walk, dt, ResortFigures.Far.Stand);
                }
            }
        }

        static void SetSledHidden(PatrolUnit u, bool hide)
        {
            if (hide == u.hidden) return;
            u.hidden = hide;
            for (int r = 0; r < u.renderers.Length; r++)
                if (u.renderers[r]) u.renderers[r].forceRenderingOff = hide;
        }

        void UpdateSkiSchools(float dt, float now, Vector3 eye)
        {
            var pistes = MountainShape.Pistes;
            float seenSq = DynamicSeen * DynamicSeen * DistanceCuller.DetailScale * DistanceCuller.DetailScale;

            for (int g = 0; g < schools.Count; g++)
            {
                var grp = schools[g];
                if (grp.pisteIndex >= pistes.Length) continue;
                var run = pistes[grp.pisteIndex];

                grp.leaderDistance += grp.speed * dt;
                if (grp.leaderDistance > run.Length - 24f) grp.leaderDistance = 42f;

                var leadPt = SnowSurface.OnSnow(run.PointAt(grp.leaderDistance));
                float leadDistSq = (leadPt - eye).sqrMagnitude;
                bool hideGroup = leadDistSq > seenSq;

                // Play occasional cheerful kids-laugh sound when the player skis right past a ski school
                grp.laughCooldown -= dt;
                if (!hideGroup && leadDistSq < 36f * 36f && grp.laughCooldown <= 0f && kidsVoice)
                {
                    grp.laughCooldown = Random.Range(18f, 34f);
                    var clip = SoundBank.Get("kids-laugh");
                    if (clip)
                    {
                        kidsVoice.transform.position = leadPt + Vector3.up * 1.2f;
                        kidsVoice.Once(clip, 0.72f, Random.Range(0.95f, 1.08f));
                    }
                }

                for (int m = 0; m < grp.members.Length; m++)
                {
                    var mem = grp.members[m];
                    if (hideGroup) { mem.figure.Hide(); continue; }

                    SnakePosition(grp.leaderDistance, m, 3.6f, grp.amplitude, grp.wavelength, run.Length,
                                  out float along, out float side, out float turnSlope);
                    var dir = run.DirectionAt(along);
                    var across = new Vector2(dir.y, -dir.x);
                    var at2D = run.PointAt(along) + across * side;
                    var pos = SnowSurface.OnSnow(at2D);
                    var norm = MountainShape.Normal(at2D.x, at2D.y, 1f);

                    var travel = (dir + across * turnSlope).normalized;
                    var fwd = Vector3.ProjectOnPlane(new Vector3(travel.x, 0f, travel.y), norm);
                    if (fwd.sqrMagnitude < 1e-4f) fwd = Vector3.forward;
                    float bank = Mathf.Clamp(-turnSlope * 18f, -14f, 14f);
                    mem.figure.root.SetPositionAndRotation(pos, Quaternion.LookRotation(fwd.normalized, norm) * Quaternion.Euler(0f, 0f, bank));

                    // Kids hold a snowplough and watch the skier ahead; the instructor skis a gentle
                    // wedge, glances back over the shoulder to check on the kids and waves now and then.
                    float edge = Mathf.Clamp(turnSlope * 0.8f, -1f, 1f);
                    var pose = new PoseInput
                    {
                        Skiing = true,
                        Brake = mem.instructor ? 0.3f : 0.85f,
                        Tuck = 0.08f,
                        Edge = edge,
                        Lean = edge * 20f,
                        Look = mem.instructor
                            ? (Mathf.Sin(now * 0.85f + g) > 0.35f ? 90f : 0f)
                            : Mathf.Clamp(turnSlope * 20f, -22f, 22f)
                    };
                    if (mem.instructor && Mathf.Sin(now * 0.31f + g * 2f) > 0.8f)
                    {
                        pose.Gesture = Gesture.Wave;
                        pose.Act = 1f;
                    }
                    float rangeSq = (pos - eye).sqrMagnitude;
                    mem.figure.Tick(rangeSq, seenSq, pose, MoveKind.Ski, dt, mem.instructor ? ResortFigures.Far.Ski : ResortFigures.Far.Plough, 7f);
                }
            }
        }

        void UpdateSnowSitters(float dt, float now, Vector3 eye)
        {
            float cullSq = StaticGroupSeen * StaticGroupSeen * DistanceCuller.DetailScale * DistanceCuller.DetailScale;
            for (int i = 0; i < snowSitters.Count; i++)
            {
                var s = snowSitters[i];
                float anchorSq = (s.anchor - eye).sqrMagnitude;
                bool hide = anchorSq > cullSq;
                if (hide != s.hidden)
                {
                    s.hidden = hide;
                    for (int r = 0; r < s.renderers.Length; r++)
                        if (s.renderers[r]) s.renderers[r].forceRenderingOff = hide;
                }
                for (int h = 0; h < s.figures.Length; h++)
                {
                    var f = s.figures[h];
                    if (hide) { f.Hide(); continue; }
                    // Resting: sitting back on the snow, gazing about, now and then stretching.
                    var pose = new PoseInput
                    {
                        Sledging = true,
                        Look = Mathf.Sin(now * 0.42f + s.phase + h * 1.7f) * 50f
                    };
                    float beat = Mathf.Sin(now * 0.17f + s.phase + h * 2.3f);
                    if (beat > 0.8f) { pose.Gesture = Gesture.Stretch; pose.Act = Mathf.Clamp01((beat - 0.8f) * 10f); }
                    f.Tick((f.root.position - eye).sqrMagnitude, cullSq, pose, MoveKind.Walk, dt, ResortFigures.Far.Sit, 6f);
                }
            }
        }

        void UpdatePhotoStops(float dt, float now, Vector3 eye)
        {
            float cullSq = StaticGroupSeen * StaticGroupSeen * DistanceCuller.DetailScale * DistanceCuller.DetailScale;
            for (int i = 0; i < photoStops.Count; i++)
            {
                var p = photoStops[i];
                bool hide = (p.anchor - eye).sqrMagnitude > cullSq;
                if (hide != p.hidden)
                {
                    p.hidden = hide;
                    for (int r = 0; r < p.renderers.Length; r++)
                        if (p.renderers[r]) p.renderers[r].forceRenderingOff = hide;
                }
                if (hide)
                {
                    p.photographer.Hide(); p.posingA.Hide(); p.posingB.Hide();
                    continue;
                }

                // Posers cheer and wave toward the camera; the photographer holds her phone to her face.
                var cheer = new PoseInput { Gesture = Gesture.Cheer, Act = 0.6f + 0.4f * Mathf.Sin(now * 2.1f + p.phase), Look = Mathf.Sin(now * 0.6f + p.phase) * 12f };
                var wave = new PoseInput { Gesture = Gesture.Wave, Act = 1f, Look = Mathf.Sin(now * 0.5f + p.phase + 1f) * 12f };
                var shoot = new PoseInput { Gesture = Gesture.Goggles, Act = 1f };
                p.posingA.Tick((p.posingA.root.position - eye).sqrMagnitude, cullSq, cheer, MoveKind.Walk, dt, ResortFigures.Far.Stand);
                p.posingB.Tick((p.posingB.root.position - eye).sqrMagnitude, cullSq, wave, MoveKind.Walk, dt, ResortFigures.Far.Stand);
                p.photographer.Tick((p.photographer.root.position - eye).sqrMagnitude, cullSq, shoot, MoveKind.Walk, dt, ResortFigures.Far.Stand);

                // Brief crisp camera flash glint every ~4.5 seconds
                p.flashTimer -= dt;
                if (p.flashTimer <= -0.14f) p.flashTimer = Random.Range(3.8f, 6.2f);
                bool flashActive = p.flashTimer <= 0f;
                if (p.flashDot)
                {
                    var wanted = flashActive ? flashOn : flashOff;
                    if (p.flashDot.sharedMaterial != wanted) p.flashDot.sharedMaterial = wanted;
                }
            }
        }
    }
}
