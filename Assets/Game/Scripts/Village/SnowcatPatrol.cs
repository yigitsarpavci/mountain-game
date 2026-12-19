using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace Mountain
{
    /// <summary>
    /// Dusk and night piste grooming snowcats (ratracs) with flashing amber beacons, headlights,
    /// diesel rumble and warning beeps, plus active snowmaking cannons on lower runs.
    /// Zero per-frame allocations; pools a single dynamic headlight and audio voices for M2 Air perf.
    /// </summary>
    public class SnowcatPatrol : MonoBehaviour
    {
        const float CatSeen = 560f;
        const float CatSpeed = 4.6f;          // ~16.5 km/h realistic grooming speed
        const float CannonSeen = 360f;

        class GroomerUnit
        {
            public int pisteIndex;
            public float distance, dir;
            public float minDist, maxDist;
            public float sideOffset;
            public Vector3 parkPos;
            public Quaternion parkRot;
            public Transform root;
            public MeshRenderer beaconL, beaconR;
            public MeshRenderer[] headLamps;
            public Renderer[] renderers;
            public float beepTimer;
            public float phase;
            public bool hidden;
        }

        class CannonUnit
        {
            public Transform root, turret;
            public Vector3 position;
            public ParticleSystem plume;
            public MeshRenderer led;
            public Renderer[] renderers;
            public float baseYaw, phase;
            public bool lowerRun;
            public bool alwaysDemo;
            public bool active;
            public bool hidden;
        }

        readonly List<GroomerUnit> cats = new();
        readonly List<CannonUnit> cannons = new();

        MapDefinition builtFor;
        EnvironmentController env;
        RiderMotor rider;
        Camera cachedCam;

        Material beaconOff, beaconBright, lampOff, lampBright, ledOn, ledStandby;
        Light sharedHeadlight;
        Voice3D catDiesel, catBeep, cannonRoar;
        ParticleSystem tillerSpray;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Watch()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (!FindAnyObjectByType<RiderMotor>() || FindAnyObjectByType<SnowcatPatrol>()) return;
            var go = new GameObject("Snowcat Patrol & Cannons", typeof(SnowcatPatrol));
            SceneManager.MoveGameObjectToScene(go, scene);
        }

        /// <summary>
        /// Steps a snowcat back and forth along its assigned piste segment (pure math for EditMode tests).
        /// Returns true if the snowcat turned around this step.
        /// </summary>
        public static bool StepTrack(ref float distance, ref float dir, float speed, float minDist, float maxDist, float dt)
        {
            if (maxDist <= minDist || dt <= 0f) return false;
            if (dir == 0f) dir = 1f;
            distance += dir * speed * dt;
            if (distance >= maxDist)
            {
                distance = maxDist;
                dir = -1f;
                return true;
            }
            if (distance <= minDist)
            {
                distance = minDist;
                dir = 1f;
                return true;
            }
            return false;
        }

        void Start()
        {
            builtFor = MountainShape.Map;
            env = FindAnyObjectByType<EnvironmentController>();
            rider = FindAnyObjectByType<RiderMotor>();

            beaconOff = ResortProps.Surface("CatBeaconOff", new Color(0.55f, 0.32f, 0.05f), 0.4f);
            beaconBright = ResortProps.Lamp("CatBeaconOn", new Color(1f, 0.62f, 0.06f), new Color(4.2f, 1.9f, 0.15f));
            lampOff = ResortProps.Surface("CatLampOff", new Color(0.45f, 0.46f, 0.48f), 0.5f);
            lampBright = ResortProps.Lamp("CatLampOn", new Color(1f, 0.96f, 0.85f), new Color(4.5f, 4.1f, 3.2f));
            ledOn = ResortProps.Lamp("CannonLedOn", new Color(0.18f, 0.95f, 0.35f), new Color(0.5f, 2.8f, 0.8f));
            ledStandby = ResortProps.Surface("CannonLedOff", new Color(0.35f, 0.16f, 0.08f), 0.3f);

            // Pooled single headlight spotlight moved to the closest active grooming snowcat
            var spotGo = new GameObject("Snowcat Shared Headlight");
            spotGo.transform.SetParent(transform, false);
            sharedHeadlight = spotGo.AddComponent<Light>();
            sharedHeadlight.type = LightType.Spot;
            sharedHeadlight.color = new Color(1f, 0.92f, 0.76f);
            sharedHeadlight.intensity = 220f;
            sharedHeadlight.range = 65f;
            sharedHeadlight.spotAngle = 68f;
            sharedHeadlight.shadows = LightShadows.None;   // zero shadow map cost on M2 Air
            sharedHeadlight.enabled = false;

            catDiesel = Voice3D.Make("Snowcat Diesel", transform, Vector3.zero, SoundBank.Get("engine-diesel"), 84f, loop: true, ambience: true);
            catDiesel.Pitch = 0.66f;
            catBeep = Voice3D.Make("Snowcat Beep", transform, Vector3.zero, null, 82f, loop: false, ambience: true);
            cannonRoar = Voice3D.Make("Snow Cannon Roar", transform, Vector3.zero, ResortAudioKit.SnowCannonLoop(), 80f, loop: true, ambience: true);

            tillerSpray = CreateTillerSpray();

            SpawnSnowcats();
            SetupLowerRunCannons();
        }

        void SpawnSnowcats()
        {
            var pistes = MountainShape.Pistes;
            if (pistes == null || pistes.Length == 0) return;

            var chosen = PickSnowcatPistes(pistes);
            // Runs where the map already parks a detailed groomer (PisteKitBuilder) get no second,
            // different-looking cat parked beside it.
            var built = new List<Vector3>();
            foreach (var t in FindObjectsByType<Transform>(FindObjectsInactive.Exclude))
                if (t.name == "Piste Groomer") built.Add(t.position);
            for (int i = 0; i < chosen.Count; i++)
            {
                int pi = chosen[i];
                var run = pistes[pi];
                float minD = Mathf.Min(run.Length * 0.14f, 90f);
                float maxD = Mathf.Max(minD + 40f, run.Length - 55f);
                float startD = Mathf.Lerp(minD, maxD, (i + 0.35f) / Mathf.Max(1f, chosen.Count));
                float side = (i % 2 == 0 ? 1f : -1f) * Mathf.Min(run.HalfWidth * 0.32f, 5.5f);

                // Park apron cleanly off the piste edge for daytime parking
                float parkD = Mathf.Clamp(run.Length - 50f, minD, maxD);
                var pDir = run.DirectionAt(parkD);
                var pAcross = new Vector2(pDir.y, -pDir.x) * (i % 2 == 0 ? -1f : 1f);
                var park2D = run.PointAt(parkD) + pAcross * (run.HalfWidthAt(parkD) + 5.5f);
                var parkPos = SnowSurface.OnSnow(park2D);
                bool doubled = false;
                foreach (var b in built) if ((b - parkPos).sqrMagnitude < 40f * 40f) { doubled = true; break; }
                if (doubled) continue;
                var parkNorm = MountainShape.Normal(park2D.x, park2D.y, 1f);
                var parkFwd = Vector3.ProjectOnPlane(new Vector3(-pDir.x, 0f, -pDir.y), parkNorm).normalized;
                var parkRot = Quaternion.LookRotation(parkFwd.sqrMagnitude > 1e-4f ? parkFwd : Vector3.forward, parkNorm);

                var unit = BuildSnowcatVisual($"Snowcat_{run.Name}", parkPos, parkRot);
                unit.pisteIndex = pi;
                unit.minDist = minD;
                unit.maxDist = maxD;
                unit.distance = startD;
                unit.dir = i % 2 == 0 ? -1f : 1f;   // half climbing uphill, half descending
                unit.sideOffset = side;
                unit.parkPos = parkPos;
                unit.parkRot = parkRot;
                unit.phase = i * 1.9f;
                unit.beepTimer = 0.5f + i * 0.3f;
                cats.Add(unit);
            }
        }

        List<int> PickSnowcatPistes(Piste[] pistes)
        {
            var result = new List<int>(4);
            string[] preferred = { "Güneş", "Kartal", "Vadi", "Orman", "Yayla 1", "Köy Yolu" };

            for (int k = 0; k < preferred.Length; k++)
            {
                for (int i = 0; i < pistes.Length; i++)
                {
                    if (pistes[i].Name == preferred[k] && pistes[i].Length >= 160f)
                    {
                        result.Add(i);
                        break;
                    }
                }
            }
            if (result.Count == 0)
            {
                for (int i = 0; i < pistes.Length && result.Count < 3; i++)
                    if (pistes[i].Length >= 160f) result.Add(i);
            }
            return result;
        }

        GroomerUnit BuildSnowcatVisual(string name, Vector3 pos, Quaternion rot)
        {
            var root = new GameObject(name).transform;
            root.SetParent(transform, false);
            root.SetPositionAndRotation(pos, rot);

            var model = FindAnyObjectByType<GroomerModel>();
            if (model && model.Complete)
            {
                var lamp = model.Build(root, out float top);
                var amberL = ResortProps.Part(root, PrimitiveType.Cylinder, beaconOff, new Vector3(-0.8f, top, 0.5f), new Vector3(0.20f, 0.10f, 0.20f), shadows: ShadowCastingMode.Off).GetComponent<MeshRenderer>();
                var amberR = ResortProps.Part(root, PrimitiveType.Cylinder, beaconOff, new Vector3(0.8f, top, 0.5f), new Vector3(0.20f, 0.10f, 0.20f), shadows: ShadowCastingMode.Off).GetComponent<MeshRenderer>();
                return new GroomerUnit
                {
                    root = root,
                    beaconL = amberL,
                    beaconR = amberR,
                    headLamps = lamp ? new[] { lamp } : new MeshRenderer[0],
                    renderers = root.GetComponentsInChildren<Renderer>(true)
                };
            }

            var red = ResortProps.Surface("CatRed", new Color(0.76f, 0.10f, 0.08f), 0.35f);
            var dark = ResortProps.Surface("CatDark", new Color(0.08f, 0.09f, 0.10f), 0.25f);
            var steel = ResortProps.Surface("CatSteel", new Color(0.32f, 0.35f, 0.39f), 0.5f, 0.45f);
            var glass = ResortProps.Surface("CatGlass", new Color(0.14f, 0.20f, 0.26f), 0.6f);
            var yellow = ResortProps.Surface("CatYellow", new Color(0.92f, 0.72f, 0.08f), 0.35f);

            // Wide dual caterpillar tracks
            foreach (float sx in new[] { -1.25f, 1.25f })
            {
                ResortProps.Part(root, PrimitiveType.Cube, dark, new Vector3(sx, 0.42f, -0.1f), new Vector3(1.08f, 0.72f, 3.8f), shadows: ShadowCastingMode.On);
                ResortProps.Part(root, PrimitiveType.Cube, steel, new Vector3(sx, 0.42f, -0.1f), new Vector3(1.14f, 0.22f, 3.2f), shadows: ShadowCastingMode.Off);
            }
            // Chassis + red engine deck + panoramic forward operator cab
            ResortProps.Part(root, PrimitiveType.Cube, dark, new Vector3(0f, 0.65f, -0.1f), new Vector3(1.8f, 0.45f, 3.6f), shadows: ShadowCastingMode.Off);
            ResortProps.Part(root, PrimitiveType.Cube, red, new Vector3(0f, 1.22f, -1.0f), new Vector3(2.15f, 0.82f, 1.95f), shadows: ShadowCastingMode.On);
            ResortProps.Part(root, PrimitiveType.Cube, red, new Vector3(0f, 1.18f, 0.92f), new Vector3(2.18f, 0.70f, 1.62f), shadows: ShadowCastingMode.On);
            ResortProps.Part(root, PrimitiveType.Cube, glass, new Vector3(0f, 1.88f, 0.88f), new Vector3(1.96f, 0.92f, 1.48f), shadows: ShadowCastingMode.Off);
            ResortProps.Part(root, PrimitiveType.Cube, red, new Vector3(0f, 2.40f, 0.78f), new Vector3(2.16f, 0.18f, 1.66f), shadows: ShadowCastingMode.Off);

            // Front hydraulic snowplow blade (yellow safety top edge)
            ResortProps.Part(root, PrimitiveType.Cube, red, new Vector3(0f, 0.58f, 2.68f), new Vector3(3.9f, 0.98f, 0.18f), Quaternion.Euler(-14f, 0f, 0f), ShadowCastingMode.Off);
            ResortProps.Part(root, PrimitiveType.Cube, yellow, new Vector3(0f, 1.08f, 2.58f), new Vector3(3.94f, 0.14f, 0.2f), Quaternion.Euler(-14f, 0f, 0f), ShadowCastingMode.Off);
            foreach (float sx in new[] { -0.68f, 0.68f })
                ResortProps.Rod(root, dark, new Vector3(sx, 0.55f, 1.6f), new Vector3(sx * 1.1f, 0.45f, 2.62f), 0.14f);

            // Rear corduroy tiller bar + finisher flap
            ResortProps.Part(root, PrimitiveType.Cube, red, new Vector3(0f, 0.46f, -2.78f), new Vector3(3.9f, 0.44f, 0.62f), shadows: ShadowCastingMode.Off);
            ResortProps.Part(root, PrimitiveType.Cube, dark, new Vector3(0f, 0.18f, -3.18f), new Vector3(4.0f, 0.10f, 0.52f), Quaternion.Euler(16f, 0f, 0f), ShadowCastingMode.Off);

            // Twin roof amber warning beacons
            var bL = ResortProps.Part(root, PrimitiveType.Cylinder, beaconOff, new Vector3(-0.82f, 2.62f, 0.52f), new Vector3(0.20f, 0.14f, 0.20f), shadows: ShadowCastingMode.Off).GetComponent<MeshRenderer>();
            var bR = ResortProps.Part(root, PrimitiveType.Cylinder, beaconOff, new Vector3(0.82f, 2.62f, 0.52f), new Vector3(0.20f, 0.14f, 0.20f), shadows: ShadowCastingMode.Off).GetComponent<MeshRenderer>();

            // Worklight bar + nose headlights + rear reverse worklights
            var lamps = new MeshRenderer[4];
            lamps[0] = ResortProps.Part(root, PrimitiveType.Cube, lampOff, new Vector3(-0.78f, 1.24f, 1.75f), new Vector3(0.32f, 0.16f, 0.06f), shadows: ShadowCastingMode.Off).GetComponent<MeshRenderer>();
            lamps[1] = ResortProps.Part(root, PrimitiveType.Cube, lampOff, new Vector3(0.78f, 1.24f, 1.75f), new Vector3(0.32f, 0.16f, 0.06f), shadows: ShadowCastingMode.Off).GetComponent<MeshRenderer>();
            lamps[2] = ResortProps.Part(root, PrimitiveType.Cube, lampOff, new Vector3(0f, 2.52f, 1.56f), new Vector3(1.65f, 0.12f, 0.09f), shadows: ShadowCastingMode.Off).GetComponent<MeshRenderer>();
            lamps[3] = ResortProps.Part(root, PrimitiveType.Cube, lampOff, new Vector3(0f, 2.48f, -0.06f), new Vector3(1.25f, 0.11f, 0.08f), shadows: ShadowCastingMode.Off).GetComponent<MeshRenderer>();

            return new GroomerUnit
            {
                root = root,
                beaconL = bL,
                beaconR = bR,
                headLamps = lamps,
                renderers = root.GetComponentsInChildren<Renderer>(true)
            };
        }

        /// <summary>
        /// Places active, oscillating snowmaking fan cannons on the lower sections of key runs
        /// (plus discovers existing scene cannons if any) with pressurized snow plumes and LEDs.
        /// </summary>
        void SetupLowerRunCannons()
        {
            var pistes = MountainShape.Pistes;
            if (pistes == null) return;
            var fences = LiftFence.All();
            Material flakeMat = null;
            if (env && env.flakeMaterial) flakeMat = env.flakeMaterial;

            int spawned = 0;
            for (int p = 0; p < pistes.Length && spawned < 8; p++)
            {
                var run = pistes[p];
                if (run.Length < 140f) continue;
                // Focus on lower runs and base return routes 
                bool isLowerPriority = run.Grade == Grade.Road || run.Grade == Grade.Blue
                                    || run.Name.Contains("Kuytu") || run.Name.Contains("Eski Pist") || run.Name.Contains("Dereboyu");
                if (!isLowerPriority) continue;

                float d = run.Length * (run.Grade == Grade.Road ? 0.72f : 0.80f);
                var dir = run.DirectionAt(d);
                int side = spawned % 2 == 0 ? 1 : -1;
                var across = new Vector2(dir.y, -dir.x) * side;
                var at2D = run.PointAt(d) + across * (run.HalfWidthAt(d) + 3.2f);
                if (LiftFence.Fenced(fences, at2D, 3.5f) || PisteLighting.NearLift(at2D, 6f)) continue;

                var aim = (-across * 0.75f + dir * 0.65f).normalized;
                var unit = BuildActiveFanCannon($"LowerSnowCannon_{run.Name}", at2D, aim, flakeMat, spawned < 4);
                cannons.Add(unit);
                spawned++;
            }
        }

        CannonUnit BuildActiveFanCannon(string name, Vector2 at2D, Vector2 aim2D, Material flakeMat, bool alwaysDemo)
        {
            var root = new GameObject(name).transform;
            root.SetParent(transform, false);
            var pos = SnowSurface.OnSnow(at2D);
            var norm = MountainShape.Normal(at2D.x, at2D.y, 1f);
            var fwd = Vector3.ProjectOnPlane(new Vector3(aim2D.x, 0f, aim2D.y), norm);
            if (fwd.sqrMagnitude < 1e-4f) fwd = Vector3.forward;
            root.SetPositionAndRotation(pos - norm * 0.05f, Quaternion.LookRotation(fwd.normalized, norm));

            var yellow = ResortProps.Surface("CannonYellow", new Color(0.86f, 0.64f, 0.08f), 0.35f);
            var grey = ResortProps.Surface("CannonGrey", new Color(0.24f, 0.27f, 0.32f), 0.45f, 0.3f);
            var dark = ResortProps.Surface("CannonDark", new Color(0.08f, 0.09f, 0.10f), 0.25f);

            // Wheeled base sled & mast
            ResortProps.Part(root, PrimitiveType.Cube, grey, new Vector3(0f, 0.45f, 0f), new Vector3(1.3f, 0.14f, 1.15f), shadows: ShadowCastingMode.Off);
            foreach (float sx in new[] { -0.78f, 0.78f })
                ResortProps.Part(root, PrimitiveType.Cylinder, dark, new Vector3(sx, 0.34f, 0f), new Vector3(0.66f, 0.10f, 0.66f), Quaternion.Euler(0f, 0f, 90f), ShadowCastingMode.Off);
            ResortProps.Part(root, PrimitiveType.Cylinder, grey, new Vector3(0f, 0.92f, 0f), new Vector3(0.22f, 0.48f, 0.22f), shadows: ShadowCastingMode.Off);

            // Oscillating fan barrel turret
            var turret = new GameObject("Turret").transform;
            turret.SetParent(root, false);
            turret.localPosition = new Vector3(0f, 1.72f, 0f);
            ResortProps.Part(turret, PrimitiveType.Cylinder, yellow, new Vector3(0f, 0.05f, 0.12f), new Vector3(1.18f, 0.66f, 1.18f), Quaternion.Euler(72f, 0f, 0f), ShadowCastingMode.On);
            ResortProps.Part(turret, PrimitiveType.Cylinder, dark, new Vector3(0f, 0.25f, 0.76f), new Vector3(1.24f, 0.05f, 1.24f), Quaternion.Euler(72f, 0f, 0f), ShadowCastingMode.Off);
            var led = ResortProps.Part(turret, PrimitiveType.Sphere, ledOn, new Vector3(0f, 0.72f, 0.05f), Vector3.one * 0.14f, shadows: ShadowCastingMode.Off).GetComponent<MeshRenderer>();

            // Snowmaking plume particle system
            var plumeGo = new GameObject("SnowPlume");
            plumeGo.transform.SetParent(turret, false);
            plumeGo.transform.localPosition = new Vector3(0f, 0.32f, 0.88f);
            plumeGo.transform.localRotation = Quaternion.Euler(-18f, 0f, 0f);
            var ps = plumeGo.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.loop = true;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = new ParticleSystem.MinMaxCurve(2.0f, 3.6f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(9f, 14f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.32f, 0.95f);
            main.startColor = new Color(1f, 1f, 1f, 0.52f);
            main.gravityModifier = 0.14f;
            main.maxParticles = 180;
            var emission = ps.emission;
            emission.rateOverTime = 52f;
            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 13f;
            shape.radius = 0.42f;
            var drag = ps.limitVelocityOverLifetime;
            drag.enabled = true;
            drag.drag = 1.2f;
            var psr = plumeGo.GetComponent<ParticleSystemRenderer>();
            if (flakeMat) psr.sharedMaterial = flakeMat;
            psr.shadowCastingMode = ShadowCastingMode.Off;

            return new CannonUnit
            {
                root = root,
                turret = turret,
                position = pos,
                plume = ps,
                led = led,
                renderers = root.GetComponentsInChildren<Renderer>(true),
                baseYaw = 0f,
                phase = cannons.Count * 1.37f,
                lowerRun = true,
                alwaysDemo = alwaysDemo
            };
        }

        ParticleSystem CreateTillerSpray()
        {
            var go = new GameObject("TillerSpray");
            go.transform.SetParent(transform, false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.loop = true;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.8f, 1.5f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(1.0f, 2.8f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.4f, 1.1f);
            main.startColor = new Color(0.95f, 0.97f, 1f, 0.35f);
            main.gravityModifier = 0.25f;
            main.maxParticles = 90;
            var em = ps.emission;
            em.rateOverTime = 30f;
            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(3.4f, 0.2f, 0.3f);
            var psr = go.GetComponent<ParticleSystemRenderer>();
            if (env && env.flakeMaterial) psr.sharedMaterial = env.flakeMaterial;
            psr.shadowCastingMode = ShadowCastingMode.Off;
            return ps;
        }

        void Update()
        {
            if (builtFor != null && !ReferenceEquals(MountainShape.Map, builtFor)) return;
            if (!cachedCam) cachedCam = Camera.main;
            float dt = Mathf.Min(Time.deltaTime, 0.05f);
            float now = Time.time;
            Vector3 eye = cachedCam ? cachedCam.transform.position : (rider ? rider.transform.position : Vector3.zero);

            float hours = env ? env.Hours : SkyState.DayHour;
            float night = env ? env.Current.Night : 0f;
            var weather = env ? env.weather : Weather.Clear;

            bool grooming = ResortCatalog.IsGroomingTime(hours, night);
            bool coldCannons = ResortCatalog.IsColdSnowmakingTime(hours, night, weather);

            UpdateSnowcats(grooming, dt, now, eye);
            UpdateCannons(coldCannons, now, eye);
        }

        void UpdateSnowcats(bool grooming, float dt, float now, Vector3 eye)
        {
            var pistes = MountainShape.Pistes;
            float seenSq = CatSeen * CatSeen * DistanceCuller.DetailScale * DistanceCuller.DetailScale;
            GroomerUnit nearestActive = null;
            float nearestSq = float.MaxValue;

            for (int i = 0; i < cats.Count; i++)
            {
                var c = cats[i];
                if (!c.root || c.pisteIndex >= pistes.Length) continue;

                if (grooming)
                {
                    var run = pistes[c.pisteIndex];
                    StepTrack(ref c.distance, ref c.dir, CatSpeed, c.minDist, c.maxDist, dt);

                    var dir2D = run.DirectionAt(c.distance);
                    var across = new Vector2(dir2D.y, -dir2D.x);
                    var at2D = run.PointAt(c.distance) + across * c.sideOffset;
                    var pos = SnowSurface.OnSnow(at2D);
                    var norm = MountainShape.Normal(at2D.x, at2D.y, 1f);
                    var travel = dir2D * c.dir;
                    var fwd = Vector3.ProjectOnPlane(new Vector3(travel.x, 0f, travel.y), norm);
                    if (fwd.sqrMagnitude < 1e-4f) fwd = Vector3.forward;
                    c.root.SetPositionAndRotation(pos - norm * 0.06f, Quaternion.LookRotation(fwd.normalized, norm));

                    // Alternating amber strobe roof beacons (~2.4 Hz)
                    bool flashA = Mathf.Sin((now * 7.5f) + c.phase) > 0f;
                    if (c.beaconL) c.beaconL.sharedMaterial = flashA ? beaconBright : beaconOff;
                    if (c.beaconR) c.beaconR.sharedMaterial = flashA ? beaconOff : beaconBright;
                    for (int l = 0; l < c.headLamps.Length; l++)
                        if (c.headLamps[l] && c.headLamps[l].sharedMaterial != lampBright)
                            c.headLamps[l].sharedMaterial = lampBright;

                    float dSq = (pos - eye).sqrMagnitude;
                    if (dSq < nearestSq) { nearestSq = dSq; nearestActive = c; }
                }
                else
                {
                    // Parked off the piste edge during bright midday
                    c.root.SetPositionAndRotation(c.parkPos, c.parkRot);
                    if (c.beaconL && c.beaconL.sharedMaterial != beaconOff) c.beaconL.sharedMaterial = beaconOff;
                    if (c.beaconR && c.beaconR.sharedMaterial != beaconOff) c.beaconR.sharedMaterial = beaconOff;
                    for (int l = 0; l < c.headLamps.Length; l++)
                        if (c.headLamps[l] && c.headLamps[l].sharedMaterial != lampOff)
                            c.headLamps[l].sharedMaterial = lampOff;
                }

                bool hide = (c.root.position - eye).sqrMagnitude > seenSq;
                if (hide != c.hidden)
                {
                    c.hidden = hide;
                    for (int r = 0; r < c.renderers.Length; r++)
                        if (c.renderers[r]) c.renderers[r].forceRenderingOff = hide;
                }
            }

            // Pooled headlight + diesel hum + periodic warning beep + tiller snow dust on nearest active snowcat
            if (grooming && nearestActive != null && nearestSq < 180f * 180f)
            {
                var t = nearestActive.root;
                sharedHeadlight.enabled = true;
                sharedHeadlight.transform.SetPositionAndRotation(
                    t.TransformPoint(new Vector3(0f, 2.35f, 1.75f)),
                    t.rotation * Quaternion.Euler(14f, 0f, 0f));

                if (catDiesel)
                {
                    catDiesel.transform.position = t.position + Vector3.up * 1.4f;
                    catDiesel.level = 0.88f;
                }

                nearestActive.beepTimer -= dt;
                if (nearestActive.beepTimer <= 0f)
                {
                    nearestActive.beepTimer = 1.15f;
                    if (catBeep && nearestSq < 130f * 130f)
                    {
                        catBeep.transform.position = t.position + Vector3.up * 2.5f;
                        catBeep.Once(ResortAudioKit.SnowcatBeep(), 0.85f, 1f);
                    }
                }

                if (tillerSpray)
                {
                    tillerSpray.transform.SetPositionAndRotation(
                        t.TransformPoint(new Vector3(0f, 0.35f, -3.1f)),
                        t.rotation * Quaternion.Euler(0f, 180f, 0f));
                    if (!tillerSpray.isPlaying) tillerSpray.Play();
                }
            }
            else
            {
                if (sharedHeadlight) sharedHeadlight.enabled = false;
                if (catDiesel) catDiesel.level = 0f;
                if (tillerSpray && tillerSpray.isPlaying) tillerSpray.Stop();
            }
        }

        void UpdateCannons(bool coldHours, float now, Vector3 eye)
        {
            float seenSq = CannonSeen * CannonSeen * DistanceCuller.DetailScale * DistanceCuller.DetailScale;
            float nearestSq = float.MaxValue;
            Vector3 nearestPos = Vector3.zero;
            bool anyActiveNear = false;

            for (int i = 0; i < cannons.Count; i++)
            {
                var c = cannons[i];
                if (!c.root) continue;
                float dSq = (c.position - eye).sqrMagnitude;
                bool hide = dSq > seenSq;
                if (hide != c.hidden)
                {
                    c.hidden = hide;
                    for (int r = 0; r < c.renderers.Length; r++)
                        if (c.renderers[r]) c.renderers[r].forceRenderingOff = hide;
                }

                // Active during cold/twilight/night hours, plus demo lower-run cannons stay running
                bool shouldBlow = !hide && dSq < 210f * 210f && (coldHours || c.alwaysDemo);
                if (shouldBlow != c.active)
                {
                    c.active = shouldBlow;
                    if (c.plume)
                    {
                        if (shouldBlow) c.plume.Play();
                        else c.plume.Stop();
                    }
                    if (c.led) c.led.sharedMaterial = shouldBlow ? ledOn : ledStandby;
                }

                if (shouldBlow)
                {
                    // Gentle horizontal sweep across the lower piste
                    if (c.turret)
                        c.turret.localRotation = Quaternion.Euler(0f, c.baseYaw + Mathf.Sin(now * 0.28f + c.phase) * 26f, 0f);
                    if (dSq < nearestSq)
                    {
                        nearestSq = dSq;
                        nearestPos = c.position;
                        anyActiveNear = true;
                    }
                }
            }

            if (cannonRoar)
            {
                if (anyActiveNear && nearestSq < 85f * 85f)
                {
                    cannonRoar.transform.position = nearestPos + Vector3.up * 2.0f;
                    cannonRoar.level = 0.78f;
                }
                else
                {
                    cannonRoar.level = 0f;
                }
            }
        }
    }
}
