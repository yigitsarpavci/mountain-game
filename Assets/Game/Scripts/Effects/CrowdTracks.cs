using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.Rendering;

namespace Mountain
{
    /// <summary>
    /// The lines other skiers and boarders leave: many unbroken grooves in one mesh. Each piece starts on the very
    /// edge the last one ended on, so a line has no gaps and no joints. The oldest pieces are used again when it is
    /// full, and only the new ones are sent to the graphics card.
    /// </summary>
    public class CrowdTracks
    {
        [StructLayout(LayoutKind.Sequential)]
        struct Corner { public Vector3 position, normal; public Vector4 tangent; public Vector2 uv; }

        /// <summary>Where a line got to, kept by whoever is laying it.</summary>
        public struct Line
        {
            public bool on;
            public Vector3 at, left, right, axis;
            public Vector4 tangent;
            public int pieces;
        }

        const float Lift = 0.011f, Step = 0.45f, Restart = 4f;
        const MeshUpdateFlags Quiet = MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontValidateIndices | MeshUpdateFlags.DontNotifyMeshUsers;

        readonly int capacity;
        readonly Corner[] corners;
        readonly Mesh mesh;
        readonly GameObject owner;
        int next, sent;

        /// <summary>Pieces laid since the start (for tests).</summary>
        public int Laid { get; private set; }

        public CrowdTracks(string name, Material material, int capacity = 4200)
        {
            this.capacity = capacity;
            corners = new Corner[capacity * 4];
            var triangles = new int[capacity * 6];
            for (int i = 0; i < capacity; i++)
            {
                int v = i * 4, t = i * 6;
                triangles[t] = v; triangles[t + 1] = v + 2; triangles[t + 2] = v + 1;
                triangles[t + 3] = v + 1; triangles[t + 4] = v + 2; triangles[t + 5] = v + 3;
            }
            mesh = new Mesh { name = name, indexFormat = IndexFormat.UInt32 };
            mesh.MarkDynamic();
            mesh.SetVertexBufferParams(corners.Length,
                new VertexAttributeDescriptor(VertexAttribute.Position), new VertexAttributeDescriptor(VertexAttribute.Normal),
                new VertexAttributeDescriptor(VertexAttribute.Tangent, dimension: 4), new VertexAttributeDescriptor(VertexAttribute.TexCoord0, dimension: 2));
            mesh.SetVertexBufferData(corners, 0, 0, corners.Length, 0, Quiet);
            mesh.SetIndices(triangles, MeshTopology.Triangles, 0, false);
            mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 5000f);
            owner = new GameObject(name);
            owner.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = owner.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
        }

        /// <summary>Carries a line on to a point; a jump (put back at the top, seen again) starts a new one.</summary>
        public void Add(ref Line line, Vector3 point, Vector3 normal, float halfWidth)
        {
            if (!line.on || (point - line.at).sqrMagnitude > Restart * Restart)
            {
                line = new Line { on = true, at = point };
                return;
            }
            var step = point - line.at;
            float length = step.magnitude;
            if (length < Step) return;
            var axis = Vector3.Cross(normal, step / length);
            if (axis.sqrMagnitude < 1e-6f) return;
            axis = line.pieces > 0 ? TrackGeometry.SteadyAxis(line.axis, axis) : axis.normalized;
            float half = TrackGeometry.TrackVisualHalfWidth(halfWidth) * Mathf.SmoothStep(0.3f, 1f, (line.pieces + 1) / 4f);
            var tangent = new Vector4(axis.x, axis.y, axis.z, TrackGeometry.GrooveDepth(halfWidth));
            if (line.pieces == 0)
            {
                line.left = Laying(line.at - axis * half, normal);
                line.right = Laying(line.at + axis * half, normal);
                line.tangent = tangent;
            }
            var left = Laying(point - axis * half, normal);
            var right = Laying(point + axis * half, normal);
            int v = next * 4;
            corners[v] = new Corner { position = line.left, normal = normal, tangent = line.tangent, uv = new Vector2(-1f, 0f) };
            corners[v + 1] = new Corner { position = line.right, normal = normal, tangent = line.tangent, uv = new Vector2(1f, 0f) };
            corners[v + 2] = new Corner { position = left, normal = normal, tangent = tangent, uv = new Vector2(-1f, 0f) };
            corners[v + 3] = new Corner { position = right, normal = normal, tangent = tangent, uv = new Vector2(1f, 0f) };
            next = (next + 1) % capacity;
            Laid++;
            line.at = point; line.left = left; line.right = right; line.axis = axis; line.tangent = tangent;
            line.pieces++;
        }

        static Vector3 Laying(Vector3 at, Vector3 normal)
        {
            at.y = SnowSurface.HeightAt(at.x, at.z);
            return at + normal * Lift;
        }

        /// <summary>Sends the frame's new pieces.</summary>
        public void Flush()
        {
            if (next == sent) return;
            if (next > sent) Send(sent, next - sent);
            else
            {
                Send(sent, capacity - sent);
                if (next > 0) Send(0, next);
            }
            sent = next;
        }

        void Send(int first, int count) => mesh.SetVertexBufferData(corners, first * 4, first * 4, count * 4, 0, Quiet);

        public void Destroy()
        {
            if (mesh) Object.Destroy(mesh);
            if (owner) Object.Destroy(owner);
        }
    }
}
