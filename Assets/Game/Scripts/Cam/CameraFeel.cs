using UnityEngine;

namespace Mountain
{
    /// <summary>Envelope shape for procedural camera impulses (Cinemachine-Impulse equivalent, zero alloc).</summary>
    public enum ImpulseShape
    {
        Recoil,     // sharp suspension dip with smooth damped rebound (landings)
        Bump,       // crisp decaying oscillation (flat-light bumps, mogul hits)
        Rumble      // multi-harmonic decaying shake (crashes, heavy body impacts)
    }

    /// <summary>
    /// Fixed-capacity ring buffer of concurrent camera impulses (landings, bumps, crashes).
    /// Zero per-frame heap allocations; pure math so it runs identically in EditMode tests.
    /// </summary>
    public sealed class CameraImpulseRig
    {
        public const int Capacity = 8;

        struct Slot
        {
            public bool Active;
            public ImpulseShape Shape;
            public Vector3 Pos;
            public Vector3 Euler;
            public float Time;
            public float Duration;
            public float Frequency;
            public float Phase;
            public float Energy;
        }

        readonly Slot[] slots = new Slot[Capacity];
        float bodyHitCooldown;
        float landingFovDip;
        int seedCounter;

        /// <summary>Transient negative FOV punch (degrees, >= 0) right after a hard touchdown.</summary>
        public float LandingFovDip => landingFovDip;

        /// <summary>Number of currently active impulse slots.</summary>
        public int ActiveCount
        {
            get
            {
                int n = 0;
                for (int i = 0; i < Capacity; i++)
                    if (slots[i].Active) n++;
                return n;
            }
        }

        public void Clear()
        {
            for (int i = 0; i < Capacity; i++) slots[i].Active = false;
            bodyHitCooldown = 0f;
            landingFovDip = 0f;
        }

        /// <summary>Adds a directional positional + rotational impulse to the mixer.</summary>
        public void GenerateImpulse(Vector3 localPos, Vector3 localEulerDeg, float duration, float frequency, ImpulseShape shape)
        {
            duration = Mathf.Max(0.05f, duration);
            float energy = localPos.magnitude * 4f + localEulerDeg.magnitude * 0.25f;
            if (energy <= 1e-5f) return;

            int pick = -1;
            float lowest = float.MaxValue;
            for (int i = 0; i < Capacity; i++)
            {
                if (!slots[i].Active) { pick = i; break; }
                float rem = slots[i].Energy * Mathf.Clamp01(1f - slots[i].Time / slots[i].Duration);
                if (rem < lowest) { lowest = rem; pick = i; }
            }

            seedCounter++;
            slots[pick] = new Slot
            {
                Active = true,
                Shape = shape,
                Pos = localPos,
                Euler = localEulerDeg,
                Time = 0f,
                Duration = duration,
                Frequency = Mathf.Max(1f, frequency),
                Phase = (seedCounter * 1.6180339f % 1f) * Mathf.PI * 2f,
                Energy = energy
            };
        }

        /// <summary>
        /// Triggers a landing compression + rebound impulse scaled by impact speed (m/s)
        /// and softened by deep powder / soft snow (0..1).
        /// </summary>
        public void TriggerLanding(float impactSpeed, float softness, float lateralBias = 0f)
        {
            float intensity = Mathf.Clamp01(Mathf.InverseLerp(1.4f, 13.5f, impactSpeed));
            if (intensity <= 0.001f) return;

            float soft = Mathf.Clamp01(softness);
            float cushion = Mathf.Lerp(1f, 0.44f, soft);
            float amp = intensity * cushion;
            float bias = Mathf.Clamp(lateralBias, -1f, 1f);
            if (Mathf.Abs(bias) < 0.1f) bias = (seedCounter & 1) == 0 ? 0.35f : -0.35f;

            // Primary knee/suspension compression dip and smooth rebound.
            GenerateImpulse(
                new Vector3(bias * 0.035f * amp, -(0.06f + 0.19f * amp), -0.025f * amp),
                new Vector3(1.1f + 3.2f * amp, bias * 0.45f * amp, bias * (0.7f + 1.4f * amp)),
                Mathf.Lerp(0.24f, 0.46f, intensity) * Mathf.Lerp(1f, 1.18f, soft),
                Mathf.Lerp(3.2f, 4.4f, 1f - soft),
                ImpulseShape.Recoil);

            // Crisp high-frequency impact rattle on moderate-to-hard landings (stronger on hardpack/ice).
            if (impactSpeed > 4.2f)
            {
                float rattle = Mathf.Clamp01(Mathf.InverseLerp(4.2f, 13f, impactSpeed)) * Mathf.Lerp(1f, 0.35f, soft);
                GenerateImpulse(
                    new Vector3(0.028f * rattle, 0.036f * rattle, 0f),
                    new Vector3(0.9f * rattle, 0.7f * rattle, 1.15f * rattle),
                    Mathf.Lerp(0.14f, 0.28f, rattle),
                    Mathf.Lerp(19f, 27f, 1f - soft),
                    ImpulseShape.Bump);
            }

            landingFovDip = Mathf.Max(landingFovDip, (0.6f + 1.9f * amp) * intensity);
        }

        /// <summary>Triggers a heavy multi-axis impulse when a crash begins.</summary>
        public void TriggerCrash(float speed, float severity)
        {
            float s = Mathf.Clamp01(Mathf.Max(severity, Mathf.InverseLerp(3f, 22f, speed)));
            float amp = 0.35f + 0.65f * s;
            float sign = (seedCounter & 1) == 0 ? 1f : -1f;

            GenerateImpulse(
                new Vector3(sign * 0.08f * amp, -0.16f * amp, -0.06f * amp),
                new Vector3(2.8f * amp, sign * 1.4f * amp, sign * 3.1f * amp),
                Mathf.Lerp(0.32f, 0.56f, s),
                12f,
                ImpulseShape.Rumble);
        }

        /// <summary>Triggers a damped thud when a tumbling ragdoll strikes the snow or an obstacle.</summary>
        public void TriggerBodyHit(float hitSpeed)
        {
            if (bodyHitCooldown > 0f) return;
            float intensity = Mathf.Clamp01(Mathf.InverseLerp(2.2f, 14f, hitSpeed));
            if (intensity <= 0.01f) return;

            bodyHitCooldown = 0.09f;
            float sign = (seedCounter & 1) == 0 ? 1f : -1f;
            GenerateImpulse(
                new Vector3(sign * 0.045f * intensity, -0.075f * intensity, 0f),
                new Vector3(1.5f * intensity, sign * 0.8f * intensity, sign * 1.8f * intensity),
                Mathf.Lerp(0.16f, 0.30f, intensity),
                15f,
                ImpulseShape.Rumble);
        }

        /// <summary>Triggers a crisp short bump impulse (unseen flat-light terrain change or mogul crest).</summary>
        public void TriggerBump(float shock)
        {
            float s = Mathf.Clamp01(shock);
            if (s <= 0.04f) return;
            float sign = (seedCounter & 1) == 0 ? 1f : -1f;

            GenerateImpulse(
                new Vector3(sign * 0.02f * s, -0.055f * s, 0f),
                new Vector3(1.1f * s, sign * 0.35f * s, sign * 0.75f * s),
                Mathf.Lerp(0.14f, 0.24f, s),
                16f,
                ImpulseShape.Bump);
        }

        /// <summary>Advances all impulses by dt and returns the combined local offset (m) and euler (deg).</summary>
        public void Evaluate(float dt, bool firstPerson, out Vector3 localOffset, out Vector3 localEulerDeg)
        {
            dt = Mathf.Max(0f, dt);
            if (bodyHitCooldown > 0f) bodyHitCooldown = Mathf.Max(0f, bodyHitCooldown - dt);
            if (landingFovDip > 0f) landingFovDip *= Mathf.Exp(-7.5f * dt);
            if (landingFovDip < 0.005f) landingFovDip = 0f;

            Vector3 pos = Vector3.zero;
            Vector3 rot = Vector3.zero;

            for (int i = 0; i < Capacity; i++)
            {
                if (!slots[i].Active) continue;
                ref var s = ref slots[i];
                s.Time += dt;
                if (s.Time >= s.Duration)
                {
                    s.Active = false;
                    continue;
                }

                float u = s.Time / s.Duration;
                float w;
                float secondary;
                switch (s.Shape)
                {
                    case ImpulseShape.Recoil:
                    {
                        // Fast initial dip followed by one clean damped spring rebound.
                        float env = Mathf.Exp(-4.2f * u) * (1f - u);
                        w = Mathf.Sin(Mathf.PI * Mathf.Pow(u, 0.55f) * 1.65f) * env * 1.45f;
                        secondary = w;
                        break;
                    }
                    case ImpulseShape.Bump:
                    {
                        float env = Mathf.Exp(-5.8f * u) * (1f - u);
                        float ang = s.Time * s.Frequency * Mathf.PI * 2f + s.Phase;
                        w = Mathf.Sin(ang) * env;
                        secondary = Mathf.Cos(ang * 1.17f + 0.6f) * env;
                        break;
                    }
                    default: // Rumble
                    {
                        float env = (1f - u) * (1f - u);
                        float ang = s.Time * s.Frequency * Mathf.PI * 2f + s.Phase;
                        w = (Mathf.Sin(ang) * 0.72f + Mathf.Cos(ang * 1.63f + 0.9f) * 0.28f) * env;
                        secondary = (Mathf.Cos(ang * 0.87f + 1.3f) * 0.70f + Mathf.Sin(ang * 1.91f) * 0.30f) * env;
                        break;
                    }
                }

                pos.x += s.Pos.x * secondary;
                pos.y += s.Pos.y * w;
                pos.z += s.Pos.z * w;
                rot.x += s.Euler.x * w;
                rot.y += s.Euler.y * secondary;
                rot.z += s.Euler.z * secondary;
            }

            float posScale = firstPerson ? 0.42f : 1f;
            float rotScale = firstPerson ? 0.65f : 1f;
            localOffset = Vector3.ClampMagnitude(pos * posScale, firstPerson ? 0.14f : 0.32f);
            localEulerDeg = new Vector3(
                Mathf.Clamp(rot.x * rotScale, -5.5f, 5.5f),
                Mathf.Clamp(rot.y * rotScale, -4.0f, 4.0f),
                Mathf.Clamp(rot.z * rotScale, -6.0f, 6.0f));
        }
    }

    /// <summary>
    /// Continuous phase-integrated subtle head-bob at skiing speed, modulated by
    /// terrain roughness (moguls, wind crust, powder damping) and tuck stance.
    /// Zero allocations.
    /// </summary>
    public struct HeadBobState
    {
        public float Phase { get; private set; }
        public float Weight { get; private set; }

        public void Reset()
        {
            Phase = 0f;
            Weight = 0f;
        }

        public void Step(
            float speed, float dt,
            bool sliding, bool grounded, bool crashed, bool carried, bool grinding,
            float tuck, float powder, float mogul, float windCrust, float bumpShock,
            bool firstPerson, float motionScale,
            out Vector3 localOffset, out float pitchDeg, out float rollDeg)
        {
            dt = Mathf.Max(0f, dt);
            bool active = sliding && grounded && !crashed && !carried && !grinding && speed > 1.8f && motionScale > 0.001f;
            float speedNorm = active ? Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(1.8f, 22f, speed)) : 0f;
            float targetWeight = speedNorm * Mathf.Clamp01(motionScale);

            float rate = targetWeight < Weight ? 8f : 4.5f;
            Weight = dt > 0f ? Mathf.Lerp(Weight, targetWeight, 1f - Mathf.Exp(-rate * dt)) : targetWeight;
            if (Weight < 0.0005f)
            {
                Weight = 0f;
                localOffset = Vector3.zero;
                pitchDeg = 0f;
                rollDeg = 0f;
                return;
            }

            powder = Mathf.Clamp01(powder);
            mogul = Mathf.Clamp01(mogul);
            windCrust = Mathf.Clamp01(windCrust);
            tuck = Mathf.Clamp01(tuck);
            bumpShock = Mathf.Clamp01(bumpShock);

            // Cadence rises smoothly with speed, slows slightly in deep powder, quickens on moguls/tuck.
            float freqHz = Mathf.Lerp(1.65f, 3.65f, Mathf.InverseLerp(3f, 26f, speed))
                           * Mathf.Lerp(1f, 0.72f, powder)
                           * (1f + 0.14f * tuck + 0.24f * mogul);
            Phase = Mathf.Repeat(Phase + dt * freqHz * Mathf.PI * 2f, Mathf.PI * 4f);

            float roughness = Mathf.Clamp(1f + mogul * 0.65f + windCrust * 0.30f + bumpShock * 0.45f - powder * 0.22f, 0.6f, 1.85f);
            float amp = Weight * roughness;

            // Subtle figure-8 head motion: 1x vertical heave + 0.5x gentle lateral sway.
            float vertWave = Mathf.Sin(Phase) * 0.78f + Mathf.Sin(Phase * 2f + 0.7f) * 0.22f;
            float sideWave = Mathf.Cos(Phase * 0.5f);

            float vertAmp = firstPerson ? 0.015f : 0.028f;
            float sideAmp = firstPerson ? 0.008f : 0.015f;
            float pitchAmp = firstPerson ? 0.24f : 0.18f;
            float rollAmp = firstPerson ? 0.16f : 0.12f;

            localOffset = new Vector3(sideWave * sideAmp * amp, vertWave * vertAmp * amp, 0f);
            pitchDeg = vertWave * pitchAmp * amp;
            rollDeg = sideWave * rollAmp * amp;
        }
    }

    /// <summary>
    /// Pure camera-feel and geometric clearance math shared by FollowCamera and EditMode tests.
    /// </summary>
    public static class CameraFeel
    {
        /// <summary>
        /// High-frequency edge chatter intensity (0..1) driven by steel edges biting hardpack,
        /// ice, wind crust, high-speed over-edging/skidding, or park rail grinds.
        /// Damped in deep soft powder and zero while airborne or crashed.
        /// </summary>
        public static float ComputeEdgeChatter(
            float speed, float absEdge, float edgeSkid, float slipSpeed,
            float ice, float hardness, float soft, float windCrust, float mogul,
            bool sliding, bool grounded, bool grinding, bool crashed)
        {
            if (!grounded || crashed) return 0f;
            if (grinding) return Mathf.Clamp01(Mathf.InverseLerp(2f, 16f, speed) * 0.72f);
            if (!sliding) return 0f;

            float speedFactor = Mathf.InverseLerp(4.5f, 24f, speed);
            if (speedFactor <= 0.001f) return 0f;

            ice = Mathf.Clamp01(ice);
            hardness = Mathf.Clamp01(hardness);
            soft = Mathf.Clamp01(soft);
            windCrust = Mathf.Clamp01(windCrust);
            mogul = Mathf.Clamp01(mogul);
            absEdge = Mathf.Clamp01(absEdge);
            edgeSkid = Mathf.Clamp01(edgeSkid);

            float surfaceHardness = Mathf.Clamp01(ice * 0.95f + windCrust * 0.55f + (1f - soft) * hardness * 0.60f + mogul * 0.28f);
            float edgeDrive = Mathf.Clamp01(absEdge * 0.72f + edgeSkid * 0.95f + Mathf.InverseLerp(1.4f, 6.5f, slipSpeed) * 0.65f);
            float powderDamp = 1f - soft * 0.78f;

            float raw = speedFactor * surfaceHardness * (0.22f + 0.78f * edgeDrive) * powderDamp
                        + edgeSkid * ice * speedFactor * 0.48f;
            return Mathf.Clamp01(raw);
        }

        /// <summary>
        /// Evaluates crisp 23–38 Hz ski-edge chatter micro-vibration modulated into natural bursts.
        /// </summary>
        public static void EvaluateChatterShake(
            float time, float intensity, float speed, float edge, bool firstPerson,
            out Vector3 localOffset, out Vector3 localEulerDeg)
        {
            intensity = Mathf.Clamp01(intensity);
            if (intensity <= 0.001f)
            {
                localOffset = Vector3.zero;
                localEulerDeg = Vector3.zero;
                return;
            }

            float freq = Mathf.Lerp(23f, 38f, Mathf.InverseLerp(6f, 26f, speed)) + Mathf.Abs(edge) * 4f;
            float w = time * freq * Mathf.PI * 2f;
            // Burst modulation so chatter pulses over snow texture rather than sounding/looking like a steady sine wave.
            float burst = 0.62f + 0.38f * Mathf.PerlinNoise(time * 9.5f, 3.1f);
            float amp = intensity * burst;

            float nx = Mathf.Sin(w) * 0.68f + Mathf.Cos(w * 1.47f + 0.8f) * 0.32f;
            float ny = Mathf.Cos(w * 1.13f + 0.4f) * 0.72f + Mathf.Sin(w * 1.83f) * 0.28f;
            float nr = Mathf.Sin(w * 0.91f + 1.5f) * 0.75f + Mathf.Cos(w * 1.61f) * 0.25f;

            float posScale = firstPerson ? 0.42f : 1f;
            float rotScale = firstPerson ? 0.58f : 1f;
            localOffset = new Vector3(nx * 0.020f, ny * 0.016f, 0f) * (amp * posScale);
            localEulerDeg = new Vector3(ny * 0.40f, nx * 0.34f, nr * 0.62f) * (amp * rotScale);
        }

        /// <summary>
        /// Target field of view (degrees) widening smoothly with 3D speed, tuck posture, and
        /// wingsuit rocket boost, with safe optical bounds and ReduceMotion comfort scaling.
        /// </summary>
        public static float ComputeTargetFov(
            float baseUserFov, float baseFov, float fastFov, float fastSpeed,
            float speed3D, float tuck, bool carried, bool rocketing,
            bool firstPerson, bool reduceMotion, float landingDip)
        {
            float restFov = firstPerson ? baseUserFov + 16f : baseUserFov;
            if (carried) return Mathf.Clamp(restFov, 45f, firstPerson ? 114f : 108f);

            float safeFast = Mathf.Max(8f, fastSpeed);
            float uMain = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(4f, safeFast, speed3D));
            float uOver = Mathf.InverseLerp(safeFast, safeFast + 16f, speed3D);
            float curve = uMain * 0.88f + uOver * 0.22f;

            float span = firstPerson ? 18f : Mathf.Max(0f, fastFov - baseFov);
            float dynamicDelta = span * curve
                                 + Mathf.Clamp01(tuck) * uMain * 3.0f
                                 + (rocketing ? 5.0f : 0f);
            if (reduceMotion) dynamicDelta *= 0.45f;

            float dip = reduceMotion ? landingDip * 0.35f : landingDip;
            float target = restFov + dynamicDelta - Mathf.Max(0f, dip);
            return Mathf.Clamp(target, 45f, firstPerson ? 114f : 108f);
        }

        /// <summary>
        /// Rotates a normalised direction from the focus toward the camera by yaw around up
        /// and pitches it upward toward up (positive pitchDeg raises the camera).
        /// </summary>
        public static Vector3 EscapeDirection(Vector3 baseDir, Vector3 up, float yawDeg, float pitchDeg)
        {
            if (baseDir.sqrMagnitude < 1e-8f) baseDir = Vector3.back;
            else baseDir.Normalize();
            if (up.sqrMagnitude < 1e-8f) up = Vector3.up;
            else up.Normalize();

            var yawed = Quaternion.AngleAxis(yawDeg, up) * baseDir;
            var right = Vector3.Cross(up, yawed);
            if (right.sqrMagnitude < 1e-6f) right = Vector3.Cross(Vector3.forward, yawed);
            if (right.sqrMagnitude < 1e-6f) right = Vector3.right;
            right.Normalize();

            // Negative rotation about (up x yawed) tilts yawed upward toward +up.
            var tilted = Quaternion.AngleAxis(-pitchDeg, right) * yawed;
            return tilted.normalized;
        }

        /// <summary>
        /// Guarantees a third-person camera position never lies inside the rider's body exclusion sphere.
        /// Pushes outward along the current radial direction (or preferredDir / +up when coincident).
        /// </summary>
        public static Vector3 PushOutsideSphere(Vector3 position, Vector3 center, float minRadius, Vector3 preferredDir)
        {
            if (minRadius <= 0f) return position;
            var delta = position - center;
            float distSq = delta.sqrMagnitude;
            if (distSq >= minRadius * minRadius) return position;

            Vector3 dir;
            if (distSq > 1e-6f)
            {
                dir = delta / Mathf.Sqrt(distSq);
            }
            else if (preferredDir.sqrMagnitude > 1e-6f)
            {
                dir = preferredDir.normalized;
            }
            else
            {
                dir = Vector3.up;
            }

            // Never push downward into the snow when escaping from very close range.
            if (dir.y < 0.25f)
            {
                dir = new Vector3(dir.x, 0.35f, dir.z).normalized;
            }
            return center + dir * minRadius;
        }
    }
}
