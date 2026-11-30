using System.Collections.Generic;
using UnityEngine;

namespace Mountain
{
    /// <summary>Where the player is looking from, flat on the map: nobody may appear or vanish where it would be noticed.</summary>
    public readonly struct Sight
    {
        /// <summary>Anything this near is noticed wherever you look; anything beyond "Far" is too small to be, m.</summary>
        public const float Near = 40f, Far = 220f;
        /// <summary>The cosine of the half angle watched: wider than the screen, so turning a little shows nothing.</summary>
        const float HalfView = 0.5f;

        public readonly Vector2 Eye, Facing;

        public Sight(Vector2 eye, Vector2 facing)
        {
            Eye = eye;
            Facing = facing.sqrMagnitude > 1e-4f ? facing.normalized : Vector2.zero;
        }

        public bool Notices(Vector2 point)
        {
            var off = point - Eye;
            float range = off.magnitude;
            if (range < Near) return true;
            if (range > Far) return false;
            // With no way of looking known (straight down), everything fairly near counts.
            if (Facing == Vector2.zero) return range < Far * 0.5f;
            return Vector2.Dot(off / range, Facing) > HalfView;
        }
    }

    /// <summary>How people keep their own room among one another. Plain sums, so they can be tested.</summary>
    public static class NpcSpacing
    {
        /// <summary>The least there ever is between the middles of two people on foot, m.</summary>
        public const float WalkerGap = 0.8f;
        /// <summary>The same between two sliding, and the room they try to leave each other.</summary>
        public const float SkierGap = 1.5f, SkierBerth = 3.2f;
        /// <summary>How much clear snow a skier needs to start again at the top.</summary>
        public const float RestartGap = 12f;

        /// <summary>Where someone is put who is not there for the moment: out of everyone's way.</summary>
        public static readonly Vector2 Nowhere = new(1e6f, 1e6f);

        /// <summary>Whether there is nobody (but "self") within a gap of a place.</summary>
        public static bool Clear(Vector2 at, IReadOnlyList<Vector2> others, float gap, int self = -1)
        {
            for (int i = 0; i < others.Count; i++)
                if (i != self && (others[i] - at).sqrMagnitude < gap * gap) return false;
            return true;
        }

        /// <summary>Whether a move would take someone into another's room, and nearer to them than before.</summary>
        public static bool Crowds(Vector2 from, Vector2 to, IReadOnlyList<Vector2> others, int self, float gap)
        {
            float room = gap - 0.001f;
            for (int i = 0; i < others.Count; i++)
            {
                if (i == self) continue;
                float after = (others[i] - to).sqrMagnitude;
                if (after < room * room && after < (others[i] - from).sqrMagnitude - 1e-6f) return true;
            }
            return false;
        }

        /// <summary>
        /// A place for someone new: one that is open, has nobody near and is outside the ground
        /// kept free. It tries places offered by "sample"; if none of those will do, it searches
        /// outward from the first, so that two who were offered the same place never share it.
        /// </summary>
        public static Vector2 Spread(System.Func<Vector2> sample, ObstacleMap map, float room, IReadOnlyList<Vector2> taken, float gap,
                                     int self = -1, Vector2 keepAway = default, float keepRadius = 0f, int tries = 60)
        {
            bool Fits(Vector2 p) => (keepRadius <= 0f || (p - keepAway).sqrMagnitude >= keepRadius * keepRadius)
                                    && Clear(p, taken, gap, self) && (map == null || map.Free(p, room));
            Vector2 first = default;
            for (int i = 0; i < tries; i++)
            {
                var at = sample();
                if (Fits(at)) return at;
                if (i == 0) first = at;
            }
            for (float ring = 0.5f; ring <= 60f; ring += 0.5f)
            {
                int around = Mathf.CeilToInt(ring * Mathf.PI * 2f / 0.7f);
                for (int k = 0; k < around; k++)
                {
                    float a = k * Mathf.PI * 2f / around;
                    var at = first + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * ring;
                    if (Fits(at)) return at;
                }
            }
            return first;
        }

        /// <summary>
        /// Which way to walk so as to pass others with room to spare. Everyone keeps to their
        /// own right, so two meeting head on step to opposite sides. "Pace" (up to 1) is how
        /// much to slow for someone close in front.
        /// </summary>
        public static Vector2 Avoid(Vector2 from, Vector2 heading, IReadOnlyList<Vector2> others, int self, float reach, out float pace)
        {
            pace = 1f;
            heading.Normalize();
            var right = new Vector2(heading.y, -heading.x);
            var way = heading;
            for (int i = 0; i < others.Count; i++)
            {
                if (i == self) continue;
                var off = others[i] - from;
                float range = off.magnitude;
                if (range >= reach || range < 1e-4f) continue;
                float ahead = Vector2.Dot(off, heading) / range;
                if (ahead < -0.2f && range > WalkerGap * 1.1f) continue;      // behind, and no bother
                float near = 1f - Mathf.InverseLerp(WalkerGap, reach, range);
                way -= off / range * (0.5f * near * near);
                if (ahead <= 0.3f) continue;
                way += right * ((Vector2.Dot(off, right) > 0.3f ? -0.9f : 0.9f) * near);
                if (ahead > 0.8f && range < 1.4f) pace = Mathf.Min(pace, Mathf.Lerp(0.35f, 1f, Mathf.InverseLerp(WalkerGap, 1.4f, range)));
            }
            return way.sqrMagnitude > 1e-4f ? way.normalized : right;
        }

        /// <summary>A place moved just far enough to leave everyone their gap.</summary>
        static Vector2 Parted(Vector2 at, IReadOnlyList<Vector2> others, int self, float gap)
        {
            for (int pass = 0; pass < 3; pass++)
            {
                bool moved = false;
                for (int i = 0; i < others.Count; i++)
                {
                    if (i == self) continue;
                    var off = at - others[i];
                    float range = off.magnitude;
                    if (range >= gap) continue;
                    // Two on the very same spot each have their own way out of it.
                    float own = Mathf.Max(0, self) * 2.39996f;
                    var way = range > 1e-4f ? off / range : new Vector2(Mathf.Cos(own), Mathf.Sin(own));
                    at = others[i] + way * (gap + 0.002f);
                    moved = true;
                }
                if (!moved) break;
            }
            return at;
        }

        static bool Open(ObstacleMap map, Vector2 from, Vector2 to, float radius)
        {
            if (map == null) return true;
            float after = map.Clearance(to, radius);
            return after >= radius - 0.002f || after >= map.Clearance(from, radius) - 0.002f;
        }

        /// <summary>
        /// Where a step really ends: where it was meant to, bent aside round anyone in the way,
        /// or nowhere if that cannot be done. It never takes anyone further into another's room,
        /// nor into a solid thing, and never further than "most" metres.
        /// </summary>
        public static Vector2 KeepApart(ObstacleMap map, Vector2 from, Vector2 to, IReadOnlyList<Vector2> others, int self,
                                        float gap, float radius, float most)
        {
            var step = Vector2.MoveTowards(from, Parted(to, others, self, gap), most);
            if (!Crowds(from, step, others, self, gap) && Open(map, from, step, radius)) return step;
            // Failing that, only make room where they stand.
            var aside = Vector2.MoveTowards(from, Parted(from, others, self, gap), most);
            if (!Crowds(from, aside, others, self, gap) && Open(map, from, aside, radius)) return aside;
            return from;
        }

        /// <summary>
        /// What a skier does about others near them: "shift" is how far to the side (positive to
        /// the right, looking downhill) they should move off their line, and "limit" the speed
        /// that keeps them off the back of the one in front.
        /// </summary>
        public static void Yield(Vector2 at, Vector2 downhill, float look, IReadOnlyList<Vector2> others, IReadOnlyList<Vector2> motion,
                                 int self, out float shift, out float limit)
        {
            shift = 0f;
            limit = float.MaxValue;
            var right = new Vector2(downhill.y, -downhill.x);
            for (int i = 0; i < others.Count; i++)
            {
                if (i == self) continue;
                var off = others[i] - at;
                float ahead = Vector2.Dot(off, downhill);
                if (ahead < -SkierGap || ahead > look) continue;
                float aside = Vector2.Dot(off, right);
                float width = Mathf.Abs(aside);
                if (width >= SkierBerth) continue;
                // Away from them; right behind one, odd and even numbers choose different sides.
                float way = width > 0.15f ? -Mathf.Sign(aside) : (self & 1) == 0 ? 1f : -1f;
                shift += way * (SkierBerth - width) * (1f - 0.6f * Mathf.Clamp01(ahead / look));
                if (ahead > 0f && width < SkierGap)
                {
                    float theirs = Mathf.Max(0f, Vector2.Dot(motion[i], downhill));
                    limit = Mathf.Min(limit, theirs + Mathf.Max(0f, ahead - SkierGap * 1.4f) * 0.7f);
                }
            }
            shift = Mathf.Clamp(shift, -SkierBerth, SkierBerth);
        }

        /// <summary>The way a run heads at a place, turning smoothly from one stretch of it to the next.</summary>
        public static Vector2 Downhill(Piste piste, float distance)
        {
            float on = Mathf.Clamp(distance, 2f, Mathf.Max(2f, piste.Length - 2f));
            var way = piste.PointAt(on + 2f) - piste.PointAt(on - 2f);
            return way.sqrMagnitude > 1e-6f ? way.normalized : piste.DirectionAt(distance);
        }

        /// <summary>A place some way down a run and to one side of its middle.</summary>
        public static Vector2 OnRun(Piste piste, float distance, float side)
        {
            var d = Downhill(piste, distance);
            return piste.PointAt(distance) + new Vector2(d.y, -d.x) * side;
        }

        /// <summary>
        /// How much of a skier's move can be made without closing in on anyone: all of it, only
        /// the way down, only the way across, or none. False if they could not go on down.
        /// </summary>
        public static bool Glide(Piste piste, float distance, float side, ref float newDistance, ref float newSide,
                                 IReadOnlyList<Vector2> others, int self)
        {
            var from = OnRun(piste, distance, side);
            if (!Crowds(from, OnRun(piste, newDistance, newSide), others, self, SkierGap)) return true;
            if (!Crowds(from, OnRun(piste, newDistance, side), others, self, SkierGap)) { newSide = side; return true; }
            newDistance = distance;
            if (Crowds(from, OnRun(piste, distance, newSide), others, self, SkierGap)) newSide = side;
            return false;
        }

        /// <summary>
        /// The first place between two distances down a run where a skier may start again: with
        /// nobody about, nothing standing there and out of the player's notice. -1 if there is none.
        /// </summary>
        public static float RestartDistance(Piste piste, float from, float to, float step, ObstacleMap map,
                                            IReadOnlyList<Vector2> others, int self, float gap, in Sight sight)
        {
            for (float distance = from; distance <= to && distance < piste.Length - 20f; distance += step)
            {
                var at = piste.PointAt(distance);
                if (sight.Notices(at) || !Clear(at, others, gap, self)) continue;
                if (map == null || map.Free(at, 1f)) return distance;
            }
            return -1f;
        }
    }
}
