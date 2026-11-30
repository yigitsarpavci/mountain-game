using UnityEngine;

namespace Mountain
{
    /// <summary>Snow flecks rushing past the camera, more of them the faster you go.</summary>
    public class SpeedStreaks : MonoBehaviour
    {
        public RiderMotor target;
        public Material material;
        public float startSpeed = 8f, fullSpeed = 24f, maxPerSecond = 150f;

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
        }

        void LateUpdate()
        {
            float speed = target.Body.linearVelocity.magnitude;
            float amount = target.Crashed || target.Carried ? 0f : Mathf.InverseLerp(startSpeed, fullSpeed, speed);
            pending += amount * maxPerSecond * Time.deltaTime;
            // A side wind blows them across the view.
            var drift = transform.InverseTransformDirection(target.Wind) * 0.7f;
            drift.z = 0f;

            for (; pending >= 1f; pending -= 1f)
            {
                // A ring around the view, leaving the middle (and the rider) clear.
                var ring = Random.insideUnitCircle.normalized * Random.Range(2.5f, 7f);
                streaks.Emit(new ParticleSystem.EmitParams
                {
                    position = new Vector3(ring.x * 1.4f, ring.y, Random.Range(7f, 14f)),
                    velocity = new Vector3(drift.x, drift.y, -speed * Random.Range(1.3f, 1.7f)),
                    startSize = Random.Range(0.012f, 0.032f),
                    startLifetime = Random.Range(0.25f, 0.45f),
                    startColor = new Color(1f, 1f, 1f, 0.3f + 0.45f * amount)
                }, 1);
            }
        }
    }
}
