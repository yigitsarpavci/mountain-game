using UnityEngine;

namespace Mountain
{
    public enum RailKind { Straight, Box, Down, Kinked, Rainbow }

    /// <summary>
    /// The park's metal features. Each is a line to slide along, described relative to the
    /// snow, so they follow the mountain. Pure data, so it can be tested.
    /// </summary>
    public static class RailLayout
    {
        // kind, distance from the summit where it starts, offset sideways, length
        static readonly (RailKind kind, float start, float side, float length)[] Rails =
        {
            (RailKind.Straight, 188f, -9f, 13f),
            (RailKind.Box, 190f, 8f, 11f),
            (RailKind.Down, 218f, 0f, 17f),
            (RailKind.Kinked, 247f, -10f, 19f),
            (RailKind.Rainbow, 252f, 9f, 13f)
        };

        public static int ParkPiste => MountainShape.Map.ParkPiste;
        public static int Count => ParkPiste >= 0 ? Rails.Length : 0;
        public static RailKind Kind(int index) => Rails[index].kind;

        /// <summary>Half the width of the part you slide on.</summary>
        public static float HalfWidth(RailKind kind) => kind == RailKind.Box ? 0.25f : 0.06f;

        /// <summary>
        /// Two skis cannot ride along a thin tube: the skier turns across it and slides.
        /// A wide box can be ridden straight, and so can a rail on a snowboard.
        /// </summary>
        public static bool SkisMustTurnAcross(RailKind kind) => kind != RailKind.Box;

        public static string Name(RailKind kind) => kind switch
        {
            RailKind.Straight => "Düz ray", RailKind.Box => "Kutu", RailKind.Down => "İniş rayı",
            RailKind.Kinked => "Kırımlı ray", _ => "Gökkuşağı"
        };

        /// <summary>How high the rail stands above the snow, from its start (0) to its end (1).</summary>
        static float HeightAbove(RailKind kind, float t) => kind switch
        {
            RailKind.Box => 0.34f,
            RailKind.Down => Mathf.Lerp(0.42f, 0.55f, t),
            // Up a little, level, then steeper down.
            RailKind.Kinked => t < 0.3f ? Mathf.Lerp(0.38f, 0.8f, t / 0.3f) : t < 0.65f ? 0.8f : Mathf.Lerp(0.8f, 0.4f, (t - 0.65f) / 0.35f),
            RailKind.Rainbow => 0.36f + Mathf.Sin(t * Mathf.PI) * 0.75f,
            _ => 0.42f
        };

        /// <summary>The top of the rail from its uphill end to its downhill end.</summary>
        public static LiftPath Path(int index)
        {
            var (kind, start, side, length) = Rails[index];
            var along = MountainShape.PisteDirection(ParkPiste, start);
            var across = new Vector3(along.z, 0f, -along.x);
            var origin = MountainShape.PistePoint(ParkPiste, start) + across * side;
            int count = Mathf.CeilToInt(length);
            var points = new Vector3[count + 1];
            for (int i = 0; i <= count; i++)
            {
                float t = i / (float)count;
                var p = origin + along * (t * length);
                p.y = MountainShape.Height(p.x, p.z) + HeightAbove(kind, t);
                points[i] = p;
            }
            return new LiftPath(points);
        }

        /// <summary>The point of a path nearest to a position, as a distance along it.</summary>
        public static float Nearest(LiftPath path, Vector3 position, out float sideways, out float above)
        {
            float best = float.MaxValue, bestAlong = 0f, travelled = 0f;
            Vector3 closest = path.PointAt(0f);
            for (int i = 1; i < path.Points.Count; i++)
            {
                Vector3 a = path.Points[i - 1], b = path.Points[i];
                var flat = new Vector2(b.x - a.x, b.z - a.z);
                float t = Mathf.Clamp01(Vector2.Dot(new Vector2(position.x - a.x, position.z - a.z), flat) / flat.sqrMagnitude);
                var on = Vector3.Lerp(a, b, t);
                float d = new Vector2(position.x - on.x, position.z - on.z).sqrMagnitude;
                float segment = Vector3.Distance(a, b);
                if (d < best) { best = d; closest = on; bestAlong = travelled + segment * t; }
                travelled += segment;
            }
            sideways = Mathf.Sqrt(best);
            above = position.y - closest.y;
            return bestAlong;
        }
    }
}
