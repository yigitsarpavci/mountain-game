using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace Mountain.EditorTools
{
    /// <summary>
    /// A riding saddle shaped to the horse's back: a blanket with a bound edge, a seat with pommel and cantle,
    /// flaps with knee rolls, a girth under the belly, and stirrups on leathers where the rider's feet stand.
    /// Everything is laid out on the barrel's own cross-section, so nothing hovers over it or sinks in.
    /// Saddle space: x right, y up, z forward, the origin on the spine (HorseVisual.saddle).
    /// </summary>
    static class SaddleModel
    {
        const string Folder = "Assets/Game/Generated/Horse";
        const float HalfWidth = 0.3f, HalfDepth = 0.33f;

        sealed class Build
        {
            public readonly List<Vector3> points = new();
            public readonly List<int> triangles = new();

            /// <summary>A grid of points as a skin; "flip" turns it to face the other way.</summary>
            public void Grid(int nu, int nv, Func<float, float, Vector3> at, bool flip = false)
            {
                int first = points.Count;
                for (int j = 0; j <= nv; j++)
                    for (int i = 0; i <= nu; i++) points.Add(at(i / (float)nu, j / (float)nv));
                for (int j = 0; j < nv; j++)
                    for (int i = 0; i < nu; i++)
                    {
                        int a = first + j * (nu + 1) + i, b = a + nu + 1;
                        if (flip) triangles.AddRange(new[] { a, a + 1, b, a + 1, b + 1, b });
                        else triangles.AddRange(new[] { a, b, a + 1, a + 1, b, b + 1 });
                    }
            }

            /// <summary>A sheet with thickness: both faces and the rim between them.</summary>
            public void Slab(int nu, int nv, Func<float, float, float, Vector3> at)
            {
                Grid(nu, nv, (u, v) => at(u, v, 1f));
                Grid(nu, nv, (u, v) => at(u, v, 0f), true);
                Grid(nu, 1, (u, h) => at(u, 0f, h));
                Grid(nu, 1, (u, h) => at(u, 1f, h), true);
                Grid(nv, 1, (v, h) => at(0f, v, h), true);
                Grid(nv, 1, (v, h) => at(1f, v, h));
            }

            /// <summary>A round cord through points.</summary>
            public void Cord(IReadOnlyList<Vector3> way, float radius, bool closed = false, int sides = 8)
            {
                int n = way.Count;
                var side = Vector3.zero;
                var rings = new Vector3[n + (closed ? 1 : 0), sides + 1];
                for (int i = 0; i < rings.GetLength(0); i++)
                {
                    var here = way[i % n];
                    var ahead = (closed ? way[(i + 1) % n] - way[(i - 1 + n) % n] : way[Mathf.Min(i + 1, n - 1)] - way[Mathf.Max(i - 1, 0)]).normalized;
                    if (side == Vector3.zero) side = Vector3.Cross(ahead, Mathf.Abs(ahead.y) > 0.9f ? Vector3.right : Vector3.up);
                    side = Vector3.ProjectOnPlane(side, ahead).normalized;
                    var other = Vector3.Cross(ahead, side);
                    for (int s = 0; s <= sides; s++)
                    {
                        float a = s * Mathf.PI * 2f / sides;
                        rings[i, s] = here + (side * Mathf.Cos(a) + other * Mathf.Sin(a)) * radius;
                    }
                }
                int rows = rings.GetLength(0) - 1;
                Grid(sides, rows, (u, v) => rings[Mathf.RoundToInt(v * rows), Mathf.RoundToInt(u * sides)], true);
            }

            public Mesh Save(string name)
            {
                if (!AssetDatabase.IsValidFolder("Assets/Game/Generated")) AssetDatabase.CreateFolder("Assets/Game", "Generated");
                if (!AssetDatabase.IsValidFolder(Folder)) AssetDatabase.CreateFolder("Assets/Game/Generated", "Horse");
                string path = $"{Folder}/{name}.asset";
                var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
                bool fresh = !mesh;
                if (fresh) mesh = new Mesh();
                mesh.Clear();
                mesh.name = name;
                mesh.SetVertices(points);
                mesh.SetTriangles(triangles, 0);
                mesh.RecalculateNormals();
                var uv = new Vector2[points.Count];
                for (int i = 0; i < uv.Length; i++) uv[i] = new Vector2(points[i].z, points[i].x + points[i].y);
                mesh.SetUVs(0, uv);
                mesh.RecalculateTangents();
                mesh.RecalculateBounds();
                if (fresh) AssetDatabase.CreateAsset(mesh, path); else EditorUtility.SetDirty(mesh);
                return mesh;
            }
        }

        /// <summary>A place on the horse: degrees round from the spine (+ = its right), z along it, and height off the coat.</summary>
        public static Vector3 OnBack(float degrees, float z, float off)
        {
            float a = degrees * Mathf.Deg2Rad;
            float rise = 0.22f * z * z;      // the back dips between withers and croup
            return new Vector3((HalfWidth + off) * Mathf.Sin(a), -0.31f + rise + (HalfDepth + off) * Mathf.Cos(a), z);
        }

        static float Smooth(float a, float b, float t) => Mathf.SmoothStep(a, b, Mathf.Clamp01(t));

        /// <summary>How high the seat stands off the coat along its middle: cantle, dip, pommel.</summary>
        public static float SeatHeight(float z) =>
            z < -0.06f ? Smooth(0.112f, 0.185f, Mathf.InverseLerp(-0.06f, -0.27f, z)) : Smooth(0.112f, 0.172f, Mathf.InverseLerp(-0.06f, 0.2f, z));

        public static void Add(Transform saddle, Material blanket, Material trim, Material leather, Material darkLeather, Material steel)
        {
            void Piece(string name, Build build, Material material)
            {
                var go = new GameObject(name);
                go.transform.SetParent(saddle, false);
                go.AddComponent<MeshFilter>().sharedMesh = build.Save(name);
                go.AddComponent<MeshRenderer>().sharedMaterial = material;
            }

            // The blanket: square-cut with rounded corners, a hand wider than the saddle all round.
            Vector3 Cloth(float u, float v, float off)
            {
                float s = u * 2f - 1f;
                float round = Mathf.Sqrt(Mathf.Max(0f, 1f - Mathf.Pow(Mathf.InverseLerp(0.78f, 1f, Mathf.Abs(s)), 2f)));
                float half = Mathf.Lerp(0.27f, 0.37f, round);
                return OnBack(s * 82f, -0.04f + (v * 2f - 1f) * half, off);
            }
            var cloth = new Build();
            cloth.Slab(36, 20, (u, v, h) => Cloth(u, v, 0.006f + 0.014f * h));
            Piece("Saddle Blanket", cloth, blanket);
            var edge = new List<Vector3>();
            for (int i = 0; i < 36; i++) edge.Add(Cloth(i / 36f, 0f, 0.014f));
            for (int i = 0; i < 16; i++) edge.Add(Cloth(1f, i / 16f, 0.014f));
            for (int i = 0; i < 36; i++) edge.Add(Cloth(1f - i / 36f, 1f, 0.014f));
            for (int i = 0; i < 16; i++) edge.Add(Cloth(0f, 1f - i / 16f, 0.014f));
            var binding = new Build();
            binding.Cord(edge, 0.012f, true);
            Piece("Saddle Blanket Edge", binding, trim);

            // The seat: broad behind, narrow where the thighs close, rising to pommel and cantle.
            float Half(float z) => z < -0.04f ? Smooth(21f, 34f, Mathf.InverseLerp(-0.04f, -0.24f, z)) : Smooth(21f, 25f, Mathf.InverseLerp(-0.04f, 0.2f, z));
            Vector3 Seat(float u, float v, float h)
            {
                float s = u * 2f - 1f, t = v * 2f - 1f;
                // Rounded in plan at both ends.
                float z = -0.035f + t * 0.25f * Mathf.Lerp(1f, 0.82f, s * s);
                float top = Mathf.Lerp(SeatHeight(z), 0.05f, Mathf.Pow(Mathf.Abs(s), 2.6f));
                float ends = Mathf.Sqrt(Mathf.Max(0f, 1f - Mathf.Pow(Mathf.InverseLerp(0.8f, 1f, Mathf.Abs(t)), 2f)));
                top = Mathf.Lerp(0.055f, top, ends);
                return OnBack(s * Half(z), z, Mathf.Lerp(0.02f, top, h));
            }
            var seat = new Build();
            seat.Slab(24, 30, Seat);
            Piece("Saddle Seat", seat, leather);

            // Flaps down each side, the knee rolls in front on them, and the welt where seat and flap meet.
            var flaps = new Build();
            var rolls = new Build();
            foreach (float side in new[] { -1f, 1f })
            {
                Vector3 Flap(float u, float v, float h)
                {
                    float down = Mathf.Lerp(14f, 80f, v);
                    float tail = Mathf.Sqrt(Mathf.Max(0f, 1f - Mathf.Pow(Mathf.InverseLerp(0.72f, 1f, v), 2f)));
                    float middle = Mathf.Lerp(0f, 0.055f, v), half = Mathf.Lerp(0.14f, 0.165f, Mathf.Sin(v * Mathf.PI)) * Mathf.Lerp(0.35f, 1f, tail);
                    return OnBack(side * down, middle + (u * 2f - 1f) * side * half, 0.022f + 0.011f * h);
                }
                flaps.Slab(14, 18, Flap);
                var roll = new List<Vector3>();
                for (int i = 0; i <= 12; i++)
                {
                    float t = i / 12f;
                    roll.Add(OnBack(side * Mathf.Lerp(30f, 66f, t), 0.135f + 0.03f * Mathf.Sin(t * Mathf.PI), 0.036f));
                }
                rolls.Cord(roll, 0.019f);
                var welt = new List<Vector3>();
                for (int i = 0; i <= 18; i++) welt.Add(Seat(side > 0f ? 1f : 0f, i / 18f, 1f));
                rolls.Cord(welt, 0.006f);
            }
            Piece("Saddle Flaps", flaps, leather);
            Piece("Saddle Rolls", rolls, darkLeather);

            // The girth goes right round under the belly, and buckles below each flap.
            var girth = new Build();
            girth.Slab(40, 2, (u, v, h) => OnBack(Mathf.Lerp(72f, 288f, u), 0.05f + (v - 0.5f) * 0.085f, 0.004f + 0.009f * h));

            // Leathers hang from under the seat to the stirrups, which stand where the boots do (RiderPoser.Riding).
            var irons = new Build();
            var treads = new Build();
            float tread = 0.98f - 1.42f - RiderPoser.AnkleHeight - 0.004f;
            foreach (float side in new[] { -1f, 1f })
            {
                var foot = new Vector3(side * 0.42f, tread, 0.28f);
                var from = OnBack(side * 48f, 0.06f, 0.036f);
                var over = OnBack(side * 80f, 0.1f, 0.05f);
                var eye = foot + new Vector3(0f, 0.185f, 0f);
                Vector3 Strap(float t) => t < 0.5f ? Vector3.Lerp(from, over, t * 2f) : Vector3.Lerp(over, eye, t * 2f - 1f);
                girth.Slab(1, 12, (u, v, h) => Strap(v) + new Vector3(side * 0.006f * h, 0f, (u - 0.5f) * 0.028f * side));
                var arch = new List<Vector3>();
                for (int i = 0; i <= 18; i++)
                {
                    float a = i / 18f * Mathf.PI;
                    arch.Add(foot + new Vector3(Mathf.Cos(a) * 0.076f, Mathf.Pow(Mathf.Max(0f, Mathf.Sin(a)), 0.7f) * 0.18f, 0f));
                }
                irons.Cord(arch, 0.0065f);
                treads.Slab(1, 1, (u, v, h) => foot + new Vector3((u - 0.5f) * 0.158f, (h - 1f) * 0.014f, (v - 0.5f) * 0.055f));
            }
            Piece("Saddle Girth", girth, darkLeather);
            Piece("Saddle Stirrups", irons, steel);
            Piece("Saddle Treads", treads, darkLeather);
        }
    }
}
