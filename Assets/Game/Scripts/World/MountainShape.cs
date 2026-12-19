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

        static MapId rangeFor = (MapId)(-1);
        static float rangeMin, rangeMax;

        /// <summary>
        /// The lowest and highest altitude shown on screen over this map's runs, lift ends, summits and
        /// village (rounded out to 10 m), for the HUD altitude bar. Worked out once per map.
        /// </summary>
        public static (float min, float max) AltitudeRange
        {
            get
            {
                var m = Map;
                if (rangeFor != m.Id)
                {
                    float lo = float.MaxValue, hi = float.MinValue;
                    void Take(Vector2 at)
                    {
                        float a = m.Altitude(Height(at.x, at.y));
                        if (a < lo) lo = a;
                        if (a > hi) hi = a;
                    }
                    foreach (var site in m.Sites) Take(site.At);
                    foreach (var piste in m.Pistes)
                        for (int i = 0; i < piste.Points.Length; i += 2) Take(piste.Points[i]);
                    foreach (var lift in m.Lifts) { Take(lift.Bottom); Take(lift.Top); }
                    foreach (var summit in m.Summits) Take(summit.at);
                    rangeMin = Mathf.Floor(lo / 10f) * 10f;
                    rangeMax = Mathf.Max(rangeMin + 10f, Mathf.Ceil(hi / 10f) * 10f);
                    rangeFor = m.Id;
                }
                return (rangeMin, rangeMax);
            }
        }

        public static void Use(MapId id)
        {
            if (map != null && map.Id == id) return;
            rangeFor = (MapId)(-1);
            map = new ZirveMap();
            Cliffs.Bind(map);
            BuildGrid();
            foreach (var site in map.Sites) site.Height = map.Base(site.At.x, site.At.y);
            villageHeight = map.Sites[0].Height;
            BuildCuttings();
            BuildCorridors();
            NaturalJumps.Bind(map);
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
            float Floor(Vector2 at) => Mathf.Lerp(map.Base(at.x, at.y), VillageHeightAt(at.x, at.y), VillageWeight(at.x, at.y));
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
        /// <summary>The level ground of the village nearest to a place.</summary>
        public static float VillageHeightAt(float x, float z) => Map.SiteNear(new Vector2(x, z)).Height;

        static void BuildGrid()
        {
            gridSide = Mathf.CeilToInt((map.MaxX - map.MinX) / Cell) + 1;
            gridDeep = Mathf.CeilToInt((map.MaxZ - map.MinZ) / Cell) + 1;
            grid = new List<int>[gridSide * gridDeep];
            for (int p = 0; p < map.Pistes.Length; p++)
            {
                float reach = map.Pistes[p].MaxHalfWidth + Shoulder;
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

        /// <summary>Distance from a point to a run's centre line, plus distance along it, looking only at nearby stretches.</summary>
        static float DistanceTo(Piste piste, float x, float z, float within, out float along)
        {
            var points = piste.Points;
            float best = within * within;
            along = 0f;
            for (int i = 0; i + 1 < points.Length; i++)
            {
                var a = points[i];
                if (Mathf.Abs(a.x - x) > within + 6f || Mathf.Abs(a.y - z) > within + 6f) continue;
                var b = points[i + 1];
                float abx = b.x - a.x, abz = b.y - a.y;
                float t = Mathf.Clamp01(((x - a.x) * abx + (z - a.y) * abz) / (abx * abx + abz * abz));
                float dx = x - a.x - abx * t, dz = z - a.y - abz * t;
                float d = dx * dx + dz * dz;
                if (d < best)
                {
                    best = d;
                    along = (i + t) * piste.Spacing;
                }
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
                float maxReach = piste.MaxHalfWidth + Shoulder;
                float d = DistanceTo(piste, x, z, maxReach, out float along);
                if (d >= maxReach) continue;
                float hw = piste.HalfWidthAt(along);
                float reach = hw + Shoulder;
                if (d >= reach) continue;
                float w = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(hw, reach, d));
                // Where runs overlap, the one whose middle is closer for its width wins.
                float relative = d / hw;
                if (w > weight + 1e-4f || (w > 0f && w >= weight - 1e-4f && relative < bestDistance))
                {
                    weight = Mathf.Max(weight, w);
                    best = p;
                    bestDistance = relative;
                }
            }
            return best;
        }

        public const float RollerLength = 24f, RollerHeight = 0.65f;

        /// <summary>
        /// Patches of natural alpine rolls and compression dips across a run: ride them and the
        /// legs work; take one fast and the skis leave the snow. Beginners' runs have gentler ones.
        /// </summary>
        static float Rollers(float x, float z, float onPiste, int piste)
        {
            if (piste < 0 || onPiste <= 0f) return 0f;
            var run = map.Pistes[piste];
            float size = run.Grade switch { Grade.Red => 1f, Grade.Black => 0.92f, Grade.Blue => 0.55f, _ => 0f };
            if (size <= 0f) return 0f;
            // Only here and there, fading in and out organically along the run.
            float patch = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.49f, 0.67f, Mathf.PerlinNoise(x * 0.011f + 77.7f, z * 0.011f + 3.1f)));
            if (patch <= 0f) return 0f;
            // Across the fall line, a little crooked.
            var downhill = new Vector2(map.Base(x + 3f, z) - map.Base(x - 3f, z), map.Base(x, z + 3f) - map.Base(x, z - 3f));
            if (downhill.sqrMagnitude < 0.04f) return 0f;
            downhill.Normalize();
            var from = new Vector2(x, z) - map.SummitOf(x, z);
            float along = from.magnitude * 0.35f - (from.x * downhill.x + from.y * downhill.y) * 0.65f;
            float wobble = Mathf.PerlinNoise(x * 0.04f, z * 0.04f) * 4.5f;
            float primary = Mathf.Sin((along + wobble) * Mathf.PI * 2f / RollerLength) * 0.72f;
            float broad = Mathf.Sin((along * 0.62f - wobble * 0.5f) * Mathf.PI * 2f / 38f) * 0.38f;
            return (primary + broad) * RollerHeight * size * patch * onPiste;
        }

        /// <summary>
        /// Natural side hits, snowcat edge lips and banked transitions right along the groomed-to-ungroomed
        /// margin of a piste (0.10..0.88 onPiste). Leaves the piste centreline untouched for racing and cruising.
        /// </summary>
        static float SideHits(float x, float z, float onPiste, int piste)
        {
            if (piste < 0 || onPiste <= 0.08f || onPiste >= 0.92f) return 0f;
            var run = map.Pistes[piste];
            if (run.Grade is Grade.Road or Grade.Park) return 0f;
            // Bell curve peaked right at the groomed edge (onPiste ~ 0.45..0.60).
            float edgeBand = Mathf.Sin(Mathf.InverseLerp(0.08f, 0.92f, onPiste) * Mathf.PI);
            edgeBand *= edgeBand;

            // Subtle pushed-snow snowcat edge berm along groomed runs.
            float berm = 0.22f * (1f - run.Roughness * 0.7f);

            // Playful natural side-hit banks appearing in sporadic patches along piste margins.
            float hitPatch = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.58f, 0.74f, Mathf.PerlinNoise(x * 0.017f + 19.4f, z * 0.017f + 83.2f)));
            float bank = 0f;
            if (hitPatch > 0f)
            {
                float shape = Mathf.PerlinNoise(x * 0.055f + 41.3f, z * 0.055f + 12.7f);
                bank = Mathf.SmoothStep(0.35f, 0.85f, shape) * 0.95f * hitPatch;
            }
            return (berm + bank) * edgeBand;
        }

        const float BenchBank = 15f, BenchDepth = 0.90f;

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
            float total = 0f, sum = 0f, most = 0f, berm = 0f;
            foreach (int p in near)
            {
                var road = map.Pistes[p];
                if (road.Grade != Grade.Road) continue;
                float maxReach = road.MaxHalfWidth + BenchBank;
                float d = Nearest(road, x, z, maxReach, out var middle, out float along);
                if (d >= maxReach) continue;
                float hw = road.HalfWidthAt(along);
                float reach = hw + BenchBank;
                if (d >= reach) continue;
                float w = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(hw * 0.8f, reach, d));
                total += w;
                float delta = map.Base(middle.x, middle.y) - hill;
                sum += w * delta;
                most = Mathf.Max(most, w);
                // Subtle pushed-snow safety lip on the downhill outer edge of a cat-track cut.
                if (delta > 0.6f && d > hw * 0.9f && d < hw + 5f)
                {
                    float rim = Mathf.Sin(Mathf.InverseLerp(hw * 0.9f, hw + 5f, d) * Mathf.PI);
                    berm = Mathf.Max(berm, rim * Mathf.Min(0.42f, delta * 0.14f));
                }
            }
            if (total <= 0f) return 0f;
            float others = 0f;
            if (piste >= 0 && map.Pistes[piste].Grade != Grade.Road) others = onPiste;
            else if (near.Count > 1)
                foreach (int p in near)
                {
                    var run = map.Pistes[p];
                    if (run.Grade == Grade.Road) continue;
                    float d = DistanceTo(run, x, z, run.MaxHalfWidth + Shoulder, out float along);
                    float hw = run.HalfWidthAt(along);
                    others = Mathf.Max(others, 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(hw, hw + Shoulder, d)));
                }
            return (sum / total * most * BenchDepth + berm) * (1f - others);
        }

        /// <summary>The nearest point of a run's middle, distance along it, and the distance to it (or "within").</summary>
        static float Nearest(Piste piste, float x, float z, float within, out Vector2 middle, out float along)
        {
            var points = piste.Points;
            float best = within * within;
            middle = default;
            along = 0f;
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
                along = (i + t) * piste.Spacing;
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
            float cover = GroomedCover(x, z, out int piste);
            if (piste < 0 || cover <= 0f) return default;
            var run = Pistes[piste];
            run.Project(new Vector2(x, z), out _, out float sideways);
            // Steep, rough runs are left less groomed.
            return new Vector2(sideways, cover * (1f - run.Roughness * 0.8f));
        }

        /// <summary>
        /// 0..1: how fully a point is packed, groomed snow (1 across the whole width of a run, easing
        /// to 0 over the snowcat edge). Unlike <see cref="Grooming"/>'s y it ignores run roughness,
        /// so a bumpy run is still firm snow with no powder to sink into.
        /// </summary>
        public static float GroomedCover(float x, float z) => GroomedCover(x, z, out _);

        static float GroomedCover(float x, float z, out int piste)
        {
            piste = PisteAt(x, z, out float weight);
            if (piste < 0 || weight <= 0f) return 0f;
            // Soft, organic snowcat edge blend into ungroomed snow along the outer margin
            // while keeping the piste core 100% crisp corduroy.
            if (weight > 0.02f && weight < 0.96f)
            {
                float edgeNoise = (Mathf.PerlinNoise(x * 0.075f + 14.2f, z * 0.075f + 29.8f) - 0.5f) * 0.24f;
                weight = Mathf.Clamp01(weight + edgeNoise * Mathf.Sin(weight * Mathf.PI));
            }
            return weight;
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
            foreach (var site in Map.Sites)
            {
                float dx = x - site.At.x, dz = z - site.At.y, reach = site.Radius + 35f;
                if (dx * dx + dz * dz >= reach * reach) continue;
                return 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(site.Radius, reach, Mathf.Sqrt(dx * dx + dz * dz)));
            }
            return 0f;
        }

        /// <summary>
        /// 0..1: how deep and untouched the snow is. Off the groomed runs it lies as powder
        /// (knee deep, slower, spraying), outside the village; the heli mountain is all of it.
        /// </summary>
        public static float Powder(float x, float z)
        {
            float wild = Map.Heli != null ? Map.Heli.Wild(x, z) : 0f;
            float cover = GroomedCover(x, z);
            if (Map.Heli != null) cover = Mathf.Max(cover, Map.Heli.PadShare(x, z));   // boots stand on the pad, not in it
            float fromPad = (new Vector2(x, z) - Map.Helipad).magnitude;     // the village's own helipad, 6 m round
            if (fromPad < 8f) cover = Mathf.Max(cover, Mathf.SmoothStep(1f, 0f, Mathf.InverseLerp(6.2f, 8f, fromPad)));
            float offPiste = (1f - cover) * (1f - VillageWeight(x, z)) * OffPistePowder;
            // Round the lift stations the snow is trodden flat by everyone waiting.
            if (offPiste > 0f)
                foreach (var lift in Map.Lifts)
                {
                    float near = Mathf.Min((lift.Bottom - new Vector2(x, z)).sqrMagnitude, (lift.Top - new Vector2(x, z)).sqrMagnitude);
                    offPiste *= Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(20f * 20f, 45f * 45f, near));
                }
            float cliffPowder = Cliffs.LandingPowder(x, z) * (1f - VillageWeight(x, z)) * (1f - cover);
            // Groomed runs ride on top: no powder at all, whatever the heli massif's wild mask says.
            return Mathf.Max(Mathf.Max(wild * (1f - cover), offPiste), cliffPowder);
        }

        /// <summary>Unpacked snow beside a run lies this much higher than the groomed surface (m): a soft step at the edge, the full rise further out.</summary>
        public const float PowderRiseEdge = 0.3f, PowderRiseFull = 0.6f;

        /// <summary>
        /// How much higher ungroomed snow sits than the packed run, from 0 on the run to
        /// <see cref="PowderRiseFull"/> well off it, with a rounded shoulder at the edge.
        /// <paramref name="onPiste"/> is the run weight from <see cref="PisteAt"/>.
        /// </summary>
        public static float PowderRise(float onPiste)
        {
            float u = 1f - Mathf.Clamp01(onPiste);
            if (u <= 0f) return 0f;
            float lip = Mathf.SmoothStep(0f, 1f, u / 0.07f);
            float body = Mathf.SmoothStep(0f, 1f, (u - 0.07f) / 0.63f);
            return PowderRiseEdge * lip + (PowderRiseFull - PowderRiseEdge) * body;
        }

        /// <summary>How deep the powder lies beside the runs, against the heli mountain's 1.</summary>
        public const float OffPistePowder = 0.75f;

        // Mean of TerrainNoise.ErosionShape(ridge, gully) over the off-piste noise (sampled, 0.284). The macro relief
        // is centred on it, so off-piste snow is no lower than the plain mountain on average; the old
        // 0.42 centre sank every off-piste patch about 2 m below the runs (ungroomed snow must stand higher).
        const float ErosionMean = 0.284f;

        public static float Height(float x, float z)
        {
            var m = Map;
            float baseY = m.Base(x, z, out float wild);
            float y = baseY;

            int piste = PisteAt(x, z, out float onPiste);
            float rough = piste < 0 ? 1f : Mathf.Lerp(1f, m.Pistes[piste].Roughness, onPiste);

            y += Bench(x, z, onPiste, piste, y);
            float village = VillageWeight(x, z);
            float lift = LiftCorridor(x, z);
            y += Rollers(x, z, onPiste, piste) * (1f - village);
            y += SideHits(x, z, onPiste, piste) * (1f - village) * (1f - lift);

            // Lift corridors are graded smooth, like a piste.
            rough = Mathf.Min(rough, Mathf.Lerp(1f, 0.08f, lift));

            // Round the village and around lift station plazas the snow stays calm and graded.
            var nearSite = m.SiteNear(new Vector2(x, z));
            float calm = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(nearSite.Radius, nearSite.Radius + 165f, (new Vector2(x, z) - nearSite.At).magnitude));
            float fade = m.RoughFade(x, z) * (1f - village) * Mathf.Lerp(0.10f, 1f, calm) * (1f - wild);

            // Evaluate jumpable cliff bands once so off-piste noise calms smoothly over their
            // run-in lips and 35-40 deg deep-powder landings.
            Cliffs.Evaluate(x, z, out float cliffOffset, out float cliffCalm);

            // Off-piste alpine geomorphology: domain-warped ridges, carved gullies, wind cornices
            // and stepped rock-band ledges on steep faces (damped cleanly around station terraces).
            float offMask = fade * (1f - onPiste) * (1f - lift);
            if (offMask > 0.005f)
            {
                float stationCalm = 1f;
                for (int i = 0; i < cuttings.Length; i++)
                {
                    float sx = x - cuttings[i].end.x, sz = z - cuttings[i].end.y;
                    float sd2 = sx * sx + sz * sz;
                    if (sd2 < 52f * 52f)
                        stationCalm = Mathf.Min(stationCalm, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(22f, 52f, Mathf.Sqrt(sd2))));
                }
                float activeOff = offMask * stationCalm;
                if (activeOff > 0.005f)
                {
                    // Local base slope drives steep-face rock bands, upper cornices and valley-floor calm.
                    float gx = (m.Base(x + 4f, z) - baseY) * 0.25f;
                    float gz = (m.Base(x, z + 4f) - baseY) * 0.25f;
                    float baseSlope = Mathf.Sqrt(gx * gx + gz * gz);
                    float slopeScale = 0.55f + 0.45f * TerrainNoise.Smooth01((baseSlope - 0.08f) / 0.22f);

                    // Sharp structural ridges & carved gullies off the pistes.
                    float ridge = TerrainNoise.WarpedRidged(x, z, 0.0046f, 3, 0.52f, 0.48f, 3.7f);
                    float gully = TerrainNoise.WarpedRidged(x, z, 0.0092f, 2, 0.45f, 0.55f, 14.2f);
                    float macro = (TerrainNoise.ErosionShape(ridge, gully) - ErosionMean) * 26f * slopeScale;

                    // Asymmetric wind cornices & wind lips along sloped off-piste ridge crests.
                    float corniceSlope = TerrainNoise.Smooth01((baseSlope - 0.20f) / 0.16f);
                    float crestMask = TerrainNoise.Smooth01((ridge - 0.58f) / 0.28f) * corniceSlope;
                    float windWave = Mathf.Sin((x * 0.022f - z * 0.017f) + gully * 3.1f);
                    float cornice = crestMask * (1.8f + Mathf.Max(0f, windWave) * 2.1f);

                    // Stepped rock bands & cliff ledges on steep off-piste slopes.
                    float steepBand = TerrainNoise.Smooth01((baseSlope - 0.36f) / 0.22f);
                    float strata = steepBand > 0f ? TerrainNoise.StrataBand(baseY, x, z, 22f) * 3.8f * steepBand : 0f;

                    float keepMacro = 1f - cliffCalm * 0.65f;
                    float keepDetail = 1f - cliffCalm;
                    y += activeOff * (macro * keepMacro + (cornice + strata) * keepDetail);
                }
            }

            // Rolling bumps, wind pillows and small-scale alpine texture.
            y += fade * rough * (1f - cliffCalm * 0.78f) * ((Mathf.PerlinNoise(x * 0.03f + 111.3f, z * 0.03f + 94.7f) - 0.5f) * 4.6f
                                                          + (Mathf.PerlinNoise(x * 0.1f + 72.1f, z * 0.1f + 58.9f) - 0.5f) * 0.95f);

            // Ungroomed snow beside the runs stands higher than the packed piste (soft rounded shoulder,
            // thicker further out); none in the village, on the heli massif or toward the world's edge.
            {
                float rimEdge = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(m.PlayEdge, m.HalfSize, m.EdgeDistance(x, z)));
                y += PowderRise(onPiste) * (1f - village) * (1f - wild) * (1f - rimEdge);
            }

            if (village > 0f) y = Mathf.Lerp(y, nearSite.Height, village);

            float pad = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(8f, 20f, (new Vector2(x, z) - m.Helipad).magnitude));
            if (pad > 0f) y = Mathf.Lerp(y, villageHeight, pad * (1f - village));

            y = Grade_(x, z, y);

            // Past the runs the ground only rolls gently on; the net, not a wall of snow, is the
            // edge of the ski area, and the country carries on beyond it.
            float edge = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(m.PlayEdge, m.HalfSize, m.EdgeDistance(x, z))) * (1f - wild);
            y += edge * (Mathf.PerlinNoise(x * 0.0072f + 5.3f, z * 0.0072f + 61.9f) - 0.5f) * 15f;

            // Jumpable off-piste cliff bands (masked completely off pistes, lift corridors and village).
            if (cliffOffset != 0f)
                y += cliffOffset * (1f - onPiste) * (1f - lift) * (1f - village);

            y += NaturalJumps.Offset(x, z);

            foreach (var pipe in m.Pipes) y += HalfPipe(x, z, pipe.piste, pipe.start, pipe.end);

            foreach (var (index, at) in m.Kickers)
            {
                var along = m.Pistes[index].PointAt(at);
                if (Mathf.Abs(x - along.x) > 20f || Mathf.Abs(z - along.y) > 20f) continue;
                var forward = m.Pistes[index].DirectionAt(at);
                float dx = x - along.x, dz = z - along.y;
                y += Kicker(dx * forward.y - dz * forward.x, dx * forward.x + dz * forward.y);
            }
            foreach (var piece in m.Snow)
            {
                float dx = x - piece.Middle.x, dz = z - piece.Middle.y;
                if (dx > piece.Reach || dx < -piece.Reach || dz > piece.Reach || dz < -piece.Reach) continue;
                m.Pistes[piece.Piste].Project(new Vector2(x, z), out float along, out float lateral);
                y += piece.Height((along - piece.Start) / piece.Length, lateral - piece.Side);
            }
            var jumps = m.Jumps;
            for (int i = 0; i < jumps.Length; i++)
            {
                float dx = x - jumps[i].at.x, dz = z - jumps[i].at.y;
                if (dx > 16f || dx < -16f || dz > 16f || dz < -16f) continue;
                var forward = jumps[i].forward;
                y += Kicker(dx * forward.y - dz * forward.x, dx * forward.x + dz * forward.y, jumps[i].size);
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
            foreach (var (park, pipeStart, pipeEnd) in m.Pipes)
            {
                for (float r = pipeStart; r <= pipeEnd; r += 6f)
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
            foreach (var jump in m.Jumps)
                if (kickerArea.Contains(jump.at)) return true;
            foreach (var piece in m.Snow)
                for (float d = 0f; d <= piece.Length; d += 8f)
                {
                    var at = ParkPlan.On(m.Pistes[piece.Piste], piece.Start + d, piece.Side);
                    float margin = piece.HalfWidth + 5f;
                    if (at.x > chunk.xMin - margin && at.x < chunk.xMax + margin && at.y > chunk.yMin - margin && at.y < chunk.yMax + margin) return true;
                }
            if (Cliffs.OverlapsFineZone(m.Id, chunk)) return true;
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

        static float HalfPipe(float x, float z, int piste, float from, float to)
        {
            var park = map.Pistes[piste];
            var middle = park.PointAt((from + to) * 0.5f);
            float reach = (to - from) * 0.5f + PipeOuter + 4f;
            if ((new Vector2(x, z) - middle).sqrMagnitude > reach * reach) return 0f;
            park.Project(new Vector2(x, z), out float along, out float lateral);
            if (along < from || along > to || Mathf.Abs(lateral) >= PipeOuter) return 0f;
            // The walls grow in over the first metres and shrink away at the end.
            float ends = Mathf.SmoothStep(0f, 1f, Mathf.Min(along - from, to - along) / 22f);
            return PipeProfile(lateral) * ends;
        }

        /// <summary>A jump: a long ramp up and a sharp lip.</summary>
        static float Kicker(float across, float along, float size = 1f)
        {
            // Steep enough to throw you off a falling slope. The lip's drop (rise / lip = 1.1 m per m) plus the
            // hill's own fall must stay under the 3.4 m per 2 m the run tests allow as "no step or wall":
            // a 2.5 m lip made 3.46 on the steeper pitched Zirve flank.
            float halfWidth = Mathf.Lerp(3f, 6f, size), ramp = Mathf.Lerp(5f, 12f, size), rise = 3.1f * size;
            const float lip = 2.8f;
            if (along < -ramp || along > lip) return 0f;
            float side = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(halfWidth * 0.6f, halfWidth, Mathf.Abs(across)));
            float shape = along <= 0f ? Mathf.Pow((along + ramp) / ramp, 2f) : 1f - along / lip;
            return rise * shape * side;
        }

        // ----- additive snow & terrain realism helpers (Height formula untouched) -----

        /// <summary>
        /// Prevailing midday sun direction on XZ (matches SkyState.EvaluateArc at 12:00: azimuth -50 deg).
        /// Slopes and rock faces turned towards this vector receive direct winter sun ("south faces").
        /// </summary>
        public static readonly Vector2 NoonSunDirectionXZ = new Vector2(0.7660444f, -0.6427876f);

        /// <summary>
        /// 0..1 how strongly a surface faces the winter midday sun (south-facing aspect).
        /// Used for snow thinning on sunny rocks, sun cups, and faster afternoon slush softening.
        /// </summary>
        public static float SouthFaceExposure(Vector3 normal)
        {
            float horiz = Mathf.Sqrt(normal.x * normal.x + normal.z * normal.z);
            if (horiz < 0.04f) return 0.35f;
            float align = (normal.x * NoonSunDirectionXZ.x + normal.z * NoonSunDirectionXZ.y) / horiz;
            float tilt = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.06f, 0.45f, horiz));
            return Mathf.Clamp01(Mathf.Lerp(0.35f, Mathf.Clamp01(align * 0.5f + 0.5f), tilt));
        }

        /// <summary>
        /// 0..1 how strongly a spot lies along the groomed-to-ungroomed margin of a ski run where
        /// afternoon traffic pushes soft snow into choppy edge piles.
        /// </summary>
        public static float PisteEdgePile(float x, float z)
        {
            int piste = PisteAt(x, z, out float onPiste);
            if (piste < 0 || onPiste <= 0.10f || onPiste >= 0.88f) return 0f;
            var run = map.Pistes[piste];
            if (run.Grade is Grade.Road or Grade.Park) return 0f;
            float bell = Mathf.Sin(Mathf.InverseLerp(0.10f, 0.88f, onPiste) * Mathf.PI);
            return bell * bell * (1f - VillageWeight(x, z));
        }

        /// <summary>
        /// 0..1 mogul development at (x, z) for a given afternoon traffic build (0..1).
        /// Moguls form primarily on steeper Red/Black pistes through the day and in wooded glades;
        /// flat beginner pistes, roads, parks and the village stay smooth.
        /// </summary>
        public static float MogulIntensity(float x, float z, float slopeDegrees, float afternoonBuild)
        {
            afternoonBuild = Mathf.Clamp01(afternoonBuild);
            if (afternoonBuild <= 0.01f) return 0f;
            float village = VillageWeight(x, z);
            if (village > 0.8f) return 0f;

            int piste = PisteAt(x, z, out float onPiste);
            float steep = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(16f, 29f, slopeDegrees));
            if (piste >= 0 && onPiste > 0.15f)
            {
                var run = map.Pistes[piste];
                if (run.Grade is Grade.Road or Grade.Park) return 0f;
                float gradeFactor = run.Grade switch { Grade.Black => 1.0f, Grade.Red => 0.72f, Grade.Blue => 0.24f, _ => 0f };
                float pisteMoguls = gradeFactor * steep * onPiste * afternoonBuild;
                return Mathf.Clamp01(pisteMoguls * (1f - village));
            }

            // Tree-skiing glades also develop natural soft mogul troughs between spruces.
            float gladeSteep = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(14f, 26f, slopeDegrees));
            float woods = ForestCover.Patchiness(x, z);
            float glade = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.46f, 0.70f, woods)) * gladeSteep * afternoonBuild * 0.55f;
            return Mathf.Clamp01(glade * (1f - village) * (1f - LiftCorridor(x, z)));
        }

        /// <summary>
        /// Deterministic staggered rhythmic mogul height offset (m) for tactile physics bumps.
        /// Does not alter baked MountainShape.Height; sampled dynamically by SnowRealismController.
        /// </summary>
        public static float MogulOffset(float x, float z, float intensity)
        {
            if (intensity <= 0.01f) return 0f;
            // ~3.5 m organic staggered bump rhythm warped slightly so rows never align to world axes.
            float wx = x + (Mathf.PerlinNoise(x * 0.07f + 13.1f, z * 0.07f + 4.7f) - 0.5f) * 2.4f;
            float wz = z + (Mathf.PerlinNoise(x * 0.07f + 41.3f, z * 0.07f + 29.2f) - 0.5f) * 2.4f;
            float a = Mathf.Sin(wx * 1.78f + wz * 0.62f);
            float b = Mathf.Sin(-wx * 0.62f + wz * 1.84f + 1.2f);
            float bump = (a * b) * 0.5f + 0.5f; // 0..1 domes & troughs
            return (bump - 0.5f) * 0.52f * Mathf.Clamp01(intensity);
        }

        /// <summary>
        /// 0..1 ridge and crest wind exposure for wind crust, sastrugi ripples and wind lips.
        /// High on exposed convex off-piste crests and upper alpine terrain; low in sheltered woods and gullies.
        /// </summary>
        public static float WindExposure(float x, float z)
        {
            var m = Map;
            float h = m.Base(x, z, out _);
            float avg = 0.25f * (m.Base(x + 14f, z) + m.Base(x - 14f, z) + m.Base(x, z + 14f) + m.Base(x, z - 14f));
            float convex = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(-0.3f, 2.2f, h - avg));
            float ridge = TerrainNoise.WarpedRidged(x, z, 0.0046f, 3, 0.52f, 0.48f, 3.7f);
            float crest = TerrainNoise.Smooth01((ridge - 0.48f) / 0.34f);
            float alt = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(1350f, 2300f, m.Altitude(h)));
            float open = (1f - GroomedCover(x, z) * 0.85f) * (1f - VillageWeight(x, z));
            return Mathf.Clamp01(Mathf.Max(convex, crest * 0.85f) * Mathf.Lerp(0.45f, 1f, alt) * open);
        }

        /// <summary>
        /// Identifies lee-side ridge crest cornice sites (matching the off-piste cornice geomorphology
        /// without altering Height). Returns true when (x, z) sits along an overhanging lee ridge crest.
        /// </summary>
        public static bool CorniceSite(float x, float z, out Vector3 leeFallDir, out float overhangMetres)
        {
            leeFallDir = Vector3.forward;
            overhangMetres = 0f;
            var m = Map;
            if (GroomedCover(x, z) > 0.08f || VillageWeight(x, z) > 0.1f || LiftCorridor(x, z) > 0.1f)
                return false;

            float baseY = m.Base(x, z, out _);
            float gx = (m.Base(x + 4f, z) - baseY) * 0.25f;
            float gz = (m.Base(x, z + 4f) - baseY) * 0.25f;
            float baseSlope = Mathf.Sqrt(gx * gx + gz * gz);
            if (baseSlope < 0.24f) return false;

            float ridge = TerrainNoise.WarpedRidged(x, z, 0.0046f, 3, 0.52f, 0.48f, 3.7f);
            if (ridge < 0.62f) return false;

            float gully = TerrainNoise.WarpedRidged(x, z, 0.0092f, 2, 0.45f, 0.55f, 14.2f);
            float windWave = Mathf.Sin((x * 0.022f - z * 0.017f) + gully * 3.1f);
            if (windWave < 0.15f) return false;

            float corniceSlope = TerrainNoise.Smooth01((baseSlope - 0.24f) / 0.18f);
            float crestMask = TerrainNoise.Smooth01((ridge - 0.62f) / 0.24f) * corniceSlope;
            overhangMetres = crestMask * (0.65f + windWave * 1.15f);
            if (overhangMetres < 0.45f) return false;

            // Downhill fall direction on the lee side of the ridge.
            var down = new Vector3(-gx, 0f, -gz);
            leeFallDir = down.sqrMagnitude > 1e-4f ? down.normalized : Vector3.forward;
            return true;
        }
    }
}
