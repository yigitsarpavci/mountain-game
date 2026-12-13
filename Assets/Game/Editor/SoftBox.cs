using System.Collections.Generic;
using UnityEngine;

namespace Mountain.EditorTools
{
    /// <summary>
    /// A unit cube with its edges rounded off by a few centimetres of the size it will be
    /// scaled to. Nothing made is truly sharp: a planed board, a painted post or a sheet of
    /// steel all catch a thin line of light along every edge, and the plain cube's knife edges
    /// are much of what made boxes read as boxes. Scaled by the same size it was made for, the
    /// rounding comes out the same in every direction.
    /// </summary>
    public static class SoftBox
    {
        static readonly Dictionary<Vector3Int, Mesh> made = new();

        /// <summary>The mesh for a box of this size (absolute, in metres), or null if too thin to round.</summary>
        public static Mesh For(Vector3 size)
        {
            var s = new Vector3(Mathf.Abs(size.x), Mathf.Abs(size.y), Mathf.Abs(size.z));
            float least = Mathf.Min(s.x, Mathf.Min(s.y, s.z));
            if (least < 0.02f) return null;        // a rounding this small is never seen
            // Millimetre steps: the same few sizes come up again and again.
            var key = new Vector3Int(Mathf.RoundToInt(s.x * 1000f), Mathf.RoundToInt(s.y * 1000f), Mathf.RoundToInt(s.z * 1000f));
            if (made.TryGetValue(key, out var mesh) && mesh) return mesh;
            mesh = Build(new Vector3(key.x, key.y, key.z) / 1000f);
            made[key] = mesh;
            return mesh;
        }

        /// <summary>Forgets what was made (a new scene is being built).</summary>
        public static void Clear() => made.Clear();

        static Mesh Build(Vector3 size)
        {
            float least = Mathf.Min(size.x, Mathf.Min(size.y, size.z));
            float radius = Mathf.Clamp(least * 0.12f, 0.004f, 0.03f);
            var half = size * 0.5f;
            var inner = half - Vector3.one * radius;

            // Each face: one flat middle and a single strip across each rounded band. The strip's
            // normals turn from the face's to the corner's, so it shades round; more rows only cost
            // triangles (a village of boxes at 300 each came to 35 million on screen).
            float[] steps = { -1f, -0.38f, 0.38f, 1f };
            float Line(float h, float k)
            {
                float band = radius;
                if (Mathf.Abs(k) < 0.5f) return Mathf.Sign(k) * (h - band);
                float t = (Mathf.Abs(k) - 0.38f) / 0.62f;          // 0 at the band's inner edge, 1 at the corner
                return Mathf.Sign(k) * (h - band + band * t);
            }

            var vertices = new List<Vector3>();
            var normals = new List<Vector3>();
            var uvs = new List<Vector2>();
            var triangles = new List<int>();
            Vector3[] axes = { Vector3.right, Vector3.up, Vector3.forward };
            for (int face = 0; face < 6; face++)
            {
                int axis = face / 2;
                float sign = face % 2 == 0 ? 1f : -1f;
                var n = axes[axis] * sign;
                var u = axes[(axis + 1) % 3];
                var v = axes[(axis + 2) % 3];
                if (sign < 0f) (u, v) = (v, u);           // keep every face wound outward
                float hu = Vector3.Dot(half, u), hv = Vector3.Dot(half, v), hn = Vector3.Dot(half, axes[axis]);
                int start = vertices.Count;
                for (int j = 0; j < steps.Length; j++)
                for (int i = 0; i < steps.Length; i++)
                {
                    var flat = n * hn + u * Line(hu, steps[i]) + v * Line(hv, steps[j]);
                    // Pull the point onto the rounded box: the nearest point of the inner box,
                    // pushed out by the radius along the way to it.
                    var core = new Vector3(Mathf.Clamp(flat.x, -inner.x, inner.x),
                                           Mathf.Clamp(flat.y, -inner.y, inner.y),
                                           Mathf.Clamp(flat.z, -inner.z, inner.z));
                    var out_ = flat - core;
                    var dir = out_.sqrMagnitude > 1e-12f ? out_.normalized : n;
                    var p = core + dir * radius;
                    // Stored for the unit cube; the transform's scale brings it back to size.
                    vertices.Add(new Vector3(p.x / size.x, p.y / size.y, p.z / size.z));
                    // Normals go through the scale's inverse, so store them pre-multiplied.
                    normals.Add(Vector3.Scale(dir, size).normalized);
                    uvs.Add(new Vector2(i / (float)(steps.Length - 1), j / (float)(steps.Length - 1)));
                }
                int w = steps.Length;
                for (int j = 0; j < w - 1; j++)
                for (int i = 0; i < w - 1; i++)
                {
                    int a = start + j * w + i, b = a + 1, c = a + w, d = c + 1;
                    // Unity's front faces turn clockwise: cross(b - a, c - a) is the outward normal.
                    triangles.Add(a); triangles.Add(b); triangles.Add(c);
                    triangles.Add(b); triangles.Add(d); triangles.Add(c);
                }
            }

            var mesh = new Mesh { name = "Cube" };          // NpcSurvey knows boxes by this name
            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateBounds();
            mesh.RecalculateTangents();
            return mesh;
        }
    }
}
