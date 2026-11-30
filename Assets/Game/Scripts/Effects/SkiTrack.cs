using UnityEngine;

namespace Mountain
{
    /// <summary>
    /// A ribbon left in the snow by one ski: a thin line when carving, a wide smear when
    /// skidding. Old pieces are reused once the buffer is full.
    /// </summary>
    public class SkiTrack
    {
        const int Segments = 900;
        const float Spacing = 0.3f, Lift = 0.015f;

        readonly Mesh mesh;
        readonly GameObject owner;
        readonly Vector3[] vertices = new Vector3[Segments * 4];
        readonly Vector3[] normals = new Vector3[Segments * 4];
        int next;
        bool drawing;
        Vector3 lastPoint, lastLeft, lastRight;

        public SkiTrack(string name, Material material)
        {
            owner = new GameObject(name);
            mesh = new Mesh { name = name };
            mesh.MarkDynamic();
            var triangles = new int[Segments * 6];
            for (int i = 0; i < Segments; i++)
            {
                int v = i * 4, t = i * 6;
                triangles[t] = v; triangles[t + 1] = v + 2; triangles[t + 2] = v + 1;
                triangles[t + 3] = v + 1; triangles[t + 4] = v + 2; triangles[t + 5] = v + 3;
            }
            mesh.vertices = vertices;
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
            1f + (Mathf.PerlinNoise(at.x * 1.9f + side, at.z * 1.9f) - 0.5f) * 1.1f * Mathf.InverseLerp(0.05f, 0.2f, halfWidth);

        /// <summary>Ends the current line, e.g. when the ski leaves the snow.</summary>
        public void Break() => drawing = false;

        public void Add(Vector3 point, Vector3 normal, float halfWidth)
        {
            var step = point - lastPoint;
            float length = step.magnitude;
            if (drawing && length < Spacing) return;

            var side = Vector3.Cross(normal, step.normalized) * halfWidth;
            var raised = point + normal * Lift;
            Vector3 left = raised - side * Ragged(point, halfWidth, 0f),
                    rightEdge = raised + side * Ragged(point, halfWidth, 17f);

            if (drawing && length < 3f)
            {
                int v = next * 4;
                vertices[v] = lastLeft; vertices[v + 1] = lastRight;
                vertices[v + 2] = left; vertices[v + 3] = rightEdge;
                for (int i = 0; i < 4; i++) normals[v + i] = normal;
                next = (next + 1) % Segments;
                mesh.vertices = vertices;
                mesh.normals = normals;
            }
            else
            {
                left = rightEdge = raised;      // a new line starts as a point
            }

            drawing = true;
            lastPoint = point;
            lastLeft = left;
            lastRight = rightEdge;
        }

        public void Clear()
        {
            System.Array.Clear(vertices, 0, vertices.Length);
            mesh.vertices = vertices;
            drawing = false;
        }

        public void Destroy()
        {
            Object.Destroy(mesh);
            Object.Destroy(owner);
        }
    }
}
