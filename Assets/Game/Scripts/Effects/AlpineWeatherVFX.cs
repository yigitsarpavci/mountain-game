using UnityEngine;

namespace Mountain
{
    /// <summary>
    /// Particle-driven alpine atmosphere effects managed by EnvironmentController:
    /// - Wind-gust spindrift plumes streaming off exposed ridges and crests
    /// - Blizzard whiteout billowing snow-veil puffs rushing across the wind
    /// - Cold-air breath condensation puffs at high altitude and night (stronger when stopped)
    /// Zero per-frame heap allocations.
    /// </summary>
    public class AlpineWeatherVFX : MonoBehaviour
    {
        ParticleSystem ridgePlumes, whiteoutVeil, breathVapour;
        Material puffMat;
        RiderAnimator cachedAnimator;
        RiderMotor cachedFor;

        float ridgePending, whiteoutPending, breathPending, breathCycle;

        public static AlpineWeatherVFX Create(Transform parent, Material baseParticleMaterial)
        {
            var go = new GameObject("Alpine Weather VFX");
            go.transform.SetParent(parent, false);
            var vfx = go.AddComponent<AlpineWeatherVFX>();
            vfx.Build(baseParticleMaterial);
            return vfx;
        }

        void Build(Material baseParticleMaterial)
        {
            if (!baseParticleMaterial) return;
            puffMat = new Material(baseParticleMaterial) { name = "AlpineWeatherPuffRuntime" };
            puffMat.SetTexture(Shader.PropertyToID("_BaseMap"), SnowSpriteTexture.Puff);

            ridgePlumes = ParticleFactory.CreateSnow(
                "Ridge Spindrift Plumes", transform, puffMat, 900,
                gravity: -0.02f, velocityLimit: 24f, dragDampen: 0.05f,
                startScale: 0.45f, midScale: 1.35f, endScale: 2.1f,
                turbulence: 0.55f, spinSpeed: 0.8f);

            whiteoutVeil = ParticleFactory.CreateSnow(
                "Whiteout Veil", transform, puffMat, 320,
                gravity: 0f, velocityLimit: 28f, dragDampen: 0.04f,
                startScale: 0.7f, midScale: 1.25f, endScale: 1.7f,
                turbulence: 0.4f, spinSpeed: 0.4f);

            breathVapour = ParticleFactory.CreateSnow(
                "Cold Breath Vapour", transform, puffMat, 180,
                gravity: -0.06f, velocityLimit: 1.6f, dragDampen: 0.14f,
                startScale: 0.25f, midScale: 0.95f, endScale: 1.85f,
                turbulence: 0.18f, spinSpeed: 0.6f);
        }

        public void ClearAll()
        {
            if (ridgePlumes) ridgePlumes.Clear();
            if (whiteoutVeil) whiteoutVeil.Clear();
            if (breathVapour) breathVapour.Clear();
        }

        public void Step(Transform eye, RiderMotor rider, in SkyState sky, Vector3 localWind,
                         float localAirTempC, float altitudeM, Color snowTint, bool indoors)
        {
            if (indoors || !eye) return;
            float dt = Time.deltaTime;
            if (dt <= 0f) return;

            EmitRidgeSpindrift(eye, localWind, altitudeM, snowTint, dt);
            EmitWhiteoutVeil(eye, rider, sky, localWind, snowTint, dt);
            // Breath vapour is drawn by RiderRealismEffects.StepBreath (in step with the body's
            // breathing). Emitting it here as well doubled the cloud, so this one stays off.
        }

        /// <summary>
        /// Probes terrain convexity ahead/around the camera and launches blowing spindrift
        /// ribbons off exposed ridges and high shoulders during wind gusts.
        /// </summary>
        void EmitRidgeSpindrift(Transform eye, Vector3 wind, float altitudeM, Color tint, float dt)
        {
            if (!ridgePlumes) return;
            float windMag = new Vector2(wind.x, wind.z).magnitude;
            float altBoost = AlpineAtmosphere.AltitudeWindMultiplier(altitudeM);
            float gustStrength = Mathf.InverseLerp(3.2f, 13.5f, windMag) * altBoost;
            if (gustStrength <= 0.02f) return;

            int probes = SnowSprayPhysics.ConsumePending(ref ridgePending, 75f * gustStrength * gustStrength, dt, 18);
            if (probes <= 0) return;

            var flatFwd = new Vector3(eye.forward.x, 0f, eye.forward.z);
            if (flatFwd.sqrMagnitude > 1e-4f) flatFwd.Normalize();
            else flatFwd = Vector3.forward;
            var flatRight = new Vector3(flatFwd.z, 0f, -flatFwd.x);

            Color plumeColor = new Color(tint.r, tint.g, tint.b, Mathf.Lerp(0.18f, 0.36f, Mathf.Clamp01(gustStrength)));
            for (int i = 0; i < probes; i++)
            {
                float ahead = Random.Range(8f, 68f);
                float side = Random.Range(-48f, 48f);
                var samplePos = eye.position + flatFwd * ahead + flatRight * side;

                float cy = MountainShape.Height(samplePos.x, samplePos.z);
                const float r = 12f;
                float exposure = AlpineAtmosphere.RidgeExposure(
                    cy,
                    MountainShape.Height(samplePos.x, samplePos.z + r),
                    MountainShape.Height(samplePos.x, samplePos.z - r),
                    MountainShape.Height(samplePos.x + r, samplePos.z),
                    MountainShape.Height(samplePos.x - r, samplePos.z),
                    r);

                // Even moderately exposed shoulders blow spindrift in a hard gust; sharp ridges blow first.
                if (exposure < Random.Range(0.08f, 0.35f)) continue;

                var emitPos = new Vector3(samplePos.x, cy + Random.Range(0.25f, 1.3f), samplePos.z);
                float speedScale = Random.Range(1.05f, 1.65f) * (0.85f + 0.45f * exposure);
                var vel = wind * speedScale + Vector3.up * Random.Range(0.35f, 1.6f);

                ridgePlumes.Emit(new ParticleSystem.EmitParams
                {
                    position = emitPos,
                    velocity = vel,
                    startSize = Random.Range(0.65f, 1.85f) * (0.75f + 0.55f * exposure),
                    rotation = Random.Range(0f, 360f),
                    startLifetime = Random.Range(1.2f, 2.6f),
                    startColor = plumeColor
                }, 1);
            }
        }

        /// <summary>
        /// In blizzard / severe whiteout conditions, drives thick low-alpha snow-mist sheets
        /// horizontally past the camera, pulsing with squalls so visibility genuinely closes in.
        /// </summary>
        void EmitWhiteoutVeil(Transform eye, RiderMotor rider, in SkyState sky, Vector3 wind, Color tint, float dt)
        {
            if (!whiteoutVeil || sky.Whiteout <= 0.12f) return;
            float squall = 0.5f + 0.85f * Mathf.PerlinNoise(Time.time * 0.17f, 41.7f);
            float intensity = Mathf.Clamp01((sky.Whiteout - 0.12f) / 0.88f) * squall;
            int count = SnowSprayPhysics.ConsumePending(ref whiteoutPending, 42f * intensity, dt, 10);
            if (count <= 0) return;

            var riderVel = rider && rider.Body ? rider.Body.linearVelocity : Vector3.zero;
            Color veilCol = Color.Lerp(tint, sky.Sky, 0.45f);
            veilCol.a = Mathf.Lerp(0.08f, 0.24f, Mathf.Clamp01(sky.Whiteout));

            for (int i = 0; i < count; i++)
            {
                var at = eye.position + eye.forward * Random.Range(5f, 26f)
                         + eye.right * Random.Range(-15f, 15f)
                         + Vector3.up * Random.Range(-2.5f, 6.5f)
                         + riderVel * 0.4f;
                whiteoutVeil.Emit(new ParticleSystem.EmitParams
                {
                    position = at,
                    velocity = wind * Random.Range(0.85f, 1.35f) + new Vector3(0f, Random.Range(-0.8f, 0.4f), 0f),
                    startSize = Random.Range(2.2f, 5.2f),
                    rotation = Random.Range(0f, 360f),
                    startLifetime = Random.Range(1.4f, 2.6f),
                    startColor = veilCol
                }, 1);
            }
        }

        /// <summary>
        /// Emits cold-air breath vapour puffs from the rider's mouth when local air temperature
        /// drops below freezing; strongest when stopped/slow on cold mornings, at high altitude,
        /// and at night.
        /// </summary>
        void EmitColdBreath(RiderMotor rider, Vector3 wind, float localAirTempC, Color tint, float dt)
        {
            if (!breathVapour || !rider) return;
            float vapour = AlpineAtmosphere.BreathVapourStrength(localAirTempC);
            if (vapour <= 0.05f) return;

            if (cachedFor != rider)
            {
                cachedAnimator = rider.GetComponent<RiderAnimator>();
                cachedFor = rider;
            }
            if (!cachedAnimator || !cachedAnimator.head) return;

            float speed = rider.Body ? rider.Body.linearVelocity.magnitude : 0f;
            // Most visible when stopped or gliding slowly; fast wind whisks it away.
            float calmFactor = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(2.5f, 14f, speed));
            if (calmFactor <= 0.04f) return;

            // Natural breathing rhythm (~3.4 s per cycle at rest, slightly faster after movement).
            float cycleRate = Mathf.Lerp(0.29f, 0.52f, Mathf.InverseLerp(0f, 8f, speed));
            breathCycle = Mathf.Repeat(breathCycle + dt * cycleRate, 1f);
            // Exhale occupies 0.0..0.38 of each breath cycle.
            if (breathCycle > 0.38f) return;

            float exhaleEnv = Mathf.Sin(breathCycle / 0.38f * Mathf.PI);
            float rate = 34f * vapour * calmFactor * exhaleEnv;
            int puffs = SnowSprayPhysics.ConsumePending(ref breathPending, rate, dt, 6);
            if (puffs <= 0) return;

            var head = cachedAnimator.head;
            var mouth = head.TransformPoint(new Vector3(0f, -0.35f, 0.62f));
            var outDir = (head.forward + Vector3.down * 0.1f).normalized;
            var riderVel = rider.Body ? rider.Body.linearVelocity * 0.65f : Vector3.zero;
            Color col = new Color(tint.r, tint.g, tint.b, Mathf.Lerp(0.08f, 0.28f, vapour) * exhaleEnv);

            for (int i = 0; i < puffs; i++)
            {
                breathVapour.Emit(new ParticleSystem.EmitParams
                {
                    position = mouth + Random.insideUnitSphere * 0.015f,
                    velocity = riderVel + outDir * Random.Range(0.28f, 0.62f) + Vector3.up * Random.Range(0.14f, 0.32f)
                               + wind * 0.08f + Random.insideUnitSphere * 0.05f,
                    startSize = Random.Range(0.045f, 0.095f),
                    rotation = Random.Range(0f, 360f),
                    startLifetime = Random.Range(0.75f, 1.45f),
                    startColor = col
                }, 1);
            }
        }

        void OnDestroy()
        {
            if (puffMat) Destroy(puffMat);
        }
    }
}
