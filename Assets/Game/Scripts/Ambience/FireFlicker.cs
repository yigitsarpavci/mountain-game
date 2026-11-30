using UnityEngine;

namespace Mountain
{
    /// <summary>A fire's light leaps and sinks, and leans a little, as flames do.</summary>
    public class FireFlicker : MonoBehaviour
    {
        Light glow;
        float steady, seed;
        Vector3 home;

        /// <summary>Gives every fire in the scene its flicker.</summary>
        public static void LightAll()
        {
            foreach (var light in FindObjectsByType<Light>(FindObjectsInactive.Include))
                if (light.name == "Fire Light" && !light.GetComponent<FireFlicker>())
                    light.gameObject.AddComponent<FireFlicker>();
        }

        void Awake()
        {
            glow = GetComponent<Light>();
            steady = glow.intensity;
            home = transform.localPosition;
            seed = Random.value * 50f;
        }

        void Update()
        {
            if (!glow.enabled) return;
            float t = Time.time;
            float slow = Mathf.PerlinNoise(t * 2.1f, seed), quick = Mathf.PerlinNoise(seed, t * 9f);
            glow.intensity = steady * (0.62f + 0.5f * slow + 0.26f * quick);
            transform.localPosition = home + new Vector3(slow - 0.5f, (quick - 0.5f) * 0.5f, quick - slow) * 0.09f;
        }
    }
}
