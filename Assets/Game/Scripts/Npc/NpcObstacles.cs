using System.Collections.Generic;
using UnityEngine;

namespace Mountain
{
    /// <summary>
    /// The ground something takes up, seen from above: a rectangle at any angle, with its
    /// edges grown by a rounding. A circle is one with no sides, only the rounding.
    /// </summary>
    public readonly struct Footprint
    {
        public readonly Vector2 Centre, Axis;       // the axis the length runs along
        public readonly float HalfLength, HalfWidth, Round;

        Footprint(Vector2 centre, Vector2 axis, float halfLength, float halfWidth, float round)
        {
            Centre = centre; Axis = axis; HalfLength = halfLength; HalfWidth = halfWidth; Round = round;
        }

        public static Footprint Circle(Vector2 centre, float radius) => new(centre, Vector2.right, 0f, 0f, radius);

        public static Footprint Box(Vector2 centre, Vector2 axis, float halfLength, float halfWidth) =>
            new(centre, axis.sqrMagnitude > 1e-8f ? axis.normalized : Vector2.right, halfLength, halfWidth, 0f);

        /// <summary>How far half of its surrounding upright rectangle reaches each way.</summary>
        public Vector2 Extents => new(
            Mathf.Abs(Axis.x) * HalfLength + Mathf.Abs(Axis.y) * HalfWidth + Round,
            Mathf.Abs(Axis.y) * HalfLength + Mathf.Abs(Axis.x) * HalfWidth + Round);

        /// <summary>Distance from a point to the edge; below zero inside.</summary>
        public float Distance(Vector2 point)
        {
            var off = point - Centre;
            float u = Mathf.Abs(off.x * Axis.x + off.y * Axis.y) - HalfLength;
            float v = Mathf.Abs(off.y * Axis.x - off.x * Axis.y) - HalfWidth;
            float outU = u > 0f ? u : 0f, outV = v > 0f ? v : 0f;
            float inside = Mathf.Min(Mathf.Max(u, v), 0f);
            return Mathf.Sqrt(outU * outU + outV * outV) + inside - Round;
        }

        /// <summary>The quickest way out from a point.</summary>
        public Vector2 Outward(Vector2 point)
        {
            var off = point - Centre;
            var side = new Vector2(-Axis.y, Axis.x);
            float a = Vector2.Dot(off, Axis), b = Vector2.Dot(off, side);
            float u = Mathf.Abs(a) - HalfLength, v = Mathf.Abs(b) - HalfWidth;
            float su = a < 0f ? -1f : 1f, sv = b < 0f ? -1f : 1f;
            if (u > 0f || v > 0f)
            {
                var way = Axis * (su * Mathf.Max(u, 0f)) + side * (sv * Mathf.Max(v, 0f));
                return way.normalized;
            }
            return u > v ? Axis * su : side * sv;
        }

        /// <summary>
        /// The footprint of a box in the world, given its middle and the three half edges, and
        /// how far it reaches above and below that middle.
        /// </summary>
        public static Footprint FromBox(Vector3 centre, Vector3 a, Vector3 b, Vector3 c, out float halfHeight)
        {
            halfHeight = Mathf.Abs(a.y) + Mathf.Abs(b.y) + Mathf.Abs(c.y);
            Vector2 fa = new(a.x, a.z), fb = new(b.x, b.z), fc = new(c.x, c.z);
            var axis = fa.sqrMagnitude >= fb.sqrMagnitude ? fa : fb;
            if (fc.sqrMagnitude > axis.sqrMagnitude) axis = fc;
            axis = axis.sqrMagnitude > 1e-8f ? axis.normalized : Vector2.right;
            var side = new Vector2(-axis.y, axis.x);
            float length = Mathf.Abs(Vector2.Dot(fa, axis)) + Mathf.Abs(Vector2.Dot(fb, axis)) + Mathf.Abs(Vector2.Dot(fc, axis));
            float width = Mathf.Abs(Vector2.Dot(fa, side)) + Mathf.Abs(Vector2.Dot(fb, side)) + Mathf.Abs(Vector2.Dot(fc, side));
            return Box(new Vector2(centre.x, centre.z), axis, length, width);
        }

        /// <summary>Whether something between two heights is in a person's way: not flat on the snow, not overhead.</summary>
        public static bool InTheWay(float bottom, float top, float ground) => top > ground + 0.2f && bottom < ground + 1.85f;
    }

    /// <summary>Everything in the way, sorted into squares of ground so that looking is cheap.</summary>
    public class ObstacleMap
    {
        const float Cell = 6f;
        readonly Dictionary<long, List<Footprint>> grid = new();

        public int Count { get; private set; }

        static int Index(float v) => Mathf.FloorToInt(v / Cell);
        static long Key(int x, int z) => ((long)x << 32) ^ (uint)z;

        public void Add(in Footprint footprint)
        {
            var c = footprint.Centre;
            var e = footprint.Extents;
            for (int x = Index(c.x - e.x); x <= Index(c.x + e.x); x++)
            for (int z = Index(c.y - e.y); z <= Index(c.y + e.y); z++)
            {
                if (!grid.TryGetValue(Key(x, z), out var list)) grid[Key(x, z)] = list = new List<Footprint>(4);
                list.Add(footprint);
            }
            Count++;
        }

        /// <summary>Distance to the nearest thing, or "within" if nothing is that near.</summary>
        public float Clearance(Vector2 point, float within) => Nearest(point, within, out _);

        float Nearest(Vector2 point, float within, out Footprint nearest)
        {
            float best = within;
            nearest = default;
            int x1 = Index(point.x + within), z1 = Index(point.y + within);
            for (int x = Index(point.x - within); x <= x1; x++)
            for (int z = Index(point.y - within); z <= z1; z++)
            {
                if (!grid.TryGetValue(Key(x, z), out var list)) continue;
                for (int i = 0; i < list.Count; i++)
                {
                    float d = list[i].Distance(point);
                    if (d >= best) continue;
                    best = d;
                    nearest = list[i];
                }
            }
            return best;
        }

        public bool Free(Vector2 point, float radius) => Clearance(point, radius) >= radius;

        /// <summary>
        /// How far a body of some size can go along a straight line before touching something.
        /// "Start" is the clearance where the whole journey began: whoever is already against
        /// a thing may always move away from it.
        /// </summary>
        public float FreeLength(Vector2 from, Vector2 to, float radius, float start)
        {
            float length = Vector2.Distance(from, to);
            int steps = Mathf.Max(1, Mathf.CeilToInt(length / Mathf.Max(0.05f, radius * 0.7f)));
            for (int i = 1; i <= steps; i++)
            {
                float d = Clearance(Vector2.Lerp(from, to, i / (float)steps), radius);
                if (d < radius && d < start - 0.002f) return length * (i - 1) / steps;
            }
            return length;
        }

        /// <summary>The nearest place to a point where a body of some size touches nothing.</summary>
        public Vector2 PushOut(Vector2 point, float radius)
        {
            for (int pass = 0; pass < 4; pass++)
            {
                float d = Nearest(point, radius, out var thing);
                if (d >= radius) break;
                point += thing.Outward(point) * (radius - d + 0.001f);
            }
            return point;
        }
    }

    /// <summary>How people find their way round things. Plain sums, so they can be tested.</summary>
    public static class NpcSteering
    {
        static readonly float[] Turns = { 25f, 50f, 75f, 100f, 130f, 160f };

        static Vector2 Turn(Vector2 v, float degrees)
        {
            float r = degrees * Mathf.Deg2Rad, c = Mathf.Cos(r), s = Mathf.Sin(r);
            return new Vector2(v.x * c - v.y * s, v.x * s + v.y * c);
        }

        /// <summary>
        /// Which way to step to get on toward a wanted direction. "Hand" remembers the side a
        /// walker has chosen to pass on (-1, 1, or 0 for none), so that they do not dither.
        /// </summary>
        public static Vector2 Around(ObstacleMap map, Vector2 from, Vector2 wanted, float look, float radius, ref int hand)
        {
            wanted.Normalize();
            float start = map.Clearance(from, radius);
            float best = map.FreeLength(from, from + wanted * look, radius, start);
            if (best >= look - 0.001f) { hand = 0; return wanted; }
            var way = wanted;
            int chosen = hand;
            // The side already chosen is tried right round before the other is thought of.
            for (int pass = 0; pass < (hand == 0 ? 1 : 2); pass++)
                foreach (float angle in Turns)
                    for (int k = 0; k < (hand == 0 ? 2 : 1); k++)
                    {
                        int side = hand == 0 ? (k == 0 ? 1 : -1) : pass == 0 ? hand : -hand;
                        var tried = Turn(wanted, angle * side);
                        float free = map.FreeLength(from, from + tried * look, radius, start);
                        if (free >= look - 0.001f) { hand = side; return tried; }
                        if (free > best + 0.05f) { best = free; way = tried; chosen = side; }
                    }
            hand = chosen;
            return way;
        }

        const float Settle = 7f;

        /// <summary>
        /// One instant of walking. People go the way they face: they turn toward where they
        /// want to go no faster than "turn" (deg/s), and slow while it is off to the side, so
        /// that to go back they stop and turn round, and never walk backwards.
        /// </summary>
        public static void Gait(ref Vector2 facing, ref float speed, Vector2 wanted, float pace, float turn, float accel, float dt)
        {
            float off = Vector2.SignedAngle(facing, wanted);
            // Quickest when far out, easing as they come round, so that small changes of mind
            // from one instant to the next hardly show.
            float step = Mathf.Clamp(off * (1f - Mathf.Exp(-Settle * dt)), -turn * dt, turn * dt);
            facing = Turn(facing, step).normalized;
            float onward = Mathf.Max(0f, Mathf.Cos((off - step) * Mathf.Deg2Rad));
            speed = Mathf.MoveTowards(speed, pace * onward, accel * dt);
        }

        /// <summary>
        /// The fastest a skier really goes sideways, m/s: never much faster than they are
        /// going, so that nobody who has pulled up slides off to the side. One who means to
        /// go on but is held (by a thing, or someone in front) may still side-step slowly.
        /// </summary>
        public static float CrabSpeed(float speed, bool stopping) =>
            Mathf.Max(stopping ? 0f : 0.6f, Mathf.Min(SideSpeed(speed), speed * 1.2f));

        /// <summary>The tightest arc someone holds at this speed, m: what the edges carry, and never a pivot on the spot.</summary>
        public static float TightestArc(float speed, float skill, bool hurried) =>
            hurried ? Mathf.Max(3f, speed * speed / 8f) : Mathf.Max(Mathf.Lerp(6f, 8f, skill), speed * speed / Mathf.Lerp(3.2f, 5.4f, skill));

        /// <summary>Turns a skier's course toward another, rolling into the arc and out of it, no tighter than they can hold.</summary>
        public static float Carve(float course, float aim, ref float rate, float speed, float skill, bool hurried, float dt)
        {
            if (dt <= 1e-5f) return course;
            float most = speed / TightestArc(speed, skill, hurried), ease = hurried ? 0.25f : 0.5f;
            float wanted = Mathf.Clamp((aim - course) / ease, -most, most);
            // Onto the other edge takes a moment.
            rate = Mathf.MoveTowards(rate, wanted, most * (hurried ? 6f : 2.6f) * dt);
            return Mathf.Clamp(course + rate * dt, -1.3f, 1.3f);
        }

        /// <summary>
        /// Which way a skier's skis point. "Drift" is how fast they are going to the right of
        /// the run. Slowing to a stop they swing across the slope toward "across" (1 right,
        /// -1 left), which is only changed while they are properly under way.
        /// </summary>
        public static Vector2 SkiHeading(Vector2 downhill, float speed, float drift, ref int across)
        {
            if (across == 0 || speed >= 1.2f && Mathf.Abs(drift) > 0.6f) across = drift < 0f ? -1 : 1;
            var right = new Vector2(downhill.y, -downhill.x);
            float slope = speed > 0.4f ? Mathf.Clamp(drift / speed, -1.5f, 1.5f) : 0f;
            var heading = (downhill + right * slope).normalized;
            if (speed < 1.2f) heading = Vector2.Lerp(right * across, heading, speed / 1.2f).normalized;
            return heading;
        }

        /// <summary>How far to the side a skier is some metres on, making for a new line.</summary>
        static float SideAt(float side, float target, float perMetre, float ahead) => Mathf.MoveTowards(side, target, perMetre * ahead);

        /// <summary>How fast a skier moves sideways, m/s.</summary>
        public static float SideSpeed(float speed) => Mathf.Max(1f, speed * 0.85f);

        /// <summary>How far down the run a skier gets, making for a line to one side, before touching something.</summary>
        public static float RunFree(ObstacleMap map, Piste piste, float distance, float side, float target,
                                    float speed, float look, float radius)
        {
            const float step = 0.6f;       // short, so the checked line is the one really skied
            float perMetre = SideSpeed(speed) / Mathf.Max(0.3f, speed);
            Vector2 At(float on) => NpcSpacing.OnRun(piste, distance + on, SideAt(side, target, perMetre, on));
            var from = At(0f);
            float start = map.Clearance(from, radius);
            for (float ahead = 0f; ahead < look; ahead += step)
            {
                float next = Mathf.Min(look, ahead + step);
                var to = At(next);
                float free = map.FreeLength(from, to, radius, start);
                if (free < Vector2.Distance(from, to) - 0.001f) return ahead;
                from = to;
            }
            return look;
        }

        /// <summary>
        /// The line a skier should make for: the one they want if it is clear; otherwise the
        /// one they were already taking round something; otherwise the clear one that needs
        /// the least change. "Free" is how far it is clear, up to "look".
        /// </summary>
        public static float PassSide(ObstacleMap map, Piste piste, float distance, float side, float wanted, float previous,
                                     float speed, float look, float radius, out float free)
        {
            free = RunFree(map, piste, distance, side, wanted, speed, look, radius);
            if (free >= look) return wanted;
            float best = wanted;
            float held = RunFree(map, piste, distance, side, previous, speed, look, radius);
            if (held >= look) { free = held; return previous; }
            if (held > free) { free = held; best = previous; }
            const float step = 0.7f;
            for (int i = 0; i <= 20; i++)
                for (int k = 0; k < (i == 0 ? 1 : 2); k++)
                {
                    // The side nearer to where they wanted to be comes first.
                    float sign = (wanted >= side ? 1f : -1f) * (k == 0 ? 1f : -1f);
                    float target = side + sign * i * step;
                    if (Mathf.Abs(target) > Mathf.Max(piste.HalfWidth + 4f, Mathf.Abs(side))) continue;
                    float length = RunFree(map, piste, distance, side, target, speed, look, radius);
                    if (length >= look) { free = length; return target; }
                    if (length > free) { free = length; best = target; }
                }
            return best;
        }

        /// <summary>
        /// Where along a seat the k-th of some passengers sits, m from its middle. "Jitter"
        /// (-1..1) places someone alone. On a chair, the footrest's struts hang 0.62 m either
        /// side of the middle, and legs must pass them by.
        /// </summary>
        public static float SeatPlace(LiftKind kind, int count, int k, float jitter)
        {
            if (count == 1)
                return jitter * (kind == LiftKind.Gondola ? 0.55f : kind == LiftKind.Chair ? 0.26f : 0.1f);
            float spread = kind == LiftKind.Gondola ? 0.55f : kind != LiftKind.Chair ? 0.55f : count == 2 ? 0.6f : 0.68f;
            return (k - (count - 1) * 0.5f) * spread;
        }
    }
}
