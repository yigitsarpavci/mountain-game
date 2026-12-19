using UnityEngine;

namespace Mountain
{
    /// <summary>
    /// Pure cold-smoke wake maths and fixed-size 3D cloud-volume tracker for deep-powder plumes
    /// hanging behind the rider. Zero per-frame allocations, directly unit-testable.
    /// </summary>
    public static class PowderCloudPhysics
    {
        /// <summary>
        /// Emission rate (plume puffs/s) for the tall, buoyant cold-smoke cloud hanging behind
        /// a rider carving or straight-lining through deep powder. Zero on groomed snow.
        /// </summary>
        public static float WakeRate(float speed, float edge, float leanNorm, float brakeAmount,
                                     float sinkDepth, float deepPowder)
        {
            if (deepPowder < 0.18f || sinkDepth < 0.06f || speed < 2.0f) return 0f;

            float p = Mathf.InverseLerp(0.18f, 0.72f, Mathf.Clamp01(deepPowder));
            float sunk = Mathf.InverseLerp(0.06f, 0.36f, sinkDepth);
            float pace = Mathf.InverseLerp(2.0f, 18f, speed);
            float energy = Mathf.Clamp01(Mathf.Max(Mathf.Abs(edge) * 0.85f, Mathf.Abs(leanNorm))
                                         + Mathf.Clamp01(brakeAmount) * 0.85f);
            // Continuous hanging trail even when planing straight, billowing thick on turns and slashes.
            return p * sunk * pace * (0.42f + 0.95f * energy) * 26f;
        }

        /// <summary>
        /// Cold-smoke lifetime (seconds): hangs in the air for 2.6-4.8 s behind the rider.
        /// </summary>
        public static float WakeLifetime(float deepPowder, float energy)
        {
            float p = Mathf.Clamp01(deepPowder);
            float e = Mathf.Clamp01(energy);
            return Mathf.Lerp(2.6f, 4.8f, Mathf.Clamp01(p * 0.65f + e * 0.35f));
        }

        /// <summary>
        /// Initial puff diameter (m) before buoyant expansion (grows ~3x over lifetime into 2-3.5 m billows).
        /// </summary>
        public static float WakeStartSize(float deepPowder, float energy)
        {
            float p = Mathf.Clamp01(deepPowder);
            float e = Mathf.Clamp01(energy);
            return Mathf.Lerp(0.50f, 1.05f, Mathf.Clamp01(p * 0.6f + e * 0.4f));
        }

        /// <summary>
        /// Lit cold-smoke vertex tint: sunlit plumes glow bright crisp white, shaded plumes
        /// shift cool slate-blue instead of glowing unlit white, warming at dusk and dimming at night.
        /// </summary>
        public static Color CloudShadeColor(float sunLit, float night, float duskMix, float alpha)
        {
            var sunlit = new Color(0.98f, 0.99f, 1f, 1f);
            var shaded = new Color(0.64f, 0.73f, 0.86f, 1f);
            var day = Color.Lerp(shaded, sunlit, Mathf.Clamp01(sunLit));
            var dusk = Color.Lerp(day, new Color(day.r * 1.02f, day.g * 0.88f, day.b * 0.80f, 1f), Mathf.Clamp01(duskMix));
            var final = Color.Lerp(dusk, new Color(0.45f, 0.54f, 0.72f, 1f), Mathf.Clamp01(night));
            final.a = Mathf.Clamp01(alpha);
            return final;
        }
    }

    /// <summary>
    /// Fixed-capacity ring buffer of recent hanging cold-smoke cloud anchors so the camera
    /// whiteout can detect physically passing through a rider's hanging powder plume in O(16)
    /// time with zero heap allocations.
    /// </summary>
    public sealed class CloudWakeVolume
    {
        public const int Capacity = 16;

        struct Anchor
        {
            public bool Active;
            public Vector3 Center;
            public float Radius;
            public float BornAt;
            public float Lifetime;
            public float Strength;
        }

        readonly Anchor[] anchors = new Anchor[Capacity];
        int cursor;

        public void Record(Vector3 center, float radius, float now, float lifetime, float strength)
        {
            anchors[cursor] = new Anchor
            {
                Active = true,
                Center = center,
                Radius = Mathf.Max(0.5f, radius),
                BornAt = now,
                Lifetime = Mathf.Max(0.25f, lifetime),
                Strength = Mathf.Clamp01(strength)
            };
            cursor = (cursor + 1) % Capacity;
        }

        /// <summary>
        /// Returns 0..1 hanging cold-smoke density at <paramref name="worldPos"/> at timestamp <paramref name="now"/>.
        /// </summary>
        public float SampleDensity(Vector3 worldPos, float now)
        {
            float sum = 0f;
            for (int i = 0; i < Capacity; i++)
            {
                var a = anchors[i];
                if (!a.Active) continue;
                float age = now - a.BornAt;
                if (age < 0f || age >= a.Lifetime) continue;

                float lifeFrac = age / a.Lifetime;
                // Cloud expands slightly as it billows and fades out smoothly in its second half.
                float r = a.Radius * Mathf.Lerp(0.85f, 1.45f, lifeFrac);
                float d2 = (worldPos - a.Center).sqrMagnitude;
                if (d2 >= r * r) continue;

                float radial = 1f - Mathf.Sqrt(d2) / r;
                float ageFade = lifeFrac < 0.12f
                    ? lifeFrac / 0.12f
                    : Mathf.Clamp01(1f - (lifeFrac - 0.12f) / 0.88f);
                sum += radial * radial * ageFade * a.Strength;
            }
            return Mathf.Clamp01(sum);
        }

        public void Clear()
        {
            for (int i = 0; i < Capacity; i++) anchors[i].Active = false;
            cursor = 0;
        }
    }

    /// <summary>
    /// Dedicated buoyant cold-smoke particle trail hanging behind a rider in deep powder.
    /// Uses <c>Mountain/SnowParticle</c> for hemisphere/sun forward-scatter shading and cool
    /// shadow bottoms so clouds never glow flat white in shade or at night. Zero per-frame allocs.
    /// </summary>
    public sealed class PowderCloudTrail
    {
        const int MaxPerFrame = 8;

        readonly ParticleSystem cloudSystem;
        readonly Material cloudMat;
        readonly bool ownsMaterial;
        readonly CloudWakeVolume volume = new();
        ParticleSystem.ForceOverLifetimeModule forceMod;

        float pending;
        float anchorCooldown;

        public CloudWakeVolume Volume => volume;

        public PowderCloudTrail(Transform parent, Material fallbackMaterial, bool lightPlatform)
        {
            var shader = Shader.Find("Mountain/SnowParticle");
            if (shader)
            {
                cloudMat = new Material(shader) { name = "PowderColdSmokeRuntime" };
                if (cloudMat.HasProperty("_BaseMap")) cloudMat.SetTexture("_BaseMap", SnowSpriteTexture.Puff);
                if (cloudMat.HasProperty("_BaseColor")) cloudMat.SetColor("_BaseColor", new Color(0.96f, 0.98f, 1f, 1f));
                ownsMaterial = true;
            }
            else if (fallbackMaterial)
            {
                cloudMat = new Material(fallbackMaterial) { name = "PowderColdSmokeFallback" };
                if (cloudMat.HasProperty("_BaseMap")) cloudMat.SetTexture("_BaseMap", SnowSpriteTexture.Puff);
                ownsMaterial = true;
            }

            // Very low gravity + strong drag so puffs shed rider speed quickly and hang behind the rider.
            cloudSystem = ParticleFactory.CreateSnow(
                "Powder Hanging Cloud",
                parent,
                cloudMat ? cloudMat : fallbackMaterial,
                lightPlatform ? 130 : 280,
                gravity: 0.035f,
                velocityLimit: 0.35f,
                dragDampen: 0.16f,
                startScale: 0.58f,
                midScale: 1.85f,
                endScale: 3.05f,
                turbulence: 0.60f,
                spinSpeed: 0.95f);

            // Soft long-hanging alpha envelope: quick bloom, long hang, gentle fade.
            var fade = cloudSystem.colorOverLifetime;
            fade.enabled = true;
            var grad = new Gradient();
            grad.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[]
                {
                    new GradientAlphaKey(0f, 0f),
                    new GradientAlphaKey(0.92f, 0.10f),
                    new GradientAlphaKey(0.76f, 0.52f),
                    new GradientAlphaKey(0.32f, 0.80f),
                    new GradientAlphaKey(0f, 1f)
                });
            fade.color = grad;

            forceMod = cloudSystem.forceOverLifetime;
            crystals = new PowderCrystals(parent);
        }

        PowderCrystals crystals;

        public void UpdateWind(Vector3 wind)
        {
            crystals?.Tick(Time.deltaTime);
            // Buoyant cold smoke drifts clearly with the wind and settles very slowly.
            forceMod.x = wind.x * 0.65f;
            forceMod.y = wind.y * 0.45f;
            forceMod.z = wind.z * 0.65f;
        }

        public void Clear()
        {
            pending = 0f;
            anchorCooldown = 0f;
            volume.Clear();
            if (cloudSystem) cloudSystem.Clear();
            crystals?.Clear();
        }

        public void Destroy()
        {
            volume.Clear();
            if (ownsMaterial && cloudMat) UnityEngine.Object.Destroy(cloudMat);
            if (cloudSystem) UnityEngine.Object.Destroy(cloudSystem.gameObject);
            crystals?.Destroy();
        }

        /// <summary>
        /// Emits the billowing cold-smoke wake hanging behind the rider while carving/riding deep powder.
        /// </summary>
        public void EmitWake(RiderMotor motor, Vector3 surfacePoint, float deepPowder, float leanNorm,
                             float turnSign, float sunLit, float night, float duskMix, float dt)
        {
            if (!cloudSystem || !motor || dt <= 0f) return;

            float speed = motor.Body ? motor.Body.linearVelocity.magnitude : 0f;
            float edge = motor.IsSliding ? motor.Edge : 0f;
            float brake = motor.IsSliding ? motor.BrakeAmount : 0f;
            float sink = motor.IsSliding ? motor.SinkDepth : 0f;

            float rate = PowderCloudPhysics.WakeRate(speed, edge, leanNorm, brake, sink, deepPowder);
            crystals?.Drive(surfacePoint, motor.GroundNormal, rate, sunLit, night, dt);
            int count = SnowSprayPhysics.ConsumePending(ref pending, rate, dt, MaxPerFrame);
            if (count <= 0) return;

            var up = motor.GroundNormal;
            var vel = motor.Body.linearVelocity;
            var travel = Vector3.ProjectOnPlane(vel, up);
            var back = travel.sqrMagnitude > 0.25f ? -travel.normalized : -motor.visual.forward;
            var outward = turnSign != 0f
                ? motor.visual.right * -Mathf.Sign(turnSign)
                : motor.visual.right * (UnityEngine.Random.value < 0.5f ? -1f : 1f);

            float energy = Mathf.Clamp01(Mathf.Max(Mathf.Abs(edge), Mathf.Abs(leanNorm)) + brake * 0.85f);
            float baseLife = PowderCloudPhysics.WakeLifetime(deepPowder, energy);
            float baseSize = PowderCloudPhysics.WakeStartSize(deepPowder, energy);

            for (int i = 0; i < count; i++)
            {
                // Spawn just behind the skis/boots and rise upward so the plume billows up behind the rider.
                var origin = surfacePoint
                             + back * UnityEngine.Random.Range(0.25f, 1.35f)
                             + outward * UnityEngine.Random.Range(-0.45f, 0.95f)
                             + up * UnityEngine.Random.Range(0.18f, 0.72f);

                // Minimal forward carry so the cloud detaches and hangs behind the rider's path.
                var driftVel = vel * UnityEngine.Random.Range(0.03f, 0.14f)
                               + up * UnityEngine.Random.Range(0.55f, 1.65f + 0.95f * energy)
                               + outward * UnityEngine.Random.Range(0.25f, 1.45f * (0.4f + energy))
                               + UnityEngine.Random.insideUnitSphere * 0.45f;

                float alpha = UnityEngine.Random.Range(0.18f, 0.34f + 0.10f * energy);
                var emit = new ParticleSystem.EmitParams
                {
                    position = origin,
                    velocity = driftVel,
                    startSize = baseSize * UnityEngine.Random.Range(0.82f, 1.25f),
                    startLifetime = baseLife * UnityEngine.Random.Range(0.82f, 1.18f),
                    rotation = UnityEngine.Random.Range(0f, 360f),
                    startColor = PowderCloudPhysics.CloudShadeColor(sunLit, night, duskMix, alpha)
                };
                cloudSystem.Emit(emit, 1);
            }

            // Record a wake-volume anchor periodically so the camera detects riding/swinging into the cloud.
            anchorCooldown -= dt;
            if (anchorCooldown <= 0f)
            {
                anchorCooldown = 0.24f;
                var anchorPos = surfacePoint + back * 0.9f + up * (1.1f + 0.55f * energy);
                volume.Record(anchorPos, Mathf.Lerp(2.1f, 3.6f, energy), Time.time, baseLife * 0.75f, 0.55f + 0.45f * energy);
            }
        }

        /// <summary>
        /// Erupts a tall hanging cold-smoke cloud on deep-powder landings (and records a strong
        /// engulfing wake volume around the impact point).
        /// </summary>
        public void EmitLandingPlume(Vector3 point, Vector3 up, Vector3 riderVel, float impact,
                                     float deepPowder, float sunLit, float night, float duskMix)
        {
            if (!cloudSystem || deepPowder < 0.20f) return;

            float strength = Mathf.Clamp01(Mathf.InverseLerp(2.0f, 10.5f, impact) * Mathf.Clamp01(deepPowder));
            int count = Mathf.Clamp(Mathf.RoundToInt(8f + strength * 14f), 6, 22);
            float baseLife = PowderCloudPhysics.WakeLifetime(deepPowder, strength);
            float baseSize = PowderCloudPhysics.WakeStartSize(deepPowder, strength) * 1.12f;

            for (int i = 0; i < count; i++)
            {
                var ring = UnityEngine.Random.insideUnitCircle;
                var dir = new Vector3(ring.x, 0f, ring.y);
                var emit = new ParticleSystem.EmitParams
                {
                    position = point + dir * UnityEngine.Random.Range(0.15f, 1.15f) + up * UnityEngine.Random.Range(0.2f, 0.85f),
                    velocity = dir * UnityEngine.Random.Range(0.6f, 2.2f + 1.4f * strength)
                               + up * UnityEngine.Random.Range(1.1f, 2.6f + 1.5f * strength)
                               + riderVel * UnityEngine.Random.Range(0.06f, 0.18f),
                    startSize = baseSize * UnityEngine.Random.Range(0.85f, 1.35f),
                    startLifetime = baseLife * UnityEngine.Random.Range(0.85f, 1.20f),
                    rotation = UnityEngine.Random.Range(0f, 360f),
                    startColor = PowderCloudPhysics.CloudShadeColor(sunLit, night, duskMix, UnityEngine.Random.Range(0.24f, 0.44f))
                };
                cloudSystem.Emit(emit, 1);
            }

            volume.Record(point + up * 1.35f, Mathf.Lerp(2.8f, 4.6f, strength), Time.time, baseLife * 0.85f, 0.85f);
        }

        public float SampleCameraDensity(Vector3 camPos) => volume.SampleDensity(camPos, Time.time);
    }
}
