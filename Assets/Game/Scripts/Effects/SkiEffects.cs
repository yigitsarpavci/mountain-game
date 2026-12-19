using UnityEngine;

namespace Mountain
{
    /// <summary>
    /// Marks left in the snow (grooved ski tracks and depressed boot/hoof prints) and tactile
    /// CPU snow particles: edge spray, billowing off-piste powder clouds, dense snow chunks,
    /// brake curtains, landing/fall bursts and kicked snow when walking.
    /// </summary>
    [DefaultExecutionOrder(50)]     // after the animator has placed the skis
    public class SkiEffects : MonoBehaviour
    {
        public RiderMotor motor;
        public SkiShape skiL, skiR, board;
        public AtvVisual atv, car, snowmobile;
        public Material trackMaterial, sprayMaterial;
        [Tooltip("Lit particle material for 3D snow clods; null keeps the old flat sprites.")]
        public Material chunkMaterial;

        static readonly float[] SledRunners = { -0.26f, 0.26f };
        static readonly int BaseMapId = Shader.PropertyToID("_BaseMap");
        static readonly int NightId = Shader.PropertyToID("_MountainNight");
        static readonly int SunMixId = Shader.PropertyToID("_TerrainSunMix");
        // Same night shade as the snowfall and the speed flecks (EnvironmentController, SpeedStreaks).
        static readonly Color NightTint = new(0.45f, 0.52f, 0.7f);
        static readonly Color DawnDuskTint = new(1f, 0.87f, 0.78f);
        Color lightTint = Color.white;

        // Per-frame emit caps prevent hitch spikes from saturating CPU particle buffers.
        const int MaxSprayPerFrame = 32, MaxCloudPerFrame = 16, MaxChunkPerFrame = 18, MaxBrakePerFrame = 24;
        const int MaxBootBreakPerFrame = 10, MaxFaceShotPerFrame = 10;
        const float SkiLiftThreshold = 0.02f, BreakAfter = 0.35f;
        const float TrenchMergeSink = 0.12f;
        // Deep powder: below this sink (m) the old flat groove/print decals are drawn, above it the snow is deformed.
        const float DeformMinSink = 0.015f;
        float gapTime;
        // Ride lines (the ribbons behind a moving ski) are one continuous chain per ski: a ski raised a little
        // (unweighting, edge change, leg swing) keeps its line, only a real hop or a pose swing ends it.
        const float RideLift = 0.10f, RideGrace = 0.12f, RideMinSpeed = 0.9f;
        float rideLiftL, rideLiftR;
        Vector3 rideLastL, rideLastR;
        bool rideKnownL, rideKnownR;

        // Deformable powder: one continuous stroke per thing pressing into the snow (capsule from
        // last frame's point to this one), so a path is never dotted, whatever the speed.
        const int StrokeSkiL = 0, StrokeSkiR = 1, StrokeMid = 2, StrokeBootL = 3, StrokeBootR = 4, StrokeBody = 5,
                  StrokeWheel = 6, StrokeCount = 10;
        readonly Vector3[] strokeAt = new Vector3[StrokeCount];
        readonly bool[] strokeOn = new bool[StrokeCount];
        int strokesTouched;
        SnowDeformation deform;

        SkiTrack trackL, trackR, frontTrackL, frontTrackR, slideTrack;
        ParticleSystem spray, powderCloud, chunks;
        ParticleSystem.ForceOverLifetimeModule sprayForce, cloudForce, chunkForce;
        Material grainMaterial, puffMaterial;
        bool solidChunks;
        FootprintTrail prints;
        RiderAnimator animator;
        HorseVisual horseVisual;

        // Deep-powder visual detail helpers (zero per-frame allocs).
        PowderTipWash tipWash;
        PowderSluffClumps sluffClumps;
        PowderCloudTrail cloudTrail;
        PowderWhiteoutEffect whiteout;
        Camera mainCam;
        System.Action<ParticleSystem.EmitParams> emitLitSpray, emitLitCloud, emitSolidChunk;
        float cachedNight, cachedDuskMix, cachedSunLit = 0.85f;
        float lastFaceShotIntensity;

        float sprayPending, cloudPending, chunkPending, fanPending, bootBreakPending, faceShotPending;
        float pivotFrom, hoofDistance, surfaceDue;
        float offPiste, deepPowder, freshSnow, softSnow;
        Vector3 pivotAt, scrapeAt, lastPosition, lastPoleL, lastPoleR;
        // Where each ski (or the board) lay at the last on-the-spot stamp, and where the trampled patch is.
        Vector3 pivotSkiAtL, pivotSkiAtR, pivotSkiFwdL, pivotSkiFwdR, trampleAt;
        bool pivotSkisKnown, trampleOn;
        MoveKind lastKind;
        bool poleDownL, poleDownR;
        AudioSource thuds;
        AudioClip thud;
        float thudAt;

        void Start()
        {
            trackL = new SkiTrack("Track L", trackMaterial);
            trackR = new SkiTrack("Track R", trackMaterial);
            frontTrackL = new SkiTrack("Track Front L", trackMaterial);
            frontTrackR = new SkiTrack("Track Front R", trackMaterial);
            slideTrack = new SkiTrack("Track Slide", trackMaterial) { FeedsField = false };
            // This rider presses its own strokes into the powder field (with its real sink depth).
            trackL.FeedsField = trackR.FeedsField = frontTrackL.FeedsField = frontTrackR.FeedsField = false;
            deform = SnowDeformation.Ensure();

            bool light = Application.isMobilePlatform;
            if (sprayMaterial)
            {
                grainMaterial = new Material(sprayMaterial) { name = "SnowGrainRuntime" };
                grainMaterial.SetTexture(BaseMapId, SnowSpriteTexture.Grain);
                puffMaterial = new Material(sprayMaterial) { name = "SnowPuffRuntime" };
                puffMaterial.SetTexture(BaseMapId, SnowSpriteTexture.Puff);
            }

            // Three capped populations for distinct weight & drag (roomy enough for deep powder clouds).
            spray = ParticleFactory.CreateSnow("Snow Spray", transform, grainMaterial ? grainMaterial : sprayMaterial,
                SnowSprayPhysics.ParticleBudget(950, light), gravity: 0.85f, velocityLimit: 1.15f, dragDampen: 0.065f,
                startScale: 0.65f, midScale: 1.28f, endScale: 0.45f, turbulence: 0.30f, spinSpeed: 3.2f);
            powderCloud = ParticleFactory.CreateSnow("Powder Cloud", transform, puffMaterial ? puffMaterial : sprayMaterial,
                SnowSprayPhysics.ParticleBudget(520, light), gravity: 0.14f, velocityLimit: 0.55f, dragDampen: 0.11f,
                startScale: 0.60f, midScale: 1.55f, endScale: 2.35f, turbulence: 0.52f, spinSpeed: 1.5f);
            chunks = ParticleFactory.CreateSnow("Snow Chunks", transform, grainMaterial ? grainMaterial : sprayMaterial,
                SnowSprayPhysics.ParticleBudget(chunkMaterial ? 440 : 220, light), gravity: 1.75f, velocityLimit: 4.5f, dragDampen: 0.02f,
                startScale: 1.0f, midScale: 0.85f, endScale: 0.30f, turbulence: 0.08f, spinSpeed: 6.5f);

            if (chunkMaterial)
            {
                // Real pieces: tumbling lit clods that land and crumble (collision only on desktop).
                ParticleFactory.MakeSolidPieces(chunks, chunkMaterial, collide: !light);
                solidChunks = true;
            }

            sprayForce = spray.forceOverLifetime;
            cloudForce = powderCloud.forceOverLifetime;
            chunkForce = chunks.forceOverLifetime;
            lastPosition = transform.position;
            lastKind = motor.Kind;

            prints = new FootprintTrail("Footprints", trackMaterial, autoFlush: false);
            animator = GetComponent<RiderAnimator>();
            animator.FootPlanted += StampFoot;
            animator.SkiPlanted += StampSki;
            if (animator.horse)
            {
                horseVisual = animator.horse.GetComponent<HorseVisual>();
                if (horseVisual) horseVisual.HoofLanded += StampHoof;
            }
            motor.Landed += Land;
            motor.BodyHit += Hit;
            thud = SoundKit.Landing("BodyThud", 23, 1.1f);
            thuds = gameObject.AddComponent<AudioSource>();
            thuds.dopplerLevel = 0f;
            thuds.playOnAwake = false;
            thuds.spatialBlend = 0f;

            emitLitSpray = EmitLitSpray;
            emitLitCloud = EmitLitCloud;
            emitSolidChunk = EmitChunk;
            tipWash = new PowderTipWash(transform);
            sluffClumps = new PowderSluffClumps(transform, light);
            cloudTrail = new PowderCloudTrail(transform, puffMaterial ? puffMaterial : sprayMaterial, light);
            whiteout = PowderWhiteoutEffect.Create(transform);
            mainCam = Camera.main;
        }

        /// <summary>A falling body striking the snow (or a tree): snow burst, cloud and dull thud.</summary>
        void Hit(Vector3 point, float speed)
        {
            SnowSprayPhysics.FallImpactBurst(speed, softSnow, out int sCount, out int cCount, out int kCount);
            Burst(point, Mathf.Clamp(speed * 1.1f, 1.5f, 11f), 0.34f, sCount, cCount, kCount);
            if (Time.time - thudAt < 0.11f) return;     // one blow, not one for every joint
            thudAt = Time.time;
            thuds.pitch = Random.Range(0.8f, 1.2f);
            thuds.PlayOneShot(thud, Mathf.Clamp01((speed - 1.8f) / 8f) * 0.8f * GameSettings.Effects);
        }

        /// <summary>Coming down leaves a dent and throws up a radial spray + powder cloud scaled with impact.</summary>
        void Land(float impact)
        {
            var snow = motor.GroundCollider;
            if (!snow || motor.Carried || motor.Grinding) return;
            var up = motor.GroundNormal;
            if (!SnowSurface.Raycast(transform.position + up, -up, out var hit, 2.5f)) return;

            var forward = motor.visual.forward;
            if (DeepHere(hit.point))
            {
                // Coming down in deep powder punches a soft crater round the skis or boots.
                float sink = Mathf.Max(motor.SinkDepth, 0.12f) + Mathf.Clamp(impact * 0.012f, 0f, 0.15f);
                deform.Deform.Stamp(hit.point - forward * 0.5f, hit.point + forward * 0.5f, 0.42f, sink);
            }
            else if (motor.IsSkiing)
            {
                StampShape(skiL.Contact, skiL.WorldForward, 1.1f, 5.6f);
                StampShape(skiR.Contact, skiR.WorldForward, 1.1f, 5.6f);
            }
            else if (motor.Kind == MoveKind.Snowboard) StampShape(board.Contact, board.WorldForward, 2.4f, 4.6f);
            else if (motor.Kind == MoveKind.Sled)
            {
                var right = Vector3.Cross(up, forward);
                foreach (float side in SledRunners) StampShape(transform.position + right * side, forward, 0.55f, 3.6f);
            }
            else prints.Stamp(hit.point, forward, hit.normal, 2.2f, 1.5f);

            SampleSurfaceNow();
            SnowSprayPhysics.LandingBurst(impact, softSnow, out int sCount, out int cCount, out int kCount);
            Burst(hit.point, Mathf.Clamp(impact, 1.5f, 12f), 0.52f, sCount, cCount, kCount);

            if (deepPowder > 0.22f && DeepHere(hit.point))
            {
                cloudTrail?.EmitLandingPlume(hit.point, up, motor.Body.linearVelocity, impact, deepPowder,
                                             cachedSunLit, cachedNight, cachedDuskMix);
                sluffClumps?.EmitLandingClumps(hit.point, up, motor.Body.linearVelocity, impact, deepPowder);
                whiteout?.TriggerLanding(impact, deepPowder, Mathf.Max(motor.SinkDepth, 0.14f), FollowCamera.InFirstPerson);

                // Tall close-range face-shot splash erupting up past chest/helmet height on deep landings.
                int faceCount = Mathf.Clamp(Mathf.RoundToInt(4f + impact * 0.9f * deepPowder), 4, 12);
                var carry = motor.Body.linearVelocity * 0.22f;
                for (int i = 0; i < faceCount; i++)
                {
                    var ring = Random.insideUnitCircle * 0.65f;
                    var spread = new Vector3(ring.x, 0f, ring.y);
                    Lit(powderCloud, new ParticleSystem.EmitParams
                    {
                        position = hit.point + spread + up * Random.Range(0.25f, 0.95f),
                        velocity = spread * Random.Range(1.2f, 2.8f)
                                   + up * Random.Range(2.1f, 3.8f + impact * 0.22f) + carry,
                        startSize = Random.Range(0.35f, 0.72f),
                        startLifetime = Random.Range(0.75f, 1.65f),
                        rotation = Random.Range(0f, 360f),
                        startColor = new Color(1f, 1f, 1f, Random.Range(0.22f, 0.38f))
                    });
                }
            }
        }

        /// <summary>Radial burst of spray, billowing cloud and heavy snow chunks around an impact.</summary>
        void Burst(Vector3 centre, float strength, float spread, int sprayCount, int cloudCount, int chunkCount)
        {
            // Solid clods carry the look of broken snow, so throw more of them.
            if (solidChunks && chunkCount > 0) chunkCount = chunkCount * 2 + 2;
            var carry = motor.Body.linearVelocity * 0.28f;
            var up = motor.Grounded ? motor.GroundNormal : Vector3.up;

            for (int i = 0; i < sprayCount; i++)
            {
                var ring = Random.insideUnitCircle;
                var dir = new Vector3(ring.x, 0f, ring.y);
                var emit = new ParticleSystem.EmitParams
                {
                    position = centre + dir * spread + up * 0.05f,
                    velocity = dir * (strength * Random.Range(0.45f, 0.95f))
                               + up * Random.Range(0.4f, 0.3f * strength + 0.9f) + carry,
                    startSize = Random.Range(0.06f, 0.16f + 0.06f * softSnow),
                    startLifetime = Random.Range(0.32f, 0.78f + 0.22f * softSnow),
                    rotation = Random.Range(0f, 360f),
                    startColor = new Color(1f, 1f, 1f, Random.Range(0.42f, 0.82f))
                };
                Lit(spray, emit);
            }

            for (int i = 0; i < cloudCount; i++)
            {
                var ring = Random.insideUnitCircle;
                var dir = new Vector3(ring.x, 0f, ring.y);
                var emit = new ParticleSystem.EmitParams
                {
                    position = centre + dir * (spread * 1.15f) + up * 0.12f,
                    velocity = dir * (strength * Random.Range(0.22f, 0.52f))
                               + up * Random.Range(0.25f, 0.15f * strength + 0.55f + 0.5f * deepPowder) + carry * Mathf.Lerp(0.6f, 0.25f, deepPowder),
                    startSize = Random.Range(0.26f, 0.54f + 0.24f * softSnow + 0.28f * deepPowder),
                    startLifetime = Random.Range(0.75f + 0.35f * deepPowder, 1.45f + 0.35f * softSnow + 0.95f * deepPowder),
                    rotation = Random.Range(0f, 360f),
                    startColor = new Color(1f, 1f, 1f, Random.Range(0.16f, 0.34f + 0.08f * deepPowder))
                };
                Lit(powderCloud, emit);
            }

            for (int i = 0; i < chunkCount; i++)
            {
                var ring = Random.insideUnitCircle;
                var dir = new Vector3(ring.x, 0f, ring.y);
                var emit = new ParticleSystem.EmitParams
                {
                    position = centre + dir * (spread * 0.6f) + up * 0.04f,
                    velocity = dir * (strength * Random.Range(0.55f, 1.05f))
                               + up * Random.Range(0.9f, 0.36f * strength + 1.3f) + carry * 0.8f,
                    startSize = Random.Range(0.028f, 0.068f),
                    startLifetime = Random.Range(0.28f, 0.62f),
                    rotation = Random.Range(0f, 360f),
                    startColor = new Color(0.95f, 0.97f, 1f, Random.Range(0.68f, 0.94f))
                };
                EmitChunk(emit);
            }
        }

        /// <summary>Emits one snow piece; as a solid clod it is bigger, lives long enough to land, and tumbles in 3D.</summary>
        void EmitChunk(ParticleSystem.EmitParams emit)
        {
            if (solidChunks)
            {
                emit.rotation3D = new Vector3(Random.Range(0f, 360f), Random.Range(0f, 360f), Random.Range(0f, 360f));
                emit.startSize *= Random.Range(1.3f, 2.1f);
                emit.startLifetime *= Random.Range(1.8f, 2.6f);
                float shade = Random.Range(0.9f, 1f);
                emit.startColor = new Color(shade, shade * 1.01f, Mathf.Min(1f, shade * 1.05f), 1f);
                chunks.Emit(emit, 1);       // lit by the scene's lights: no tint of its own
                return;
            }
            Lit(chunks, emit);
        }

        void EmitLitSpray(ParticleSystem.EmitParams emit) => Lit(spray, emit);
        void EmitLitCloud(ParticleSystem.EmitParams emit) => Lit(powderCloud, emit);

        /// <summary>
        /// The spray and powder sprites are unlit: tinted here as the snowfall is, so at dusk and
        /// at night they dim and turn blue with everything else instead of glowing white.
        /// </summary>
        void Lit(ParticleSystem into, ParticleSystem.EmitParams emit)
        {
            Color c = emit.startColor;
            emit.startColor = new Color(c.r * lightTint.r, c.g * lightTint.g, c.b * lightTint.b, c.a);
            into.Emit(emit, 1);
        }

        void StampShape(Vector3 at, Vector3 along, float width, float length)
        {
            if (DeepHere(at))
            {
                // A ski or board turned on the spot in deep powder presses its whole shape down.
                float half = Mathf.Clamp(length * 0.16f, 0.5f, 0.9f);
                deform.Deform.Stamp(at - along * half, at + along * half, Mathf.Clamp(width * 0.08f, 0.08f, 0.2f), motor.SinkDepth);
                return;
            }
            var up = motor.GroundNormal;
            if (SnowSurface.Raycast(at + up, -up, out var hit, 2f))
                prints.Stamp(hit.point, along, hit.normal, width, length);
        }

        /// <summary>Stamps one short V-angled herringbone ski mark where the stepping ski planted.</summary>
        void StampSki(SkiShape ski)
        {
            if (!ski || !motor.Grounded || !motor.GroundCollider || motor.Carried || motor.Crashed) return;
            if (IndoorArea.At(ski.Contact)) return;
            var up = motor.GroundNormal;
            var sampleAt = TrackGeometry.HerringboneStampPoint(ski.Contact, ski.WorldForward, up);
            if (!SnowSurface.Raycast(sampleAt + up, -up, out var hit, 2f)) return;
            if (motor.SinkDepth > DeformMinSink && DeepHere(hit.point))
            {
                // Stepping up in deep powder: the planted ski presses its whole length into the snow.
                var along = ski.WorldForward * 0.8f;
                deform.Deform.Stamp(hit.point - along, hit.point + along, 0.07f + 0.15f * motor.SinkDepth, motor.SinkDepth);
            }
            else prints.Stamp(hit.point, ski.WorldForward, hit.normal,
                              TrackGeometry.HerringboneWidth, TrackGeometry.HerringboneLength);
            int kick = SnowSprayPhysics.FootstepKickCount(motor.Body.linearVelocity.magnitude, softSnow);
            if (kick > 0) Burst(hit.point, 0.9f, 0.16f, Mathf.Min(kick, 4), softSnow > 0.35f ? 1 : 0, softSnow > 0.35f && Random.value < 0.5f ? 1 : 0);
        }

        /// <summary>Stamps a hoof cup under the exact animated hoof as it lands in the gait cycle.</summary>
        void StampHoof(int leg, float speed)
        {
            if (motor.Kind != MoveKind.Horse || !motor.Grounded || motor.Carried || motor.Crashed) return;
            if (!horseVisual || horseVisual.hooves == null || leg < 0 || leg >= horseVisual.hooves.Length) return;
            var hoof = horseVisual.hooves[leg];
            if (!hoof || IndoorArea.At(hoof.position)) return;
            var up = motor.GroundNormal;
            if (!SnowSurface.Raycast(hoof.position + up, -up, out var hit, 2f)) return;
            prints.Stamp(hit.point, motor.visual.forward, hit.normal, 1.05f, 0.55f);
            if (speed > 3.5f)
                Burst(hit.point, Mathf.Clamp(speed * 0.28f, 1.2f, 3.6f), 0.16f, 7, 2, 4);
        }

        /// <summary>
        /// Turning on the spot, or shuffling, presses the skis into new places. Real stepped imprints
        /// overlap into one trampled fan, so each step fills the whole sweep from where the ski lay
        /// before to where it lies now (a few in-between stamps, never more than PivotFanStep apart),
        /// over a shallow trampled patch under the rider. Thin separate ticks read as a sunburst.
        /// </summary>
        const float PivotFanStep = 6f;          // degrees between in-between stamps (tips move ~0.12 m, print is ~0.28 m wide)
        const int PivotFanMax = 8;
        void Pivot()
        {
            if (!motor.IsSliding || !motor.Grounded || motor.Carried || motor.Grinding || motor.Crashed
                || motor.Herringbone || motor.Body.linearVelocity.magnitude > 1.2f)
            {
                pivotFrom = motor.Heading;
                pivotAt = transform.position;
                pivotSkisKnown = false;
                trampleOn = false;
                return;
            }
            bool turned = Mathf.Abs(Mathf.DeltaAngle(pivotFrom, motor.Heading)) > 9f;
            bool shuffled = (transform.position - pivotAt).sqrMagnitude > 0.12f;
            var up = motor.GroundNormal;
            var forward = motor.ForwardOn(up);
            var right = Vector3.Cross(up, forward);
            if (!pivotSkisKnown)
            {
                // The pose the skis start from: the first step sweeps from here.
                pivotSkisKnown = true;
                RememberPivotSkis(forward, right);
            }
            if (!turned && !shuffled) return;
            pivotFrom = motor.Heading;
            pivotAt = transform.position;

            if (motor.IsSkiing || motor.Kind == MoveKind.Snowboard)
            {
                // The trampled patch, about a ski length across, laid once per spot (again after shuffling off it).
                if (!trampleOn || (transform.position - trampleAt).sqrMagnitude > 0.8f * 0.8f)
                {
                    trampleOn = true;
                    trampleAt = transform.position;
                    if (!DeepHere(trampleAt) && SnowSurface.Raycast(trampleAt + up, -up, out var floor, 2f))
                        prints.Stamp(floor.point, forward, floor.normal, 8.5f, 4.6f);
                }
            }
            if (motor.IsSkiing)
            {
                if (skiL && skiL.Lift < SkiLiftThreshold) PivotSweep(pivotSkiAtL, pivotSkiFwdL, skiL.Contact, skiL.WorldForward, 1.25f, 5.6f);
                if (skiR && skiR.Lift < SkiLiftThreshold) PivotSweep(pivotSkiAtR, pivotSkiFwdR, skiR.Contact, skiR.WorldForward, 1.25f, 5.6f);
            }
            else if (motor.Kind == MoveKind.Snowboard)
            {
                if (board) PivotSweep(pivotSkiAtL, pivotSkiFwdL, board.Contact, board.WorldForward, 2.2f, 4.8f);
            }
            else
            {
                foreach (float side in SledRunners)
                    StampShape(transform.position + right * side, forward, 0.38f, 3.6f);
            }
            RememberPivotSkis(forward, right);
            if (turned)
                Burst(transform.position + forward * (Random.value < 0.5f ? 0.8f : -0.7f), 1.3f, 0.22f, 8, 2, 3);
        }

        void RememberPivotSkis(Vector3 forward, Vector3 right)
        {
            if (motor.IsSkiing && skiL && skiR)
            {
                pivotSkiAtL = skiL.Contact; pivotSkiFwdL = skiL.WorldForward;
                pivotSkiAtR = skiR.Contact; pivotSkiFwdR = skiR.WorldForward;
            }
            else if (motor.Kind == MoveKind.Snowboard && board)
            {
                pivotSkiAtL = board.Contact; pivotSkiFwdL = board.WorldForward;
            }
            else
            {
                pivotSkiAtL = pivotSkiAtR = transform.position;
                pivotSkiFwdL = pivotSkiFwdR = forward;
            }
        }

        /// <summary>Stamps a ski's shape at its new pose and at in-between poses back to the old one, so the imprints join.</summary>
        void PivotSweep(Vector3 fromAt, Vector3 fromFwd, Vector3 toAt, Vector3 toFwd, float width, float length)
        {
            // A ski turned end for end lies along the same line: sweep the short way round.
            if (Vector3.Dot(fromFwd, toFwd) < 0f) fromFwd = -fromFwd;
            float angle = Vector3.Angle(fromFwd, toFwd);
            bool far = (toAt - fromAt).sqrMagnitude > 1.5f * 1.5f;      // not a step: just the new pose
            int steps = far ? 1 : Mathf.Clamp(Mathf.CeilToInt(angle / PivotFanStep), 1, PivotFanMax);
            // A ski that slid or stepped sideways too: stamp along the path, never more than 0.15 m apart, so it is one smear not dashes.
            if (!far) steps = Mathf.Max(steps, Mathf.Min(12, Mathf.CeilToInt((toAt - fromAt).magnitude / 0.15f)));
            for (int k = 1; k <= steps; k++)
            {
                float t = (float)k / steps;
                var along = steps == 1 ? toFwd : Vector3.Slerp(fromFwd, toFwd, t);
                StampShape(Vector3.Lerp(fromAt, toAt, t), along, width, length);
            }
        }

        /// <summary>A body sliding after a fall scrapes a broad trough and scatters snow.</summary>
        void Scrape()
        {
            if (!motor.Crashed) { slideTrack.Break(); return; }
            if (!motor.Grounded || motor.Body.linearVelocity.magnitude < 0.5f) return;
            float gone = (transform.position - scrapeAt).sqrMagnitude;
            if (gone < 0.03f) return;
            if (gone > 4f) slideTrack.Break();       // thrown through the air: a new mark where the body lands
            scrapeAt = transform.position;
            var up = motor.GroundNormal;
            if (!SnowSurface.Raycast(transform.position + up, -up, out var hit, 2f)) return;
            // One unbroken scrape, wider and narrower as the body rolls over. Deep snow keeps the body's own hollow instead.
            if (!DeepHere(hit.point))
                slideTrack.Add(hit.point, hit.normal, Mathf.Lerp(0.2f, 0.42f, Mathf.PerlinNoise(Time.time * 2.6f, 7f)), softSnow);
            else slideTrack.Break();
            if (Random.value > 0.45f) return;
            float speed = Mathf.Min(7f, motor.Body.linearVelocity.magnitude * 0.6f);
            Burst(hit.point, speed, 0.45f, 10, 4, 4);
        }

        /// <summary>Stamps small round pole-tip punches whenever a ski or climbing pole plants in the snow.</summary>
        void StampPoles()
        {
            if (!animator || !motor.Grounded || motor.Carried || motor.Crashed || motor.Grinding
                || (!motor.IsSkiing && !motor.Climbing))
            {
                poleDownL = poleDownR = false;
                return;
            }
            var up = motor.GroundNormal;
            var forward = motor.visual.forward;
            StampPole(animator.poleL, up, forward, ref poleDownL, ref lastPoleL);
            StampPole(animator.poleR, up, forward, ref poleDownR, ref lastPoleR);
        }

        void StampPole(Transform pole, Vector3 up, Vector3 forward, ref bool wasDown, ref Vector3 lastAt)
        {
            if (!pole || !pole.gameObject.activeInHierarchy)
            {
                wasDown = false;
                return;
            }
            var tip = pole.TransformPoint(Vector3.up);
            if (!SnowSurface.Raycast(tip + up * 0.6f, -up, out var hit, 1.2f))
            {
                wasDown = false;
                return;
            }
            float clearance = Vector3.Dot(tip - hit.point, up);
            bool planted = clearance <= 0.09f && clearance >= -0.2f;   // a planted tip sits up to BasketRise under the surface
            // One punch per plant. A tip that only drags along must not leave a dotted line, so it
            // has to be lifted clearly off the snow before it can punch again.
            if (planted && !wasDown)
            {
                if ((hit.point - lastAt).sqrMagnitude >= 0.09f && !IndoorArea.At(hit.point))
                {
                    if (DeepHere(hit.point)) deform.Deform.Stamp(hit.point, hit.point, 0.06f, 0.22f, 0.35f);
                    else prints.Stamp(hit.point, forward, hit.normal, TrackGeometry.PoleMarkWidth, TrackGeometry.PoleMarkLength);
                }
                lastAt = hit.point;
                wasDown = true;
            }
            else if (clearance > 0.18f) wasDown = false;
        }

        /// <summary>Leaves a depressed boot print and kicks a small tuft of snow on every step.</summary>
        void StampFoot(Transform boot)
        {
            if (IndoorArea.At(boot.position)) return;          // no prints or snow kick on a carpet
            var snow = motor.GroundCollider;
            if (!snow || !motor.Grounded) return;
            var up = motor.GroundNormal;
            if (!SnowSurface.Raycast(boot.position + up, -up, out var hit, 2f)) return;
            // In deep powder the boots plough a continuous trench (DeformWalk); prints only on packed snow.
            if (!(motor.SinkDepth > DeformMinSink && DeepHere(hit.point))) prints.Stamp(hit.point, boot.forward, hit.normal);

            var vel = motor.Body.linearVelocity;
            float walkSpeed = new Vector2(vel.x, vel.z).magnitude;
            int kick = SnowSprayPhysics.FootstepKickCount(walkSpeed, softSnow);
            if (kick <= 0) return;

            var back = Vector3.ProjectOnPlane(-boot.forward, hit.normal);
            if (back.sqrMagnitude < 1e-4f) back = Vector3.forward;
            else back.Normalize();
            var side = Vector3.Cross(hit.normal, back);

            for (int i = 0; i < kick; i++)
            {
                float kickForce = Mathf.Lerp(0.45f, 1.55f, Mathf.InverseLerp(0.4f, 5.5f, walkSpeed));
                var emit = new ParticleSystem.EmitParams
                {
                    position = hit.point + hit.normal * 0.03f + side * Random.Range(-0.07f, 0.07f) - back * Random.Range(-0.04f, 0.08f),
                    velocity = back * Random.Range(0.35f, kickForce)
                               + hit.normal * Random.Range(0.35f, 0.65f + 0.45f * kickForce)
                               + side * Random.Range(-0.45f, 0.45f) + vel * 0.25f,
                    startSize = Random.Range(0.03f, 0.075f + 0.03f * softSnow),
                    startLifetime = Random.Range(0.22f, 0.48f),
                    rotation = Random.Range(0f, 360f),
                    startColor = new Color(1f, 1f, 1f, Random.Range(0.36f, 0.68f))
                };
                Lit(spray, emit);
            }

            if (softSnow > 0.25f && walkSpeed > 1.2f)
            {
                var puff = new ParticleSystem.EmitParams
                {
                    position = hit.point + hit.normal * 0.06f,
                    velocity = back * 0.35f + hit.normal * Random.Range(0.2f, 0.45f) + vel * 0.2f,
                    startSize = Random.Range(0.14f, 0.28f),
                    startLifetime = Random.Range(0.45f, 0.85f),
                    rotation = Random.Range(0f, 360f),
                    startColor = new Color(1f, 1f, 1f, Random.Range(0.12f, 0.24f))
                };
                Lit(powderCloud, puff);
            }
        }

        void OnDestroy()
        {
            if (animator)
            {
                animator.FootPlanted -= StampFoot;
                animator.SkiPlanted -= StampSki;
            }
            if (horseVisual) horseVisual.HoofLanded -= StampHoof;
            if (motor)
            {
                motor.Landed -= Land;
                motor.BodyHit -= Hit;
            }
            if (thud) Destroy(thud);
            if (grainMaterial) Destroy(grainMaterial);
            if (puffMaterial) Destroy(puffMaterial);
            prints?.Destroy();
            trackL?.Destroy();
            slideTrack?.Destroy();
            trackR?.Destroy();
            frontTrackL?.Destroy();
            frontTrackR?.Destroy();
            tipWash?.Destroy();
            sluffClumps?.Destroy();
            cloudTrail?.Destroy();
            if (whiteout) Destroy(whiteout.gameObject);
        }

        void LateUpdate()
        {
            UpdateWindAndSurface();
            if (deform)
            {
                deform.Hardness = motor.SnowHardness;
                deform.Follow(transform.position);
            }
            strokesTouched = 0;
            lastFaceShotIntensity = 0f;
            LeaveMarks();
            DeformBody();
            for (int k = 0; k < StrokeCount; k++)
                if ((strokesTouched & (1 << k)) == 0) strokeOn[k] = false;

            float dt = Time.deltaTime;
            tipWash?.Step(motor, skiL, skiR, board, deepPowder, dt, emitLitSpray, emitLitCloud, emitSolidChunk);
            sluffClumps?.Step(dt, emitLitCloud);
            if (whiteout)
            {
                if (!mainCam) mainCam = Camera.main;
                float camCloud = (cloudTrail != null && mainCam) ? cloudTrail.SampleCameraDensity(mainCam.transform.position) : 0f;
                bool menuBusy = GameMenu.IsOpen || GameMenu.ClosedFrame == Time.frameCount
                                || MapView.IsOpen || PrototypeHud.HelpOpen || InteractionSystem.MenuOpen;
                bool suppressed = menuBusy || motor.Carried || IndoorArea.At(transform.position);
                whiteout.Apply(lastFaceShotIntensity, camCloud, FollowCamera.InFirstPerson,
                               cachedSunLit, cachedNight, cachedDuskMix, suppressed, dt);
            }

            prints.Flush();     // after the animator's footfalls and landings too
            slideTrack?.Flush(); trackL?.Flush(); trackR?.Flush(); frontTrackL?.Flush(); frontTrackR?.Flush();
        }

        void UpdateWindAndSurface()
        {
            var wind = motor.Wind;
            var hour = Shader.GetGlobalVector(SunMixId);
            cachedDuskMix = Mathf.Clamp01(hour.x * 0.45f + hour.z * 0.75f);
            cachedNight = Mathf.Clamp01(Shader.GetGlobalFloat(NightId));
            var dayTint = Color.Lerp(Color.white, DawnDuskTint, cachedDuskMix);
            lightTint = Color.Lerp(dayTint, NightTint, cachedNight);
            var sunLight = RenderSettings.sun;
            if (sunLight)
            {
                float ndl = Vector3.Dot(motor.GroundNormal, -sunLight.transform.forward);
                cachedSunLit = Mathf.Clamp01(Mathf.InverseLerp(-0.10f, 0.45f, ndl) * (1f - motor.FlatLight * 0.55f));
            }
            else
            {
                cachedSunLit = 0.75f;
            }
            // Light clouds drift strongly in wind; crisp spray drifts moderately; dense chunks barely.
            sprayForce.x = wind.x * 0.28f; sprayForce.y = wind.y * 0.28f; sprayForce.z = wind.z * 0.28f;
            cloudForce.x = wind.x * 0.52f; cloudForce.y = wind.y * 0.52f; cloudForce.z = wind.z * 0.52f;
            chunkForce.x = wind.x * 0.08f; chunkForce.y = wind.y * 0.08f; chunkForce.z = wind.z * 0.08f;
            cloudTrail?.UpdateWind(wind);

            surfaceDue -= Time.deltaTime;
            if (surfaceDue <= 0f)
            {
                surfaceDue = 0.12f;
                SampleSurfaceNow();
            }
        }

        void SampleSurfaceNow()
        {
            var pos = transform.position;
            MountainShape.PisteAt(pos.x, pos.z, out float onPiste);
            offPiste = 1f - Mathf.Clamp01(onPiste);
            deepPowder = MountainShape.Powder(pos.x, pos.z);
            freshSnow = Mathf.InverseLerp(1.05f, 1.35f, motor.SnowFrictionScale);
            softSnow = Mathf.Clamp01(offPiste * 0.55f + deepPowder * 0.85f + freshSnow * 0.35f);
        }

        void LeaveMarks()
        {
            if ((transform.position - lastPosition).sqrMagnitude > 100f)    // respawned
            {
                trackL.Clear();
                slideTrack.Clear();
                trackR.Clear();
                frontTrackL.Clear();
                frontTrackR.Clear();
                spray.Clear();
                powderCloud.Clear();
                chunks.Clear();
                prints.Clear();
                if (deform) deform.ClearAll();
                tipWash?.Clear();
                sluffClumps?.Clear();
                cloudTrail?.Clear();
                whiteout?.Clear();
                for (int k = 0; k < StrokeCount; k++) strokeOn[k] = false;
                poleDownL = poleDownR = false;
                bootBreakPending = faceShotPending = 0f;
            }
            lastPosition = transform.position;
            Pivot();
            Scrape();
            StampPoles();

            float speed = motor.Body.linearVelocity.magnitude;
            if (motor.Kind != lastKind)
            {
                // Mode swaps can happen below 3 m/s; break tracks so old marks do not bridge to the new ride.
                lastKind = motor.Kind;
                trackL.Break();
                trackR.Break();
                frontTrackL.Break();
                frontTrackR.Break();
            }
            bool onSnow = !motor.Carried || LiftLayout.OnSnowAllTheWay(motor.CarriedBy);
            if (motor.Grounded && onSnow && !motor.Crashed && !motor.Grinding && motor.SinkDepth > 0.06f && speed > 0.45f
                && (motor.IsSliding || motor.Kind == MoveKind.Walk) && !IndoorArea.At(transform.position))
            {
                EmitBootBreak(speed);
            }
            DeformStanding(speed, onSnow);
            bool leaving = motor.Kind != MoveKind.Walk && motor.Grounded && onSnow && !motor.Crashed && !motor.Grinding && speed >= 0.4f;
            if (!leaving)
            {
                // A bump, a hop or a flicker of ground contact must not cut the line into pieces
                // (each new piece starts narrow): only a real time off the snow ends it.
                // Off the snow for real (a jump), the line ends at once: carried on, its next
                // piece would be drawn straight across the gap to the landing.
                gapTime += Time.deltaTime;
                if (gapTime > (motor.Grounded || motor.Crashed ? BreakAfter : 0.08f))
                {
                    trackL.Break();
                    trackR.Break();
                    frontTrackL.Break();
                    frontTrackR.Break();
                }
                return;
            }
            gapTime = 0f;

            float braking = motor.IsSliding ? motor.BrakeAmount : motor.Braking ? 1f : 0f;
            float skid = Mathf.Max(Mathf.InverseLerp(0.6f, 5f, motor.SlipSpeed),
                                   braking * Mathf.InverseLerp(0.5f, 6f, speed));
            if (motor.IsSliding && braking > 0.18f) BrakeFan(speed, braking);
            var up = motor.GroundNormal;
            bool frontWheels = false;
            switch (motor.Kind)
            {
                case MoveKind.Ski:
                    if (motor.Herringbone)
                    {
                        // Herringbone steps uphill on splayed skis: discrete V-marks come from SkiPlanted,
                        // not continuous parallel sliding ribbons.
                        trackL.Break();
                        trackR.Break();
                    }
                    else
                    {
                        float halfW = Mathf.Lerp(0.048f, 0.20f, skid);
                        float sink = motor.SinkDepth;
                        Vector3 anchorL = sink > 0.005f ? OnSnow(skiL.Contact) : skiL.Contact;
                        Vector3 anchorR = sink > 0.005f ? OnSnow(skiR.Contact) : skiR.Contact;
                        if (sink > DeformMinSink && DeepHere(transform.position))
                        {
                            // Each ski ploughs its own slot; once they sink, the two run together into
                            // one trench, as they do in real deep snow.
                            float skiHalf = halfW * 0.6f + 0.035f + 0.2f * sink;
                            // The trench is kept near the rider only. The line laid along with it is not drawn
                            // where the trench is, and carries the track on beyond it.
                            RideLine(trackL, skiL, anchorL, up, FarTrackHalf(skiHalf), speed, ref rideLiftL, ref rideKnownL, ref rideLastL);
                            RideLine(trackR, skiR, anchorR, up, FarTrackHalf(skiHalf), speed, ref rideLiftR, ref rideKnownR, ref rideLastR);
                            if (skiL.Lift < SkiLiftThreshold) PressSki(StrokeSkiL, skiL, skiHalf, sink);
                            if (skiR.Lift < SkiLiftThreshold) PressSki(StrokeSkiR, skiR, skiHalf, sink);
                            if (sink > TrenchMergeSink)
                            {
                                var mid = (skiL.Contact + skiR.Contact) * 0.5f;
                                float apart = new Vector2(skiL.Contact.x - skiR.Contact.x, skiL.Contact.z - skiR.Contact.z).magnitude;
                                Sweep(StrokeMid, mid, apart * 0.5f + skiHalf * 0.7f, sink * 0.94f);
                            }
                        }
                        else
                        {
                            RideLine(trackL, skiL, anchorL, up, halfW, speed, ref rideLiftL, ref rideKnownL, ref rideLastL);
                            RideLine(trackR, skiR, anchorR, up, halfW, speed, ref rideLiftR, ref rideKnownR, ref rideLastR);
                        }
                        Vector3 tailA = sink > 0.005f ? OnSnow(skiL.Tail) : skiL.Tail;
                        Vector3 tailB = sink > 0.005f ? OnSnow(skiR.Tail) : skiR.Tail;
                        EmitEdgeSpray(speed, braking, tailA, anchorL, tailB, anchorR);
                    }
                    break;
                case MoveKind.Snowboard:        // one board, one groove (a wide trench in powder)
                    {
                        float sink = motor.SinkDepth;
                        float boardW = Mathf.Lerp(0.08f, 0.36f, skid);
                        Vector3 boardAt = sink > 0.005f ? OnSnow(board.Contact) : board.Contact;
                        Vector3 boardTail = sink > 0.005f ? OnSnow(board.Tail) : board.Tail;
                        if (sink > DeformMinSink && DeepHere(transform.position))
                        {
                            float half = 0.13f + 0.18f * sink + 0.12f * skid;
                            trackL.Add(boardAt, up, FarTrackHalf(half), softSnow);
                            Sweep(StrokeMid, board.Contact, half, sink);
                            // The whole deck, tail to nose, lies in the slot.
                            deform.Deform.Stamp(board.Tail, board.Contact * 2f - board.Tail, 0.12f, sink);
                        }
                        else trackL.Add(boardAt, up, boardW, softSnow);
                        trackR.Break();      // (a board has no second line)
                        EmitEdgeSpray(speed, braking, boardTail, boardAt, boardTail, boardAt);
                    }
                    break;
                case MoveKind.Sled:             // two thin runner grooves (+ braking heel trenches)
                    {
                        var side_ = Vector3.Cross(up, motor.visual.forward) * 0.26f;
                        float sledRut = TrackGeometry.RutSink(MoveKind.Sled, deepPowder);
                        if (sledRut > DeformMinSink && DeepHere(transform.position))
                        {
                            trackL.Break();
                            trackR.Break();
                            // Runners and the hull between them: one shallow bobsleigh trough.
                            Sweep(StrokeMid, transform.position, 0.36f, sledRut);
                            Sweep(StrokeSkiL, transform.position - side_, 0.06f, sledRut * 1.25f);
                            Sweep(StrokeSkiR, transform.position + side_, 0.06f, sledRut * 1.25f);
                            if (braking > 0.18f && animator && animator.bootL && animator.bootR)
                            {
                                Sweep(StrokeBootL, animator.bootL.position, 0.1f, sledRut * 1.6f);
                                Sweep(StrokeBootR, animator.bootR.position, 0.1f, sledRut * 1.6f);
                            }
                        }
                        else
                        {
                            trackL.Add(OnSnow(transform.position - side_), up, 0.04f, softSnow);
                            trackR.Add(OnSnow(transform.position + side_), up, 0.04f, softSnow);
                            if (braking > 0.18f && animator && animator.bootL && animator.bootR)
                            {
                                frontTrackL.Add(OnSnow(animator.bootL.position), up, TrackGeometry.SledHeelHalfWidth, softSnow);
                                frontTrackR.Add(OnSnow(animator.bootR.position), up, TrackGeometry.SledHeelHalfWidth, softSnow);
                                frontWheels = true;
                            }
                        }
                        EmitEdgeSpray(speed, braking, transform.position - side_, transform.position, transform.position + side_, transform.position);
                    }
                    break;
                case MoveKind.Horse:            // depressed hoof cups (driven by HorseVisual.HoofLanded)
                    trackL.Break();
                    trackR.Break();
                    // In deep powder a horse wades: legs and chest leave one broad trench.
                    if (DeepHere(transform.position)) Sweep(StrokeBody, transform.position, 0.4f, 0.45f);
                    else if (!horseVisual) Hooves(speed);
                    break;
                default:                        // ATV/car: four tyre ruts; snowmobile: wide centre belt + two front skis
                    var wheels = motor.Kind == MoveKind.Car ? car : motor.Kind == MoveKind.Snowmobile ? snowmobile : atv;
                    if (!wheels || !wheels.rearLeft || !wheels.rearRight) break;
                    Vector3 left = OnSnow(wheels.RearContactLeft), right = OnSnow(wheels.RearContactRight);
                    bool sledding = motor.Kind == MoveKind.Snowmobile;
                    float driveBrake = sledding ? Mathf.Max(braking, Mathf.InverseLerp(2f, 14f, speed) * 0.5f) : braking;
                    bool fronts = wheels.frontPivots != null && wheels.frontPivots.Length >= 2 && wheels.frontPivots[0] && wheels.frontPivots[1];
                    bool deepRuts = DeepHere(transform.position);
                    if (sledding)
                    {
                        Vector3 beltAt = (wheels.RearContactLeft + wheels.RearContactRight) * 0.5f;
                        float beltRut = TrackGeometry.RutSink(MoveKind.Snowmobile, deepPowder);
                        float beltW = TrackGeometry.RutHalfWidth(TrackGeometry.SnowmobileBeltHalfWidth, beltRut);
                        if (deepRuts && beltRut > DeformMinSink)
                        {
                            trackL.Break();
                            Sweep(StrokeMid, beltAt, beltW, beltRut);
                            if (fronts)
                            {
                                float skiRutW = TrackGeometry.RutHalfWidth(TrackGeometry.SnowmobileSkiHalfWidth, beltRut * 0.7f);
                                Sweep(StrokeWheel, wheels.frontPivots[0].position, skiRutW, beltRut * 0.7f);
                                Sweep(StrokeWheel + 1, wheels.frontPivots[1].position, skiRutW, beltRut * 0.7f);
                            }
                        }
                        else
                        {
                            trackL.Add(OnSnow(beltAt), up, beltW, softSnow);
                            if (fronts)
                            {
                                frontTrackL.Add(OnSnow(wheels.frontPivots[0].position), up, TrackGeometry.SnowmobileSkiHalfWidth, softSnow);
                                frontTrackR.Add(OnSnow(wheels.frontPivots[1].position), up, TrackGeometry.SnowmobileSkiHalfWidth, softSnow);
                                frontWheels = true;
                            }
                        }
                        trackR.Break();
                    }
                    else
                    {
                        float tyre = motor.Kind == MoveKind.Car ? 0.17f : 0.13f;
                        float rut = TrackGeometry.RutSink(motor.Kind, deepPowder);
                        float rutW = TrackGeometry.RutHalfWidth(tyre, rut);
                        var wheelDown = wheels.transform.up * wheels.wheelRadius;
                        float frontW = TrackGeometry.RutHalfWidth(tyre * TrackGeometry.FrontWheelWidthScale, rut);
                        if (deepRuts && rut > DeformMinSink)
                        {
                            trackL.Break();
                            trackR.Break();
                            Sweep(StrokeWheel, wheels.RearContactLeft, rutW, rut);
                            Sweep(StrokeWheel + 1, wheels.RearContactRight, rutW, rut);
                            if (fronts)
                            {
                                Sweep(StrokeWheel + 2, wheels.frontPivots[0].position - wheelDown, frontW, rut);
                                Sweep(StrokeWheel + 3, wheels.frontPivots[1].position - wheelDown, frontW, rut);
                            }
                        }
                        else
                        {
                            trackL.Add(left, up, tyre, softSnow);
                            trackR.Add(right, up, tyre, softSnow);
                            if (fronts)
                            {
                                float frontTyre = tyre * TrackGeometry.FrontWheelWidthScale;
                                frontTrackL.Add(OnSnow(wheels.frontPivots[0].position - wheelDown), up, frontTyre, softSnow);
                                frontTrackR.Add(OnSnow(wheels.frontPivots[1].position - wheelDown), up, frontTyre, softSnow);
                                frontWheels = true;
                            }
                        }
                    }
                    EmitEdgeSpray(speed, driveBrake, left, left, right, right);
                    break;
            }
            if (!frontWheels)
            {
                frontTrackL.Break();
                frontTrackR.Break();
            }
        }

        /// <summary>Half width of the flat line that goes on where a trench of this half width is no longer kept (inside its walls).</summary>
        static float FarTrackHalf(float trenchHalf) => trenchHalf * 0.8f / TrackGeometry.TrackVisualScale;

        /// <summary>Whether the snow here is deep enough to deform (not a groomed run, not indoors).</summary>
        bool DeepHere(Vector3 at)
        {
            var field = deform ? deform.Deform : null;
            return field != null && field.Contains(at.x, at.z) && field.PackAt(at.x, at.z) > 0.04f && !IndoorArea.At(at);
        }

        /// <summary>Continues one stroke: a capsule from where it was last frame to <paramref name="at"/>.</summary>
        /// <summary>
        /// Adds one ski's point to its ribbon. The ribbon joins consecutive points with shared rows, so the line is
        /// continuous at any speed or frame rate; what used to cut it into dashes was breaking at the slightest lift.
        /// A ski that is only slightly raised skips the point but keeps the line; past RideGrace of real lift it ends.
        /// A contact that moved much further than the rider travelled is a leg/ski swing (turning on the spot,
        /// stepping), not a track: that would draw dark straight lines radiating from the rider, so it restarts the line.
        /// </summary>
        void RideLine(SkiTrack track, SkiShape ski, Vector3 anchor, Vector3 up, float halfW, float speed,
                      ref float liftTime, ref bool known, ref Vector3 last)
        {
            float dt = Mathf.Max(Time.deltaTime, 1e-3f);
            if (ski.Lift >= RideLift)
            {
                liftTime += dt;
                if (liftTime > RideGrace) { track.Break(); known = false; }
                return;
            }
            liftTime = 0f;
            if (speed < RideMinSpeed) { track.Break(); known = false; return; }
            if (known && (anchor - last).magnitude > speed * dt * 1.6f + 0.25f) track.Break();
            last = anchor;
            known = true;
            track.Add(anchor, up, halfW, softSnow);
        }

        void Sweep(int stroke, Vector3 at, float halfWidth, float depth, float rimScale = 1f)
        {
            var field = deform ? deform.Deform : null;
            if (field == null) return;
            var from = strokeOn[stroke] && (at - strokeAt[stroke]).sqrMagnitude < 9f ? strokeAt[stroke] : at;
            field.Stamp(from, at, halfWidth, depth, rimScale);
            strokeAt[stroke] = at;
            strokeOn[stroke] = true;
            strokesTouched |= 1 << stroke;
        }

        /// <summary>A ski in deep snow: its swept path, plus its back half lying in the slot (the front is still buried ahead).</summary>
        void PressSki(int stroke, SkiShape ski, float halfWidth, float depth)
        {
            Sweep(stroke, ski.Contact, halfWidth, depth);
            deform.Deform.Stamp(ski.Tail, ski.Contact, halfWidth * 0.85f, depth);
        }

        /// <summary>
        /// Standing, shuffling or walking in deep powder: the legs plough one continuous trench (each
        /// boot a slot, the shins between them), and standing still the snow lies pressed round them.
        /// </summary>
        void DeformStanding(float speed, bool onSnow)
        {
            if (!deform) return;
            float sink = motor.SinkDepth;
            bool afoot = motor.Kind == MoveKind.Walk || ((motor.IsSkiing || motor.Kind == MoveKind.Snowboard) && speed < 0.4f);
            if (!afoot || !onSnow || !motor.Grounded || motor.Crashed || motor.Grinding || motor.Carried
                || sink <= DeformMinSink || !DeepHere(transform.position)) return;
            if (motor.Kind == MoveKind.Walk)
            {
                if (animator && animator.bootL && animator.bootR)
                {
                    float boot = 0.1f + 0.12f * sink;
                    Sweep(StrokeBootL, animator.bootL.position, boot, sink);
                    Sweep(StrokeBootR, animator.bootR.position, boot, sink);
                }
                // Knee deep and more, the shins drag the snow between the boot slots away too.
                if (sink > 0.12f) Sweep(StrokeBody, transform.position, 0.16f + 0.2f * sink, sink * 0.8f);
            }
            else if (motor.IsSkiing)
            {
                float skiHalf = 0.06f + 0.2f * sink;
                if (skiL) PressSki(StrokeSkiL, skiL, skiHalf, sink);
                if (skiR) PressSki(StrokeSkiR, skiR, skiHalf, sink);
                Sweep(StrokeBody, transform.position, 0.22f + 0.15f * sink, sink * 0.9f);
            }
            else if (board)
            {
                deform.Deform.Stamp(board.Tail, board.Contact * 2f - board.Tail, 0.14f + 0.1f * sink, sink);
                Sweep(StrokeBody, transform.position, 0.22f + 0.15f * sink, sink * 0.9f);
            }
        }

        /// <summary>A fallen body in deep powder leaves its own shape: torso, legs and the slide it made.</summary>
        void DeformBody()
        {
            if (!deform || !motor.Crashed || !animator || !animator.pelvis) return;
            var hips = animator.pelvis.position;
            if (!DeepHere(hips)) return;
            float surface = MountainShape.Height(hips.x, hips.z);
            if (hips.y > surface + 0.55f) return;      // still tumbling through the air
            float speed = motor.Body.linearVelocity.magnitude;
            float depth = SkiPhysics.CrashBuryDepth(deepPowder, speed) + 0.08f;
            var field = deform.Deform;
            if (animator.head) field.Stamp(hips, animator.head.position, 0.24f, depth);
            if (animator.bootL) field.Stamp(hips, animator.bootL.position, 0.12f, depth * 0.85f);
            if (animator.bootR) field.Stamp(hips, animator.bootR.position, 0.12f, depth * 0.85f);
            Sweep(StrokeBody, hips, 0.26f, depth);
        }

        /// <summary>The sweeping snow curtain a hockey stop shoves ahead of the biting edges.</summary>
        void BrakeFan(float speed, float amount)
        {
            float rate = SnowSprayPhysics.BrakeFanRate(speed, amount, softSnow);
            int count = SnowSprayPhysics.ConsumePending(ref fanPending, rate, Time.deltaTime, MaxBrakePerFrame);
            if (count <= 0) return;

            var up = motor.GroundNormal;
            var travel = Vector3.ProjectOnPlane(motor.Body.linearVelocity, up);
            if (travel.sqrMagnitude < 1e-4f) return;
            travel.Normalize();
            var across = Vector3.Cross(up, travel);
            Vector3 contactA, contactB;
            if (motor.IsSkiing)
            {
                contactA = motor.SinkDepth > 0.005f ? OnSnow(skiL.Contact) : skiL.Contact;
                contactB = motor.SinkDepth > 0.005f ? OnSnow(skiR.Contact) : skiR.Contact;
            }
            else if (motor.Kind == MoveKind.Snowboard)
            {
                contactA = contactB = motor.SinkDepth > 0.005f ? OnSnow(board.Contact) : board.Contact;
            }
            else
            {
                var runner = Vector3.Cross(up, motor.visual.forward) * 0.26f;
                contactA = OnSnow(transform.position - runner);
                contactB = OnSnow(transform.position + runner);
            }

            for (int i = 0; i < count; i++)
            {
                var origin = Random.value < 0.5f ? contactA : contactB;
                var from = origin + across * Random.Range(-0.72f, 0.72f) + travel * Random.Range(0.05f, 0.35f) + up * 0.04f;
                var emit = new ParticleSystem.EmitParams
                {
                    position = from,
                    velocity = travel * (speed * Random.Range(0.65f, 1.1f))
                               + across * Random.Range(-2.0f, 2.0f)
                               + up * Random.Range(0.75f, 3.6f + 1.0f * softSnow),
                    startSize = Random.Range(0.045f, 0.15f + 0.06f * softSnow),
                    startLifetime = Random.Range(0.28f, 0.68f + 0.25f * softSnow),
                    rotation = Random.Range(0f, 360f),
                    startColor = new Color(1f, 1f, 1f, Random.Range(0.32f, 0.74f))
                };
                Lit(spray, emit);

                // Every 3rd fan particle spawns a soft lingering cloud puff so the stop hangs in the air.
                if (i % 3 == 0)
                {
                    var cloud = new ParticleSystem.EmitParams
                    {
                        position = from + up * 0.08f,
                        velocity = travel * (speed * Random.Range(0.35f, 0.65f))
                                   + across * Random.Range(-1.4f, 1.4f)
                                   + up * Random.Range(0.55f, 1.85f),
                        startSize = Random.Range(0.26f, 0.58f + 0.22f * softSnow),
                        startLifetime = Random.Range(0.65f, 1.35f + 0.35f * softSnow),
                        rotation = Random.Range(0f, 360f),
                        startColor = new Color(1f, 1f, 1f, Random.Range(0.14f, 0.28f))
                    };
                    Lit(powderCloud, cloud);
                }
                else if (i % 4 == 1)
                {
                    var bit = new ParticleSystem.EmitParams
                    {
                        position = from,
                        velocity = travel * (speed * Random.Range(0.75f, 1.15f))
                                   + across * Random.Range(-1.8f, 1.8f)
                                   + up * Random.Range(1.2f, 3.8f),
                        startSize = Random.Range(0.025f, 0.058f),
                        startLifetime = Random.Range(0.25f, 0.55f),
                        rotation = Random.Range(0f, 360f),
                        startColor = new Color(0.95f, 0.97f, 1f, Random.Range(0.65f, 0.92f))
                    };
                    EmitChunk(bit);
                }
            }
        }

        void Hooves(float speed)
        {
            hoofDistance += speed * Time.deltaTime;
            if (hoofDistance < 0.55f) return;
            hoofDistance = 0f;
            var up = motor.GroundNormal;
            var forward = motor.visual.forward;
            var side = Vector3.Cross(up, forward) * (Random.value < 0.5f ? -0.2f : 0.2f);
            var at = transform.position + side + forward * Random.Range(-0.7f, 0.7f);
            if (!SnowSurface.Raycast(at + up, -up, out var hit, 2f)) return;
            prints.Stamp(hit.point, forward, hit.normal, 1.05f, 0.55f);
            if (speed > 3.5f)
                Burst(hit.point, Mathf.Clamp(speed * 0.28f, 1.2f, 3.6f), 0.16f, 7, 2, 4);
        }

        Vector3 OnSnow(Vector3 point)
        {
            var up = motor.GroundNormal;
            return SnowSurface.Raycast(point + up, -up, out var hit, 3f) ? hit.point : point;
        }

        void EmitEdgeSpray(float speed, float braking, Vector3 tailA, Vector3 midA, Vector3 tailB, Vector3 midB)
        {
            float maxLean = Mathf.Max(1f, motor.ActiveSettings.maxLean);
            float lean = motor.IsSliding ? SkiPhysics.LeanAngle(speed, motor.YawRate, maxLean) : 0f;
            float leanNorm = lean / maxLean;
            float edge = motor.IsSliding ? motor.Edge : 0f;
            float sink = motor.IsSliding ? motor.SinkDepth : 0f;

            var sample = SnowSprayPhysics.Evaluate(speed, edge, leanNorm, motor.SlipSpeed, braking,
                                                   offPiste, deepPowder, freshSnow, sink);

            float dt = Time.deltaTime;
            int sCount = SnowSprayPhysics.ConsumePending(ref sprayPending, sample.SprayRate, dt, MaxSprayPerFrame);
            int cCount = SnowSprayPhysics.ConsumePending(ref cloudPending, sample.CloudRate, dt, MaxCloudPerFrame);
            int kCount = SnowSprayPhysics.ConsumePending(ref chunkPending, sample.ChunkRate * (solidChunks ? 1.8f : 1f), dt, MaxChunkPerFrame);

            var vel = motor.Body.linearVelocity;
            var up = motor.GroundNormal;
            // Carve spray throws toward the outside of the turn; the loaded outside ski throws more snow.
            float turnSign = Mathf.Abs(lean) > 1.5f ? Mathf.Sign(lean) : Mathf.Abs(edge) > 0.08f ? Mathf.Sign(edge) : 0f;
            var outward = turnSign != 0f ? motor.visual.right * -turnSign : motor.visual.right * (Random.value < 0.5f ? -1f : 1f);
            // Turning right (turnSign > 0) loads the left ski (A); turning left loads the right ski (B).
            float pickAChance = turnSign > 0f ? 0.72f : turnSign < 0f ? 0.28f : 0.5f;

            float powderPlume = Mathf.Clamp01(deepPowder * Mathf.InverseLerp(0.06f, 0.38f, sink));
            if (motor.IsSliding && sink > 0.06f && deepPowder > 0.18f)
            {
                var wakeSurface = OnSnow(transform.position);
                cloudTrail?.EmitWake(motor, wakeSurface, deepPowder, leanNorm, turnSign,
                                     cachedSunLit, cachedNight, cachedDuskMix, dt);
                sluffClumps?.EmitTurnClumps(motor, deepPowder, turnSign, dt);
            }
            if (motor.IsSliding && sink > 0.08f)
                EmitFaceShot(speed, edge, leanNorm, braking, sink, outward, up, dt);

            if (sCount == 0 && cCount == 0 && kCount == 0) return;

            for (int i = 0; i < sCount; i++)
            {
                bool useA = Random.value < pickAChance;
                var pos = Vector3.Lerp(useA ? tailA : tailB, useA ? midA : midB, Random.value * 0.7f) + up * 0.03f;
                var emit = new ParticleSystem.EmitParams
                {
                    position = pos,
                    velocity = vel * Random.Range(0.32f, 0.58f)
                               + up * Random.Range(0.45f, sample.UpwardSpeed)
                               + outward * Random.Range(0.35f, sample.OutwardSpeed)
                               + Random.insideUnitSphere * (0.75f + 0.55f * sample.SoftSnow),
                    startSize = Random.Range(0.055f, 0.14f + 0.14f * sample.SkidFactor + 0.14f * sample.SoftSnow),
                    startLifetime = Random.Range(0.28f, 0.68f + 0.30f * sample.SoftSnow + 0.25f * powderPlume),
                    rotation = Random.Range(0f, 360f),
                    startColor = new Color(1f, 1f, 1f, Random.Range(0.42f, 0.84f))
                };
                Lit(spray, emit);
            }

            float cloudCarryMax = Mathf.Lerp(0.42f, 0.18f, powderPlume);
            float cloudCarryMin = Mathf.Lerp(0.18f, 0.06f, powderPlume);
            for (int i = 0; i < cCount; i++)
            {
                bool useA = Random.value < pickAChance;
                var pos = Vector3.Lerp(useA ? tailA : tailB, useA ? midA : midB, Random.value * 0.55f) + up * (0.10f + 0.18f * powderPlume);
                var emit = new ParticleSystem.EmitParams
                {
                    position = pos,
                    velocity = vel * Random.Range(cloudCarryMin, cloudCarryMax)
                               + up * Random.Range(0.35f, 0.85f + 1.35f * sample.SoftSnow + 0.75f * sample.SkidFactor + 0.75f * powderPlume)
                               + outward * Random.Range(0.2f, sample.OutwardSpeed * 0.55f)
                               + Random.insideUnitSphere * (0.55f + 0.55f * sample.SoftSnow + 0.35f * powderPlume),
                    startSize = Random.Range(0.26f + 0.14f * powderPlume, 0.48f + 0.34f * sample.SoftSnow + 0.36f * powderPlume),
                    startLifetime = Random.Range(0.75f + 0.65f * powderPlume, 1.35f + 0.45f * sample.SoftSnow + 1.35f * powderPlume),
                    rotation = Random.Range(0f, 360f),
                    startColor = new Color(1f, 1f, 1f, Random.Range(0.14f + 0.04f * powderPlume, 0.24f + 0.14f * sample.SoftSnow))
                };
                Lit(powderCloud, emit);
            }

            for (int i = 0; i < kCount; i++)
            {
                bool useA = Random.value < pickAChance;
                var pos = Vector3.Lerp(useA ? tailA : tailB, useA ? midA : midB, Random.value * 0.8f) + up * 0.03f;
                var emit = new ParticleSystem.EmitParams
                {
                    position = pos,
                    velocity = vel * Random.Range(0.45f, 0.72f)
                               + up * Random.Range(0.95f, sample.UpwardSpeed * 1.15f + 0.6f)
                               + outward * Random.Range(0.55f, sample.OutwardSpeed * 1.15f)
                               + Random.insideUnitSphere * 0.6f,
                    startSize = Random.Range(0.025f, 0.062f),
                    startLifetime = Random.Range(0.26f, 0.58f),
                    rotation = Random.Range(0f, 360f),
                    startColor = new Color(0.95f, 0.97f, 1f, Random.Range(0.68f, 0.94f))
                };
                EmitChunk(emit);
            }
        }

        /// <summary>Snow surface breaking apart around submerged boots and shins in deep powder.</summary>
        void EmitBootBreak(float speed)
        {
            float rate = SnowSprayPhysics.BootBreakRate(speed, motor.SinkDepth, deepPowder);
            int count = SnowSprayPhysics.ConsumePending(ref bootBreakPending, rate, Time.deltaTime, MaxBootBreakPerFrame);
            if (count <= 0) return;

            var up = motor.GroundNormal;
            var surface = OnSnow(transform.position);
            var vel = motor.Body.linearVelocity;
            var forward = Vector3.ProjectOnPlane(vel.sqrMagnitude > 0.2f ? vel : motor.visual.forward, up);
            forward = forward.sqrMagnitude > 1e-4f ? forward.normalized : motor.visual.forward;
            var right = Vector3.Cross(up, forward);

            for (int i = 0; i < count; i++)
            {
                float sideSign = (i & 1) == 0 ? -1f : 1f;
                var pos = surface + forward * Random.Range(-0.15f, 0.35f) + right * (sideSign * Random.Range(0.10f, 0.28f)) + up * 0.03f;
                if (i % 2 == 0)
                {
                    var clod = new ParticleSystem.EmitParams
                    {
                        position = pos,
                        velocity = vel * Random.Range(0.18f, 0.42f)
                                   + right * (sideSign * Random.Range(0.55f, 1.75f))
                                   + up * Random.Range(0.65f, 1.85f)
                                   + Random.insideUnitSphere * 0.35f,
                        startSize = Random.Range(0.026f, 0.064f),
                        startLifetime = Random.Range(0.24f, 0.52f),
                        rotation = Random.Range(0f, 360f),
                        startColor = new Color(0.96f, 0.98f, 1f, Random.Range(0.68f, 0.92f))
                    };
                    EmitChunk(clod);
                }
                else
                {
                    var grain = new ParticleSystem.EmitParams
                    {
                        position = pos + up * 0.03f,
                        velocity = vel * Random.Range(0.20f, 0.48f)
                                   + right * (sideSign * Random.Range(0.45f, 1.55f))
                                   + up * Random.Range(0.45f, 1.55f)
                                   + Random.insideUnitSphere * 0.45f,
                        startSize = Random.Range(0.06f, 0.16f),
                        startLifetime = Random.Range(0.28f, 0.65f),
                        rotation = Random.Range(0f, 360f),
                        startColor = new Color(1f, 1f, 1f, Random.Range(0.38f, 0.72f))
                    };
                    Lit(spray, grain);
                }
            }
        }

        /// <summary>Billowing chest- and face-height powder plumes thrown up during deep powder turns.</summary>
        void EmitFaceShot(float speed, float edge, float leanNorm, float braking, float sink, Vector3 outward, Vector3 up, float dt)
        {
            float intensity = SnowSprayPhysics.FaceShotIntensity(speed, edge, leanNorm, braking, sink, deepPowder);
            lastFaceShotIntensity = Mathf.Max(lastFaceShotIntensity, intensity);
            if (braking > 0.45f && sink > 0.14f && speed > 7f && deepPowder > 0.25f)
                whiteout?.TriggerBurst(Mathf.Max(intensity, braking * 0.75f), FollowCamera.InFirstPerson);
            if (intensity <= 0.02f) return;
            int count = SnowSprayPhysics.ConsumePending(ref faceShotPending, intensity * 46f, dt, MaxFaceShotPerFrame);
            if (count <= 0) return;

            var surface = OnSnow(transform.position);
            var vel = motor.Body.linearVelocity;
            var forward = motor.visual.forward;

            for (int i = 0; i < count; i++)
            {
                // Erupts from the snow beside the shins and billows right up past chest and face height.
                var origin = surface + forward * Random.Range(0.05f, 0.55f)
                             + outward * Random.Range(-0.18f, 0.35f)
                             + up * Random.Range(0.18f, 0.72f);
                if (i % 2 == 0)
                {
                    var billow = new ParticleSystem.EmitParams
                    {
                        position = origin,
                        velocity = vel * Random.Range(0.28f, 0.52f)
                                   + up * Random.Range(1.8f, 3.4f + 1.6f * intensity)
                                   + outward * Random.Range(-0.35f, 1.35f)
                                   + Random.insideUnitSphere * 0.65f,
                        startSize = Random.Range(0.28f, 0.56f + 0.24f * intensity),
                        startLifetime = Random.Range(0.85f, 1.85f + 0.65f * intensity),
                        rotation = Random.Range(0f, 360f),
                        startColor = new Color(1f, 1f, 1f, Random.Range(0.14f, 0.28f))
                    };
                    Lit(powderCloud, billow);
                }
                else
                {
                    var mist = new ParticleSystem.EmitParams
                    {
                        position = origin + up * 0.15f,
                        velocity = vel * Random.Range(0.36f, 0.62f)
                                   + up * Random.Range(2.4f, 4.4f + 1.4f * intensity)
                                   + outward * Random.Range(-0.25f, 1.85f)
                                   + Random.insideUnitSphere * 0.75f,
                        startSize = Random.Range(0.07f, 0.18f + 0.08f * intensity),
                        startLifetime = Random.Range(0.35f, 0.85f),
                        rotation = Random.Range(0f, 360f),
                        startColor = new Color(1f, 1f, 1f, Random.Range(0.34f, 0.68f))
                    };
                    Lit(spray, mist);
                }
            }
        }
    }
}
