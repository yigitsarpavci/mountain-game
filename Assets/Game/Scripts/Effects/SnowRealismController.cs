using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace Mountain
{
    /// <summary>
    /// Runtime Section B alpine snow realism & terrain hazards controller:
    /// - Drives global snow shader state (corduroy wear through the day, afternoon steep-run moguls,
    ///   pushed piste-edge piles, wind-scoured sastrugi/crust, icy pitches, wet afternoon slush,
    ///   sun cups, blue shadows, fresh snowfall accumulation, and night grooming recovery).
    /// - Feeds snowfall track refill into SnowDeformation and smooths tracks behind passing night snowcats.
    /// - Stamps deep soft tree wells around spruces (TreeInstancer) and applies tree-well sink/escape drag.
    /// - Drops snow bombs from spruce branches when brushed, hit, or shaken by wind gusts.
    /// - Launches small loose-snow sluffs on steep off-piste slopes after aggressive turns/landings.
    /// - Places and collapses lee-side ridge cornices when ridden onto, plus cold-air diamond dust sparkle.
    /// Zero per-frame heap allocations; self-bootstraps on scene load without scene edits.
    /// </summary>
    [DefaultExecutionOrder(60)]
    public class SnowRealismController : MonoBehaviour
    {
        public static SnowRealismController Instance { get; private set; }

        static readonly int SnowDayStateId = Shader.PropertyToID("_SnowDayState");
        static readonly int SnowClimateId = Shader.PropertyToID("_SnowClimate");
        static readonly int SnowWindDirId = Shader.PropertyToID("_SnowWindDir");
        static readonly int SnowTrackFadeId = Shader.PropertyToID("_SnowTrackFade");

        const int MaxSnowBombs = 8;
        const int MaxSluffs = 4;
        const int MaxCornices = 6;

        struct SnowBomb
        {
            public bool Active;
            public Vector3 Position;
            public Vector3 Velocity;
            public float Radius;
            public float Age;
            public GameObject Visual;
        }

        /// <summary>A falling snow bomb is retired after this long even if no ground was found (void, stale map).</summary>
        public const float MaxBombAge = 6f;

        struct CorniceSlot
        {
            public bool Placed;
            public bool Collapsed;
            public Vector3 Position;
            public Vector3 LeeDir;
            public float Overhang;
            public float CollapseCooldown;
            public GameObject Visual;
        }

        struct CatTracker
        {
            public Transform Transform;
            public Vector3 LastPos;
            public bool HasLast;
        }

        readonly SnowHazardPhysics.SpruceSpatialGrid spruceGrid = new();
        readonly List<SnowHazardPhysics.SpruceEntry> spruceQuery = new(64);
        readonly HashSet<int> stampedWellIds = new();
        readonly SnowBomb[] bombs = new SnowBomb[MaxSnowBombs];
        readonly SnowHazardPhysics.SluffState[] sluffs = new SnowHazardPhysics.SluffState[MaxSluffs];
        readonly CorniceSlot[] cornices = new CorniceSlot[MaxCornices];
        readonly List<CatTracker> snowcats = new(6);

        EnvironmentController env;
        RiderMotor rider;
        Camera viewCam;
        MapDefinition builtFor;

        ParticleSystem hazardCloud, hazardChunks, diamondDust;
        Material puffMat, chunkMat, dustMat, corniceMat;
        Mesh corniceMesh;
        Voice3D hazardVoice, sluffVoice;

        float freshSnowCover;
        float trackSnowFade;
        float lastHours = -1f;
        int lastDayIndex = -1;
        Vector2 lastWellStampOrigin;
        bool hasWellStampOrigin;
        float windBombTimer = 2.5f;
        float sluffCooldown;
        float corniceScanTimer;
        float catScanTimer;
        float mogulPhasePrev;
        float treeWellBurstCooldown;
        int lastBrushedTreeId = -1;
        float lastBrushedTreeTime = -10f;

        /// <summary>Most recent enriched alpine snow feel sampled under the local rider.</summary>
        public SnowConditions.Feel CurrentFeel { get; private set; }
        /// <summary>Current accumulated fresh snowfall cover (0..1).</summary>
        public float FreshSnowCover => freshSnowCover;
        /// <summary>Current afternoon mogul development (0..1).</summary>
        public float AfternoonMogulBuild { get; private set; }
        /// <summary>Current groomed corduroy crispness (0..1).</summary>
        public float CorduroyFreshness { get; private set; } = 1f;
        /// <summary>0..1 how deeply the rider is currently trapped in a spruce tree well.</summary>
        public float RiderTreeWell { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Watch()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (!FindAnyObjectByType<RiderMotor>() || FindAnyObjectByType<SnowRealismController>()) return;
            var go = new GameObject("Snow Realism Controller", typeof(SnowRealismController));
            SceneManager.MoveGameObjectToScene(go, scene);
        }

        void Awake()
        {
            if (Instance && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
        }

        void Start()
        {
            builtFor = MountainShape.Map;
            env = FindAnyObjectByType<EnvironmentController>();
            rider = FindAnyObjectByType<RiderMotor>();
            viewCam = Camera.main;

            BuildTreeIndex();
            BuildVfxAndAudio();
            BuildCornicePool();

            Subscribe();

            // Initialize globals immediately so the very first rendered frame is consistent.
            UpdateSnowClimateAndShaders(0f);
        }

        RiderMotor subscribedTo;

        /// <summary>Listens to the current rider's hits and landings, once, even when it turns up after Start.</summary>
        void Subscribe()
        {
            if (subscribedTo == rider) return;
            if (subscribedTo)
            {
                subscribedTo.BodyHit -= OnRiderBodyHit;
                subscribedTo.Landed -= OnRiderLanded;
            }
            subscribedTo = rider;
            if (subscribedTo)
            {
                subscribedTo.BodyHit += OnRiderBodyHit;
                subscribedTo.Landed += OnRiderLanded;
            }
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
            if (subscribedTo)
            {
                subscribedTo.BodyHit -= OnRiderBodyHit;
                subscribedTo.Landed -= OnRiderLanded;
            }
            subscribedTo = null;
            Shader.SetGlobalVector(SnowDayStateId, new Vector4(0f, 1f, 0f, 0f));
            Shader.SetGlobalVector(SnowClimateId, new Vector4(0f, 0.35f, 0f, -6f));
            Shader.SetGlobalVector(SnowWindDirId, Vector4.zero);
            Shader.SetGlobalFloat(SnowTrackFadeId, 0f);
            if (puffMat) Destroy(puffMat);
            if (chunkMat) Destroy(chunkMat);
            if (dustMat) Destroy(dustMat);
            if (corniceMat) Destroy(corniceMat);
            if (corniceMesh) Destroy(corniceMesh);
        }

        void BuildTreeIndex()
        {
            var instancers = FindObjectsByType<TreeInstancer>(FindObjectsSortMode.None);
            spruceGrid.PopulateFrom(instancers);
            stampedWellIds.Clear();
            hasWellStampOrigin = false;
        }

        void BuildVfxAndAudio()
        {
            bool light = Application.isMobilePlatform;
            var particleShader = Shader.Find("Mountain/SnowParticle");
            if (!particleShader) particleShader = Shader.Find("Universal Render Pipeline/Particles/Unlit");

            puffMat = new Material(particleShader) { name = "SnowHazardPuff" };
            if (puffMat.HasProperty("_BaseMap")) puffMat.SetTexture("_BaseMap", SnowSpriteTexture.Puff);

            var capShader = Shader.Find("Mountain/SnowCap") ?? Shader.Find("Universal Render Pipeline/Lit");
            chunkMat = new Material(capShader) { name = "SnowHazardClump" };
            chunkMat.color = new Color(0.92f, 0.95f, 0.99f, 1f);

            hazardCloud = ParticleFactory.CreateSnow("Snow Hazard Cloud", transform, puffMat,
                light ? 160 : 340, gravity: 0.22f, velocityLimit: 0.9f, dragDampen: 0.12f,
                startScale: 0.7f, midScale: 1.75f, endScale: 2.5f, turbulence: 0.45f, spinSpeed: 1.4f);
            hazardChunks = ParticleFactory.CreateSnow("Snow Hazard Clods", transform, puffMat,
                light ? 90 : 210, gravity: 1.65f, velocityLimit: 5.5f, dragDampen: 0.02f,
                startScale: 1.0f, midScale: 0.85f, endScale: 0.25f, turbulence: 0.05f, spinSpeed: 6.0f);
            ParticleFactory.MakeSolidPieces(hazardChunks, chunkMat, collide: !light);

            // Subtle airborne cold-sun diamond dust sparkle motes.
            dustMat = new Material(particleShader) { name = "DiamondDustMat" };
            if (dustMat.HasProperty("_BaseMap")) dustMat.SetTexture("_BaseMap", SnowSpriteTexture.Grain);
            diamondDust = ParticleFactory.CreateSnow("Diamond Dust", transform, dustMat,
                light ? 36 : 90, gravity: 0.015f, velocityLimit: 0.35f, dragDampen: 0.15f,
                startScale: 0.35f, midScale: 1.0f, endScale: 0.2f, turbulence: 0.22f, spinSpeed: 2.4f);

            hazardVoice = Voice3D.Make("Snow Hazard SFX", transform, Vector3.zero, null, 72f, loop: false, ambience: false);
            sluffVoice = Voice3D.Make("Snow Sluff Rush", transform, Vector3.zero, SnowHazardPhysics.SluffRushClip(), 68f, loop: true, ambience: false);
        }

        void BuildCornicePool()
        {
            var capShader = Shader.Find("Mountain/SnowCap") ?? Shader.Find("Universal Render Pipeline/Lit");
            corniceMat = new Material(capShader) { name = "SnowCorniceMat" };
            if (corniceMat.HasProperty("_BaseColor")) corniceMat.SetColor("_BaseColor", new Color(0.95f, 0.97f, 1.0f, 1f));
            corniceMesh = SnowHazardPhysics.BuildCorniceMesh();

            var clodMesh = SnowClumpMesh.Variants[0];
            for (int i = 0; i < MaxSnowBombs; i++)
            {
                var go = new GameObject($"SnowBomb_{i}");
                go.transform.SetParent(transform, false);
                go.AddComponent<MeshFilter>().sharedMesh = clodMesh;
                var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = chunkMat;
                mr.shadowCastingMode = ShadowCastingMode.Off;
                go.SetActive(false);
                bombs[i].Visual = go;
            }

            for (int i = 0; i < MaxCornices; i++)
            {
                var go = new GameObject($"SnowCornice_{i}");
                go.transform.SetParent(transform, false);
                go.AddComponent<MeshFilter>().sharedMesh = corniceMesh;
                var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = corniceMat;
                mr.shadowCastingMode = ShadowCastingMode.On;
                mr.receiveShadows = true;
                go.SetActive(false);
                cornices[i].Visual = go;
            }
        }

        void Update()
        {
            if (MountainShape.Map != builtFor)
            {
                builtFor = MountainShape.Map;
                BuildTreeIndex();
                snowcats.Clear();
                ResetCornices();
                ResetFallingSnow();
            }
            // Scene lookups only a few times a second while something is missing, never every frame.
            if ((!rider || !env) && (lookupTimer -= Time.unscaledDeltaTime) <= 0f)
            {
                lookupTimer = 1f;
                if (!rider) rider = FindAnyObjectByType<RiderMotor>();
                if (!env) env = FindAnyObjectByType<EnvironmentController>();
                Subscribe();
            }
            if (!viewCam) viewCam = Camera.main;

            float dt = Time.deltaTime;
            UpdateSnowClimateAndShaders(dt);
            UpdateNightGroomingCats(dt);
            UpdateTreeWellsAndBranchBombs(dt);
            UpdateActiveSnowBombs(dt);
            UpdateActiveSluffs(dt);
            UpdateCornices(dt);
            UpdateDiamondDust(dt);
        }

        void FixedUpdate()
        {
            if (!rider || !rider.Grounded || rider.Crashed || rider.Carried || rider.Grinding)
            {
                RiderTreeWell = 0f;
                return;
            }
            var pos = rider.transform.position;
            if (IndoorArea.At(pos))
            {
                RiderTreeWell = 0f;
                return;
            }

            float dt = Time.fixedDeltaTime;
            float powder = MountainShape.Powder(pos.x, pos.z);
            float groomed = MountainShape.Grooming(pos.x, pos.z).y;
            var normal = rider.GroundNormal;
            float slope = Mathf.Acos(Mathf.Clamp01(normal.y)) * Mathf.Rad2Deg;
            float airTempC = env ? env.LocalAirTempC : -6f;
            float windExp = MountainShape.WindExposure(pos.x, pos.z);
            float southExp = MountainShape.SouthFaceExposure(normal);
            float mogul = MountainShape.MogulIntensity(pos.x, pos.z, slope, AfternoonMogulBuild);

            // Evaluate spruce tree-well trap right under the rider.
            float treeWell = 0f;
            Vector3 wellCenter = pos;
            float wellDepth = 0f;
            if (spruceGrid.Nearest(pos.x, pos.z, 2.3f, out var tree, out float treeDist))
            {
                treeWell = SnowConditions.TreeWellAt(treeDist, tree.Scale, powder, out _, out wellDepth);
                wellCenter = new Vector3(tree.X, pos.y, tree.Z);
            }
            RiderTreeWell = treeWell;

            var feel = SnowConditions.At(groomed, powder, slope, rider.SnowHardness,
                                         windExp, southExp, mogul, airTempC, treeWell);
            CurrentFeel = feel;

            var body = rider.Body;
            if (!body) return;
            var vel = body.linearVelocity;
            var planar = Vector3.ProjectOnPlane(vel, normal);
            float speed = planar.magnitude;

            // 1. Tree-well sink & escape resistance (deep soft hole around spruce trunk, hard to get out).
            if (treeWell > 0.08f)
            {
                float targetWellSink = Mathf.Clamp(wellDepth * treeWell, 0f, 0.85f);
                if (rider.SinkDepth < targetWellSink)
                    rider.SinkDepth = Mathf.MoveTowards(rider.SinkDepth, targetWellSink, 3.8f * dt);

                // Heavy loose-snow drag + gentle funnel pull toward the trunk hollow.
                // Going slowly it is only heavy wading: at full strength it held a horse where it stood.
                float wellDrag = (3.4f + 5.2f * treeWell) * Mathf.InverseLerp(0.6f, 3.5f, speed) * dt;
                float nextSpeed = Mathf.MoveTowards(speed, 0f, wellDrag * Mathf.Max(1f, speed * 0.45f));
                if (speed > 0.05f)
                {
                    var scaled = planar * (nextSpeed / speed);
                    var toTrunk = wellCenter - pos;
                    toTrunk.y = 0f;
                    // Only sliding in does it draw you on: a slow step out must not be pulled back.
                    if (toTrunk.sqrMagnitude > 0.16f && speed > 1.5f)
                        scaled += toTrunk.normalized * (treeWell * 1.15f * dt);
                    body.linearVelocity = scaled + Vector3.Project(vel, normal);
                }

                treeWellBurstCooldown -= dt;
                if (speed > 0.8f && treeWellBurstCooldown <= 0f)
                {
                    treeWellBurstCooldown = 0.28f;
                    EmitSnowBurst(pos + Vector3.up * 0.2f, 2.2f, 5, 3);
                }
            }

            // 2. Afternoon steep-run mogul bumps: subtle rhythmic normal impulses & chatter at speed.
            if (mogul > 0.12f && rider.IsSliding && speed > 3.5f)
            {
                float h = MountainShape.MogulOffset(pos.x, pos.z, mogul);
                float dh = (h - mogulPhasePrev) / Mathf.Max(dt, 0.005f);
                mogulPhasePrev = h;
                float crestBump = Mathf.Clamp(dh * 0.22f, -1.6f, 2.2f) * mogul * Mathf.InverseLerp(3.5f, 14f, speed);
                body.AddForce(normal * (crestBump * 3.8f), ForceMode.Acceleration);
                // Mild churned-mogul speed scrub on big hits.
                if (Mathf.Abs(crestBump) > 0.35f)
                    body.AddForce(-planar.normalized * (Mathf.Abs(crestBump) * 0.85f), ForceMode.Acceleration);
            }
            else
            {
                mogulPhasePrev = 0f;
            }

            // 3. Wet afternoon slush suction & breakable ridge wind-crust drag (fizik.md deltas on top of base SkiMode).
            if (rider.IsSliding && speed > 1.2f)
            {
                float extraMu = 0f;
                if (feel.Slush > 0.25f) extraMu += (SnowConditions.MuSlush - SnowConditions.MuGroomed) * feel.Slush * 0.65f;
                if (feel.WindCrust > 0.35f)
                {
                    // Breakable wind crust catches skis most at slow-to-moderate speeds before planing.
                    float crustCatch = Mathf.InverseLerp(14f, 3f, speed);
                    extraMu += 0.018f * feel.WindCrust * (0.4f + 0.6f * crustCatch);
                }
                if (extraMu > 0.001f)
                {
                    float gN = Mathf.Abs(Vector3.Dot(Physics.gravity, normal));
                    body.AddForce(-planar.normalized * (extraMu * gN), ForceMode.Acceleration);
                }
            }

            // 4. Steep off-piste turns & braking can trigger small loose-snow sluffs.
            sluffCooldown -= dt;
            if (sluffCooldown <= 0f && rider.IsSliding && slope >= 26f && powder >= 0.30f && speed > 4.5f)
            {
                float turnOrBrake = Mathf.Clamp01(Mathf.Max(Mathf.Abs(rider.Edge) * 0.9f, rider.BrakeAmount));
                float trig = SnowConditions.SluffTriggerStrength(slope, powder, speed, turnOrBrake, freshSnowCover);
                if (trig > 0.34f)
                {
                    SpawnSluff(pos - planar.normalized * 0.9f, normal, trig);
                    sluffCooldown = Mathf.Lerp(5.5f, 2.4f, trig);
                }
            }
        }

        void UpdateSnowClimateAndShaders(float dt)
        {
            float hours = env ? env.Hours : SkyState.DayHour;
            int dayIndex = env ? env.DayIndex : 0;
            float airTempC = env ? env.LocalAirTempC : -6f;
            float hardness = env ? env.LocalSnowHardness : 0.5f;
            var sky = env ? env.Current : SkyState.Compose(TimeOfDay.Day, Weather.Clear);
            float localAlt = env ? env.LocalAltitudeM : AlpineAtmosphere.ReferenceAltitudeM;
            float localSnowRate = sky.SnowPerSecond * AlpineAtmosphere.AltitudeSnowfallMultiplier(localAlt);

            // Detect fast-forward or overnight rollover across night grooming window -> smooth pistes & tracks.
            bool nightGrooming = SnowConditions.IsNightGroomingWindow(hours);
            bool crossedNight = lastHours >= 0f && (dayIndex != lastDayIndex
                || (lastHours < 18f && hours >= 22f)
                || (lastHours > 18f && hours >= 6f && hours < 12f));
            if (crossedNight)
            {
                trackSnowFade = 0f;
                if (SnowDeformation.Field != null && localSnowRate < 50f)
                {
                    // Overnight grooming leaves freshly rolled corduroy; clear shallow worn marks.
                    SnowDeformation.Field.RefillSnowfall(0.20f);
                }
                ResetCornices();
            }
            lastHours = hours;
            lastDayIndex = dayIndex;

            // Fresh snowfall accumulation over real minutes (fills tracks & softens corduroy).
            float fillRate = SnowConditions.SnowfallFillRate(localSnowRate);
            if (fillRate > 0f && dt > 0f)
            {
                freshSnowCover = Mathf.MoveTowards(freshSnowCover, 1f, fillRate * 1.45f * dt);
                trackSnowFade = Mathf.MoveTowards(trackSnowFade, 1f, fillRate * 2.2f * dt);
            }
            else if (dt > 0f)
            {
                // Fresh snow settles gradually in bright sun or when night groomers roll it in.
                float settle = nightGrooming ? 0.045f : Mathf.Lerp(0.002f, 0.012f, Mathf.InverseLerp(-4f, 3f, airTempC));
                freshSnowCover = Mathf.MoveTowards(freshSnowCover, 0f, settle * dt);
                if (nightGrooming) trackSnowFade = Mathf.MoveTowards(trackSnowFade, 1f, 0.055f * dt);
                else trackSnowFade = Mathf.MoveTowards(trackSnowFade, 0f, 0.004f * dt);
            }

            if (SnowDeformation.Instance)
                SnowDeformation.Instance.SnowfallRefillRate = fillRate;

            AfternoonMogulBuild = SnowConditions.AfternoonMogulBuild(hours, freshSnowCover);
            CorduroyFreshness = SnowConditions.CorduroyFreshness(hours, freshSnowCover);

            float slushState = Mathf.Clamp01(Mathf.Max(
                Mathf.InverseLerp(0.36f, 0.12f, hardness),
                Mathf.InverseLerp(-0.5f, 3.5f, airTempC)) * (1f - sky.Night * 0.7f));
            float windCrustBoost = Mathf.Clamp01(Mathf.InverseLerp(2.5f, 12f, sky.WindSpeed) * 0.7f + hardness * 0.35f);
            float sunCup = SnowConditions.SunCupStrength(hours, airTempC, sky.FlatLight, sky.Night);
            float clearContrast = 1f - Mathf.Clamp01(sky.FlatLight);

            var wind = Breeze.Wind;
            Vector2 wDir = wind.sqrMagnitude > 0.04f ? new Vector2(wind.x, wind.z).normalized : new Vector2(0.7071f, 0.7071f);

            Shader.SetGlobalVector(SnowDayStateId, new Vector4(AfternoonMogulBuild, CorduroyFreshness, freshSnowCover, nightGrooming ? 1f : 0f));
            Shader.SetGlobalVector(SnowClimateId, new Vector4(slushState, windCrustBoost, sunCup, airTempC));
            Shader.SetGlobalVector(SnowWindDirId, new Vector4(wDir.x, wDir.y, clearContrast, 1f));
            Shader.SetGlobalFloat(SnowTrackFadeId, trackSnowFade);
        }

        void UpdateNightGroomingCats(float dt)
        {
            if (dt <= 0f) return;
            var field = SnowDeformation.Field;
            if (field == null) return;

            catScanTimer -= dt;
            if (snowcats.Count == 0 && catScanTimer <= 0f)
            {
                catScanTimer = 3f;
                var patrol = FindAnyObjectByType<SnowcatPatrol>();
                if (patrol)
                {
                    var root = patrol.transform;
                    for (int i = 0; i < root.childCount; i++)
                    {
                        var child = root.GetChild(i);
                        if (child.name.StartsWith("Snowcat_"))
                            snowcats.Add(new CatTracker { Transform = child });
                    }
                }
            }

            float hours = env ? env.Hours : SkyState.DayHour;
            bool grooming = SnowConditions.IsNightGroomingWindow(hours);
            for (int i = 0; i < snowcats.Count; i++)
            {
                var cat = snowcats[i];
                if (!cat.Transform) continue;
                var p = cat.Transform.position;
                if (grooming && cat.HasLast && (p - cat.LastPos).sqrMagnitude > 0.04f && field.Contains(p.x, p.z))
                {
                    // Tiller sits ~3 m behind the snowcat centre, smoothing a ~5.2 m wide groomed strip.
                    var back = -cat.Transform.forward * 2.8f;
                    field.SmoothCapsule(cat.LastPos + back, p + back, 2.6f, 0.92f);
                }
                cat.LastPos = p;
                cat.HasLast = true;
                snowcats[i] = cat;
            }
        }

        void UpdateTreeWellsAndBranchBombs(float dt)
        {
            if (!rider || spruceGrid.Count == 0) return;
            var pos = rider.transform.position;
            if (IndoorArea.At(pos)) return;

            // 1. Stamp spruce tree wells into SnowDeformField as the deformation window shifts.
            var field = SnowDeformation.Field;
            if (field != null)
            {
                var origin = field.Origin;
                if (!hasWellStampOrigin || (origin - lastWellStampOrigin).sqrMagnitude > 36f)
                {
                    if (hasWellStampOrigin && (origin - lastWellStampOrigin).sqrMagnitude > 1600f)
                        stampedWellIds.Clear(); // teleport/respawn cleared the field
                    hasWellStampOrigin = true;
                    lastWellStampOrigin = origin;

                    spruceGrid.QueryWithin(pos.x, pos.z, 27f, spruceQuery);
                    for (int i = 0; i < spruceQuery.Count; i++)
                    {
                        var sp = spruceQuery[i];
                        if (stampedWellIds.Contains(sp.Id)) continue;
                        float powder = MountainShape.Powder(sp.X, sp.Z);
                        if (powder <= 0.08f) continue;
                        SnowConditions.TreeWellAt(0f, sp.Scale, powder, out float wellR, out float wellD);
                        if (wellD > 0.15f)
                        {
                            field.StampTreeWell(new Vector3(sp.X, sp.Y, sp.Z), wellR, wellD);
                            stampedWellIds.Add(sp.Id);
                        }
                    }
                    if (stampedWellIds.Count > 512) stampedWellIds.Clear();
                }
            }

            // 2. Brushing close to a spruce while moving shakes loose a branch snow bomb.
            float speed = rider.Body ? rider.Body.linearVelocity.magnitude : 0f;
            if (speed > 2.2f && spruceGrid.Nearest(pos.x, pos.z, 3.2f, out var nearTree, out float nearDist))
            {
                if (nearDist < nearTree.CanopyRadius + 0.65f
                    && (nearTree.Id != lastBrushedTreeId || Time.time - lastBrushedTreeTime > 4.5f))
                {
                    lastBrushedTreeId = nearTree.Id;
                    lastBrushedTreeTime = Time.time;
                    SpawnSnowBomb(nearTree, true);
                }
            }

            // 3. Gusty wind occasionally sheds snow bombs off nearby spruces ahead of the rider.
            float windMag = Breeze.Wind.magnitude;
            if (windMag > 4.5f)
            {
                windBombTimer -= dt * Mathf.InverseLerp(4.2f, 14f, windMag);
                if (windBombTimer <= 0f)
                {
                    windBombTimer = Random.Range(2.2f, 5.2f);
                    var ahead = pos + (viewCam ? viewCam.transform.forward : rider.transform.forward) * 14f;
                    spruceGrid.QueryWithin(ahead.x, ahead.z, 26f, spruceQuery);
                    if (spruceQuery.Count > 0)
                    {
                        var chosen = spruceQuery[Random.Range(0, spruceQuery.Count)];
                        SpawnSnowBomb(chosen, false);
                    }
                }
            }
        }

        void OnRiderBodyHit(Vector3 point, float speed)
        {
            if (speed < 2.0f || spruceGrid.Count == 0) return;
            if (spruceGrid.Nearest(point.x, point.z, 3.5f, out var tree, out _))
            {
                // Hitting a spruce shakes down a couple of heavy branch snow bombs.
                SpawnSnowBomb(tree, true);
                SpawnSnowBomb(tree, true);
            }
        }

        void OnRiderLanded(float impact)
        {
            if (!rider || impact < 3.0f || sluffCooldown > 0f) return;
            var pos = rider.transform.position;
            float powder = MountainShape.Powder(pos.x, pos.z);
            var normal = rider.GroundNormal;
            float slope = Mathf.Acos(Mathf.Clamp01(normal.y)) * Mathf.Rad2Deg;
            float trig = SnowConditions.SluffTriggerStrength(slope, powder, impact * 2.2f, 0.85f, freshSnowCover);
            if (trig > 0.28f)
            {
                SpawnSluff(pos, normal, trig);
                sluffCooldown = 3.5f;
            }
        }

        void SpawnSnowBomb(SnowHazardPhysics.SpruceEntry tree, bool nearRider)
        {
            int slot = -1;
            for (int i = 0; i < MaxSnowBombs; i++)
                if (!bombs[i].Active) { slot = i; break; }
            if (slot < 0) return;

            float angle = Random.Range(0f, Mathf.PI * 2f);
            float radial = tree.CanopyRadius * Random.Range(0.35f, 0.82f);
            float dropY = tree.Y + tree.Height * Random.Range(0.45f, 0.82f);
            var start = new Vector3(tree.X + Mathf.Cos(angle) * radial, dropY, tree.Z + Mathf.Sin(angle) * radial);

            var b = bombs[slot];
            b.Active = true;
            b.Position = start;
            b.Velocity = Breeze.Wind * 0.12f + new Vector3(Random.Range(-0.4f, 0.4f), -0.6f, Random.Range(-0.4f, 0.4f));
            b.Radius = Random.Range(0.24f, 0.42f);
            b.Age = 0f;
            if (b.Visual)
            {
                b.Visual.transform.position = start;
                b.Visual.transform.localScale = Vector3.one * (b.Radius * 2.2f);
                b.Visual.transform.rotation = Random.rotation;
                b.Visual.SetActive(true);
            }
            bombs[slot] = b;

            // Subtle white puff detaching from the upper bough.
            if (nearRider) EmitSnowBurst(start, 1.4f, 4, 2);
        }

        void UpdateActiveSnowBombs(float dt)
        {
            if (dt <= 0f) return;
            for (int i = 0; i < MaxSnowBombs; i++)
            {
                var b = bombs[i];
                if (!b.Active) continue;
                b.Velocity += Physics.gravity * dt;
                b.Position += b.Velocity * dt;
                b.Age += dt;
                if (b.Age > MaxBombAge)
                {
                    b.Active = false;
                    if (b.Visual) b.Visual.SetActive(false);
                    bombs[i] = b;
                    continue;
                }
                if (b.Visual)
                {
                    b.Visual.transform.position = b.Position;
                    b.Visual.transform.Rotate(240f * dt, 180f * dt, 140f * dt);
                }

                // Trailing powdery snow dust while falling.
                if (hazardCloud && Random.value < 0.45f)
                {
                    var ep = new ParticleSystem.EmitParams
                    {
                        position = b.Position,
                        velocity = b.Velocity * 0.25f + Random.insideUnitSphere * 0.4f,
                        startSize = b.Radius * 1.6f,
                        startLifetime = Random.Range(0.35f, 0.65f),
                        startColor = new Color(0.95f, 0.97f, 1f, 0.42f)
                    };
                    hazardCloud.Emit(ep, 1);
                }

                float snowY = MountainShape.Height(b.Position.x, b.Position.z);
                if (SnowSurface.Raycast(b.Position + Vector3.up * 1.5f, Vector3.down, out var hit, 4f))
                    snowY = hit.point.y;

                if (b.Position.y <= snowY + 0.12f)
                {
                    var impactPos = new Vector3(b.Position.x, snowY, b.Position.z);
                    b.Active = false;
                    if (b.Visual) b.Visual.SetActive(false);

                    EmitSnowBurst(impactPos + Vector3.up * 0.15f, 3.6f, 10, 8);
                    SnowDeformation.Field?.StampMound(impactPos, b.Radius * 2.1f, b.Radius * 0.42f, allowOnGroomed: true);

                    if (hazardVoice)
                    {
                        hazardVoice.transform.position = impactPos;
                        hazardVoice.Once(SnowHazardPhysics.SnowBombThumpClip(), 0.55f, Random.Range(0.88f, 1.15f));
                    }
                    // Splash extra powder puff if the bomb lands right next to the rider.
                    if (rider && (impactPos - rider.transform.position).sqrMagnitude < 4f)
                        EmitSnowBurst(rider.transform.position + Vector3.up * 1.1f, 2.4f, 8, 4);
                }
                bombs[i] = b;
            }
        }

        void SpawnSluff(Vector3 origin, Vector3 normal, float strength)
        {
            int slot = -1;
            for (int i = 0; i < MaxSluffs; i++)
                if (!sluffs[i].Active) { slot = i; break; }
            if (slot < 0) return;

            var fall = Vector3.ProjectOnPlane(Vector3.down, normal);
            var dir = fall.sqrMagnitude > 1e-4f ? fall.normalized : Vector3.forward;
            sluffs[slot] = new SnowHazardPhysics.SluffState
            {
                Active = true,
                Position = origin,
                Velocity = dir * Mathf.Lerp(3.2f, 6.2f, strength),
                Width = Mathf.Lerp(1.1f, 1.8f, strength),
                Strength = strength,
                Travelled = 0f,
                MaxDistance = Mathf.Lerp(16f, 44f, strength),
                Age = 0f
            };
        }

        void UpdateActiveSluffs(float dt)
        {
            if (dt <= 0f) return;
            bool anyActive = false;
            float nearestDist2 = float.MaxValue;
            Vector3 nearestPos = Vector3.zero;
            float nearestStrength = 0f;
            var eye = viewCam ? viewCam.transform.position : rider ? rider.transform.position : Vector3.zero;

            for (int i = 0; i < MaxSluffs; i++)
            {
                var sl = sluffs[i];
                if (!sl.Active) continue;

                var prev = sl.Position;
                var n = MountainShape.Normal(sl.Position.x, sl.Position.z, 1.5f);
                bool alive = SnowHazardPhysics.StepSluff(ref sl, n, dt);
                float groundY = MountainShape.Height(sl.Position.x, sl.Position.z);
                if (SnowSurface.Raycast(new Vector3(sl.Position.x, groundY + 12f, sl.Position.z), Vector3.down, out var hit, 24f))
                {
                    groundY = hit.point.y;
                    n = hit.normal;
                }
                sl.Position.y = groundY;

                var field = SnowDeformation.Field;
                if (field != null && field.Contains(sl.Position.x, sl.Position.z))
                {
                    if (alive)
                        field.Stamp(prev, sl.Position, sl.Width * 0.42f, 0.08f + 0.10f * sl.Strength, rimScale: 0.65f);
                    else
                        field.StampMound(sl.Position, sl.Width * 0.55f, 0.16f * sl.Strength, allowOnGroomed: false);
                }

                // Emit low hugging powder billows and tumbling clods along the sluff front.
                if (alive && PowderSluffClumps.Instance != null)
                    PowderSluffClumps.Instance.EmitFromSluff(sl.Position, sl.Velocity, n, sl.Width, sl.Strength, dt);
                var side = Vector3.Cross(n, sl.Velocity.sqrMagnitude > 0.01f ? sl.Velocity.normalized : Vector3.forward).normalized;
                int cloudCount = alive ? 2 : 6;
                int clodCount = alive ? 2 : 4;
                for (int k = 0; k < cloudCount; k++)
                {
                    var offset = side * Random.Range(-sl.Width * 0.45f, sl.Width * 0.45f) + n * 0.25f;
                    var ep = new ParticleSystem.EmitParams
                    {
                        position = sl.Position + offset,
                        velocity = sl.Velocity * 0.55f + n * Random.Range(0.4f, 1.4f) + Random.insideUnitSphere * 0.5f,
                        startSize = Random.Range(0.75f, 1.45f),
                        startLifetime = Random.Range(0.55f, 1.15f),
                        startColor = new Color(0.95f, 0.97f, 1f, 0.36f)
                    };
                    hazardCloud?.Emit(ep, 1);
                }
                for (int k = 0; k < clodCount; k++)
                {
                    var offset = side * Random.Range(-sl.Width * 0.45f, sl.Width * 0.45f) + n * 0.15f;
                    var ep = new ParticleSystem.EmitParams
                    {
                        position = sl.Position + offset,
                        velocity = sl.Velocity * Random.Range(0.7f, 1.15f) + n * Random.Range(0.6f, 2.0f),
                        startSize = Random.Range(0.08f, 0.20f),
                        startLifetime = Random.Range(0.5f, 1.0f),
                        startColor = Color.white
                    };
                    hazardChunks?.Emit(ep, 1);
                }

                if (alive)
                {
                    anyActive = true;
                    float d2 = (sl.Position - eye).sqrMagnitude;
                    if (d2 < nearestDist2)
                    {
                        nearestDist2 = d2;
                        nearestPos = sl.Position;
                        nearestStrength = sl.Strength;
                    }
                }
                sluffs[i] = sl;
            }

            if (sluffVoice)
            {
                if (anyActive && nearestDist2 < 65f * 65f)
                {
                    sluffVoice.transform.position = nearestPos;
                    sluffVoice.level = Mathf.Lerp(0.18f, 0.52f, nearestStrength);
                }
                else
                {
                    sluffVoice.level = 0f;
                }
            }
        }

        void ResetCornices()
        {
            for (int i = 0; i < MaxCornices; i++)
            {
                cornices[i].Placed = false;
                cornices[i].Collapsed = false;
                cornices[i].CollapseCooldown = 0f;
                if (cornices[i].Visual) cornices[i].Visual.SetActive(false);
            }
        }

        void UpdateCornices(float dt)
        {
            if (!rider || dt <= 0f) return;
            var pos = rider.transform.position;
            float speed = rider.Body ? rider.Body.linearVelocity.magnitude : 0f;

            // Check collapse on active cornices and recycle far ones.
            for (int i = 0; i < MaxCornices; i++)
            {
                var c = cornices[i];
                if (!c.Placed) continue;

                float dist2 = (c.Position - pos).sqrMagnitude;
                if (dist2 > 140f * 140f)
                {
                    c.Placed = false;
                    c.Collapsed = false;
                    if (c.Visual) c.Visual.SetActive(false);
                    cornices[i] = c;
                    continue;
                }

                if (c.Collapsed)
                {
                    c.CollapseCooldown -= dt;
                    if (c.CollapseCooldown <= 0f && dist2 > 55f * 55f)
                    {
                        c.Collapsed = false;
                        if (c.Visual) c.Visual.SetActive(true);
                    }
                    cornices[i] = c;
                    continue;
                }

                // Trigger fracture when the rider steps/skis onto the overhanging lee lip.
                var lipCenter = c.Position + c.LeeDir * (c.Overhang * 0.55f);
                float lipDist = Vector2.Distance(new Vector2(pos.x, pos.z), new Vector2(lipCenter.x, lipCenter.z));
                if (Mathf.Abs(pos.y - c.Position.y) < 3.5f
                    && SnowConditions.CorniceShouldCollapse(c.Overhang, lipDist, speed, freshSnowCover))
                {
                    c.Collapsed = true;
                    c.CollapseCooldown = 90f;
                    if (c.Visual) c.Visual.SetActive(false);

                    // Fracture burst + tumbling blocks + downhill sluff + snow scar.
                    EmitSnowBurst(lipCenter + Vector3.up * 0.35f, 5.5f, 18, 16);
                    var n = MountainShape.Normal(lipCenter.x, lipCenter.z, 1.5f);
                    SpawnSluff(lipCenter + c.LeeDir * 1.4f, n, Mathf.Clamp01(0.55f + c.Overhang * 0.25f));
                    SnowDeformation.Field?.Stamp(
                        c.Position - Vector3.Cross(Vector3.up, c.LeeDir) * 2.2f,
                        c.Position + Vector3.Cross(Vector3.up, c.LeeDir) * 2.2f,
                        0.65f, 0.42f, rimScale: 0.2f);
                    if (hazardVoice)
                    {
                        hazardVoice.transform.position = lipCenter;
                        hazardVoice.Once(SnowHazardPhysics.CorniceCrackClip(), 0.85f, Random.Range(0.92f, 1.08f));
                    }
                    cornices[i] = c;
                }
            }

            // Periodically probe a few off-piste ridge points around the rider to populate open cornice slots.
            corniceScanTimer -= dt;
            if (corniceScanTimer > 0f) return;
            corniceScanTimer = 0.65f;

            int freeSlot = -1;
            for (int i = 0; i < MaxCornices; i++)
                if (!cornices[i].Placed) { freeSlot = i; break; }
            if (freeSlot < 0) return;

            for (int attempt = 0; attempt < 8; attempt++)
            {
                float ang = Random.Range(0f, Mathf.PI * 2f);
                float dist = Random.Range(24f, 115f);
                float sx = pos.x + Mathf.Cos(ang) * dist;
                float sz = pos.z + Mathf.Sin(ang) * dist;
                if (!MountainShape.CorniceSite(sx, sz, out var leeDir, out float overhang)) continue;

                // Keep cornices well spaced from one another.
                bool tooClose = false;
                for (int j = 0; j < MaxCornices; j++)
                {
                    if (!cornices[j].Placed) continue;
                    float dx = cornices[j].Position.x - sx, dz = cornices[j].Position.z - sz;
                    if (dx * dx + dz * dz < 26f * 26f) { tooClose = true; break; }
                }
                if (tooClose) continue;

                float sy = MountainShape.Height(sx, sz);
                if (SnowSurface.Raycast(new Vector3(sx, sy + 20f, sz), Vector3.down, out var hit, 40f))
                    sy = hit.point.y;

                var c = cornices[freeSlot];
                c.Placed = true;
                c.Collapsed = false;
                c.Position = new Vector3(sx, sy, sz);
                c.LeeDir = leeDir;
                c.Overhang = overhang;
                if (c.Visual)
                {
                    c.Visual.transform.position = c.Position;
                    c.Visual.transform.rotation = Quaternion.LookRotation(leeDir, Vector3.up);
                    float scaleLen = Mathf.Lerp(0.85f, 1.35f, Mathf.Clamp01(overhang / 1.6f));
                    c.Visual.transform.localScale = new Vector3(scaleLen, Mathf.Lerp(0.75f, 1.25f, overhang / 1.6f), Mathf.Lerp(0.8f, 1.3f, overhang / 1.6f));
                    c.Visual.SetActive(true);
                }
                cornices[freeSlot] = c;
                break;
            }
        }

        float dustPending;
        float lookupTimer;

        /// <summary>Retires every falling bomb and running sluff (map change): they belong to the old terrain.</summary>
        void ResetFallingSnow()
        {
            for (int i = 0; i < MaxSnowBombs; i++)
            {
                bombs[i].Active = false;
                bombs[i].Age = 0f;
                if (bombs[i].Visual) bombs[i].Visual.SetActive(false);
            }
            for (int i = 0; i < MaxSluffs; i++) sluffs[i].Active = false;
            if (sluffVoice) sluffVoice.level = 0f;
        }

        void UpdateDiamondDust(float dt)
        {
            if (!diamondDust || !viewCam || dt <= 0f) return;
            var sky = env ? env.Current : SkyState.Compose(TimeOfDay.Day, Weather.Clear);
            float airTempC = env ? env.LocalAirTempC : -6f;
            // Diamond dust forms in cold (< -3 C), bright clear sunlight outdoors.
            float cold = Mathf.InverseLerp(-2.5f, -12f, airTempC);
            float sun = sky.SunVisibility * sky.ShadowStrength * (1f - sky.Night) * (1f - sky.FlatLight * 0.7f);
            float strength = cold * sun;
            if (strength < 0.08f || IndoorArea.At(viewCam.transform.position)) return;

            dustPending += strength * 26f * dt;
            int emit = Mathf.Min(6, Mathf.FloorToInt(dustPending));
            if (emit <= 0) return;
            dustPending -= emit;

            var camPos = viewCam.transform.position;
            var camFwd = viewCam.transform.forward;
            for (int i = 0; i < emit; i++)
            {
                var p = camPos + camFwd * Random.Range(2.5f, 14f) + Random.insideUnitSphere * 6.5f;
                var ep = new ParticleSystem.EmitParams
                {
                    position = p,
                    velocity = Breeze.Wind * 0.14f + new Vector3(0f, -0.18f, 0f),
                    startSize = Random.Range(0.025f, 0.055f),
                    startLifetime = Random.Range(0.9f, 1.9f),
                    startColor = Color.Lerp(new Color(0.92f, 0.97f, 1f, 0.85f), new Color(1f, 0.97f, 0.88f, 0.9f), Random.value)
                };
                diamondDust.Emit(ep, 1);
            }
        }

        void EmitSnowBurst(Vector3 at, float speed, int cloudCount, int clodCount)
        {
            if (hazardCloud)
            {
                for (int i = 0; i < cloudCount; i++)
                {
                    var dir = Random.onUnitSphere;
                    dir.y = Mathf.Abs(dir.y) * 0.75f + 0.15f;
                    var ep = new ParticleSystem.EmitParams
                    {
                        position = at + Random.insideUnitSphere * 0.35f,
                        velocity = dir * Random.Range(speed * 0.35f, speed * 0.95f),
                        startSize = Random.Range(0.55f, 1.35f),
                        startLifetime = Random.Range(0.5f, 1.15f),
                        startColor = new Color(0.95f, 0.97f, 1f, 0.45f)
                    };
                    hazardCloud.Emit(ep, 1);
                }
            }
            if (hazardChunks)
            {
                for (int i = 0; i < clodCount; i++)
                {
                    var dir = Random.onUnitSphere;
                    dir.y = Mathf.Abs(dir.y) * 0.85f + 0.2f;
                    var ep = new ParticleSystem.EmitParams
                    {
                        position = at + Random.insideUnitSphere * 0.25f,
                        velocity = dir * Random.Range(speed * 0.45f, speed * 1.15f),
                        startSize = Random.Range(0.08f, 0.24f),
                        startLifetime = Random.Range(0.6f, 1.3f),
                        startColor = Color.white
                    };
                    hazardChunks.Emit(ep, 1);
                }
            }
        }
    }
}
