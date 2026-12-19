using System.Collections.Generic;
using UnityEngine;

namespace Mountain
{
    /// <summary>
    /// A frozen wall that can be climbed: ice hanging over one side of a cliff band, from the snow at its
    /// foot to the snow at its top. The builder measures its face into a grid, and climbers move on that grid.
    /// </summary>
    public class IceWall : MonoBehaviour
    {
        public const int Across = 15, Up = 29;      // points of the grid
        public string title;
        public Vector3[] face;          // world, row by row from the foot; Across points a row
        public Vector3[] crest;         // where a climber stands after topping out, per column
        public Vector3 outward;         // level, away from the ice
        public float width;

        static readonly List<IceWall> all = new();
        public static IReadOnlyList<IceWall> All => all;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Forget() => all.Clear();

        void OnEnable() { if (!all.Contains(this)) all.Add(this); }
        void OnDisable() => all.Remove(this);

        public float Heading => Quaternion.LookRotation(-outward).eulerAngles.y;
        public float FootY(float u) => Column(u, 0).y;
        public float TopY(float u) => Column(u, Up - 1).y;
        public float Rise(float u) => TopY(u) - FootY(u);

        Vector3 Column(float u, int row)
        {
            float f = Mathf.Clamp01(u) * (Across - 1);
            int i = Mathf.Min((int)f, Across - 2);
            return Vector3.LerpUnclamped(face[row * Across + i], face[row * Across + i + 1], f - i);
        }

        /// <summary>The ice at a place across (0..1) and a height in the world; beyond either end it goes straight on.</summary>
        public Vector3 At(float u, float y)
        {
            float low = FootY(u), high = TopY(u);
            float f = Mathf.Clamp01((y - low) / Mathf.Max(0.1f, high - low)) * (Up - 1);
            int r = Mathf.Min((int)f, Up - 2);
            var p = Vector3.Lerp(Column(u, r), Column(u, r + 1), f - r);
            p.y = y;
            return p;
        }

        public Vector3 Crest(float u)
        {
            float f = Mathf.Clamp01(u) * (Across - 1);
            int i = Mathf.Min((int)f, Across - 2);
            return Vector3.Lerp(crest[i], crest[i + 1], f - i);
        }

        /// <summary>Where across the wall a point is, 0..1 (outside it, below 0 or above 1).</summary>
        public float AcrossAt(Vector3 point)
        {
            var left = face[0];
            var along = face[Across - 1] - left;
            along.y = 0f;
            var to = point - left;
            to.y = 0f;
            return Vector3.Dot(to, along) / Mathf.Max(0.01f, along.sqrMagnitude);
        }

        /// <summary>The wall someone on foot is standing at, and whether at its top or its foot.</summary>
        public static IceWall Near(Vector3 point, float reach, out float u, out bool atTop)
        {
            u = 0.5f;
            atTop = false;
            foreach (var wall in all)
            {
                if (!wall || wall.face == null || wall.face.Length != Across * Up) continue;
                float at = wall.AcrossAt(point);
                if (at < -0.08f || at > 1.08f) continue;
                at = Mathf.Clamp(at, 0.08f, 0.92f);
                if ((wall.Column(at, 0) - point).sqrMagnitude < reach * reach) { u = at; return wall; }
                if ((wall.Crest(at) - point).sqrMagnitude < reach * reach) { u = at; atTop = true; return wall; }
            }
            return null;
        }
    }
}
