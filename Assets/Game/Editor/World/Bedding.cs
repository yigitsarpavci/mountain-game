using System.Collections.Generic;
using UnityEngine;

namespace Mountain.EditorTools
{
    /// <summary>
    /// Sets things down on the snow that is drawn. The mountain's formula and the drawn ground (four-metre pieces off the
    /// runs) are up to half a metre apart on a ridge, so what is placed by the formula can be left hanging.
    /// </summary>
    static class Bedding
    {
        const int Sides = 16;
        static readonly Dictionary<Mesh, Vector3[]> corners = new();

        /// <summary>Call once the ground is built: its colliders answer from here on.</summary>
        public static void Begin() { corners.Clear(); Physics.SyncTransforms(); }

        public static float Ground(float x, float z) => SnowSurface.HeightAt(x, z);

        static Vector3[] Corners(Mesh mesh)
        {
            if (corners.TryGetValue(mesh, out var some)) return some;
            var all = mesh.vertices;
            int step = Mathf.Max(1, all.Length / 700);
            some = new Vector3[(all.Length + step - 1) / step];
            for (int i = 0; i < some.Length; i++) some[i] = all[i * step];
            return corners[mesh] = some;
        }

        /// <summary>How far the rim of a thing stands off the snow on its worst side (m; below 0: in the snow all round).</summary>
        public static float RimGap(Transform thing, Mesh mesh, out float height)
        {
            var points = Corners(mesh);
            var low = Vector3.one * float.MaxValue; var high = -low;
            var world = new Vector3[points.Length];
            for (int i = 0; i < points.Length; i++)
            {
                world[i] = thing.TransformPoint(points[i]);
                low = Vector3.Min(low, world[i]); high = Vector3.Max(high, world[i]);
            }
            height = high.y - low.y;
            var middle = (low + high) * 0.5f;
            float inner = Mathf.Min(high.x - low.x, high.z - low.z) * 0.25f;
            // The nearest it comes to the snow towards each side: where that is in the snow, nobody sees under it.
            var rim = new float[Sides];
            for (int s = 0; s < Sides; s++) rim[s] = float.MaxValue;
            foreach (var w in world)
            {
                float dx = w.x - middle.x, dz = w.z - middle.z;
                if (dx * dx + dz * dz < inner * inner) continue;
                int s = Mathf.Clamp((int)((Mathf.Atan2(dz, dx) / (2f * Mathf.PI) + 0.5f) * Sides), 0, Sides - 1);
                float off = w.y - Ground(w.x, w.z);
                if (off < rim[s]) rim[s] = off;
            }
            float worst = float.MinValue;
            for (int s = 0; s < Sides; s++) if (rim[s] < float.MaxValue) worst = Mathf.Max(worst, rim[s]);
            return worst;
        }

        /// <summary>
        /// Lowers a boulder until the snow closes round it. False where that would bury more than the given share of it:
        /// the ground falls away too steeply there for anything to lie on.
        /// </summary>
        public static bool Settle(Transform thing, Mesh mesh, float most = 0.6f)
        {
            float lower = RimGap(thing, mesh, out float height) + 0.07f;
            if (lower <= 0f) return true;
            if (lower > height * most) return false;
            thing.position += Vector3.down * lower;
            return true;
        }

        /// <summary>Moves everything directly under these groups by what the drawn snow differs from the formula it was placed by.</summary>
        public static int Fit(float within, params string[] groups)
        {
            int moved = 0;
            foreach (var name in groups)
            {
                var group = GameObject.Find(name);
                if (!group) continue;
                foreach (Transform child in group.transform)
                {
                    var p = child.position;
                    float formula = MountainShape.Height(p.x, p.z);
                    if (Mathf.Abs(p.y - formula) > within) continue;
                    float off = Ground(p.x, p.z) - formula;
                    if (Mathf.Abs(off) < 0.015f || Mathf.Abs(off) > 2f) continue;
                    child.position = p + Vector3.up * off;
                    moved++;
                }
            }
            return moved;
        }

        /// <summary>The place on a cliff's face at a distance across and a height, as the mountain is shaped there.</summary>
        public static Vector3 OnFace(in Cliff cliff, float u, float y)
        {
            const int steps = 60;
            float from = Cliffs.FaceSpan(cliff) + 1.6f, to = -0.2f;
            var last = Cliffs.LipPoint(cliff, u, from);
            for (int i = 1; i <= steps; i++)
            {
                var at = Cliffs.LipPoint(cliff, u, Mathf.Lerp(from, to, i / (float)steps));
                float h = MountainShape.Height(at.x, at.y);
                if (h >= y)
                {
                    var p = Vector2.Lerp(last, at, Mathf.InverseLerp(MountainShape.Height(last.x, last.y), h, y));
                    return new Vector3(p.x, y, p.y);
                }
                last = at;
            }
            return new Vector3(last.x, y, last.y);
        }
    }
}
