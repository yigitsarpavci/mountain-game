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
        const int MaxSprayPerFrame = 24, MaxCloudPerFrame = 10, MaxChunkPerFrame = 14, MaxBrakePerFrame = 22;
        const float SkiLiftThreshold = 0.02f, BreakAfter = 0.35f;
        float gapTime;
        Vector3? lastFootL, lastFootR;

        SkiTrack trackL, trackR, frontTrackL, frontTrackR;
        ParticleSystem spray, powderCloud, chunks;
        ParticleSystem.ForceOverLifetimeModule sprayForce, cloudForce, chunkForce;
        Material grainMaterial, puffMaterial;
        bool solidChunks;
        FootprintTrail prints;
        RiderAnimator animator;
        HorseVisual horseVisual;

        float sprayPending, cloudPending, chunkPending, fanPending;
        float pivotFrom, hoofDistance, surfaceDue;
        float offPiste, deepPowder, freshSnow, softSnow;
        Vector3 pivotAt, scrapeAt, lastPosition, lastPoleL, lastPoleR;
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

            bool light = Application.platform == RuntimePlatform.WebGLPlayer || Application.isMobilePlatform;
            if (sprayMaterial)
            {
                grainMaterial = new Material(sprayMaterial) { name = "SnowGrainRuntime" };
                grainMaterial.SetTexture(BaseMapId, SnowSpriteTexture.Grain);
                puffMaterial = new Material(sprayMaterial) { name = "SnowPuffRuntime" };
                puffMaterial.SetTexture(BaseMapId, SnowSpriteTexture.Puff);
            }

            // Three capped populations (1200 total desktop, 624 WebGL/mobile) for distinct weight & drag.
            spray = ParticleFactory.CreateSnow("Snow Spray", transform, grainMaterial ? grainMaterial : sprayMaterial,
                SnowSprayPhysics.ParticleBudget(700, light), gravity: 0.85f, velocityLimit: 1.15f, dragDampen: 0.065f,
                startScale: 0.65f, midScale: 1.28f, endScale: 0.45f, turbulence: 0.30f, spinSpeed: 3.2f);
            powderCloud = ParticleFactory.CreateSnow("Powder Cloud", transform, puffMaterial ? puffMaterial : sprayMaterial,
                SnowSprayPhysics.ParticleBudget(320, light), gravity: 0.14f, velocityLimit: 0.55f, dragDampen: 0.11f,
                startScale: 0.60f, midScale: 1.55f, endScale: 2.35f, turbulence: 0.52f, spinSpeed: 1.5f);
            chunks = ParticleFactory.CreateSnow("Snow Chunks", transform, grainMaterial ? grainMaterial : sprayMaterial,
                SnowSprayPhysics.ParticleBudget(chunkMaterial ? 360 : 180, light), gravity: 1.75f, velocityLimit: 4.5f, dragDampen: 0.02f,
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
            thuds.playOnAwake = false;
            thuds.spatialBlend = 0f;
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
            if (motor.IsSkiing)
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
                               + up * Random.Range(0.25f, 0.15f * strength + 0.55f) + carry * 0.6f,
                    startSize = Random.Range(0.26f, 0.54f + 0.24f * softSnow),
                    startLifetime = Random.Range(0.75f, 1.45f + 0.35f * softSnow),
                    rotation = Random.Range(0f, 360f),
                    startColor = new Color(1f, 1f, 1f, Random.Range(0.16f, 0.34f))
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
            prints.Stamp(hit.point, ski.WorldForward, hit.normal,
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
        /// Turning on the spot, or shuffling, presses the skis into new places: each few
        /// degrees leaves their shape, so a fan of marks builds up.
        /// </summary>
        void Pivot()
        {
            if (!motor.IsSliding || !motor.Grounded || motor.Carried || motor.Grinding || motor.Crashed
                || motor.Herringbone || motor.Body.linearVelocity.magnitude > 1.2f)
            {
                pivotFrom = motor.Heading;
                pivotAt = transform.position;
                return;
            }
            bool turned = Mathf.Abs(Mathf.DeltaAngle(pivotFrom, motor.Heading)) > 9f;
            bool shuffled = (transform.position - pivotAt).sqrMagnitude > 0.12f;
            if (!turned && !shuffled) return;
            pivotFrom = motor.Heading;
            pivotAt = transform.position;

            var up = motor.GroundNormal;
            var forward = motor.ForwardOn(up);
            var right = Vector3.Cross(up, forward);
            if (motor.IsSkiing)
            {
                if (skiL && skiL.Lift < SkiLiftThreshold) StampShape(skiL.Contact, skiL.WorldForward, 0.62f, 5.6f);
                if (skiR && skiR.Lift < SkiLiftThreshold) StampShape(skiR.Contact, skiR.WorldForward, 0.62f, 5.6f);
            }
            else if (motor.Kind == MoveKind.Snowboard)
            {
                if (board) StampShape(board.Contact, board.WorldForward, 1.5f, 4.8f);
            }
            else
            {
                foreach (float side in SledRunners)
                    StampShape(transform.position + right * side, forward, 0.38f, 3.6f);
            }
            if (turned)
                Burst(transform.position + forward * (Random.value < 0.5f ? 0.8f : -0.7f), 1.3f, 0.22f, 8, 2, 3);
        }

        /// <summary>A body sliding after a fall scrapes a broad trough and scatters snow.</summary>
        void Scrape()
        {
            if (!motor.Crashed || !motor.Grounded || motor.Body.linearVelocity.magnitude < 1f) return;
            if ((transform.position - scrapeAt).sqrMagnitude < 0.14f) return;
            scrapeAt = transform.position;
            var up = motor.GroundNormal;
            if (!SnowSurface.Raycast(transform.position + up, -up, out var hit, 2f)) return;
            prints.Stamp(hit.point, motor.Body.linearVelocity, hit.normal, Random.Range(3.4f, 5.2f), Random.Range(1.6f, 2.4f));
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
            bool planted = clearance <= 0.09f && clearance >= -0.15f;
            // One punch per plant. A tip that only drags along must not leave a dotted line, so it
            // has to be lifted clearly off the snow before it can punch again.
            if (planted && !wasDown)
            {
                if ((hit.point - lastAt).sqrMagnitude >= 0.09f && !IndoorArea.At(hit.point))
                    prints.Stamp(hit.point, forward, hit.normal, TrackGeometry.PoleMarkWidth, TrackGeometry.PoleMarkLength);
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
            prints.Stamp(hit.point, boot.forward, hit.normal);
            // In soft snow the boot drags a shallow furrow on from its last print, so a trail
            // reads as one line of steps and not as separate stamps.
            if (softSnow > 0.25f && animator && (boot == animator.bootL || boot == animator.bootR))
            {
                bool left = boot == animator.bootL;
                var line = left ? frontTrackL : frontTrackR;
                var from = left ? lastFootL : lastFootR;
                if (from.HasValue && (hit.point - from.Value).sqrMagnitude < 4.5f)
                {
                    line.Break();
                    line.Add(from.Value, hit.normal, 0.05f, softSnow);
                    line.Add(hit.point, hit.normal, 0.06f, softSnow);
                    line.Break();
                }
                if (left) lastFootL = hit.point; else lastFootR = hit.point;
            }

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
            trackR?.Destroy();
            frontTrackL?.Destroy();
            frontTrackR?.Destroy();
        }

        void LateUpdate()
        {
            UpdateWindAndSurface();
            LeaveMarks();
            prints.Flush();     // after the animator's footfalls and landings too
            trackL?.Flush(); trackR?.Flush(); frontTrackL?.Flush(); frontTrackR?.Flush();
        }

        void UpdateWindAndSurface()
        {
            var wind = motor.Wind;
            var hour = Shader.GetGlobalVector(SunMixId);
            var dayTint = Color.Lerp(Color.white, DawnDuskTint, Mathf.Clamp01(hour.x * 0.45f + hour.z * 0.75f));
            lightTint = Color.Lerp(dayTint, NightTint, Mathf.Clamp01(Shader.GetGlobalFloat(NightId)));
            // Light clouds drift strongly in wind; crisp spray drifts moderately; dense chunks barely.
            sprayForce.x = wind.x * 0.28f; sprayForce.y = wind.y * 0.28f; sprayForce.z = wind.z * 0.28f;
            cloudForce.x = wind.x * 0.52f; cloudForce.y = wind.y * 0.52f; cloudForce.z = wind.z * 0.52f;
            chunkForce.x = wind.x * 0.08f; chunkForce.y = wind.y * 0.08f; chunkForce.z = wind.z * 0.08f;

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
                trackR.Clear();
                frontTrackL.Clear();
                frontTrackR.Clear();
                spray.Clear();
                powderCloud.Clear();
                chunks.Clear();
                prints.Clear();
                poleDownL = poleDownR = false;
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
            bool leaving = motor.Kind != MoveKind.Walk && motor.Grounded && onSnow && !motor.Crashed && !motor.Grinding && speed >= 0.4f;
            if (!leaving)
            {
                // A bump, a hop or a flicker of ground contact must not cut the line into pieces
                // (each new piece starts narrow): only a real time off the snow ends it.
                gapTime += Time.deltaTime;
                if (gapTime > BreakAfter)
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
                        if (skiL.Lift < SkiLiftThreshold) trackL.Add(skiL.Contact, up, halfW, softSnow);
                        else trackL.Break();
                        if (skiR.Lift < SkiLiftThreshold) trackR.Add(skiR.Contact, up, halfW, softSnow);
                        else trackR.Break();
                        EmitEdgeSpray(speed, braking, skiL.Tail, skiL.Contact, skiR.Tail, skiR.Contact);
                    }
                    break;
                case MoveKind.Snowboard:        // one board, one groove
                    trackL.Add(board.Contact, up, Mathf.Lerp(0.08f, 0.36f, skid), softSnow);
                    trackR.Break();      // (a board has no second line)
                    EmitEdgeSpray(speed, braking, board.Tail, board.Contact, board.Tail, board.Contact);
                    break;
                case MoveKind.Sled:             // two thin runner grooves (+ braking heel trenches)
                    var side_ = Vector3.Cross(up, motor.visual.forward) * 0.26f;
                    trackL.Add(OnSnow(transform.position - side_), up, 0.04f, softSnow);
                    trackR.Add(OnSnow(transform.position + side_), up, 0.04f, softSnow);
                    if (braking > 0.18f && animator && animator.bootL && animator.bootR)
                    {
                        frontTrackL.Add(OnSnow(animator.bootL.position), up, TrackGeometry.SledHeelHalfWidth, softSnow);
                        frontTrackR.Add(OnSnow(animator.bootR.position), up, TrackGeometry.SledHeelHalfWidth, softSnow);
                        frontWheels = true;
                    }
                    EmitEdgeSpray(speed, braking, transform.position - side_, transform.position, transform.position + side_, transform.position);
                    break;
                case MoveKind.Horse:            // depressed hoof cups (driven by HorseVisual.HoofLanded)
                    trackL.Break();
                    trackR.Break();
                    if (!horseVisual) Hooves(speed);
                    break;
                default:                        // ATV/car: four tyre ruts; snowmobile: wide centre belt + two front skis
                    var wheels = motor.Kind == MoveKind.Car ? car : motor.Kind == MoveKind.Snowmobile ? snowmobile : atv;
                    if (!wheels || !wheels.rearLeft || !wheels.rearRight) break;
                    Vector3 left = OnSnow(wheels.RearContactLeft), right = OnSnow(wheels.RearContactRight);
                    bool sledding = motor.Kind == MoveKind.Snowmobile;
                    float driveBrake = sledding ? Mathf.Max(braking, Mathf.InverseLerp(2f, 14f, speed) * 0.5f) : braking;
                    if (sledding)
                    {
                        Vector3 belt = OnSnow((wheels.RearContactLeft + wheels.RearContactRight) * 0.5f);
                        trackL.Add(belt, up, TrackGeometry.SnowmobileBeltHalfWidth, softSnow);
                        trackR.Break();
                        if (wheels && wheels.frontPivots != null && wheels.frontPivots.Length >= 2
                            && wheels.frontPivots[0] && wheels.frontPivots[1])
                        {
                            frontTrackL.Add(OnSnow(wheels.frontPivots[0].position), up, TrackGeometry.SnowmobileSkiHalfWidth, softSnow);
                            frontTrackR.Add(OnSnow(wheels.frontPivots[1].position), up, TrackGeometry.SnowmobileSkiHalfWidth, softSnow);
                            frontWheels = true;
                        }
                    }
                    else
                    {
                        float tyre = motor.Kind == MoveKind.Car ? 0.17f : 0.13f;
                        trackL.Add(left, up, tyre, softSnow);
                        trackR.Add(right, up, tyre, softSnow);
                        if (wheels && wheels.frontPivots != null && wheels.frontPivots.Length >= 2
                            && wheels.frontPivots[0] && wheels.frontPivots[1])
                        {
                            var wheelDown = wheels.transform.up * wheels.wheelRadius;
                            float frontTyre = tyre * TrackGeometry.FrontWheelWidthScale;
                            frontTrackL.Add(OnSnow(wheels.frontPivots[0].position - wheelDown), up, frontTyre, softSnow);
                            frontTrackR.Add(OnSnow(wheels.frontPivots[1].position - wheelDown), up, frontTyre, softSnow);
                            frontWheels = true;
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
            if (motor.IsSkiing) { contactA = skiL.Contact; contactB = skiR.Contact; }
            else if (motor.Kind == MoveKind.Snowboard) { contactA = contactB = board.Contact; }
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

            var sample = SnowSprayPhysics.Evaluate(speed, edge, leanNorm, motor.SlipSpeed, braking,
                                                   offPiste, deepPowder, freshSnow);

            float dt = Time.deltaTime;
            int sCount = SnowSprayPhysics.ConsumePending(ref sprayPending, sample.SprayRate, dt, MaxSprayPerFrame);
            int cCount = SnowSprayPhysics.ConsumePending(ref cloudPending, sample.CloudRate, dt, MaxCloudPerFrame);
            int kCount = SnowSprayPhysics.ConsumePending(ref chunkPending, sample.ChunkRate * (solidChunks ? 1.8f : 1f), dt, MaxChunkPerFrame);
            if (sCount == 0 && cCount == 0 && kCount == 0) return;

            var vel = motor.Body.linearVelocity;
            var up = motor.GroundNormal;
            // Carve spray throws toward the outside of the turn; the loaded outside ski throws more snow.
            float turnSign = Mathf.Abs(lean) > 1.5f ? Mathf.Sign(lean) : Mathf.Abs(edge) > 0.08f ? Mathf.Sign(edge) : 0f;
            var outward = turnSign != 0f ? motor.visual.right * -turnSign : motor.visual.right * (Random.value < 0.5f ? -1f : 1f);
            // Turning right (turnSign > 0) loads the left ski (A); turning left loads the right ski (B).
            float pickAChance = turnSign > 0f ? 0.72f : turnSign < 0f ? 0.28f : 0.5f;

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
                    startLifetime = Random.Range(0.28f, 0.68f + 0.30f * sample.SoftSnow),
                    rotation = Random.Range(0f, 360f),
                    startColor = new Color(1f, 1f, 1f, Random.Range(0.42f, 0.84f))
                };
                Lit(spray, emit);
            }

            for (int i = 0; i < cCount; i++)
            {
                bool useA = Random.value < pickAChance;
                var pos = Vector3.Lerp(useA ? tailA : tailB, useA ? midA : midB, Random.value * 0.55f) + up * 0.10f;
                var emit = new ParticleSystem.EmitParams
                {
                    position = pos,
                    velocity = vel * Random.Range(0.18f, 0.42f)
                               + up * Random.Range(0.35f, 0.85f + 1.35f * sample.SoftSnow + 0.75f * sample.SkidFactor)
                               + outward * Random.Range(0.2f, sample.OutwardSpeed * 0.55f)
                               + Random.insideUnitSphere * (0.55f + 0.55f * sample.SoftSnow),
                    startSize = Random.Range(0.26f, 0.48f + 0.34f * sample.SoftSnow),
                    startLifetime = Random.Range(0.75f, 1.35f + 0.45f * sample.SoftSnow),
                    rotation = Random.Range(0f, 360f),
                    startColor = new Color(1f, 1f, 1f, Random.Range(0.14f, 0.24f + 0.14f * sample.SoftSnow))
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
    }
}
