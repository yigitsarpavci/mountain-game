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

        void Awake()
        {
            nearest = new int[lights.Length];
            distance = new float[lights.Length];
        }

        void LateUpdate()
        {
            float night = environment.Current.Night;
            bool on = night > 0.05f;
            foreach (var lamp in lights)
            {
                if (lamp.enabled != on) lamp.enabled = on;
                lamp.intensity = 140f * night;
            }
            if (!on || (refresh -= Time.deltaTime) > 0f) return;
            refresh = 0.25f;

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
                if (nearest[i] < 0) continue;
                var head = heads[nearest[i]];
                lights[i].transform.SetPositionAndRotation(head, Quaternion.LookRotation(aims[nearest[i]] - head));
            }
        }
    }
}
