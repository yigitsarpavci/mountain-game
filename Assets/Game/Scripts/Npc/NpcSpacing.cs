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

        // Every query exists twice: on a plain list (a scan of everyone) and on a PointGrid (only those in
        // nearby cells). Both run the same core, which visits the candidates in index order, so results are identical.

        /// <summary>The candidates for a query: everyone (cand null) or those near "at", ascending by index.</summary>
        static int Pick(PointGrid grid, List<Vector2> pts, Vector2 at, float radius, out int[] cand)
        {
            if (grid == null) { cand = null; return pts.Count; }
            int n = grid.Gather(at, radius);
            cand = n < 0 ? null : grid.Buffer;
            return n < 0 ? pts.Count : n;
        }

        /// <summary>Whether there is nobody (but "self") within a gap of a place.</summary>
        public static bool Clear(Vector2 at, List<Vector2> others, float gap, int self = -1) => ClearCore(at, others, null, gap, self);
        public static bool Clear(Vector2 at, PointGrid others, float gap, int self = -1) => ClearCore(at, others.Points, others, gap, self);

        static bool ClearCore(Vector2 at, List<Vector2> pts, PointGrid grid, float gap, int self)
        {
            int n = Pick(grid, pts, at, gap, out var cand);
            for (int k = 0; k < n; k++)
            {
                int i = cand == null ? k : cand[k];
                if (i != self && (pts[i] - at).sqrMagnitude < gap * gap) return false;
            }
            return true;
        }

        /// <summary>Whether a move would take someone into another's room, and nearer to them than before.</summary>
        public static bool Crowds(Vector2 from, Vector2 to, List<Vector2> others, int self, float gap) => CrowdsCore(from, to, others, null, self, gap);
        public static bool Crowds(Vector2 from, Vector2 to, PointGrid others, int self, float gap) => CrowdsCore(from, to, others.Points, others, self, gap);

        static bool CrowdsCore(Vector2 from, Vector2 to, List<Vector2> pts, PointGrid grid, int self, float gap)
        {
            float room = gap - 0.001f;
            int n = Pick(grid, pts, to, gap, out var cand);
            for (int k = 0; k < n; k++)
            {
                int i = cand == null ? k : cand[k];
                if (i == self) continue;
                float after = (pts[i] - to).sqrMagnitude;
                if (after < room * room && after < (pts[i] - from).sqrMagnitude - 1e-6f) return true;
            }
            return false;
        }

        /// <summary>
        /// A place for someone new: one that is open, has nobody near and is outside the ground
        /// kept free. It tries places offered by "sample"; if none of those will do, it searches
        /// outward from the first, so that two who were offered the same place never share it.
        /// </summary>
        public static Vector2 Spread(System.Func<Vector2> sample, ObstacleMap map, float room, List<Vector2> taken, float gap,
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
        public static Vector2 Avoid(Vector2 from, Vector2 heading, List<Vector2> others, int self, float reach, out float pace)
            => AvoidCore(from, heading, others, null, self, reach, out pace);
        public static Vector2 Avoid(Vector2 from, Vector2 heading, PointGrid others, int self, float reach, out float pace)
            => AvoidCore(from, heading, others.Points, others, self, reach, out pace);

        static Vector2 AvoidCore(Vector2 from, Vector2 heading, List<Vector2> pts, PointGrid grid, int self, float reach, out float pace)
        {
            pace = 1f;
            heading.Normalize();
            var right = new Vector2(heading.y, -heading.x);
            var way = heading;
            int n = Pick(grid, pts, from, reach, out var cand);
            for (int k = 0; k < n; k++)
            {
                int i = cand == null ? k : cand[k];
                if (i == self) continue;
                var off = pts[i] - from;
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
        static Vector2 Parted(Vector2 at, List<Vector2> pts, PointGrid grid, int self, float gap)
        {
            // A move lands "gap" from someone who was within "gap" of where it started, so the next
            // one can be up to 2 gap further on. Look wide, and fall back to everyone if it drifts further.
            float reach = gap * 4f;
            var centre = at;
            int n = Pick(grid, pts, centre, reach, out var cand);
            int[] own = null;
            for (int pass = 0; pass < 3; pass++)
            {
                bool moved = false;
                for (int k = 0; k < n; k++)
                {
                    int i = cand == null ? k : cand[k];
                    if (i == self) continue;
                    var off = at - pts[i];
                    float range = off.magnitude;
                    if (range >= gap) continue;
                    // Two on the very same spot each have their own way out of it.
                    float spin = Mathf.Max(0, self) * 2.39996f;
                    var way = range > 1e-4f ? off / range : new Vector2(Mathf.Cos(spin), Mathf.Sin(spin));
                    at = pts[i] + way * (gap + 0.002f);
                    moved = true;
                    if (cand != null && (at - centre).sqrMagnitude > (reach - gap) * (reach - gap))
                    {
                        // Drifted out of what was looked at: carry on through everyone.
                        if (own == null || own.Length < pts.Count) own = new int[pts.Count];
                        for (int j = 0; j < pts.Count; j++) own[j] = j;
                        cand = own; n = pts.Count; k = i;
                    }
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
        public static Vector2 KeepApart(ObstacleMap map, Vector2 from, Vector2 to, List<Vector2> others, int self,
                                        float gap, float radius, float most) => KeepApartCore(map, from, to, others, null, self, gap, radius, most);
        public static Vector2 KeepApart(ObstacleMap map, Vector2 from, Vector2 to, PointGrid others, int self,
                                        float gap, float radius, float most) => KeepApartCore(map, from, to, others.Points, others, self, gap, radius, most);

        static Vector2 KeepApartCore(ObstacleMap map, Vector2 from, Vector2 to, List<Vector2> pts, PointGrid grid, int self,
                                     float gap, float radius, float most)
        {
            var step = Vector2.MoveTowards(from, Parted(to, pts, grid, self, gap), most);
            if (!CrowdsCore(from, step, pts, grid, self, gap) && Open(map, from, step, radius)) return step;
            // Failing that, only make room where they stand.
            var aside = Vector2.MoveTowards(from, Parted(from, pts, grid, self, gap), most);
            if (!CrowdsCore(from, aside, pts, grid, self, gap) && Open(map, from, aside, radius)) return aside;
            return from;
        }

        /// <summary>
        /// What a skier does about others near them: "shift" is how far to the side (positive to
        /// the right, looking downhill) they should move off their line, and "limit" the speed
        /// that keeps them off the back of the one in front.
        /// </summary>
        public static void Yield(Vector2 at, Vector2 downhill, float look, List<Vector2> others, List<Vector2> motion,
                                 int self, out float shift, out float limit) => YieldCore(at, downhill, look, others, null, motion, self, out shift, out limit);
        public static void Yield(Vector2 at, Vector2 downhill, float look, PointGrid others, List<Vector2> motion,
                                 int self, out float shift, out float limit) => YieldCore(at, downhill, look, others.Points, others, motion, self, out shift, out limit);

        static void YieldCore(Vector2 at, Vector2 downhill, float look, List<Vector2> pts, PointGrid grid, List<Vector2> motion,
                              int self, out float shift, out float limit)
        {
            shift = 0f;
            limit = float.MaxValue;
            var right = new Vector2(downhill.y, -downhill.x);
            // Everyone counted is within "look" ahead and under a berth to the side (a hair more for rounding).
            int n = Pick(grid, pts, at, (Mathf.Max(look, SkierGap) + SkierBerth) * 1.01f + 0.1f, out var cand);
            for (int k = 0; k < n; k++)
            {
                int i = cand == null ? k : cand[k];
                if (i == self) continue;
                var off = pts[i] - at;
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
                                 List<Vector2> others, int self) => GlideCore(piste, distance, side, ref newDistance, ref newSide, others, null, self);
        public static bool Glide(Piste piste, float distance, float side, ref float newDistance, ref float newSide,
                                 PointGrid others, int self) => GlideCore(piste, distance, side, ref newDistance, ref newSide, others.Points, others, self);

        static bool GlideCore(Piste piste, float distance, float side, ref float newDistance, ref float newSide,
                              List<Vector2> pts, PointGrid grid, int self)
        {
            var from = OnRun(piste, distance, side);
            if (!CrowdsCore(from, OnRun(piste, newDistance, newSide), pts, grid, self, SkierGap)) return true;
            if (!CrowdsCore(from, OnRun(piste, newDistance, side), pts, grid, self, SkierGap)) { newSide = side; return true; }
            newDistance = distance;
            if (CrowdsCore(from, OnRun(piste, distance, newSide), pts, grid, self, SkierGap)) newSide = side;
            return false;
        }

        /// <summary>
        /// The first place between two distances down a run where a skier may start again: with
        /// nobody about, nothing standing there and out of the player's notice. -1 if there is none.
        /// </summary>
        public static float RestartDistance(Piste piste, float from, float to, float step, ObstacleMap map,
                                            List<Vector2> others, int self, float gap, in Sight sight)
            => RestartCore(piste, from, to, step, map, others, null, self, gap, sight);
        public static float RestartDistance(Piste piste, float from, float to, float step, ObstacleMap map,
                                            PointGrid others, int self, float gap, in Sight sight)
            => RestartCore(piste, from, to, step, map, others.Points, others, self, gap, sight);

        static float RestartCore(Piste piste, float from, float to, float step, ObstacleMap map,
                                 List<Vector2> pts, PointGrid grid, int self, float gap, in Sight sight)
        {
            for (float distance = from; distance <= to && distance < piste.Length - 20f; distance += step)
            {
                var at = piste.PointAt(distance);
                if (sight.Notices(at) || !ClearCore(at, pts, grid, gap, self)) continue;
                if (map == null || map.Free(at, 1f)) return distance;
            }
            return -1f;
        }
    }

    /// <summary>
    /// A list of flat positions that also knows who is near whom: a hashed grid of cells, kept up to date as
    /// places are set, so a query looks only at nearby people and no frame rebuilds anything. Reuses its arrays.
    /// </summary>
    public sealed class PointGrid
    {
        const float Cell = 8f;
        const int Buckets = 512, MaxCells = 100;

        readonly List<Vector2> pts = new();
        readonly int[] head = new int[Buckets];
        int[] next = new int[64], bucket = new int[64];
        int[] found = new int[64];
        readonly int[] seen = new int[MaxCells];

        public PointGrid() { System.Array.Fill(head, -1); }

        /// <summary>The places themselves, in index order. Read only: set places through the indexer.</summary>
        public List<Vector2> Points => pts;
        public int Count => pts.Count;
        /// <summary>The indices found by the last Gather, ascending.</summary>
        public int[] Buffer => found;

        public Vector2 this[int i]
        {
            get => pts[i];
            set
            {
                pts[i] = value;
                int b = BucketOf(value);
                if (b == bucket[i]) return;
                Unlink(i);
                Link(i, b);
            }
        }

        public void Add(Vector2 p)
        {
            int i = pts.Count;
            pts.Add(p);
            if (i >= next.Length)
            {
                System.Array.Resize(ref next, next.Length * 2);
                System.Array.Resize(ref bucket, bucket.Length * 2);
            }
            Link(i, BucketOf(p));
        }

        public void RemoveRange(int start, int count)
        {
            for (int i = start + count - 1; i >= start; i--) Unlink(i);
            pts.RemoveRange(start, count);
        }

        static int Cx(float v) => Mathf.FloorToInt(v / Cell);
        static int BucketFor(int cx, int cy) => (int)(((uint)cx * 73856093u ^ (uint)cy * 19349663u) % Buckets);
        static int BucketOf(Vector2 p) => BucketFor(Cx(p.x), Cx(p.y));

        void Link(int i, int b) { bucket[i] = b; next[i] = head[b]; head[b] = i; }

        void Unlink(int i)
        {
            int b = bucket[i];
            if (head[b] == i) { head[b] = next[i]; return; }
            for (int j = head[b]; j >= 0; j = next[j])
                if (next[j] == i) { next[j] = next[i]; return; }
        }

        /// <summary>
        /// Puts the indices of everyone who may be within "radius" of "at" (a superset) into Buffer, ascending,
        /// and returns how many; -1 when the area is so big that everyone should be looked at.
        /// </summary>
        public int Gather(Vector2 at, float radius)
        {
            int x0 = Cx(at.x - radius), x1 = Cx(at.x + radius), y0 = Cx(at.y - radius), y1 = Cx(at.y + radius);
            if ((long)(x1 - x0 + 1) * (y1 - y0 + 1) > MaxCells) return -1;
            int n = 0, buckets = 0;
            for (int cx = x0; cx <= x1; cx++)
                for (int cy = y0; cy <= y1; cy++)
                {
                    int b = BucketFor(cx, cy);
                    bool again = false;
                    for (int s = 0; s < buckets; s++) if (seen[s] == b) { again = true; break; }
                    if (again) continue;
                    seen[buckets++] = b;
                    for (int i = head[b]; i >= 0; i = next[i])
                    {
                        if (n == found.Length) System.Array.Resize(ref found, found.Length * 2);
                        found[n++] = i;
                    }
                }
            for (int a = 1; a < n; a++)
            {
                int v = found[a], j = a - 1;
                while (j >= 0 && found[j] > v) { found[j + 1] = found[j]; j--; }
                found[j + 1] = v;
            }
            return n;
        }
    }
}
