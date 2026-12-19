using UnityEngine;

namespace Mountain
{
    /// <summary>
    /// Deep boot postholes and the hole round the legs of a rider standing in powder. Each is a
    /// small 3D pit (flat floor, steep crumbly wall, thrown-up rim) built from the same cross-section
    /// as SkiTrack's trench (TrackGeometry.TrenchU/H) and shaded by SnowTrack.shader. Fixed ring
    /// buffer: the oldest pit is reused once full, nothing is allocated after construction.
    /// </summary>
    public class PostholeTrail
    {
        const int Corners = 8, DefaultPits = 220;
        const int Rings = 6;                                // outer edge, berm, crest, lip, wall, floor edge
        const int VertsPerPit = 1 + Rings * Corners;
        const float Lift = 0.011f;

        // Ring radii (0..1) run from the outer edge in to the floor edge: the right half of the trench table, reversed.
        static readonly float[] RingU = { 1f, 0.84f, 0.68f, 0.56f, 0.47f, 0.40f };
        static readonly float[] RingH = { 0f, 0.5f, 1f, 0.85f, 0.42f, 0f };

        readonly int capacity;
        readonly Mesh mesh;
        readonly GameObject owner;
        readonly Vector3[] vertices;
        readonly Vector3[] normals;
        readonly Vector4[] tangents;
        int next, stamped;
        bool dirty;

        // Age fade: a pit's rim settles lower and lower with time, as wind and snowfall soften it.
        public const float FadeAfter = 40f, FadeOver = 160f, FadeFloor = 0.15f, FadeEvery = 1.5f;
        readonly float[] born, rimOf, fadeOf;
        readonly int[] serialOf;
        float nextFade;

        /// <summary>How much of a pit's rim is left (1 fresh .. FadeFloor) at an age in seconds.</summary>
        public static float AgeFade(float age) =>
            Mathf.Lerp(1f, FadeFloor, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(FadeAfter, FadeAfter + FadeOver, age)));

        public int Count { get; private set; }

        public PostholeTrail(string name, Material material, int capacity = DefaultPits)
        {
            this.capacity = capacity;
            vertices = new Vector3[capacity * VertsPerPit];
            normals = new Vector3[capacity * VertsPerPit];
            tangents = new Vector4[capacity * VertsPerPit];
            born = new float[capacity];
            rimOf = new float[capacity];
            fadeOf = new float[capacity];
            serialOf = new int[capacity];
            var uvs = new Vector2[capacity * VertsPerPit];
            var triangles = new int[capacity * (Corners * 3 + (Rings - 1) * Corners * 6)];
            int t = 0;
            for (int p = 0; p < capacity; p++)
            {
                int first = p * VertsPerPit;
                uvs[first] = Vector2.zero;
                for (int r = 0; r < Rings; r++)
                    for (int c = 0; c < Corners; c++)
                    {
                        float a = c * Mathf.PI * 2f / Corners;
                        uvs[first + 1 + r * Corners + c] = new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * RingU[r];
                    }
                int inner = first + 1 + (Rings - 1) * Corners;
                for (int c = 0; c < Corners; c++)           // floor fan
                {
                    triangles[t++] = first;
                    triangles[t++] = inner + (c + 1) % Corners;
                    triangles[t++] = inner + c;
                }
                for (int r = 0; r < Rings - 1; r++)         // bands, outer to inner
                {
                    int o = first + 1 + r * Corners, i = o + Corners;
                    for (int c = 0; c < Corners; c++)
                    {
                        int c2 = (c + 1) % Corners;
                        triangles[t++] = o + c; triangles[t++] = i + c; triangles[t++] = o + c2;
                        triangles[t++] = o + c2; triangles[t++] = i + c; triangles[t++] = i + c2;
                    }
                }
            }
            owner = new GameObject(name);
            mesh = new Mesh { name = name };
            mesh.MarkDynamic();
            mesh.vertices = vertices;
            mesh.normals = normals;
            mesh.tangents = tangents;
            mesh.uv = uvs;
            mesh.triangles = triangles;
            mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 6000f);
            owner.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = owner.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        /// <summary>
        /// Presses one pit. halfWidth/halfLength are the outer edge of the rim (m); rim is its crest height.
        /// </summary>
        public void Stamp(Vector3 point, Vector3 forward, Vector3 normal, float halfWidth, float halfLength, float rim)
        {
            var along = Vector3.ProjectOnPlane(forward, normal);
            if (along.sqrMagnitude < 1e-6f) along = Vector3.ProjectOnPlane(Vector3.forward, normal);
            along.Normalize();
            var right = Vector3.Cross(normal, along);
            float rl = right.magnitude;
            right = rl > 1e-5f ? right / rl : Vector3.right;

            var tangent = new Vector4(right.x, right.y, right.z, TrackGeometry.PackTrench(rim));
            var centre = point + normal * Lift;
            int first = next * VertsPerPit;
            vertices[first] = centre;
            normals[first] = normal;
            tangents[first] = tangent;
            stamped++;
            born[next] = Time.time; rimOf[next] = rim; fadeOf[next] = 1f; serialOf[next] = stamped;
            for (int c = 0; c < Corners; c++)
            {
                // Each corner of the rim heaps up differently: a lumpy collar, not a ring.
                float lump = 0.6f + 0.8f * Rhythm.Hash(stamped, c);
                float angle = c * Mathf.PI * 2f / Corners;
                var dir = right * (Mathf.Cos(angle) * halfWidth) + along * (Mathf.Sin(angle) * halfLength);
                for (int r = 0; r < Rings; r++)
                {
                    float wob = r is 3 or 4 ? 1f + 0.14f * (Rhythm.Hash(c + 31, stamped + r) - 0.5f) : 1f;
                    int idx = first + 1 + r * Corners + c;
                    vertices[idx] = centre + dir * (RingU[r] * wob) + normal * (rim * RingH[r] * lump);
                    normals[idx] = normal;
                    tangents[idx] = tangent;
                }
            }
            next = (next + 1) % capacity;
            Count = Mathf.Min(Count + 1, capacity);
            dirty = true;
        }

        /// <summary>Uploads new pits to the GPU once per frame.</summary>
        public void Flush()
        {
            if (Count > 0 && Time.time >= nextFade)
            {
                nextFade = Time.time + FadeEvery;
                Settle();
            }
            if (!dirty) return;
            dirty = false;
            mesh.vertices = vertices;
            mesh.normals = normals;
            mesh.tangents = tangents;
        }

        /// <summary>Lowers the rim of pits that have aged enough to matter (a few percent), a little at a time.</summary>
        void Settle()
        {
            float now = Time.time;
            for (int p = 0; p < Count; p++)
            {
                float f = AgeFade(now - born[p]);
                if (fadeOf[p] - f < 0.04f) continue;
                int first = p * VertsPerPit;
                var normal = normals[first];
                float dropped = fadeOf[p] - f;
                for (int c = 0; c < Corners; c++)
                {
                    float lump = 0.6f + 0.8f * Rhythm.Hash(serialOf[p], c);
                    for (int r = 0; r < Rings; r++)
                        vertices[first + 1 + r * Corners + c] -= normal * (rimOf[p] * RingH[r] * lump * dropped);
                }
                float w = TrackGeometry.PackTrench(rimOf[p] * f);
                for (int v = 0; v < VertsPerPit; v++) tangents[first + v].w = w;
                fadeOf[p] = f;
                dirty = true;
            }
        }

        public void Clear()
        {
            System.Array.Clear(fadeOf, 0, fadeOf.Length);
            System.Array.Clear(vertices, 0, vertices.Length);
            mesh.vertices = vertices;
            Count = next = 0;
            dirty = false;
        }

        public void Destroy()
        {
            Object.Destroy(mesh);
            Object.Destroy(owner);
        }
    }
}
