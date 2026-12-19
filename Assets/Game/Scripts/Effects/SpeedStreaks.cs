using UnityEngine;

namespace Mountain
{
    /// <summary>Snow flecks rushing past the camera, more of them the faster you go.</summary>
    public class SpeedStreaks : MonoBehaviour
    {
        public RiderMotor target;
        public Material material;
        public float startSpeed = 8f, fullSpeed = 24f, maxPerSecond = 150f;

        static readonly int NightId = Shader.PropertyToID("_MountainNight");

        ParticleSystem streaks;
        float pending;

        void Start()
        {
            // Local space: the flecks live in front of the lens and move toward it.
            streaks = ParticleFactory.Create("Speed Streaks", transform, material, 150, 0f,
                                             ParticleSystemSimulationSpace.Local);
            var renderer = streaks.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.Stretch;
            renderer.velocityScale = 0.045f;
            renderer.lengthScale = 1f;

            // They are born in mid-air in front of the lens: fade them in, or each one pops on.
            var fade = streaks.colorOverLifetime;
            fade.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                             new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.2f), new GradientAlphaKey(0.7f, 0.6f), new GradientAlphaKey(0f, 1f) });
            fade.color = gradient;
        }

        void LateUpdate()
        {
            if (!target || !target.Body || !streaks) return;
            float speed = target.Body.linearVelocity.magnitude;
            float amount = target.Crashed || target.Carried ? 0f : Mathf.InverseLerp(startSpeed, fullSpeed, speed);
            int emitCount = SnowSprayPhysics.ConsumePending(ref pending, amount * maxPerSecond, Time.deltaTime, 8);
            if (emitCount <= 0) return;

            // A side wind blows them across the view; at night flecks dim so they never glow.
            var drift = transform.InverseTransformDirection(target.Wind) * 0.7f;
            drift.z = 0f;
            float night = Mathf.Clamp01(Shader.GetGlobalFloat(NightId));
            var tint = Color.Lerp(Color.white, new Color(0.45f, 0.52f, 0.7f), night);

            for (int i = 0; i < emitCount; i++)
            {
                // A ring around the view, leaving the middle (and the rider) clear.
                float angle = Random.Range(0f, Mathf.PI * 2f);
                float radius = Random.Range(2.5f, 7f);
                tint.a = 0.28f + 0.44f * amount;
                streaks.Emit(new ParticleSystem.EmitParams
                {
                    position = new Vector3(Mathf.Cos(angle) * radius * 1.4f, Mathf.Sin(angle) * radius, Random.Range(7f, 14f)),
                    velocity = new Vector3(drift.x, drift.y, -speed * Random.Range(1.3f, 1.7f)),
                    startSize = Random.Range(0.012f, 0.030f),
                    startLifetime = Random.Range(0.25f, 0.45f),
                    startColor = tint
                }, 1);
            }
        }
    }
}
