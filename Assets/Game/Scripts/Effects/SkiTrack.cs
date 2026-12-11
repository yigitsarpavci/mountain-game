using UnityEngine;

namespace Mountain
{
    /// <summary>
    /// A sculpted snow groove left by one ski or board: a crisp trench with raised edges when
    /// carving, a wider feathered trough when skidding. Old pieces are reused once full.
    /// </summary>
    public class SkiTrack
    {
        const int Segments = 1500;
        const float Spacing = 0.18f, Lift = 0.011f;
        const int TaperPieces = 5;          // a line swells to its width over about a metre

        readonly Mesh mesh;
        readonly GameObject owner;
        readonly Vector3[] vertices = new Vector3[Segments * 4];
        readonly Vector3[] normals = new Vector3[Segments * 4];
        readonly Vector4[] tangents = new Vector4[Segments * 4];
        int next;
        bool drawing, hasPrevAxis;
        Vector3 lastPoint, lastLeft, lastRight, lastAxis;
        float width;
        int pieces;
        Vector4 lastTangent;

        public SkiTrack(string name, Material material)
        {
            owner = new GameObject(name);
            mesh = new Mesh { name = name };
            mesh.MarkDynamic();
            var uvs = new Vector2[Segments * 4];
            var triangles = new int[Segments * 6];
            for (int i = 0; i < Segments; i++)
            {
                int v = i * 4, t = i * 6;
                uvs[v] = new Vector2(-1f, 0f);
                uvs[v + 1] = new Vector2(1f, 0f);
                uvs[v + 2] = new Vector2(-1f, 0f);
                uvs[v + 3] = new Vector2(1f, 0f);
                triangles[t] = v; triangles[t + 1] = v + 2; triangles[t + 2] = v + 1;
                triangles[t + 3] = v + 1; triangles[t + 4] = v + 2; triangles[t + 5] = v + 3;
            }
            mesh.vertices = vertices;
            mesh.normals = normals;
            mesh.tangents = tangents;
            mesh.uv = uvs;
            mesh.triangles = triangles;
            mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 5000f);
            owner.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = owner.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        /// <summary>
        /// How far an edge strays from its width: a carved line is clean, a skidded smear
        /// ragged, and each side its own way.
        /// </summary>
        public static float Ragged(Vector3 at, float halfWidth, float side) =>
            1f + (Mathf.PerlinNoise(at.x * 1.1f + side, at.z * 1.1f) - 0.5f) * 0.36f * Mathf.InverseLerp(0.05f, 0.2f, halfWidth);

        /// <summary>Ends the current line, e.g. when the ski leaves the snow.</summary>
        public void Break()
        {
            drawing = false;
            hasPrevAxis = false;
        }

        public void Add(Vector3 point, Vector3 normal, float halfWidth) => Add(point, normal, halfWidth, 0f);

        public void Add(Vector3 point, Vector3 normal, float halfWidth, float softSnow)
        {
            var step = point - lastPoint;
            float length = step.magnitude;
            if (drawing && length < Spacing) return;

            var raised = point + normal * Lift;
            Vector3 left, rightEdge;
            Vector4 tangent = lastTangent;

            if (drawing && length < 3.5f && length > 1e-4f)
            {
                var rightAxis = Vector3.Cross(normal, step / length);
                float axisLen = rightAxis.magnitude;
                rightAxis = axisLen > 1e-4f ? rightAxis / axisLen : hasPrevAxis ? lastAxis : Vector3.right;
                if (hasPrevAxis) rightAxis = TrackGeometry.SteadyAxis(lastAxis, rightAxis);
                lastAxis = rightAxis;

                // Width eases from piece to piece, and a new line swells from a narrow start.
                width = hasPrevAxis ? Mathf.Lerp(width, halfWidth, 0.3f) : halfWidth;
                pieces = hasPrevAxis ? pieces + 1 : 1;
                float taper = Mathf.SmoothStep(0.35f, 1f, pieces / (float)TaperPieces);
                float visualHalf = TrackGeometry.TrackVisualHalfWidth(width) * taper;
                var side = rightAxis * visualHalf;
                left = raised - side * Ragged(point, halfWidth, 0f);
                rightEdge = raised + side * Ragged(point, halfWidth, 17f);

                float depth = TrackGeometry.GrooveDepth(halfWidth, softSnow);
                tangent = new Vector4(rightAxis.x, rightAxis.y, rightAxis.z, depth);
                var prevTangent = hasPrevAxis ? lastTangent : tangent;

                // A line's first piece starts as narrow as the line, not as a point.
                if (!hasPrevAxis) { lastLeft = lastPoint + normal * Lift - side; lastRight = lastPoint + normal * Lift + side; }
                int v = next * 4;
                vertices[v] = lastLeft; vertices[v + 1] = lastRight;
                vertices[v + 2] = left; vertices[v + 3] = rightEdge;
                normals[v] = normals[v + 1] = normals[v + 2] = normals[v + 3] = normal;
                tangents[v] = prevTangent; tangents[v + 1] = prevTangent;
                tangents[v + 2] = tangent; tangents[v + 3] = tangent;

                next = (next + 1) % Segments;
                dirty = true;           // sent to the mesh once a frame, in Flush
                hasPrevAxis = true;
            }
            else
            {
                left = rightEdge = raised;      // a new line starts as a point
                hasPrevAxis = false;
            }

            drawing = true;
            lastPoint = point;
            lastLeft = left;
            lastRight = rightEdge;
            lastTangent = tangent;
        }

        bool dirty;

        /// <summary>Hands the frame's new pieces to the mesh in one go.</summary>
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
            dirty = false;
            System.Array.Clear(vertices, 0, vertices.Length);
            mesh.vertices = vertices;
            drawing = false;
            hasPrevAxis = false;
        }

        public void Destroy()
        {
            Object.Destroy(mesh);
            Object.Destroy(owner);
        }
    }
}
