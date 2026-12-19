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
            Kindle();
        }

        static Mesh fire;
        static Material flames;

        /// <summary>The flames, embers, sparks and smoke, under the light at the height of the hearth.</summary>
        void Kindle()
        {
            var shader = Shader.Find("Mountain/Flame");
            if (!shader) return;
            if (!flames) flames = new Material(shader) { name = "Flames", hideFlags = HideFlags.HideAndDontSave };
            if (!fire) fire = FireMesh();
            var hearth = new GameObject("Flames");
            hearth.transform.SetParent(transform.parent, false);
            hearth.transform.localPosition = new Vector3(home.x, 0f, home.z);
            hearth.AddComponent<MeshFilter>().sharedMesh = fire;
            var drawn = hearth.AddComponent<MeshRenderer>();
            drawn.sharedMaterial = flames;
            drawn.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            drawn.receiveShadows = false;
        }

        /// <summary>One quad each for the bed of embers, the tongues of flame, the sparks and the puffs of smoke.</summary>
        static Mesh FireMesh()
        {
            var at = new System.Collections.Generic.List<Vector3>();
            var corner = new System.Collections.Generic.List<Vector2>();
            var shape = new System.Collections.Generic.List<Vector4>();
            var index = new System.Collections.Generic.List<int>();
            var random = new System.Random(12);
            float R() => (float)random.NextDouble();
            void Quad(Vector3 where, float wide, float tall, float own, float kind)
            {
                int n = at.Count;
                for (int i = 0; i < 4; i++)
                {
                    at.Add(where);
                    corner.Add(new Vector2(i == 1 || i == 2 ? 1f : -1f, i >= 2 ? 1f : 0f));
                    shape.Add(new Vector4(wide, tall, own, kind));
                }
                index.AddRange(new[] { n, n + 1, n + 2, n, n + 2, n + 3 });
            }
            Quad(new Vector3(0f, 0.09f, 0f), 0.6f, 0.6f, 0.3f, 3f);
            for (int i = 0; i < 4; i++)
            {
                float a = i * 2.2f;
                Quad(new Vector3(Mathf.Sin(a) * 0.1f, 1.0f, Mathf.Cos(a) * 0.1f), 0.28f, 0.56f, (i + R() * 0.5f) / 4f, 2f);
            }
            for (int i = 0; i < 9; i++)
            {
                // The tall ones in the middle, licking smaller round the logs.
                float a = i * 2.4f, off = 0.07f + 0.034f * i;
                Quad(new Vector3(Mathf.Sin(a) * off, 0.1f, Mathf.Cos(a) * off), Mathf.Lerp(0.34f, 0.17f, i / 8f), Mathf.Lerp(1.12f, 0.46f, i / 8f) * (0.88f + 0.24f * R()), R(), 0f);
            }
            for (int i = 0; i < 16; i++) Quad(new Vector3(0f, 0.35f, 0f), 0.008f + 0.007f * R(), 0.02f + 0.016f * R(), R(), 1f);
            var mesh = new Mesh { name = "Fire", hideFlags = HideFlags.HideAndDontSave };
            mesh.SetVertices(at);
            mesh.SetUVs(0, corner);
            mesh.SetUVs(1, shape);
            mesh.SetTriangles(index, 0, false);
            mesh.bounds = new Bounds(new Vector3(0f, 1.6f, 0f), new Vector3(2.4f, 3.6f, 2.4f));
            return mesh;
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
