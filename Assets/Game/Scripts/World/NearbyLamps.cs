using UnityEngine;

namespace Mountain
{
    /// <summary>
    /// The snow is lit from a texture, which does nothing for the rider, trees or lifts.
    /// A handful of real lights hop to the posts nearest the rider to light those.
    /// </summary>
    public class NearbyLamps : MonoBehaviour
    {
        public RiderMotor rider;
        public EnvironmentController environment;
        public Light[] lights;
        public Vector3[] heads;         // world positions of all lamp heads
        public Vector3[] aims;

        int[] nearest;
        float[] distance;
        float refresh;
        bool wasOn;

        void Awake()
        {
            int count = lights != null ? lights.Length : 0;
            nearest = new int[count];
            distance = new float[count];
        }

        void LateUpdate()
        {
            if (!environment || lights == null || lights.Length == 0) return;
            float glow = PisteLighting.LampGlow(environment.Current.Night);
            bool on = glow > 0.005f;
            var tint = PisteLighting.LampColor(glow);
            float intensity = 140f * glow;
            for (int i = 0; i < lights.Length; i++)
            {
                var lamp = lights[i];
                if (!lamp) continue;
                bool active = on && (nearest == null || i >= nearest.Length || nearest[i] >= 0 || !wasOn);
                if (lamp.enabled != active) lamp.enabled = active;
                if (active)
                {
                    if (lamp.intensity != intensity) lamp.intensity = intensity;
                    if (lamp.color != tint) lamp.color = tint;
                }
            }
            if (!on)
            {
                wasOn = false;
                return;
            }
            // Snap immediately to the closest posts as soon as lamps begin fading on at dusk.
            if (!wasOn)
            {
                wasOn = true;
                refresh = 0f;
            }
            if (!rider || heads == null || heads.Length == 0 || (refresh -= Time.deltaTime) > 0f) return;
            refresh = 0.25f;

            if (nearest == null || nearest.Length != lights.Length)
            {
                nearest = new int[lights.Length];
                distance = new float[lights.Length];
            }

            // Keep the closest few, in order, without allocating.
            for (int i = 0; i < nearest.Length; i++) { nearest[i] = -1; distance[i] = float.MaxValue; }
            var at = rider.transform.position;
            for (int h = 0; h < heads.Length; h++)
            {
                float d = (heads[h] - at).sqrMagnitude;
                for (int slot = 0; slot < nearest.Length; slot++)
                {
                    if (d >= distance[slot]) continue;
                    for (int k = nearest.Length - 1; k > slot; k--) { nearest[k] = nearest[k - 1]; distance[k] = distance[k - 1]; }
                    nearest[slot] = h;
                    distance[slot] = d;
                    break;
                }
            }
            for (int i = 0; i < lights.Length; i++)
            {
                var lamp = lights[i];
                if (!lamp) continue;
                if (nearest[i] < 0)
                {
                    lamp.enabled = false;
                    continue;
                }
                var head = heads[nearest[i]];
                lamp.transform.SetPositionAndRotation(head, Quaternion.LookRotation(aims[nearest[i]] - head));
            }
        }
    }
}
