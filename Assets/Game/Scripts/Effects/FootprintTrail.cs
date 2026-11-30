using UnityEngine;

namespace Mountain
{
    /// <summary>Boot prints pressed into the snow. The oldest are reused once the buffer is full.</summary>
    public class FootprintTrail
    {
        const int DefaultPrints = 700, Corners = 8;
        const float Lift = 0.017f;

        // The outline of a boot sole: x = sideways, y = along the foot, in metres.
        static readonly Vector2[] Sole =
        {
            new(-0.055f, -0.15f), new(-0.08f, -0.09f), new(-0.085f, 0.07f), new(-0.05f, 0.16f),
            new(0.05f, 0.16f), new(0.085f, 0.07f), new(0.08f, -0.09f), new(0.055f, -0.15f)
        };

        readonly int capacity;
        readonly bool autoFlush;
        readonly Mesh mesh;
        readonly GameObject owner;
        readonly Vector3[] vertices;
        readonly Vector3[] normals;
        int next;
        bool dirty;

        public int Count { get; private set; }

        public FootprintTrail(string name, Material material, int capacity = DefaultPrints, bool autoFlush = true)
        {
            this.capacity = capacity;
            this.autoFlush = autoFlush;
            vertices = new Vector3[capacity * Corners];
            normals = new Vector3[capacity * Corners];
            owner = new GameObject(name);
            mesh = new Mesh { name = name };
            mesh.MarkDynamic();
            var triangles = new int[capacity * (Corners - 2) * 3];
            int t = 0;
            for (int p = 0; p < capacity; p++)
            for (int c = 1; c < Corners - 1; c++)
            {
                int first = p * Corners;
                triangles[t++] = first;
                triangles[t++] = first + c;
                triangles[t++] = first + c + 1;
            }
            mesh.vertices = vertices;
            mesh.triangles = triangles;
            mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 6000f);
            owner.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = owner.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        /// <param name="width">Scales the print sideways, so the same shape can mark a ski or a body.</param>
        /// <param name="length">Scales the print along its direction.</param>
        public void Stamp(Vector3 point, Vector3 forward, Vector3 normal, float width = 1f, float length = 1f)
        {
            var along = Vector3.ProjectOnPlane(forward, normal);
            if (along.sqrMagnitude < 1e-6f) return;
            along.Normalize();
            // No two prints are pressed quite alike. Long marks (skis, a board) keep their line.
            if (length < 2f)
            {
                along = Quaternion.AngleAxis((Rhythm.Hash(next, Count) - 0.5f) * 11f, normal) * along;
                width *= 0.92f + 0.16f * Rhythm.Hash(Count, next + 1);
                length *= 0.94f + 0.12f * Rhythm.Hash(next + 2, Count);
            }
            var right = Vector3.Cross(normal, along);
            int first = next * Corners;
            for (int c = 0; c < Corners; c++)
            {
                vertices[first + c] = point + normal * Lift + right * (Sole[c].x * width) + along * (Sole[c].y * length);
                normals[first + c] = normal;
            }
            next = (next + 1) % capacity;
            Count = Mathf.Min(Count + 1, capacity);
            dirty = true;
            if (autoFlush) Flush();
        }

        /// <summary>Uploads batched stamps to the GPU once per frame.</summary>
        public void Flush()
        {
            if (!dirty) return;
            dirty = false;
            mesh.vertices = vertices;
            mesh.normals = normals;
        }

        public void Clear()
        {
            System.Array.Clear(vertices, 0, vertices.Length);
            mesh.vertices = vertices;
            Count = next = 0;
        }

        public void Destroy()
        {
            Object.Destroy(mesh);
            Object.Destroy(owner);
        }
    }
}
