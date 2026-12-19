using System.Collections.Generic;
using UnityEngine;

namespace Mountain
{
    public enum NaturalHitKind { WindLip, Step, Pillow, Whale, Gully }

    /// <summary>One natural shape in the open snow: where its lip is, which way is down, how big it is.</summary>
    public readonly struct NaturalHit
    {
        public readonly NaturalHitKind Kind;
        public readonly Vector2 At, Down;
        public readonly float Size, Seed;

        public NaturalHit(NaturalHitKind kind, Vector2 at, Vector2 down, float size, float seed)
        {
            Kind = kind; At = at; Down = down; Size = size; Seed = seed;
        }

        /// <summary>Nothing of it lies further than this from its middle (m).</summary>
        public const float Reach = 23f;

        /// <summary>Half the width that has to stay free of trees and rocks (m).</summary>
        public float HalfWidth => Kind switch
        {
            NaturalHitKind.WindLip => 6f, NaturalHitKind.Step => 8.5f, NaturalHitKind.Pillow => 6f, NaturalHitKind.Whale => 10f, _ => 9f
        };

        static float Smooth(float t) { t = Mathf.Clamp01(t); return t * t * (3f - 2f * t); }

        /// <summary>Snow added at a place: s metres down the hill from the lip, u metres across.</summary>
        public float Height(float s, float u)
        {
            float a = Mathf.Abs(u);
            switch (Kind)
            {
                // A drift with a lip: a run-up that steepens, a short drop, a steeper landing.
                case NaturalHitKind.WindLip:
                case NaturalHitKind.Step:
                {
                    bool step = Kind == NaturalHitKind.Step;
                    s += Mathf.Sin(u * 0.45f + Seed) * 0.55f;
                    float run = step ? 19f : 15f, half = step ? 6.5f : 4.5f, side = step ? 6f : 5f;
                    float sides = 1f - Smooth((a - half) / side);
                    if (sides <= 0f || s <= -run || s >= 18f) return 0f;
                    float t = (s + run) / run;
                    float up = s <= 0f ? (step ? Smooth(t * 0.92f) / Smooth(0.92f) : t * t * (0.7f + 0.3f * t)) : 1f - Smooth(s / 3.4f);
                    float scoop = s > 2f ? Mathf.Sin((s - 2f) / 16f * Mathf.PI) : 0f;
                    return (up - 0.15f * scoop * scoop) * Size * sides;
                }
                // Snow on a boulder: a round cushion.
                case NaturalHitKind.Pillow:
                {
                    float d = s * s / (s < 0f ? 64f : 36f) + u * u / 34f, k = Mathf.Max(0f, 1f - d);
                    return k * k * (3f - 2f * k) * Size;
                }
                // A long back across the hill.
                case NaturalHitKind.Whale:
                {
                    float d = s * s / (s < 0f ? 121f : 56f), k = Mathf.Max(0f, 1f - d);
                    return k * k * (3f - 2f * k) * (1f - Smooth((a - 6f) / 9f)) * Size;
                }
                // A hollow between two banks, to be ridden from side to side.
                default:
                {
                    float ends = Smooth((19f - Mathf.Abs(s)) / 8f);
                    if (ends <= 0f) return 0f;
                    float wall = Smooth((a - 2.5f) / 5f) * (1f - Smooth((a - 8f) / 6f));
                    float floor = 1f - Smooth((a - 1.5f) / 5f);
                    return (wall - 0.55f * floor) * Size * ends;
                }
            }
        }
    }

    /// <summary>
    /// Wind lips, steps, snow-covered boulders, whalebacks and gullies all over the ungroomed snow, so there is something to
    /// jump off away from the runs too. They stand together in some of the ground's squares (and only those are drawn in
    /// two-metre pieces); each is turned down its own slope, clear of runs, lifts, villages, stations and cliffs.
    /// </summary>
    public static class NaturalJumps
    {
        const float Square = 96f;           // the ground's chunk size
        const float Share = 0.34f;          // of the squares that can have them
        static NaturalHit[][] hits;         // square by square
        static int across, deep;
        static float minX, minZ, sizeX, sizeZ;

        /// <summary>Every natural jump of the open map.</summary>
        public static readonly List<NaturalHit> All = new();

        static float Random(int x, int z, int n)
        {
            uint h = (uint)(x * 374761393 + z * 668265263 + n * 974634541 + 12345);
            h = (h ^ (h >> 13)) * 1274126177u;
            h ^= h >> 16;
            return (h & 0xFFFFFF) / 16777216f;
        }

        /// <summary>Finds the places. Called by MountainShape.Use once all the rest of the shape is ready.</summary>
        public static void Bind(MapDefinition map)
        {
            hits = null;                    // the ground is asked about below, and must not have any yet
            All.Clear();
            across = Mathf.RoundToInt((map.MaxX - map.MinX) / Square);
            deep = Mathf.RoundToInt((map.MaxZ - map.MinZ) / Square);
            minX = map.MinX; minZ = map.MinZ;
            sizeX = (map.MaxX - map.MinX) / across; sizeZ = (map.MaxZ - map.MinZ) / deep;
            var found = new NaturalHit[across * deep][];
            var some = new List<NaturalHit>();
            for (int cz = 0; cz < deep; cz++)
            for (int cx = 0; cx < across; cx++)
            {
                if (Random(cx, cz, 0) > Share) continue;
                some.Clear();
                for (int k = 0; k < 4; k++)
                {
                    float jx = (Random(cx, cz, 10 + k) - 0.5f) * 3f, jz = (Random(cx, cz, 20 + k) - 0.5f) * 3f;
                    var at = new Vector2(minX + (cx + (k % 2 == 0 ? 0.26f : 0.74f)) * sizeX + jx, minZ + (cz + (k < 2 ? 0.26f : 0.74f)) * sizeZ + jz);
                    if (!Fits(map, at, out var down)) continue;
                    float kind = Random(cx, cz, 30 + k), size = Random(cx, cz, 40 + k);
                    var what = kind < 0.34f ? NaturalHitKind.WindLip : kind < 0.54f ? NaturalHitKind.Step : kind < 0.72f ? NaturalHitKind.Pillow
                             : kind < 0.87f ? NaturalHitKind.Whale : NaturalHitKind.Gully;
                    float rise = what switch
                    {
                        NaturalHitKind.WindLip => Mathf.Lerp(1.6f, 2.7f, size), NaturalHitKind.Step => Mathf.Lerp(1.9f, 3.1f, size),
                        NaturalHitKind.Pillow => Mathf.Lerp(1.4f, 2.3f, size), NaturalHitKind.Whale => Mathf.Lerp(1.4f, 2.1f, size), _ => Mathf.Lerp(1.1f, 1.7f, size)
                    };
                    some.Add(new NaturalHit(what, at, down, rise, Random(cx, cz, 50 + k) * 6.28f));
                }
                LetOut(some, cx, cz);
                if (some.Count == 0) continue;
                found[cz * across + cx] = some.ToArray();
                All.AddRange(some);
            }
            hits = found;
        }

        const int Cells = 32, Coarse = 8;
        static readonly float[,] bare = new float[Coarse + 1, Coarse + 1], lie = new float[Cells + 1, Cells + 1], with = new float[Cells + 1, Cells + 1];

        /// <summary>
        /// No shape may hold back a slow rider: where the snow of a square would have a hollow with no way down out of it
        /// that was not there before, the shape nearest to it is made lower, and left out if that is not enough.
        /// </summary>
        static void LetOut(List<NaturalHit> some, int cx, int cz)
        {
            if (some.Count == 0) return;
            float x0 = minX + cx * sizeX, z0 = minZ + cz * sizeZ, fx = sizeX / Cells, fz = sizeZ / Cells;
            for (int i = 0; i <= Coarse; i++)
            for (int j = 0; j <= Coarse; j++) bare[i, j] = MountainShape.Height(x0 + i * sizeX / Coarse, z0 + j * sizeZ / Coarse);
            for (int i = 0; i <= Cells; i++)
            for (int j = 0; j <= Cells; j++)
            {
                float u = i * Coarse / (float)Cells, w = j * Coarse / (float)Cells;
                int a = Mathf.Min((int)u, Coarse - 1), b = Mathf.Min((int)w, Coarse - 1);
                lie[i, j] = Mathf.Lerp(Mathf.Lerp(bare[a, b], bare[a + 1, b], u - a), Mathf.Lerp(bare[a, b + 1], bare[a + 1, b + 1], u - a), w - b);
            }
            for (int tries = 0; tries < 12 && some.Count > 0; tries++)
            {
                for (int i = 0; i <= Cells; i++)
                for (int j = 0; j <= Cells; j++) with[i, j] = lie[i, j] + Added(some, x0 + i * fx, z0 + j * fz, i * fx, j * fz);
                int worst = -1;
                for (int i = 1; i < Cells && worst < 0; i++)
                for (int j = 1; j < Cells && worst < 0; j++)
                {
                    if (!Hollow(with, i, j) || Hollow(lie, i, j)) continue;
                    var at = new Vector2(x0 + i * fx, z0 + j * fz);
                    worst = 0;
                    for (int k = 1; k < some.Count; k++) if ((some[k].At - at).sqrMagnitude < (some[worst].At - at).sqrMagnitude) worst = k;
                }
                if (worst < 0) return;
                var hit = some[worst];
                if (hit.Size > 1.5f) some[worst] = new NaturalHit(hit.Kind, hit.At, hit.Down, hit.Size * 0.75f, hit.Seed);
                else some.RemoveAt(worst);
            }
        }

        static bool Hollow(float[,] h, int i, int j)
        {
            for (int a = -1; a <= 1; a++)
            for (int b = -1; b <= 1; b++)
                if ((a != 0 || b != 0) && h[i + a, j + b] < h[i, j] - 0.04f) return false;
            return true;
        }

        static bool Open(MapDefinition map, Vector2 at)
        {
            if (map.EdgeDistance(at.x, at.y) > map.Boundary - 25f) return false;
            MountainShape.PisteAt(at.x, at.y, out float onPiste);
            if (onPiste > 0f || MountainShape.LiftCorridor(at.x, at.y) > 0f) return false;
            var site = map.SiteNear(at);
            if ((at - site.At).magnitude < site.Radius + 60f) return false;
            if ((at - map.Helipad).sqrMagnitude < 50f * 50f || (at - map.HeliDrop).sqrMagnitude < 60f * 60f || (at - map.Spawn).sqrMagnitude < 60f * 60f) return false;
            foreach (var lift in map.Lifts)
                if ((at - lift.Bottom).sqrMagnitude < 55f * 55f || (at - lift.Top).sqrMagnitude < 55f * 55f) return false;
            Cliffs.Evaluate(at.x, at.y, out float cliff, out float calm);
            return cliff == 0f && calm <= 0f;
        }

        static bool Fits(MapDefinition map, Vector2 at, out Vector2 down)
        {
            down = default;
            if (!Open(map, at)) return false;
            const float step = 9f;
            down = new Vector2(MountainShape.Height(at.x - step, at.y) - MountainShape.Height(at.x + step, at.y),
                               MountainShape.Height(at.x, at.y - step) - MountainShape.Height(at.x, at.y + step)) / (2f * step);
            float slope = down.magnitude;
            if (slope < 0.17f || slope > 0.68f) return false;
            down /= slope;
            Vector2 above = at - down * 24f, below = at + down * 30f;
            if (!Open(map, above) || !Open(map, below)) return false;
            // Down all the way: no lip that throws its rider into a bank.
            float here = MountainShape.Height(at.x, at.y), low = MountainShape.Height(at.x + down.x * 14f, at.y + down.y * 14f);
            // And none behind the lip either: the run-up may not flatten out on the way.
            float half = MountainShape.Height(at.x - down.x * 7f, at.y - down.y * 7f), back = MountainShape.Height(at.x - down.x * 14f, at.y - down.y * 14f);
            if (half - here < 1.1f || back - half < 0.9f) return false;
            return here - low > 1.8f && low - MountainShape.Height(below.x, below.y) > 2.7f && MountainShape.Height(above.x, above.y) - here > 2f;
        }

        static NaturalHit[] In(float x, float z)
        {
            if (hits == null) return null;
            int cx = Mathf.FloorToInt((x - minX) / sizeX), cz = Mathf.FloorToInt((z - minZ) / sizeZ);
            return cx < 0 || cz < 0 || cx >= across || cz >= deep ? null : hits[cz * across + cx];
        }

        /// <summary>Snow the natural jumps add at a place (m).</summary>
        public static float Offset(float x, float z)
        {
            var near = In(x, z);
            if (near == null) return 0f;
            return Added(near, x, z, Mathf.Repeat(x - minX, sizeX), Mathf.Repeat(z - minZ, sizeZ));
        }

        /// <summary>What these add at a place that lies ex, ez into their square.</summary>
        static float Added(IReadOnlyList<NaturalHit> near, float x, float z, float ex, float ez)
        {
            // Nothing reaches the edge of its square, whose neighbours may be coarser.
            float rim = Mathf.Min(Mathf.Min(ex, sizeX - ex), Mathf.Min(ez, sizeZ - ez));
            if (rim < 2.2f) return 0f;
            float sum = 0f;
            for (int k = 0; k < near.Count; k++)
            {
                var hit = near[k];
                float dx = x - hit.At.x, dz = z - hit.At.y;
                if (dx * dx + dz * dz > NaturalHit.Reach * NaturalHit.Reach) continue;
                sum += hit.Height(dx * hit.Down.x + dz * hit.Down.y, dx * hit.Down.y - dz * hit.Down.x);
            }
            return sum * Mathf.SmoothStep(0f, 1f, (rim - 2.2f) / 5f);
        }

        /// <summary>Whether a square of the ground has any, and so needs two-metre pieces.</summary>
        public static bool Inside(Rect chunk) => In(chunk.center.x, chunk.center.y) != null;

        /// <summary>The run-up and the landing of a natural jump, where no tree or rock may stand.</summary>
        public static bool InClearZone(float x, float z, float margin = 0f)
        {
            if (hits == null) return false;
            for (int i = -1; i <= 1; i++)
            for (int j = -1; j <= 1; j++)
            {
                var near = In(x + i * 30f, z + j * 30f);
                if (near == null) continue;
                foreach (var hit in near)
                {
                    float dx = x - hit.At.x, dz = z - hit.At.y, s = dx * hit.Down.x + dz * hit.Down.y;
                    if (s > -24f - margin && s < 28f + margin && Mathf.Abs(dx * hit.Down.y - dz * hit.Down.x) < hit.HalfWidth + margin) return true;
                }
            }
            return false;
        }
    }
}
