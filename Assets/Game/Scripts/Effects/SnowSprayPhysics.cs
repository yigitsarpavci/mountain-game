using UnityEngine;

namespace Mountain
{
    /// <summary>
    /// Pure snow-particle emission and burst maths: translates speed, carve angle, braking,
    /// surface softness and impacts into spray, billowing powder cloud and chunk rates.
    /// Zero allocations, no scene dependencies, directly unit-testable.
    /// </summary>
    public static class SnowSprayPhysics
    {
        public readonly struct SpraySample
        {
            public readonly float SprayRate;        // crisp edge spray, particles/s
            public readonly float CloudRate;        // soft billowing powder mist, particles/s
            public readonly float ChunkRate;        // heavy kicked snow pellets, particles/s
            public readonly float CarveFactor;      // 0..1 combined edge + lean carve intensity
            public readonly float SkidFactor;       // 0..1 sideways slip / braking intensity
            public readonly float SoftSnow;         // 0..1 off-piste + powder + fresh snowfall
            public readonly float OutwardSpeed;     // lateral throw speed away from turn centre, m/s
            public readonly float UpwardSpeed;      // lift off the slope normal, m/s

            public SpraySample(float sprayRate, float cloudRate, float chunkRate,
                               float carveFactor, float skidFactor, float softSnow,
                               float outwardSpeed, float upwardSpeed)
            {
                SprayRate = sprayRate;
                CloudRate = cloudRate;
                ChunkRate = chunkRate;
                CarveFactor = carveFactor;
                SkidFactor = skidFactor;
                SoftSnow = softSnow;
                OutwardSpeed = outwardSpeed;
                UpwardSpeed = upwardSpeed;
            }
        }

        /// <summary>
        /// Computes continuous edge-spray, powder-cloud and chunk rates for a sliding rider.
        /// </summary>
        public static SpraySample Evaluate(float speed, float edge, float leanNorm, float slipSpeed,
                                           float brakeAmount, float offPiste, float deepPowder, float freshSnow)
        {
            float soft = Mathf.Clamp01(Mathf.Clamp01(offPiste) * 0.55f
                                       + Mathf.Clamp01(deepPowder) * 0.85f
                                       + Mathf.Clamp01(freshSnow) * 0.35f);
            if (speed < 1.2f) return new SpraySample(0f, 0f, 0f, 0f, 0f, soft, 0f, 0f);

            float carve = Mathf.Clamp01(Mathf.Max(Mathf.Abs(edge) * 0.8f, Mathf.Abs(leanNorm)));
            float skid = Mathf.Clamp01(Mathf.Max(Mathf.InverseLerp(0.55f, 4.8f, slipSpeed),
                                                 Mathf.Clamp01(brakeAmount) * Mathf.InverseLerp(0.5f, 5.5f, speed)));
            float fast = Mathf.InverseLerp(1.6f, 22f, speed);

            // Crisp rooster-tail & edge spray: quiet on flat straight cruising, explodes on carves & skids.
            float sprayRate = fast * (0.06f + carve * 1.2f + skid * 2.15f + soft * 0.85f) * 140f;

            // Powder cloud billows strongly off-piste/deep powder, and lightly on hard skids/high-speed carves.
            float cloudDrive = soft * (0.32f + carve * 0.75f + skid * 0.9f)
                             + skid * 0.42f
                             + Mathf.Max(0f, carve - 0.5f) * 0.35f;
            float cloudRate = Mathf.InverseLerp(2.2f, 20f, speed) * cloudDrive * 68f;

            // Dense snow pellets kicked out by biting edges or skidding.
            float bite = Mathf.Max(carve * 0.85f, skid);
            float chunkRate = Mathf.InverseLerp(2.5f, 18f, speed) * bite * (0.65f + 0.55f * soft) * 38f;

            float outward = Mathf.Lerp(0.9f, 5.4f, Mathf.Clamp01(fast * (0.35f + carve * 0.85f + skid * 0.55f)))
                          * (1f + 0.25f * soft);
            float upward = Mathf.Lerp(0.65f, 3.8f, Mathf.Clamp01(fast * (0.25f + carve * 0.65f + skid * 0.75f + soft * 0.55f)));

            return new SpraySample(sprayRate, cloudRate, chunkRate, carve, skid, soft, outward, upward);
        }

        /// <summary>
        /// Sink-aware snow emission for deep powder: submerged skis and shins throw thicker
        /// lingering clouds, taller turn spray (face shots) and heavier surface-break clods.
        /// Zero sink matches the 8-argument Evaluate(...) exactly.
        /// </summary>
        public static SpraySample Evaluate(float speed, float edge, float leanNorm, float slipSpeed,
                                           float brakeAmount, float offPiste, float deepPowder, float freshSnow,
                                           float sinkDepth)
        {
            var baseSample = Evaluate(speed, edge, leanNorm, slipSpeed, brakeAmount, offPiste, deepPowder, freshSnow);
            if (sinkDepth <= 0.005f || speed < 1.2f) return baseSample;

            float sinkNorm = Mathf.Clamp01(sinkDepth / 0.50f);
            float p = Mathf.Clamp01(deepPowder);
            float plunge = sinkNorm * Mathf.Max(p, 0.35f);
            float fast = Mathf.InverseLerp(1.2f, 18f, speed);
            float faceShot = FaceShotIntensity(speed, edge, leanNorm, brakeAmount, sinkDepth, p);

            float sprayRate = baseSample.SprayRate * (1f + 0.55f * plunge + 0.45f * faceShot) + fast * plunge * 42f;
            float cloudRate = baseSample.CloudRate * (1f + 0.95f * plunge + 0.60f * faceShot) + fast * plunge * 36f;
            float chunkRate = baseSample.ChunkRate * (1f + 0.50f * plunge) + fast * plunge * 14f;
            float outward = baseSample.OutwardSpeed * (1f + 0.20f * plunge);
            float upward = baseSample.UpwardSpeed * (1f + 0.38f * plunge + 0.55f * faceShot) + faceShot * 1.15f;

            return new SpraySample(sprayRate, cloudRate, chunkRate,
                                   baseSample.CarveFactor, baseSample.SkidFactor,
                                   Mathf.Max(baseSample.SoftSnow, plunge), outward, upward);
        }

        /// <summary>
        /// Chest/face-height powder plume intensity (0..1) during banked turns or braking in deep snow.
        /// </summary>
        public static float FaceShotIntensity(float speed, float edge, float leanNorm, float brakeAmount,
                                              float sinkDepth, float deepPowder)
        {
            float p = Mathf.InverseLerp(0.15f, 0.72f, Mathf.Clamp01(deepPowder));
            if (p <= 0f || sinkDepth <= 0.08f || speed < 3.5f) return 0f;
            float sunk = Mathf.InverseLerp(0.08f, 0.34f, sinkDepth);
            float turn = Mathf.Clamp01(Mathf.Max(Mathf.Abs(edge), Mathf.Abs(leanNorm)) * 0.92f + Mathf.Clamp01(brakeAmount) * 0.72f);
            float pace = Mathf.InverseLerp(3.5f, 16f, speed);
            return Mathf.Clamp01(p * sunk * turn * pace);
        }

        /// <summary>
        /// Emission rate (particles/s) for snow surface breaking around submerged boots and shins.
        /// Active even at slow wading speeds whenever sunk into deep powder.
        /// </summary>
        public static float BootBreakRate(float speed, float sinkDepth, float deepPowder)
        {
            float p = Mathf.InverseLerp(0.15f, 0.7f, Mathf.Clamp01(deepPowder));
            if (p <= 0f || sinkDepth <= 0.06f || speed < 0.45f) return 0f;
            float sunk = Mathf.InverseLerp(0.06f, 0.42f, sinkDepth);
            float pace = Mathf.InverseLerp(0.45f, 14f, speed);
            return p * sunk * Mathf.Lerp(10f, 52f, pace);
        }

        /// <summary>Emission rate for the snow fan shoved forward during a hockey stop.</summary>
        public static float BrakeFanRate(float speed, float brakeAmount, float softSnow)
        {
            float strength = Mathf.Clamp01(brakeAmount) * SkiPhysics.HockeyShare(speed) * Mathf.InverseLerp(2.5f, 16f, speed);
            return strength * Mathf.Lerp(320f, 440f, Mathf.Clamp01(softSnow));
        }

        /// <summary>Particle counts for a landing burst, scaling with impact speed and powder softness.</summary>
        public static void LandingBurst(float impact, float softSnow, out int sprayCount, out int cloudCount, out int chunkCount)
        {
            float s = Mathf.Clamp(impact, 0.8f, 12f);
            float soft = Mathf.Clamp01(softSnow);
            sprayCount = Mathf.Clamp(Mathf.RoundToInt((8f + s * 3.8f) * (1f + 0.3f * soft)), 6, 60);
            cloudCount = Mathf.Clamp(Mathf.RoundToInt((3f + s * 1.4f) * (0.55f + 1.15f * soft)), 2, 28);
            chunkCount = Mathf.Clamp(Mathf.RoundToInt(4f + s * 1.6f), 3, 24);
        }

        /// <summary>Particle counts for a falling body striking the snow.</summary>
        public static void FallImpactBurst(float speed, float softSnow, out int sprayCount, out int cloudCount, out int chunkCount)
        {
            float s = Mathf.Clamp(speed, 1.2f, 11f);
            float soft = Mathf.Clamp01(softSnow);
            sprayCount = Mathf.Clamp(Mathf.RoundToInt((6f + s * 3.4f) * (1f + 0.25f * soft)), 5, 48);
            cloudCount = Mathf.Clamp(Mathf.RoundToInt((2f + s * 1.2f) * (0.6f + soft)), 2, 22);
            chunkCount = Mathf.Clamp(Mathf.RoundToInt(3f + s * 1.4f), 2, 18);
        }

        /// <summary>Small tuft of snow kicked up by a walking or running boot.</summary>
        public static int FootstepKickCount(float walkSpeed, float softSnow)
        {
            if (walkSpeed < 0.25f) return 0;
            float pace = Mathf.InverseLerp(0.25f, 5.5f, walkSpeed);
            return Mathf.Clamp(Mathf.RoundToInt(2f + pace * 4f + Mathf.Clamp01(softSnow) * 3f), 2, 9);
        }

        /// <summary>
        /// Advances a fractional particle accumulator and returns a strictly bounded whole count
        /// to emit this frame, preventing hitch spikes from flooding the particle buffer.
        /// </summary>
        public static int ConsumePending(ref float pending, float ratePerSecond, float dt, int maxPerFrame)
        {
            if (ratePerSecond <= 0f || dt <= 0f || maxPerFrame <= 0) return 0;
            pending += ratePerSecond * Mathf.Min(dt, 0.1f);
            int emit = Mathf.FloorToInt(pending);
            if (emit <= 0) return 0;
            pending -= emit;
            if (emit > maxPerFrame)
            {
                emit = maxPerFrame;
                pending = Mathf.Min(pending, 1f);
            }
            return emit;
        }

        /// <summary>Strict particle budget: lighter cap on mobile platforms.</summary>
        public static int ParticleBudget(int desktopMax, bool lightPlatform) =>
            lightPlatform ? Mathf.Max(32, Mathf.RoundToInt(desktopMax * 0.52f)) : Mathf.Max(32, desktopMax);
    }
}
