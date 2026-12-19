using System.Collections.Generic;
using UnityEngine;

namespace Mountain
{
    /// <summary>
    /// Lays out the snow parks: row after row down a run, each row a few lanes wide, rails and jumps by turns, a halfpipe
    /// where the run is long enough. Pure positions, so the snow, the metal and the sliding all read the same plan.
    /// </summary>
    public static class ParkPlan
    {
        static readonly RailKind[] Order =
        {
            RailKind.Box, RailKind.Straight, RailKind.Tube, RailKind.Down, RailKind.Log, RailKind.Curved, RailKind.Table,
            RailKind.Rainbow, RailKind.Kinked, RailKind.DoubleKink
        };

        static float LengthOf(RailKind kind) => kind switch
        {
            RailKind.Table => 4.8f, RailKind.Log => 9f, RailKind.Tube => 12f, RailKind.Curved => 15f, RailKind.DoubleKink => 21f,
            RailKind.Kinked => 18f, RailKind.Down => 16f, RailKind.Box => 11f, _ => 13f
        };

        /// <summary>Whether a feature this big may stand here: clear of every other run, the lifts and the cliffs.</summary>
        static bool Clear(MapDefinition map, int own, Vector2 at, float reach)
        {
            for (int i = 0; i < map.Pistes.Length; i++)
            {
                if (i == own) continue;
                map.Pistes[i].Project(at, out float along, out float sideways);
                if (along > 0.5f && along < map.Pistes[i].Length - 0.5f && Mathf.Abs(sideways) < map.Pistes[i].MaxHalfWidth + reach) return false;
            }
            foreach (var lift in map.Lifts)
            {
                var run = lift.Top - lift.Bottom;
                float t = Mathf.Clamp01(Vector2.Dot(at - lift.Bottom, run) / run.sqrMagnitude);
                if ((at - lift.Bottom - run * t).magnitude < reach + 7f) return false;
            }
            foreach (var cliff in Cliffs.For(map.Id))
                if ((cliff.Position - at).magnitude < cliff.HalfWidth + reach + 14f) return false;
            foreach (var site in map.Sites) if ((at - site.At).magnitude < site.Radius + 25f) return false;
            return true;
        }

        // The big line down the middle of a park: every landing runs straight into the next take-off.
        static readonly (SnowKind kind, float size)[] Line =
        {
            (SnowKind.Rollers, 0.8f), (SnowKind.Tabletop, 0.7f), (SnowKind.StepDown, 0.85f), (SnowKind.Hip, 0.9f), (SnowKind.Tabletop, 0.9f),
            (SnowKind.Berms, 1f), (SnowKind.StepUp, 0.85f), (SnowKind.Tabletop, 1f), (SnowKind.Spine, 1f), (SnowKind.Pyramid, 1f)
        };
        // Beside it, between the rails: smaller, each way down a little different.
        static readonly SnowKind[] Beside = { SnowKind.Tabletop, SnowKind.Spine, SnowKind.StepUp, SnowKind.Pyramid, SnowKind.Hip, SnowKind.Rollers, SnowKind.StepDown };

        static float LaneOf(Piste run, float d) => Mathf.Max(0f, run.HalfWidthAt(d) - 5f) * 0.72f;

        /// <summary>Whether a park is wide enough for a line down its middle with a way past on either side.</summary>
        static bool HasLine(Piste run) => run.HalfWidth >= 19f;

        static bool Clear(MapDefinition map, int own, float start, float length, float side, float halfWidth)
        {
            for (float d = 0f; d <= length; d += 8f)
                if (!Clear(map, own, On(map.Pistes[own], start + d, side), halfWidth + 1f)) return false;
            return true;
        }

        /// <summary>Links feature after feature down the middle of a park.</summary>
        static void Link(MapDefinition map, int piste, float from, float to, List<SnowFeature> snow, System.Func<float, float, bool> busy)
        {
            var run = map.Pistes[piste];
            int n = piste;
            for (float d = from; d < to - 26f;)
            {
                float half = Mathf.Clamp(LaneOf(run, d) - 6f, 4.4f, 9f), scale = Mathf.Lerp(0.6f, 1f, Mathf.InverseLerp(4.4f, 8.5f, half));
                var (kind, size) = Line[n % Line.Length];
                var piece = new SnowFeature(map, kind, piste, d, 0f, half, size * scale);
                if (d + piece.Length > to || busy(d - 2f, d + piece.Length + 6f) || !Clear(map, piste, d, piece.Length, 0f, half))
                {
                    // Something stands here: a shorter one may still fit before it, else on past it.
                    piece = new SnowFeature(map, SnowKind.Spine, piste, d, 0f, half, 0.8f * scale);
                    if (d + piece.Length > to || busy(d - 2f, d + piece.Length + 6f) || !Clear(map, piste, d, piece.Length, 0f, half)) { d += 8f; continue; }
                }
                else n++;
                snow.Add(piece);
                d += piece.Length + 7f;
            }
        }

        /// <summary>Fills a stretch of a run; taken lists the distances already built on.</summary>
        public static void Fill(MapDefinition map, int piste, float from, float to, List<(RailKind, int, float, float, float)> rails,
                                List<(Vector2, Vector2, float)> jumps, List<SnowFeature> snow, params (float from, float to)[] taken)
        {
            var run = map.Pistes[piste];
            int turn = piste * 3, row = 0;
            bool Busy(float a, float b)
            {
                foreach (var (x, y) in taken) if (a < y && b > x) return true;
                return false;
            }
            bool line = HasLine(run);
            if (line) Link(map, piste, from, to, snow, Busy);
            for (float d = from; d < to - 30f; row++)
            {
                float lane = LaneOf(run, d);
                if (row % 2 == 0)
                {
                    if (Busy(d - 4f, d + 24f)) { d += 10f; row--; continue; }
                    foreach (float side in lane > 13f && !line ? new[] { -lane, 0f, lane } : new[] { -lane, lane })
                    {
                        var kind = Order[turn++ % Order.Length];
                        float length = LengthOf(kind), start = d + (side == 0f ? 3f : 0f);
                        var at = run.PointAt(start + length * 0.5f) + Across(run, start) * side;
                        if (Clear(map, piste, at, length * 0.5f + 2f)) rails.Add((kind, piste, start, side, length));
                    }
                    d += 46f;        // room to land and set up for the jumps
                }
                else
                {
                    if (Busy(d - 16f, d + 20f)) { d += 10f; row--; continue; }
                    // The big one in the middle (or to alternate sides on a narrow run), small ones beside it.
                    if (line || lane < 9f)
                    {
                        // Shaped snow on one side, a plain kicker on the other, changing over every time.
                        float shaped = row % 4 == 1 ? lane : -lane, half = Mathf.Clamp(lane * 0.32f, 3.2f, 5f);
                        var piece = new SnowFeature(map, Beside[turn++ % Beside.Length], piste, d - 12f, shaped, half, lane > 13f ? 0.55f : 0.42f);
                        if (Clear(map, piste, piece.Start, piece.Length, shaped, half)) snow.Add(piece);
                        var other = run.PointAt(d) - Across(run, d) * shaped;
                        if (Clear(map, piste, other, 9f)) jumps.Add((other, run.DirectionAt(d), lane > 13f ? 0.7f : 0.55f));
                        d += 44f;
                        continue;
                    }
                    var three = lane > 13f ? new[] { (-lane, 0.55f), (0f, 0.82f), (lane, 0.7f) }
                             : row % 4 == 1 ? new[] { (-lane, 0.55f), (lane, 0.8f) } : new[] { (-lane, 0.8f), (lane, 0.55f) };
                    foreach (var (side, size) in three)
                    {
                        var at = run.PointAt(d) + Across(run, d) * side;
                        if (Clear(map, piste, at, 9f)) jumps.Add((at, run.DirectionAt(d), size));
                    }
                    d += 44f;
                }
            }
        }

        /// <summary>A jump and a rail at the edge of an ordinary run now and then, the middle left to everyone else.</summary>
        public static void Sides(MapDefinition map, int piste, List<(RailKind, int, float, float, float)> rails, List<(Vector2, Vector2, float)> jumps)
        {
            var run = map.Pistes[piste];
            int n = piste;
            for (float d = 190f + piste * 17f % 60f; d < run.Length - 120f; d += 235f, n++)
            {
                float side = (n % 2 == 0 ? 1f : -1f) * (run.HalfWidthAt(d) - 3.6f);
                var at = run.PointAt(d) + Across(run, d) * side;
                bool raced = false;
                foreach (var course in map.Courses) raced |= course.Piste == piste && d > course.From - 30f && d < course.To + 30f;
                foreach (var (index, distance) in map.Kickers) raced |= index == piste && Mathf.Abs(distance - d) < 45f;
                if (raced || !Clear(map, piste, at, 8f)) continue;
                if (n % 3 == 2)
                {
                    var kind = Order[n % Order.Length];
                    if (kind is RailKind.Curved or RailKind.DoubleKink) kind = RailKind.Log;
                    rails.Add((kind, piste, d, side, LengthOf(kind)));
                }
                else jumps.Add((at, run.DirectionAt(d), 0.55f));
            }
        }

        public static Vector2 On(Piste run, float d, float side) => run.PointAt(d) + Across(run, d) * side;

        static Vector2 Across(Piste run, float d) { var f = run.DirectionAt(d); return new Vector2(f.y, -f.x); }
    }
}
