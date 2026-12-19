using UnityEngine;

namespace Mountain
{
    public enum RailKind { Straight, Box, Down, Kinked, Rainbow, Log, Tube, Table, Curved, DoubleKink }

    /// <summary>
    /// The park's metal features. Each is a line to slide along, described relative to the
    /// snow, so they follow the mountain. Pure data, so it can be tested.
    /// </summary>
    public static class RailLayout
    {
        static (RailKind kind, int piste, float start, float side, float length)[] Rails => MountainShape.Map.Rails;

        public static int ParkPiste => MountainShape.Map.ParkPiste;
        public static int Count => Rails.Length;
        public static RailKind Kind(int index) => Rails[index].kind;

        /// <summary>Half the width of the part you slide on.</summary>
        public static float HalfWidth(RailKind kind) => kind switch { RailKind.Box => 0.25f, RailKind.Table => 0.36f, RailKind.Tube => 0.2f, RailKind.Log => 0.16f, _ => 0.06f };

        /// <summary>
        /// Two skis cannot ride along a thin tube: the skier turns across it and slides.
        /// A wide box can be ridden straight, and so can a rail on a snowboard.
        /// </summary>
        public static bool SkisMustTurnAcross(RailKind kind) => kind is not (RailKind.Box or RailKind.Table);

        public static string Name(RailKind kind) => kind switch
        {
            RailKind.Straight => GameSettings.T("Düz ray", "Flat rail"), RailKind.Box => GameSettings.T("Kutu", "Box"), RailKind.Down => GameSettings.T("İniş rayı", "Down rail"),
            RailKind.Kinked => GameSettings.T("Kırımlı ray", "Kinked rail"),
            RailKind.Log => GameSettings.T("Kütük", "Log"), RailKind.Tube => GameSettings.T("Boru", "Tube"), RailKind.Table => GameSettings.T("Piknik masası", "Picnic table"),
            RailKind.Curved => GameSettings.T("Kavisli ray", "Curved rail"), RailKind.DoubleKink => GameSettings.T("Çift kırımlı ray", "Double kink"), _ => GameSettings.T("Gökkuşağı", "Rainbow rail")
        };

        /// <summary>How forgiving this rail is to balance on (1 = wide box, lower = narrow/kinked tube).</summary>
        public static float Stability(RailKind kind) => kind switch
        {
            RailKind.Box or RailKind.Table => 1f,
            RailKind.Tube => 0.85f,
            RailKind.Log => 0.8f,
            RailKind.Curved => 0.5f,
            RailKind.Straight => 0.65f,
            RailKind.Down => 0.58f,
            RailKind.Rainbow => 0.50f,
            _ => 0.44f
        };

        /// <summary>Slope change along the rail at <paramref name="along"/> (kinks and rainbow crests spike it).</summary>
        public static float CurvatureAt(LiftPath path, float along)
        {
            if (path == null || path.Length < 1f) return 0f;
            float a = Mathf.Clamp(along - 0.6f, 0f, path.Length);
            float b = Mathf.Clamp(along + 0.6f, 0f, path.Length);
            if (b - a < 0.2f) return 0f;
            var dirA = path.DirectionAt(a);
            var dirB = path.DirectionAt(b);
            return Vector3.Angle(dirA, dirB) / (b - a);     // deg/m
        }

        /// <summary>True near a rail's exit lip or over a pronounced kink/crest where lip tricks shine.</summary>
        public static bool IsLipSection(LiftPath path, float along)
        {
            if (path == null || path.Length < 1f) return false;
            return along > path.Length - 2.6f || CurvatureAt(path, along) > 3.5f;
        }

        /// <summary>How high the rail stands above the snow, from its start (0) to its end (1).</summary>
        static float HeightAbove(RailKind kind, float t) => kind switch
        {
            RailKind.Box => 0.34f,
            RailKind.Table => 0.74f,
            RailKind.Tube => 0.55f,
            RailKind.Log => 0.48f,
            RailKind.DoubleKink => 0.4f + 0.42f * Mathf.SmoothStep(0f, 1f, Mathf.PingPong(t * 4f, 1f) * 1.6f - 0.3f),
            RailKind.Down => Mathf.Lerp(0.42f, 0.55f, t),
            // Up a little, level, then steeper down.
            RailKind.Kinked => t < 0.3f ? Mathf.Lerp(0.38f, 0.8f, t / 0.3f) : t < 0.65f ? 0.8f : Mathf.Lerp(0.8f, 0.4f, (t - 0.65f) / 0.35f),
            RailKind.Rainbow => 0.36f + Mathf.Sin(t * Mathf.PI) * 0.75f,
            _ => 0.42f
        };

        /// <summary>The top of the rail from its uphill end to its downhill end.</summary>
        public static LiftPath Path(int index)
        {
            var (kind, piste, start, side, length) = Rails[index];
            var along = MountainShape.PisteDirection(piste, start);
            var across = new Vector3(along.z, 0f, -along.x);
            var origin = MountainShape.PistePoint(piste, start) + across * side;
            int count = Mathf.CeilToInt(length);
            var points = new Vector3[count + 1];
            for (int i = 0; i <= count; i++)
            {
                float t = i / (float)count;
                var p = origin + along * (t * length);
                if (kind == RailKind.Curved) p += across * ((side > 0f ? -1f : 1f) * length * 0.11f * Mathf.Sin(t * Mathf.PI));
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
