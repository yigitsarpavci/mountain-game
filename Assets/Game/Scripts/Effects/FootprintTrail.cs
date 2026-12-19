using UnityEngine;

namespace Mountain
{
    /// <summary>
    /// Depressed boot prints, hoof cups and stamped ski/board trenches in the snow. Each print
    /// carries a centre vertex, unit-disc UVs and lateral tangent so the track shader sculpts
    /// shadowed concave walls and a soft pushed-snow rim. Oldest prints are reused once full.
    /// </summary>
    public class FootprintTrail
    {
        const int DefaultPrints = 700, Corners = 8, VertsPerPrint = Corners + 1;
        const float Lift = 0.011f;

        // The outline of a boot sole: x = sideways, y = along the foot, in metres.
        static readonly Vector2[] Sole =
        {
            new(-0.055f, -0.15f), new(-0.08f, -0.09f), new(-0.085f, 0.07f), new(-0.05f, 0.16f),
            new(0.05f, 0.16f), new(0.085f, 0.07f), new(0.08f, -0.09f), new(0.055f, -0.15f)
        };

        static readonly Vector2[] SoleUvs = BuildSoleUvs();

        readonly int capacity;
        readonly bool autoFlush;
        readonly Mesh mesh;
        readonly GameObject owner;
        readonly Vector3[] vertices;
        readonly Vector3[] normals;
        readonly Vector4[] tangents;
        int next;
        bool dirty;

        public int Count { get; private set; }

        static Vector2[] BuildSoleUvs()
        {
            var uvs = new Vector2[Corners];
            for (int c = 0; c < Corners; c++)
                uvs[c] = TrackGeometry.SoleRimUv(Sole[c], 0.085f, 0.16f);
            return uvs;
        }

        public FootprintTrail(string name, Material material, int capacity = DefaultPrints, bool autoFlush = true)
        {
            this.capacity = capacity;
            this.autoFlush = autoFlush;
            vertices = new Vector3[capacity * VertsPerPrint];
            normals = new Vector3[capacity * VertsPerPrint];
            tangents = new Vector4[capacity * VertsPerPrint];
            var uvs = new Vector2[capacity * VertsPerPrint];
            owner = new GameObject(name);
            mesh = new Mesh { name = name };
            mesh.MarkDynamic();
            var triangles = new int[capacity * Corners * 3];
            int t = 0;
            for (int p = 0; p < capacity; p++)
            {
                int first = p * VertsPerPrint;
                uvs[first] = Vector2.zero;
                for (int c = 0; c < Corners; c++)
                {
                    uvs[first + 1 + c] = SoleUvs[c];
                    triangles[t++] = first;
                    triangles[t++] = first + 1 + c;
                    triangles[t++] = first + 1 + (c + 1) % Corners;
                }
            }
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
            float rightLen = right.magnitude;
            right = rightLen > 1e-5f ? right / rightLen : Vector3.right;

            float depth = TrackGeometry.StampDepth(width, length);
            var tangent = new Vector4(right.x, right.y, right.z, depth);
            var centre = point + normal * Lift;
            float visualW = width * TrackGeometry.PrintVisualScale;
            float visualL = length * TrackGeometry.PrintVisualScale;

            int first = next * VertsPerPrint;
            vertices[first] = centre;
            normals[first] = normal;
            tangents[first] = tangent;
            // Big marks (a crash scrape is a metre across) would lie as a flat plate: on a slope or over a
            // crease of the terrain mesh one side sinks under the snow and the depth test cuts a jagged
            // dark edge into it. Each corner is draped onto the snow instead (ground on the Terrain layer).
            float reach = Mathf.Max(visualW * 0.09f, visualL * 0.17f);
            bool drape = reach > 0.2f;
            for (int c = 0; c < Corners; c++)
            {
                int idx = first + 1 + c;
                var corner = centre + right * (Sole[c].x * visualW) + along * (Sole[c].y * visualL);
                if (drape && SnowSurface.Raycast(corner + normal * 0.6f, -normal, out var hit, 1.2f))
                    corner = hit.point + normal * Lift;
                vertices[idx] = corner;
                normals[idx] = normal;
                tangents[idx] = tangent;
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
            mesh.tangents = tangents;
        }

        public void Clear()
        {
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
