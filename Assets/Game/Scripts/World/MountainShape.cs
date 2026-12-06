using System.Collections.Generic;
using UnityEngine;

namespace Mountain
{
    /// <summary>
    /// The mountain being played: its height at any point and what is where. Built from the
    /// current map's definition, so the same mountain comes out every time.
    /// </summary>
    public static class MountainShape
    {
        const float Cell = 40f, Shoulder = 22f;

        static MapDefinition map;
        static List<int>[] grid;        // which pistes pass near each square of the world
        static int gridSide, gridDeep;
        static float villageHeight;

        public static MapDefinition Map
        {
            get
            {
                if (map == null) Use(MapId.Zirve);
                return map;
            }
        }

        public static void Use(MapId id)
        {
            if (map != null && map.Id == id) return;
            map = id == MapId.Bansko ? new BanskoMap() : new ZirveMap();
            BuildGrid();
            villageHeight = map.Base(map.Village.x, map.Village.y);
            BuildCuttings();
            BuildCorridors();
        }

        // ----- station cuttings -----
        /// <summary>
        /// Under each end of a cabin or chair lift the snow is graded as a machine would:
        /// level from side to side, running evenly along the line, with banks round it.
        /// </summary>
        struct Cutting
        {
            public Vector2 end, along;          // the wheel, and the way the line leaves it
            public float atEnd, atHold;         // floor height under the wheel and where the level run ends
        }

        public const float CuttingRun = 10.5f, CuttingHalfWidth = 4.8f, CuttingBank = 9f;
        const float CuttingBehind = 4.5f, CuttingAhead = 13f;
        static Cutting[] cuttings = new Cutting[0];

        static void BuildCuttings()
        {
            var list = new List<Cutting>();
            float Floor(Vector2 at) => Mathf.Lerp(map.Base(at.x, at.y), villageHeight, VillageWeight(at.x, at.y));
            foreach (var lift in map.Lifts)
            {
                if (lift.Kind is not (LiftKind.Gondola or LiftKind.Chair)) continue;
                foreach (var (end, other) in new[] { (lift.Bottom, lift.Top), (lift.Top, lift.Bottom) })
                {
                    var along = (other - end).normalized;
                    list.Add(new Cutting { end = end, along = along, atEnd = Floor(end), atHold = Floor(end + along * CuttingRun) });
                }
            }
            cuttings = list.ToArray();
        }

        /// <summary>Applies the cuttings to a height: full on their floors, easing into the hill over the banks.</summary>
        static float Grade_(float x, float z, float y)
        {
            float total = 0f, sum = 0f, most = 0f;
            foreach (var cut in cuttings)
            {
                float ax = x - cut.end.x, az = z - cut.end.y;
                float forward = ax * cut.along.x + az * cut.along.y;
                if (forward < -CuttingBehind - CuttingBank || forward > CuttingAhead + CuttingBank) continue;
                float lateral = Mathf.Abs(ax * cut.along.y - az * cut.along.x);
                if (lateral > CuttingHalfWidth + CuttingBank) continue;
                float outside = new Vector2(Mathf.Max(0f, lateral - CuttingHalfWidth),
                                            Mathf.Max(0f, Mathf.Max(-CuttingBehind - forward, forward - CuttingAhead))).magnitude;
                float weight = 1f - Mathf.SmoothStep(0f, 1f, outside / CuttingBank);
                if (weight <= 0f) continue;
                float floor = Mathf.LerpUnclamped(cut.atEnd, cut.atHold, Mathf.Clamp(forward, 0f, CuttingAhead + 2f) / CuttingRun);
                // Where two meet, the nearer floor counts for much more than the other's bank.
                float share = weight * weight * weight / Mathf.Max(0.02f, 1.02f - weight);
                total += share;
                sum += floor * share;
                most = Mathf.Max(most, weight);
            }
            return most > 0f ? Mathf.Lerp(y, sum / total, most) : y;
        }

        public static Piste[] Pistes => Map.Pistes;
        public static LiftDef[] Lifts => Map.Lifts;
        public static float HalfSize => Map.HalfSize;
        public static float PlayEdge => Map.PlayEdge;
        public static (int piste, float distance)[] Kickers => Map.Kickers;
        public static float VillageHeight { get { _ = Map; return villageHeight; } }

        static void BuildGrid()
        {
            gridSide = Mathf.CeilToInt((map.MaxX - map.MinX) / Cell) + 1;
            gridDeep = Mathf.CeilToInt((map.MaxZ - map.MinZ) / Cell) + 1;
            grid = new List<int>[gridSide * gridDeep];
            for (int p = 0; p < map.Pistes.Length; p++)
            {
                float reach = map.Pistes[p].HalfWidth + Shoulder;
                foreach (var point in map.Pistes[p].Points)
                {
                    int x0 = Column(point.x - reach), x1 = Column(point.x + reach);
                    int z0 = Row(point.y - reach), z1 = Row(point.y + reach);
                    for (int z = z0; z <= z1; z++)
                    for (int x = x0; x <= x1; x++)
                    {
                        var list = grid[z * gridSide + x] ??= new List<int>(4);
                        if (list.Count == 0 || list[list.Count - 1] != p) { if (!list.Contains(p)) list.Add(p); }
                    }
                }
            }
        }

        static int Column(float x) => Mathf.Clamp((int)((x - map.MinX) / Cell), 0, gridSide - 1);
        static int Row(float z) => Mathf.Clamp((int)((z - map.MinZ) / Cell), 0, gridDeep - 1);
        static List<int> Near(float x, float z) => grid[Row(z) * gridSide + Column(x)];

        /// <summary>Distance from a point to a run's centre line, looking only at nearby stretches.</summary>
        static float DistanceTo(Piste piste, float x, float z, float within)
        {
            var points = piste.Points;
            float best = within * within;
            for (int i = 0; i + 1 < points.Length; i++)
            {
                var a = points[i];
                if (Mathf.Abs(a.x - x) > within + 6f || Mathf.Abs(a.y - z) > within + 6f) continue;
                var b = points[i + 1];
                float abx = b.x - a.x, abz = b.y - a.y;
                float t = Mathf.Clamp01(((x - a.x) * abx + (z - a.y) * abz) / (abx * abx + abz * abz));
                float dx = x - a.x - abx * t, dz = z - a.y - abz * t;
                float d = dx * dx + dz * dz;
                if (d < best) best = d;
            }
            return Mathf.Sqrt(best);
        }

        /// <summary>The piste at a position (or -1) and how much the position belongs to it, 0..1.</summary>
        public static int PisteAt(float x, float z, out float weight)
        {
            _ = Map;
            weight = 0f;
            if (x < map.MinX || x > map.MaxX || z < map.MinZ || z > map.MaxZ) return -1;
            int best = -1;
            float bestDistance = float.MaxValue;
            var near = Near(x, z);
            if (near == null) return -1;
            foreach (int p in near)
            {
                var piste = map.Pistes[p];
                float reach = piste.HalfWidth + Shoulder;
                float d = DistanceTo(piste, x, z, reach);
                float w = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(piste.HalfWidth, reach, d));
                // Where runs overlap, the one whose middle is closer for its width wins.
                float relative = d / piste.HalfWidth;
                if (w > weight + 1e-4f || (w > 0f && w >= weight - 1e-4f && relative < bestDistance))
                {
                    weight = Mathf.Max(weight, w);
                    best = p;
                    bestDistance = relative;
                }
            }
            return best;
        }

        public const float RollerLength = 24f, RollerHeight = 0.55f;

        /// <summary>
        /// Patches of rolls across a run, as a mountain has: ride them and the legs work;
        /// take one fast and the skis leave the snow. Beginners' runs have gentler ones.
        /// </summary>
        static float Rollers(float x, float z, float onPiste, int piste)
        {
            if (piste < 0 || onPiste <= 0f) return 0f;
            var run = map.Pistes[piste];
            float size = run.Grade switch { Grade.Red => 1f, Grade.Black => 0.85f, Grade.Blue => 0.55f, _ => 0f };
            if (size <= 0f) return 0f;
            // Only here and there, and fading in and out.
            float patch = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.52f, 0.68f, Mathf.PerlinNoise(x * 0.011f + 77.7f, z * 0.011f + 3.1f)));
            if (patch <= 0f) return 0f;
            // Across the fall line, a little crooked.
            var downhill = new Vector2(map.Base(x + 3f, z) - map.Base(x - 3f, z), map.Base(x, z + 3f) - map.Base(x, z - 3f));
            if (downhill.sqrMagnitude < 0.04f) return 0f;
            downhill.Normalize();
            var from = new Vector2(x, z) - map.SummitOf(x, z);
            float along = from.magnitude * 0.35f - (from.x * downhill.x + from.y * downhill.y) * 0.65f;
            float wobble = Mathf.PerlinNoise(x * 0.04f, z * 0.04f) * 4f;
            return Mathf.Sin((along + wobble) * Mathf.PI * 2f / RollerLength) * RollerHeight * size * patch * onPiste;
        }

        const float BenchBank = 15f, BenchDepth = 0.85f;

        /// <summary>
        /// A run that cuts across a slope is dug level from side to side, as a piste machine
        /// would leave it: this is how much to raise or lower a point so that it sits level with
        /// the run's middle, easing away over the banks. Where it crosses a wider run, that
        /// run's own surface wins.
        /// </summary>
        static float Bench(float x, float z, float onPiste, int piste, float hill)
        {
            var near = Near(x, z);
            if (near == null) return 0f;
            float total = 0f, sum = 0f, most = 0f;
            foreach (int p in near)
            {
                var road = map.Pistes[p];
                if (road.Grade != Grade.Road) continue;
                float reach = road.HalfWidth + BenchBank;
                float d = Nearest(road, x, z, reach, out var middle);
                if (d >= reach) continue;
                float w = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(road.HalfWidth * 0.8f, reach, d));
                total += w;
                sum += w * (map.Base(middle.x, middle.y) - hill);
                most = Mathf.Max(most, w);
            }
            if (total <= 0f) return 0f;
            float others = 0f;
            if (piste >= 0 && map.Pistes[piste].Grade != Grade.Road) others = onPiste;
            else if (near.Count > 1)
                foreach (int p in near)
                {
                    var run = map.Pistes[p];
                    if (run.Grade == Grade.Road) continue;
                    float d = DistanceTo(run, x, z, run.HalfWidth + Shoulder);
                    others = Mathf.Max(others, 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(run.HalfWidth, run.HalfWidth + Shoulder, d)));
                }
            return sum / total * most * BenchDepth * (1f - others);
        }

        /// <summary>The nearest point of a run's middle, and the distance to it (or "within").</summary>
        static float Nearest(Piste piste, float x, float z, float within, out Vector2 middle)
        {
            var points = piste.Points;
            float best = within * within;
            middle = default;
            for (int i = 0; i + 1 < points.Length; i++)
            {
                var a = points[i];
                if (Mathf.Abs(a.x - x) > within + 6f || Mathf.Abs(a.y - z) > within + 6f) continue;
                var b = points[i + 1];
                float abx = b.x - a.x, abz = b.y - a.y;
                float t = Mathf.Clamp01(((x - a.x) * abx + (z - a.y) * abz) / (abx * abx + abz * abz));
                float dx = x - a.x - abx * t, dz = z - a.y - abz * t;
                float d = dx * dx + dz * dz;
                if (d >= best) continue;
                best = d;
                middle = new Vector2(a.x + abx * t, a.y + abz * t);
            }
            return Mathf.Sqrt(best);
        }

        /// <summary>
        /// For drawing groomed snow: how far a point is to the side of its run's middle (m,
        /// signed) and how fully it is on that run, 0..1.
        /// </summary>
        public static Vector2 Grooming(float x, float z)
        {
            int piste = PisteAt(x, z, out float weight);
            if (piste < 0 || weight <= 0f) return default;
            var run = Pistes[piste];
            run.Project(new Vector2(x, z), out _, out float sideways);
            // Steep, rough runs are left less groomed.
            return new Vector2(sideways, weight * (1f - run.Roughness * 0.8f));
        }

        public static Vector3 OnSnow(Vector2 at) => new(at.x, Height(at.x, at.y), at.y);

        /// <summary>A point on a piste's centre line, on the snow.</summary>
        public static Vector3 PistePoint(int index, float distance) => OnSnow(Pistes[index].PointAt(distance));

        public static Vector3 PisteDirection(int index, float distance)
        {
            var d = Pistes[index].DirectionAt(distance);
            return new Vector3(d.x, 0f, d.y);
        }

        /// <summary>Compass heading down a piste, deg.</summary>
        public static float PisteHeading(int index, float distance)
        {
            var d = Pistes[index].DirectionAt(distance);
            return Mathf.Atan2(d.x, d.y) * Mathf.Rad2Deg;
        }

        /// <summary>Each lift's line, worked out once: the height function asks very often.</summary>
        static (Vector2 bottom, Vector2 along, float length)[] corridors;

        static void BuildCorridors()
        {
            corridors = new (Vector2, Vector2, float)[map.Lifts.Length];
            for (int i = 0; i < corridors.Length; i++)
            {
                var ab = map.Lifts[i].Top - map.Lifts[i].Bottom;
                float length = ab.magnitude;
                corridors[i] = (map.Lifts[i].Bottom, ab / length, length);
            }
        }

        /// <summary>How much a position belongs to a lift corridor, 0..1.</summary>
        public static float LiftCorridor(float x, float z)
        {
            _ = Map;
            float best = 0f;
            foreach (var (bottom, u, length) in corridors)
            {
                float ax = x - bottom.x, az = z - bottom.y;
                float forward = ax * u.x + az * u.y;
                if (forward < -22f || forward > length + 6f) continue;
                float lateral = Mathf.Abs(ax * u.y - az * u.x);
                if (lateral > 24f) continue;
                best = Mathf.Max(best, 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(9f, 24f, lateral)));
            }
            return best;
        }

        /// <summary>How much a position belongs to the village's levelled ground, 0..1.</summary>
        public static float VillageGround(float x, float z)
        {
            _ = Map;
            return VillageWeight(x, z);
        }

        static float VillageWeight(float x, float z)
        {
            float dx = x - Map.Village.x, dz = z - map.Village.y;
            float d = Mathf.Sqrt(dx * dx + dz * dz);
            return 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(map.VillageRadius, map.VillageRadius + 35f, d));
        }

        /// <summary>
        /// 0..1: how deep and untouched the snow is. Off the groomed runs it lies as powder
        /// (knee deep, slower, spraying), outside the village; the heli mountain is all of it.
        /// </summary>
        public static float Powder(float x, float z)
        {
            float wild = Map.Heli != null ? Map.Heli.Wild(x, z) : 0f;
            float offPiste = (1f - Mathf.Clamp01(Grooming(x, z).y)) * (1f - VillageWeight(x, z)) * OffPistePowder;
            // Round the lift stations the snow is trodden flat by everyone waiting.
            if (offPiste > 0f)
                foreach (var lift in Map.Lifts)
                {
                    float near = Mathf.Min((lift.Bottom - new Vector2(x, z)).sqrMagnitude, (lift.Top - new Vector2(x, z)).sqrMagnitude);
                    offPiste *= Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(20f * 20f, 45f * 45f, near));
                }
            return Mathf.Max(wild, offPiste);
        }

        /// <summary>How deep the powder lies beside the runs, against the heli mountain's 1.</summary>
        public const float OffPistePowder = 0.75f;

        public static float Height(float x, float z)
        {
            var m = Map;
            float y = m.Base(x, z, out float wild);

            int piste = PisteAt(x, z, out float onPiste);
            float rough = piste < 0 ? 1f : Mathf.Lerp(1f, m.Pistes[piste].Roughness, onPiste);

            y += Bench(x, z, onPiste, piste, y);
            float village = VillageWeight(x, z);
            y += Rollers(x, z, onPiste, piste) * (1f - village);

            // Lift corridors are graded smooth, like a piste.
            float lift = LiftCorridor(x, z);
            rough = Mathf.Min(rough, Mathf.Lerp(1f, 0.08f, lift));

            // Round the village the land stays easy for a good way: no humps standing over it.
            float calm = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(m.VillageRadius, m.VillageRadius + 150f,
                                                                    new Vector2(x - m.Village.x, z - m.Village.y).magnitude));
            float fade = m.RoughFade(x, z) * (1f - village) * Mathf.Lerp(0.12f, 1f, calm) * (1f - wild);

            // Ridges and gullies off the pistes.
            float ridge = Mathf.PerlinNoise(x * 0.0095f + 31.7f, z * 0.0095f + 12.9f) - 0.5f;
            y += fade * (1f - onPiste) * (1f - lift) * ridge * 24f;

            // Rolling bumps and small texture.
            y += fade * rough * ((Mathf.PerlinNoise(x * 0.03f + 111.3f, z * 0.03f + 94.7f) - 0.5f) * 4.5f
                                 + (Mathf.PerlinNoise(x * 0.1f + 72.1f, z * 0.1f + 58.9f) - 0.5f) * 0.9f);

            if (village > 0f) y = Mathf.Lerp(y, villageHeight, village);

            float pad = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(8f, 20f, (new Vector2(x, z) - m.Helipad).magnitude));
            if (pad > 0f) y = Mathf.Lerp(y, villageHeight, pad * (1f - village));

            y = Grade_(x, z, y);

            // Past the runs the ground only rolls gently on; the net, not a wall of snow, is the
            // edge of the ski area, and the country carries on beyond it.
            float edge = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(m.PlayEdge, m.HalfSize, m.EdgeDistance(x, z))) * (1f - wild);
            y += edge * (Mathf.PerlinNoise(x * 0.0072f + 5.3f, z * 0.0072f + 61.9f) - 0.5f) * 15f;

            if (m.ParkPiste >= 0) y += HalfPipe(x, z);

            foreach (var (index, at) in m.Kickers)
            {
                var along = m.Pistes[index].PointAt(at);
                if (Mathf.Abs(x - along.x) > 20f || Mathf.Abs(z - along.y) > 20f) continue;
                var forward = m.Pistes[index].DirectionAt(at);
                float dx = x - along.x, dz = z - along.y;
                y += Kicker(dx * forward.y - dz * forward.x, dx * forward.x + dz * forward.y);
            }
            return y;
        }

        /// <summary>Surface normal from the height function, so mesh chunks join without seams.</summary>
        public static Vector3 Normal(float x, float z, float step = 1.5f) => new Vector3(
            Height(x - step, z) - Height(x + step, z), 2f * step,
            Height(x, z - step) - Height(x, z + step)).normalized;

        // The snow park's halfpipe: where it runs, how wide its floor is and how high its walls.
        public const float PipeStart = 300f, PipeEnd = 465f;
        public const float PipeFloor = 4.5f, PipeLip = 11.5f, PipeDeck = 13.5f, PipeOuter = 21f, PipeDepth = 3.8f;

        // Kicker footprint reach (ramp 12 m, halfWidth 6 m -> ~13.4 m) plus margin so no coarse seam crosses a jump.
        public const float KickerFineMargin = 16f;

        /// <summary>
        /// Whether a terrain chunk overlaps a sharp snow feature (the halfpipe or any kicker)
        /// that requires fine (1 m) tessellation instead of the default 4 m grid.
        /// </summary>
        public static bool NeedsFineSnow(Rect chunk)
        {
            var m = Map;
            int park = m.ParkPiste;
            if (park >= 0)
            {
                for (float r = PipeStart; r <= PipeEnd; r += 6f)
                {
                    var at = m.Pistes[park].PointAt(r);
                    var d = m.Pistes[park].DirectionAt(r);
                    var across = new Vector2(d.y, -d.x) * PipeOuter;
                    if (chunk.Contains(at) || chunk.Contains(at + across) || chunk.Contains(at - across)) return true;
                }
            }
            var kickerArea = new Rect(chunk.xMin - KickerFineMargin, chunk.yMin - KickerFineMargin,
                                      chunk.width + KickerFineMargin * 2f, chunk.height + KickerFineMargin * 2f);
            foreach (var (piste, at_) in m.Kickers)
                if (kickerArea.Contains(m.Pistes[piste].PointAt(at_))) return true;
            return false;
        }

        /// <summary>Extra height the halfpipe adds: a flat floor, curving walls, a deck and a bank outside.</summary>
        public static float PipeProfile(float lateral)
        {
            float u = Mathf.Abs(lateral);
            if (u <= PipeFloor || u >= PipeOuter) return 0f;
            if (u < PipeLip) return PipeDepth * Mathf.Pow((u - PipeFloor) / (PipeLip - PipeFloor), 2.1f);
            if (u < PipeDeck) return PipeDepth;
            return PipeDepth * (1f - Mathf.SmoothStep(0f, 1f, (u - PipeDeck) / (PipeOuter - PipeDeck)));
        }

        static float HalfPipe(float x, float z)
        {
            var park = map.Pistes[map.ParkPiste];
            var middle = park.PointAt((PipeStart + PipeEnd) * 0.5f);
            float reach = (PipeEnd - PipeStart) * 0.5f + PipeOuter + 4f;
            if ((new Vector2(x, z) - middle).sqrMagnitude > reach * reach) return 0f;
            park.Project(new Vector2(x, z), out float along, out float lateral);
            if (along < PipeStart || along > PipeEnd || Mathf.Abs(lateral) >= PipeOuter) return 0f;
            // The walls grow in over the first metres and shrink away at the end.
            float ends = Mathf.SmoothStep(0f, 1f, Mathf.Min(along - PipeStart, PipeEnd - along) / 22f);
            return PipeProfile(lateral) * ends;
        }

        /// <summary>A jump: a long ramp up and a sharp lip.</summary>
        static float Kicker(float across, float along)
        {
            const float halfWidth = 6f, ramp = 12f, lip = 2.5f, rise = 3.1f;      // steep enough to throw you off a falling slope
            if (along < -ramp || along > lip) return 0f;
            float side = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(halfWidth * 0.6f, halfWidth, Mathf.Abs(across)));
            float shape = along <= 0f ? Mathf.Pow((along + ramp) / ramp, 2f) : 1f - along / lip;
            return rise * shape * side;
        }
    }
}
