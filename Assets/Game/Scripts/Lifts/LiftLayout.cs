using System.Collections.Generic;
using UnityEngine;

namespace Mountain
{
    /// <summary>A line of points ridden from the bottom station to the top one.</summary>
    public class LiftPath
    {
        readonly Vector3[] points;
        readonly float[] along;

        public IReadOnlyList<Vector3> Points => points;
        public float Length => along[along.Length - 1];

        public LiftPath(Vector3[] points)
        {
            this.points = points;
            along = new float[points.Length];
            for (int i = 1; i < points.Length; i++)
                along[i] = along[i - 1] + Vector3.Distance(points[i - 1], points[i]);
        }

        int Segment(float distance)
        {
            int lo = 1, hi = points.Length - 1;
            while (lo < hi)
            {
                int mid = (lo + hi) >> 1;
                if (along[mid] < distance) lo = mid + 1;
                else hi = mid;
            }
            return lo;
        }

        public Vector3 PointAt(float distance)
        {
            distance = Mathf.Clamp(distance, 0f, Length);
            int i = Segment(distance);
            float t = Mathf.InverseLerp(along[i - 1], along[i], distance);
            return Vector3.Lerp(points[i - 1], points[i], t);
        }

        public Vector3 DirectionAt(float distance)
        {
            int i = Segment(Mathf.Clamp(distance, 0f, Length));
            return (points[i] - points[i - 1]).normalized;
        }
    }

    /// <summary>Where each lift runs and what its passengers follow. Worked out from the map.</summary>
    public static class LiftLayout
    {
        public const float CabinDrop = 4f;          // cabin floor below the cable: one low step up at a station
        public const float ChairDrop = 4f;          // a chair passenger's feet below the cable: the seat meets the knees
        public const float StationCableHeight = 4.15f, GondolaTower = 12f, ChairTower = 10f, TBarCableHeight = 5f;

        /// <summary>
        /// Speed out on the line, m/s, as real lifts run: a detachable gondola 6, a detachable
        /// chair at most 5, drags about 3, and a beginners' rope slow enough to hold on to.
        /// </summary>
        public static float Speed(LiftKind kind) => kind switch
        {
            LiftKind.Gondola => 6.0f, LiftKind.Chair => 5.0f, LiftKind.TBar => 3.2f, LiftKind.Platter => 3.0f, _ => 1.8f
        };

        /// <summary>Speed through a station: cabins and chairs slow right down; drags only ease off.</summary>
        public static float StationSpeed(LiftKind kind) => kind switch
        {
            LiftKind.Gondola => 0.6f, LiftKind.Chair => 1.1f, LiftKind.RopeTow => 1.6f, _ => 1.8f
        };

        /// <summary>Seconds between one carrier and the next: the longest wait.</summary>
        public static float Headway(LiftKind kind) => kind switch
        {
            LiftKind.Gondola => 9f, LiftKind.Chair => 6.5f, LiftKind.RopeTow => 3f, _ => 5f
        };

        public static string KindName(LiftKind kind) => kind switch
        {
            LiftKind.Gondola => "Teleferik", LiftKind.Chair => "Telesiyej", LiftKind.TBar => "T-bar",
            LiftKind.Platter => "Tabak lifti", _ => "İp lifti"
        };

        /// <summary>You sit in cabins and chairs; on the others you stay on the snow.</summary>
        public static bool OnSnowAllTheWay(LiftKind kind) => kind is LiftKind.TBar or LiftKind.Platter or LiftKind.RopeTow;

        /// <summary>On a rope tow you ski beside the rope, not under it: this far to its outer side, m.</summary>
        public const float RopeBeside = 0.38f;
        /// <summary>Height above the snow where a drag lift's bar or platter meets the rider's hips, m.</summary>
        public const float DragBarHeight = 0.86f;

        /// <summary>From a point of the rope to where the passenger goes, given the way of travel.</summary>
        public static Vector3 BesideRope(LiftKind kind, Vector3 heading) =>
            kind == LiftKind.RopeTow ? Vector3.Cross(Vector3.up, heading).normalized * RopeBeside : Vector3.zero;

        /// <summary>How far behind a drag lift's cable grip the rider's feet slide (platter poles angle back), m.</summary>
        public static float DragTrail(LiftKind kind) => kind == LiftKind.Platter ? 0.78f : 0f;

        public static float CableHeight(LiftKind kind) => kind == LiftKind.RopeTow ? 1.15f : TBarCableHeight;

        /// <summary>The flat direction from the top station toward the bottom one.</summary>
        public static Vector3 Direction(int lift)
        {
            var d = (MountainShape.Lifts[lift].Bottom - MountainShape.Lifts[lift].Top).normalized;
            return new Vector3(d.x, 0f, d.y);
        }

        public static Vector3 BottomStation(int lift) => MountainShape.OnSnow(MountainShape.Lifts[lift].Bottom);
        public static Vector3 TopStation(int lift) => MountainShape.OnSnow(MountainShape.Lifts[lift].Top);

        public static float DropFor(LiftKind kind) =>
            kind == LiftKind.Gondola ? CabinDrop : kind == LiftKind.Chair ? ChairDrop : CableHeight(kind);

        /// <summary>Out on the line a passing cabin or chair must clear a person's head.</summary>
        public const float HeadClearance = 2.2f, StationRun = 26f;

        /// <summary>Whether a point is in the skied middle of any run.</summary>
        public static bool OnRunCentre(Vector2 at, float keep)
        {
            foreach (var piste in MountainShape.Pistes)
            {
                piste.Project(at, out float along, out float sideways);
                if (Mathf.Abs(sideways) < keep && along > 1f && along < piste.Length - 1f) return true;
            }
            return false;
        }

        /// <summary>How far from each end the cable is held level with the snow, m.</summary>
        public static readonly float[] StationHolds = { 4.5f, 8f, 10.5f };

        /// <summary>Whether a cable point is one of those under a station rather than a tower.</summary>
        public static bool UnderStation(int lift, Vector3 point)
        {
            var def = MountainShape.Lifts[lift];
            var at = new Vector2(point.x, point.z);
            float reach = StationHolds[StationHolds.Length - 1] + 0.5f;
            return Vector2.Distance(at, def.Bottom) < reach || Vector2.Distance(at, def.Top) < reach;
        }

        /// <summary>Slides a tower along the line, if need be, until it is out of the way.</summary>
        static float ClearOfRuns(LiftDef def, float t, float run)
        {
            for (int k = 0; k <= 15; k++)
                foreach (float side in new[] { 1f, -1f })
                {
                    float moved = Mathf.Clamp01(t + side * k * 1.7f / run);
                    if (!OnRunCentre(Vector2.Lerp(def.Bottom, def.Top, moved), 4.5f)) return moved;
                }
            return t;
        }

        /// <summary>
        /// The cable from bottom to top, held up by towers. Wherever the ground would rise
        /// too close under a span, the towers at its ends are made taller.
        /// </summary>
        public static Vector3[] Cable(int lift)
        {
            var def = MountainShape.Lifts[lift];
            bool drag = OnSnowAllTheWay(def.Kind);
            float spacing = def.Kind == LiftKind.RopeTow ? 16f : drag ? 30f : 34f;
            float run = Vector2.Distance(def.Bottom, def.Top);
            int segments = Mathf.Max(2, Mathf.CeilToInt(run / spacing));

            // Where along the line (0..1) the cable is held, and which of those are under a station roof.
            var places = new List<(float t, bool station)> { (0f, true), (1f, true) };
            if (!drag)
                // Through each station the cable runs level with the snow, so that chairs and
                // cabins pass at a height you can get on and off at.
                foreach (float s in StationHolds)
                    if (s < run * 0.4f)
                    {
                        places.Add((s / run, true));
                        places.Add((1f - s / run, true));
                    }
            for (int i = 1; i < segments; i++)
            {
                float t = i / (float)segments;
                if (!drag) t = ClearOfRuns(def, t, run);
                float fromEnd = Mathf.Min(t, 1f - t) * run;
                if (drag || fromEnd > StationHolds[StationHolds.Length - 1] + 6f) places.Add((t, false));
            }
            places.Sort((x, y) => x.t.CompareTo(y.t));

            var cable = new Vector3[places.Count];
            for (int i = 0; i < cable.Length; i++)
            {
                float height = drag ? CableHeight(def.Kind) : places[i].station ? StationCableHeight
                             : def.Kind == LiftKind.Gondola ? GondolaTower : ChairTower;
                cable[i] = MountainShape.OnSnow(Vector2.Lerp(def.Bottom, def.Top, places[i].t)) + Vector3.up * height;
            }
            int last = cable.Length - 1;
            if (drag) return cable;

            // Carriers go round behind each wheel, so the wheel is set above the highest
            // ground anywhere under that turn.
            var along = (def.Top - def.Bottom).normalized;
            var sideways = new Vector2(along.y, -along.x);
            foreach (int end in new[] { 0, last })
            {
                var centre = end == 0 ? def.Bottom : def.Top;
                var beyond = end == 0 ? -along : along;
                float highest = float.MinValue;
                for (int a = 0; a <= 12; a++)
                {
                    float t = a / 12f * Mathf.PI;
                    var p = centre + sideways * (Mathf.Cos(t) * LiftLoop.HalfGap) + beyond * (Mathf.Sin(t) * LiftLoop.HalfGap);
                    highest = Mathf.Max(highest, MountainShape.Height(p.x, p.y));
                }
                cable[end].y = Mathf.Max(cable[end].y, highest + StationCableHeight);
            }

            float drop = DropFor(def.Kind);
            var across = new Vector3((def.Top - def.Bottom).y, 0f, -(def.Top - def.Bottom).x).normalized * LiftLoop.HalfGap;
            for (int pass = 0; pass < 10; pass++)
                for (int i = 0; i < last; i++)
                {
                    // How much each end of this span must come up, given that stations stay put.
                    float raise = 0f;
                    for (int k = 0; k <= 24; k++)
                    {
                        float t = k / 24f;
                        var p = Vector3.Lerp(cable[i], cable[i + 1], t);
                        float placed = Mathf.Lerp(places[i].t, places[i + 1].t, t);
                        float fromEnd = Mathf.Min(placed, 1f - placed) * run;
                        float need = fromEnd > StationRun ? HeadClearance + 0.15f : 0.2f;
                        // How far this point of the span rises for each metre its towers do.
                        float share = (places[i].station ? 0f : 1f - t) + (places[i + 1].station ? 0f : t);
                        if (share < 0.2f) continue;
                        // Both cables, left and right of the middle, must clear the ground.
                        foreach (float side in new[] { -1f, 1f })
                        {
                            var q = p + across * side;
                            float shortfall = need - (q.y - drop - MountainShape.Height(q.x, q.z));
                            if (shortfall > 0f) raise = Mathf.Max(raise, shortfall / share);
                        }
                    }
                    if (raise <= 0f) continue;
                    if (!places[i].station) cable[i].y += raise + 0.05f;
                    if (!places[i + 1].station) cable[i + 1].y += raise + 0.05f;
                }
            return cable;
        }
    }

    /// <summary>
    /// The whole moving rope as one closed loop: up one side, round the top wheel, down the
    /// other side and round the bottom wheel. Carriers slow down through the stations, so
    /// positions are worked out from time. No scene needed.
    /// </summary>
    public class LiftLoop
    {
        public const float HalfGap = 2.6f, BoardingAt = 7f;
        const float SlowZone = 7f, SpeedUp = 14f;
        const int ArcSteps = 28;

        public readonly LiftKind Kind;
        public readonly LiftPath Path;      // points along the cable, closed
        public readonly float UpLength, ArcLength, Period;

        readonly float[] distances, times;

        public LiftLoop(int lift) : this(MountainShape.Lifts[lift].Kind, LiftLayout.Cable(lift)) { }

        public LiftLoop(LiftKind kind, Vector3[] cable)
        {
            Kind = kind;
            int last = cable.Length - 1;
            var forward = cable[last] - cable[0];
            forward.y = 0f;
            forward.Normalize();
            var side = Vector3.Cross(Vector3.up, forward) * HalfGap;

            var points = new List<Vector3>();
            for (int i = 0; i <= last; i++) points.Add(cable[i] + side);
            float up = 0f;
            for (int i = 1; i < points.Count; i++) up += Vector3.Distance(points[i - 1], points[i]);
            for (int a = 1; a < ArcSteps; a++)
            {
                float t = a / (float)ArcSteps * Mathf.PI;
                points.Add(cable[last] + side * Mathf.Cos(t) + forward * (HalfGap * Mathf.Sin(t)));
            }
            for (int i = last; i >= 0; i--) points.Add(cable[i] - side);
            for (int a = 1; a < ArcSteps; a++)
            {
                float t = a / (float)ArcSteps * Mathf.PI;
                points.Add(cable[0] - side * Mathf.Cos(t) - forward * (HalfGap * Mathf.Sin(t)));
            }
            points.Add(cable[0] + side);

            Path = new LiftPath(points.ToArray());
            UpLength = up;
            ArcLength = (Path.Length - 2f * up) * 0.5f;

            // A table of when a carrier reaches each distance round the loop.
            int count = Mathf.CeilToInt(Path.Length / 0.75f) + 1;
            distances = new float[count];
            times = new float[count];
            float step = Path.Length / (count - 1);
            for (int i = 1; i < count; i++)
            {
                distances[i] = i * step;
                times[i] = times[i - 1] + step / SpeedAt((i - 0.5f) * step);
            }
            Period = times[count - 1];
        }

        /// <summary>How far a point of the loop is, along the rope, from the nearest station.</summary>
        public float FromStation(float distance)
        {
            distance = Mathf.Repeat(distance, Path.Length);
            if (distance <= UpLength) return Mathf.Min(distance, UpLength - distance);
            if (distance <= UpLength + ArcLength) return 0f;
            float down = distance - UpLength - ArcLength;
            return down <= UpLength ? Mathf.Min(down, UpLength - down) : 0f;
        }

        /// <summary>
        /// Which way a carrier faces: taken across a stretch of rope rather than from the
        /// single piece it is on, so it swings round the wheels without jerking.
        /// </summary>
        public Vector3 HeadingAt(float distance)
        {
            Vector3 At(float d) => Path.PointAt(Mathf.Repeat(d, Path.Length));
            var chord = At(distance + 1.8f) - At(distance - 1.8f);
            chord.y = 0f;
            return chord.sqrMagnitude > 1e-6f ? chord.normalized : Vector3.forward;
        }

        public float SpeedAt(float distance) =>
            Mathf.Lerp(LiftLayout.StationSpeed(Kind), LiftLayout.Speed(Kind),
                       Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(SlowZone, SlowZone + SpeedUp, FromStation(distance))));

        static float Interpolate(float[] from, float[] to, float value)
        {
            int low = 0, high = from.Length - 1;
            while (high - low > 1)
            {
                int middle = (low + high) / 2;
                if (from[middle] > value) high = middle;
                else low = middle;
            }
            return Mathf.Lerp(to[low], to[high], Mathf.InverseLerp(from[low], from[high], value));
        }

        public float DistanceAtTime(float time) => Interpolate(times, distances, Mathf.Repeat(time, Period));
        public float TimeAtDistance(float distance) => Interpolate(distances, times, Mathf.Repeat(distance, Path.Length));

        // Where passengers get on and off.
        public float BoardUp => BoardingAt;
        public float LeaveUp => UpLength - BoardingAt;
        public float BoardDown => UpLength + ArcLength + BoardingAt;
        public float LeaveDown => UpLength * 2f + ArcLength - BoardingAt;
    }
}
