using System.Collections.Generic;
using UnityEngine;

namespace Mountain
{
    /// <summary>A fence's collider: it blocks, but it is never ground to stand on.</summary>
    public class Barrier : MonoBehaviour { }

    /// <summary>
    /// Where the fences go round a hanging lift's stations. Worked out from the loop, so
    /// they always cover the stretch where carriers pass below head height.
    /// </summary>
    public static class LiftFence
    {
        public const float Clear = 1.55f;      // from the cable to the fence: wider than half a cabin
        const float Step = 2.5f;

        /// <summary>True if a carrier passing this point of the loop could hit a person.</summary>
        public static bool Low(LiftLoop loop, float distance)
        {
            var p = loop.Path.PointAt(distance);
            return p.y - LiftLayout.DropFor(loop.Kind) - MountainShape.Height(p.x, p.z) < LiftLayout.HeadClearance - 0.1f;
        }

        /// <summary>How far along the line from one station the low stretch reaches.</summary>
        public static float LowReach(LiftLoop loop, bool top)
        {
            float reach = LiftLoop.BoardingAt + 3f;
            for (float s = 0f; s <= LiftLayout.StationRun + 6f && s < loop.UpLength * 0.5f; s += 1f)
            {
                float up = top ? loop.UpLength - s : s;
                float down = top ? loop.UpLength + loop.ArcLength + s : loop.UpLength * 2f + loop.ArcLength - s;
                if (Low(loop, up) || Low(loop, down)) reach = Mathf.Max(reach, s + 2f);
            }
            return reach;
        }

        /// <summary>Half the width of the fenced area, from the lift's middle line.</summary>
        public const float HalfWidth = LiftLoop.HalfGap + Clear;

        /// <summary>
        /// The fenced rectangle at one station: its corner points on the map, in order. It
        /// runs from just behind the wheel to where the carriers have risen out of reach.
        /// </summary>
        public static Vector2[] Area(LiftLoop loop, bool top)
        {
            Vector2 Flat(Vector3 v) => new(v.x, v.z);
            var bottomMiddle = (Flat(loop.Path.PointAt(0f)) + Flat(loop.Path.PointAt(loop.Path.Length - loop.ArcLength - loop.UpLength))) * 0.5f;
            // The middle of the line at each end lies between the up and down cables.
            Vector2 Middle(bool atTop) => atTop
                ? (Flat(loop.Path.PointAt(loop.UpLength)) + Flat(loop.Path.PointAt(loop.UpLength + loop.ArcLength))) * 0.5f
                : (Flat(loop.Path.PointAt(0f)) + Flat(loop.Path.PointAt(loop.UpLength * 2f + loop.ArcLength))) * 0.5f;

            var end = Middle(top);
            var into = (Middle(!top) - end).normalized;       // from the station along the line
            var across = new Vector2(into.y, -into.x) * HalfWidth;
            var back = end - into * HalfWidth;
            var front = end + into * LowReach(loop, top);
            return new[] { back + across, front + across, front - across, back - across };
        }

        /// <summary>Whether a point on the map is inside a fenced area (grown by a margin).</summary>
        public static bool Contains(Vector2[] area, Vector2 point, float margin = 0f)
        {
            var origin = area[0];
            var length = area[1] - area[0];
            var width = area[3] - area[0];
            float u = Vector2.Dot(point - origin, length.normalized);
            float v = Vector2.Dot(point - origin, width.normalized);
            return u > -margin && u < length.magnitude + margin && v > -margin && v < width.magnitude + margin;
        }

        /// <summary>The closest point just outside an area to one inside it.</summary>
        public static Vector2 NearestOutside(Vector2[] area, Vector2 point, float margin)
        {
            var origin = area[0];
            var length = area[1] - area[0];
            var width = area[3] - area[0];
            Vector2 along = length.normalized, across = width.normalized;
            float u = Vector2.Dot(point - origin, along), v = Vector2.Dot(point - origin, across);
            float toStart = u, toEnd = length.magnitude - u, toSide = v, toOther = width.magnitude - v;
            float least = Mathf.Min(toStart, toEnd, Mathf.Min(toSide, toOther));
            if (least == toStart) u = -margin;
            else if (least == toEnd) u = length.magnitude + margin;
            else if (least == toSide) v = -margin;
            else v = width.magnitude + margin;
            return origin + along * u + across * v;
        }

        /// <summary>The fence as short pieces following the ground, closed all the way round.</summary>
        public static List<(Vector3 from, Vector3 to)> Segments(LiftLoop loop)
        {
            var result = new List<(Vector3, Vector3)>();
            foreach (bool top in new[] { false, true })
            {
                var area = Area(loop, top);
                for (int side = 0; side < 4; side++)
                {
                    Vector2 a = area[side], b = area[(side + 1) % 4];
                    int pieces = Mathf.Max(1, Mathf.CeilToInt(Vector2.Distance(a, b) / Step));
                    for (int i = 0; i < pieces; i++)
                        result.Add((MountainShape.OnSnow(Vector2.Lerp(a, b, i / (float)pieces)),
                                    MountainShape.OnSnow(Vector2.Lerp(a, b, (i + 1) / (float)pieces))));
                }
            }
            return result;
        }

        /// <summary>Whether a piece of fence lies across the way from a gate to the loading line (seen from above).</summary>
        public static bool Crosses(Vector3 from, Vector3 to, Vector3 gate, Vector3 line)
        {
            static float Side(Vector2 a, Vector2 b, Vector2 p) => (b.x - a.x) * (p.y - a.y) - (b.y - a.y) * (p.x - a.x);
            Vector2 a = new(from.x, from.z), b = new(to.x, to.z), c = new(gate.x, gate.z), d = new(line.x, line.z);
            return Side(a, b, c) * Side(a, b, d) < 0f && Side(c, d, a) * Side(c, d, b) < 0f;
        }

        /// <summary>Whether any lift's fence covers a point of the current map.</summary>
        public static bool Fenced(IReadOnlyList<Vector2[]> areas, Vector2 point, float margin = 0f)
        {
            foreach (var area in areas)
                if (Contains(area, point, margin)) return true;
            return false;
        }

        /// <summary>Every fenced area of the current map.</summary>
        public static List<Vector2[]> All()
        {
            var areas = new List<Vector2[]>();
            for (int i = 0; i < MountainShape.Lifts.Length; i++)
            {
                if (LiftLayout.OnSnowAllTheWay(MountainShape.Lifts[i].Kind)) continue;
                var loop = new LiftLoop(i);
                areas.Add(Area(loop, false));
                areas.Add(Area(loop, true));
            }
            return areas;
        }
    }
}
