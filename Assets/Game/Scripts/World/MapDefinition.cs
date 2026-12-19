using System.Collections.Generic;
using UnityEngine;

namespace Mountain
{
    public enum MapId { Zirve }
    public enum Grade { Blue, Red, Black, Park, Road }
    public enum LiftKind
    {
        Gondola,    // closed cabins
        TBar,       // drag lift, two to a bar
        Chair,      // seated chairlift
        Platter,    // drag lift, a disc on a spring pole
        RopeTow     // hold the moving rope
    }

    /// <summary>A marked run: a smooth line from its top to its bottom.</summary>
    public class Piste
    {
        const float Step = 4f;

        public readonly string Name;
        public readonly Grade Grade;
        public readonly float HalfWidth;    // m (nominal)
        public readonly float MaxHalfWidth; // m (widest point along the run, for spatial indexing)
        public readonly float Roughness;    // 0 groomed .. 1 as rough as off-piste
        public readonly Vector2[] Points;   // evenly spaced, top first
        public readonly float Length;
        public readonly float Spacing;      // m between consecutive Points
        public bool Lit = true;             // floodlit for night skiing

        readonly float widthSeed;

        public Piste(string name, Grade grade, float halfWidth, float roughness, params Vector2[] controls)
        {
            Name = name;
            Grade = grade;
            HalfWidth = halfWidth;
            Roughness = roughness;

            // Deterministic per-run phase so each piste breathes wider in bowls and pinches at pitches.
            int hash = 17;
            if (!string.IsNullOrEmpty(name))
                for (int i = 0; i < name.Length; i++) hash = hash * 31 + name[i];
            widthSeed = (hash & 0xFFFF) * 0.0137f;

            // A smooth curve through the control points, then re-spaced evenly.
            var curve = new List<Vector2>();
            for (int i = 0; i + 1 < controls.Length; i++)
            {
                Vector2 p0 = controls[Mathf.Max(0, i - 1)], p1 = controls[i], p2 = controls[i + 1],
                        p3 = controls[Mathf.Min(controls.Length - 1, i + 2)];
                for (int k = 0; k < 24; k++)
                {
                    float t = k / 24f, t2 = t * t, t3 = t2 * t;
                    curve.Add(0.5f * (2f * p1 + (p2 - p0) * t + (2f * p0 - 5f * p1 + 4f * p2 - p3) * t2
                                      + (3f * p1 - p0 - 3f * p2 + p3) * t3));
                }
            }
            curve.Add(controls[controls.Length - 1]);

            float total = 0f;
            for (int i = 1; i < curve.Count; i++) total += Vector2.Distance(curve[i - 1], curve[i]);
            int count = Mathf.Max(2, Mathf.CeilToInt(total / Step) + 1);
            Spacing = total / (count - 1);
            Points = new Vector2[count];
            Points[0] = curve[0];
            float walked = 0f;
            int segment = 1;
            for (int i = 1; i < count; i++)
            {
                float want = i * Spacing;
                while (segment < curve.Count - 1 && walked + Vector2.Distance(curve[segment - 1], curve[segment]) < want)
                {
                    walked += Vector2.Distance(curve[segment - 1], curve[segment]);
                    segment++;
                }
                float length = Vector2.Distance(curve[segment - 1], curve[segment]);
                Points[i] = Vector2.Lerp(curve[segment - 1], curve[segment], length > 0f ? (want - walked) / length : 0f);
            }
            Length = total;
            MaxHalfWidth = grade == Grade.Park ? halfWidth : halfWidth * (grade == Grade.Road ? 1.14f : 1.28f);
        }

        /// <summary>
        /// Realistic varying half-width along the run: keeps nominal width near summit starts
        /// (preserving station/hut clearance) and in the snow park, widens gracefully on open
        /// bowls and run-outs, and narrows subtly at pitches and tree chutes.
        /// </summary>
        public float HalfWidthAt(float along)
        {
            if (Grade == Grade.Park || Length <= 1f) return HalfWidth;
            // Fade variation in smoothly past the summit/start zone so summit hubs stay exact.
            float active = TerrainNoise.Smooth01((along - 65f) / 70f);
            if (active <= 0f) return HalfWidth;

            float t = Mathf.Clamp01(along / Length);
            float wave = Mathf.Sin(along * 0.0115f + widthSeed) * 0.62f
                       + Mathf.Sin(along * 0.027f + widthSeed * 1.9f + 1.1f) * 0.38f;
            float runOut = TerrainNoise.Smooth01((t - 0.76f) / 0.24f);

            float factor;
            if (Grade == Grade.Road)
                factor = 1f + (wave * 0.08f + runOut * 0.06f) * active;
            else
                factor = 1f + (wave * 0.16f + runOut * 0.12f) * active;

            return HalfWidth * Mathf.Clamp(factor, 0.84f, Grade == Grade.Road ? 1.14f : 1.28f);
        }

        public Vector2 PointAt(float distance)
        {
            float f = Mathf.Clamp(distance / Spacing, 0f, Points.Length - 1.001f);
            int i = (int)f;
            return Vector2.Lerp(Points[i], Points[i + 1], f - i);
        }

        public Vector2 DirectionAt(float distance)
        {
            int i = Mathf.Clamp((int)(distance / Spacing), 0, Points.Length - 2);
            return (Points[i + 1] - Points[i]).normalized;
        }

        /// <summary>
        /// The nearest place on the run: how far along it, and how far to the side
        /// (positive = to the right looking downhill).
        /// </summary>
        public void Project(Vector2 at, out float along, out float sideways)
        {
            float best = float.MaxValue;
            along = sideways = 0f;
            for (int i = 0; i + 1 < Points.Length; i++)
            {
                var ab = Points[i + 1] - Points[i];
                float t = Mathf.Clamp01(Vector2.Dot(at - Points[i], ab) / ab.sqrMagnitude);
                var off = at - (Points[i] + ab * t);
                float d = off.sqrMagnitude;
                if (d >= best) continue;
                best = d;
                along = (i + t) * Spacing;
                sideways = Mathf.Sqrt(d) * (off.x * ab.y - off.y * ab.x >= 0f ? 1f : -1f);
            }
        }
    }

    /// <summary>A lift from its bottom station to its top one, in a straight line.</summary>
    public readonly struct LiftDef
    {
        public readonly string Name;
        public readonly LiftKind Kind;
        public readonly Vector2 Bottom, Top;

        public LiftDef(string name, LiftKind kind, Vector2 bottom, Vector2 top)
        {
            Name = name; Kind = kind; Bottom = bottom; Top = top;
        }
    }

    /// <summary>One of the villages of a map: where it lies, how far its level ground reaches and which way its street faces.</summary>
    public sealed class VillageSite
    {
        public readonly string Name;
        public readonly Vector2 At;
        public readonly float Radius, Yaw;
        public readonly bool OldTown;
        public float Height;                // of its level ground; set by MountainShape
        public VillageSite(string name, Vector2 at, float radius, float yaw, bool oldTown) { Name = name; At = at; Radius = radius; Yaw = yaw; OldTown = oldTown; }
        public Vector2 ToWorld(Vector2 local) => At + VillagePlan.Turn(local, Yaw);
    }

    /// <summary>Everything that makes one mountain different from another. Pure data.</summary>
    public abstract class MapDefinition
    {
        public abstract MapId Id { get; }
        public abstract string Name { get; }
        public abstract string SceneName { get; }

        public const float Scale = 1.25f;   // how much bigger than the first drawing of each map

        public float HalfSize = 1344f;      // the resort is a square this far from the centre
        public float EastExtra = 0f;        // extra eastward extent for the heli-ski mountain
        public float WestExtra = 0f;        // extra westward extent for a second mountain
        public float MinX => -HalfSize - WestExtra;
        public float MaxX => HalfSize + EastExtra;
        public float SouthExtra = 0f;       // extra southward extent (a mountain standing off the east-west line)
        public float NorthExtra = 0f;
        public float MinZ => -HalfSize - SouthExtra;
        public float MaxZ => HalfSize + NorthExtra;
        public float PlayEdge = 1190f;      // runs and woods stay inside this
        public float Boundary = 1225f;      // nobody can go further than this
        public HeliMountain Heli;           // unpisted backcountry peak east of the resort

        /// <summary>The nearest point that is still inside the boundary.</summary>
        public abstract Vector2 Inside(Vector2 at);

        /// <summary>The round pieces the ski area is made of, where it is not a square.</summary>
        public virtual Vector2[] Rounds => System.Array.Empty<Vector2>();
        /// <summary>The summit whose mountain a place belongs to.</summary>
        public virtual Vector2 SummitOf(float x, float z) => Vector2.zero;
        /// <summary>Whether a point lies in the ski area proper (the heli mountain aside).</summary>
        public virtual bool InResort(Vector2 at) => Mathf.Max(Mathf.Abs(at.x), Mathf.Abs(at.y)) < Boundary;

        public Piste[] Pistes;
        public LiftDef[] Lifts;
        public (int piste, float distance)[] Kickers = System.Array.Empty<(int, float)>();
        public int ParkPiste = -1;          // the run with the first halfpipe and rails, if any
        /// <summary>Every run that is a snow park, and what stands in them (and at the edges of other runs), see ParkPlan.</summary>
        public int[] Parks = System.Array.Empty<int>();
        public (RailKind kind, int piste, float start, float side, float length)[] Rails = System.Array.Empty<(RailKind, int, float, float, float)>();
        public (int piste, float start, float end)[] Pipes = System.Array.Empty<(int, float, float)>();
        /// <summary>Jumps of every size beside the old full-size <see cref="Kickers"/>: lip, way down the hill, 0.5..1.</summary>
        public (Vector2 at, Vector2 forward, float size)[] Jumps = System.Array.Empty<(Vector2, Vector2, float)>();

        /// <summary>Everything shaped out of snow in the parks: tabletops, steps, hips, spines, rollers, pyramids, banked turns.</summary>
        public SnowFeature[] Snow = System.Array.Empty<SnowFeature>();

        /// <summary>Adds the park runs after all others, so nothing that counts runs from the start moves.</summary>
        protected void AddParks(params Piste[] more)
        {
            int first = Pistes.Length;
            System.Array.Resize(ref Pistes, first + more.Length);
            more.CopyTo(Pistes, first);
            var parks = new System.Collections.Generic.List<int>();
            for (int i = 0; i < Pistes.Length; i++) if (Pistes[i].Grade == Grade.Park) parks.Add(i);
            Parks = parks.ToArray();
        }

        /// <summary>Fills the parks and the edges of the runs. After the runs, lifts, courses and kickers are set.</summary>
        protected void PlanParks()
        {
            var rails = new System.Collections.Generic.List<(RailKind, int, float, float, float)>();
            var jumps = new System.Collections.Generic.List<(Vector2, Vector2, float)>();
            var pipes = new System.Collections.Generic.List<(int, float, float)>();
            var snow = new System.Collections.Generic.List<SnowFeature>();
            if (ParkPiste >= 0)
            {
                // The first park's own five keep their places and their numbers.
                rails.Add((RailKind.Straight, ParkPiste, 188f, -9f, 13f));
                rails.Add((RailKind.Box, ParkPiste, 190f, 8f, 11f));
                rails.Add((RailKind.Down, ParkPiste, 218f, 0f, 17f));
                rails.Add((RailKind.Kinked, ParkPiste, 247f, -10f, 19f));
                rails.Add((RailKind.Rainbow, ParkPiste, 252f, 9f, 13f));
                pipes.Add((ParkPiste, MountainShape.PipeStart, MountainShape.PipeEnd));
            }
            foreach (int park in Parks)
            {
                var run = Pistes[park];
                if (park == ParkPiste)
                {
                    var taken = new System.Collections.Generic.List<(float, float)> { (180f, 300f), (MountainShape.PipeStart - 8f, MountainShape.PipeEnd + 12f) };
                    foreach (var (index, at) in Kickers)
                    {
                        if (index != park) continue;
                        taken.Add((at - 18f, at + 24f));
                        foreach (float side in new[] { -17f, 17f })
                        {
                            var f = run.DirectionAt(at);
                            jumps.Add((run.PointAt(at) + new Vector2(f.y, -f.x) * side, f, side < 0f ? 0.55f : 0.8f));
                        }
                    }
                    ParkPlan.Fill(this, park, 60f, run.Length - 40f, rails, jumps, snow, taken.ToArray());
                    continue;
                }
                float pipe = run.Length * 0.5f;
                bool piped = run.Length > 620f && run.HalfWidth >= 24f;
                if (piped) pipes.Add((park, pipe, pipe + 190f));
                ParkPlan.Fill(this, park, 50f, run.Length - 40f, rails, jumps, snow, piped ? new[] { (pipe - 10f, pipe + 206f) } : System.Array.Empty<(float, float)>());
            }
            for (int i = 0; i < Pistes.Length; i++)
                if (Pistes[i].Grade is Grade.Blue or Grade.Red) ParkPlan.Sides(this, i, rails, jumps);
            Rails = rails.ToArray();
            Jumps = jumps.ToArray();
            Pipes = pipes.ToArray();
            Snow = snow.ToArray();
        }

        public Vector2 Spawn;
        public float SpawnHeading;
        public string SpawnName = "Zirve";
        public Vector2 Village;             // the base village, on a levelled pad
        public float VillageRadius = 67f;
        public float VillageYaw;            // which way the village street faces, deg
        /// <summary>Every village; the first is the one beside the helipad, <see cref="Village"/>.</summary>
        public VillageSite[] Sites = System.Array.Empty<VillageSite>();
        public VillageSite SiteNear(Vector2 at)
        {
            var best = Sites[0];
            foreach (var site in Sites) if ((site.At - at).sqrMagnitude < (best.At - at).sqrMagnitude) best = site;
            return best;
        }
        public Vector2 Helipad;             // beside the village
        public Vector2 HeliDrop;            // a high shoulder away from every run
        /// <summary>Further summits one can travel to: the place to stand and the way to face.</summary>
        public (string name, Vector2 at, float heading)[] Summits = System.Array.Empty<(string, Vector2, float)>();
        /// <summary>Other named places one can travel to: sports grounds, the helipad and so on.</summary>
        public (string name, Vector2 at, float heading, string about)[] Places = System.Array.Empty<(string, Vector2, float, string)>();
        public const string HelipadPlace = "Helikopter Pisti", HeliDropPlace = "Heli-Ski İniş";
        /// <summary>Timed race courses set on runs.</summary>
        public CourseDef[] Courses = System.Array.Empty<CourseDef>();

        /// <summary>
        /// The places every map has (the helipad, the heli-ski drop) and the start of each race
        /// course, with any of the map's own after them.
        /// </summary>
        /// <summary>A place's description ("Turkish||English") in the language the player chose.</summary>
        public static string About(string about)
        {
            int bar = about.IndexOf("||", System.StringComparison.Ordinal);
            if (bar < 0) return about;
            return GameSettings.Lang == GameSettings.Language.English ? about.Substring(bar + 2) : about.Substring(0, bar);
        }

        protected void SetPlaces(params (string, Vector2, float, string)[] own)
        {
            var list = new List<(string, Vector2, float, string)>();
            var toVillage = Village - Helipad;
            var nearPad = Helipad + (toVillage.sqrMagnitude > 1f ? toVillage.normalized : Vector2.up) * 16f;
            list.Add((HelipadPlace, nearPad, Mathf.Atan2(-toVillage.x, -toVillage.y) * Mathf.Rad2Deg, "Helikopter kalkış noktası||Helicopter take-off point"));
            if (Heli != null)
            {
                var down = Heli.Outlet - HeliDrop;
                list.Add((HeliDropPlace, HeliDrop, Mathf.Atan2(down.x, down.y) * Mathf.Rad2Deg, "Pist dışı zirve, derin toz kar||Off-piste summit, deep powder"));
            }
            foreach (var course in Courses)
            {
                var run = Pistes[course.Piste];
                float at = Mathf.Max(0f, course.From - 14f);
                var way = run.DirectionAt(at);
                list.Add((course.Name, run.PointAt(at), Mathf.Atan2(way.x, way.y) * Mathf.Rad2Deg,
                          $"{RaceGates.TitleTr(course.Kind)} parkuru, {run.Name} pistinde: kapılardan geç, süreni yen||{RaceGates.TitleEn(course.Kind)} course on {SignTranslations.English(run.Name)}: pass the gates and beat your time"));
            }
            list.AddRange(own);
            Places = list.ToArray();
        }

        /// <summary>The mountain's overall shape, before pistes, bumps and other detail.</summary>
        public float Base(float x, float z) => Base(x, z, out _);

        /// <summary>The same, also telling how wild (deep untouched powder) the place is, 0..1.</summary>
        public float Base(float x, float z, out float wild)
        {
            float resort = ResortHeight(x, z);
            if (Heli != null) return Heli.Total(x, z, resort, out wild);
            wild = 0f;
            return resort;
        }

        /// <summary>The ski area's own shape, without the heli-ski mountain.</summary>
        protected abstract float ResortHeight(float x, float z);
        /// <summary>How far toward the edge of the world a place is.</summary>
        public abstract float EdgeDistance(float x, float z);
        /// <summary>0..1: how rough the ground may be here (calm on summits and valley floors).</summary>
        public abstract float RoughFade(float x, float z);
        /// <summary>The altitude shown on screen.</summary>
        public abstract float Altitude(float y);
        /// <summary>Whether trees may grow here (below the tree line).</summary>
        public abstract bool Treeline(float x, float z);
    }

    /// <summary>
    /// The first mountain: one summit that can be skied down in every direction, and west of
    /// it, over a saddle, the far bigger Akdoruk with runs and lifts of its own, and past that,
    /// over a second saddle, Karadoruk, the tallest and steepest.
    /// </summary>
    public partial class ZirveMap : MapDefinition
    {
        public const float Gradient = 0.36f, SummitRadius = 22f, RunOutStart = 1000f, RunOutEnd = 1115f;

        // Akdoruk: its summit stands well above Zirve's, with a steep horn on top.
        public static readonly Vector2 AkPeak = new(-2350f, 0f);
        public const float AkRise = 180f, AkHorn = 62f, AkGradient = 0.42f;
        const float AkRunOutStart = 1300f, AkRunOutEnd = 1420f, Saddle = 16f;

        // Karadoruk: to the south-west, the third corner of a triangle with Zirve and Akdoruk, the
        // tallest and steepest of the three, with a broad rock horn on top. Its flanks run into
        // both of the others and meet them in saddles.
        public static readonly Vector2 KaPeak = new(-1250f, -1980f);
        public const float KaRise = 236f, KaHorn = 95f, KaGradient = 0.47f;
        const float KaHornReach = 560f;

        public override MapId Id => MapId.Zirve;
        public override string Name => "Zirve Dağı";
        public override string SceneName => "Zirve";

        static Vector2 Polar(float angle, float radius) =>
            new(Mathf.Sin(angle * Mathf.Deg2Rad) * radius * Scale, Mathf.Cos(angle * Mathf.Deg2Rad) * radius * Scale);

        // Made once: the edge of the world is asked about every physics step.
        static readonly Vector2[] Peaks = { Vector2.zero, AkPeak, KaPeak, GunPeak }, OtherPeaks = { AkPeak, KaPeak, GunPeak };

        public override Vector2[] Rounds => Peaks;

        public override Vector2 SummitOf(float x, float z) => PeakAt(x, z) switch { 1 => AkPeak, 2 => KaPeak, 3 => Gun(40f, -600f), _ => Vector2.zero };

        public override bool InResort(Vector2 at) =>
            at.magnitude < Boundary || (at - AkPeak).magnitude < Boundary || (at - KaPeak).magnitude < Boundary || (at - GunPeak).magnitude < Boundary
            || MiddleEdge(at.x, at.y) < Boundary;

        /// <summary>
        /// The valley held between the three peaks belongs to the resort too: as round fields
        /// alone, a hole was left in the middle that the net shut off. Measured like the rounds'
        /// distance (less than the boundary is inside): deep inside the triangle of the summits,
        /// rising to the boundary a short way past its sides.
        /// </summary>
        float MiddleEdge(float x, float z) => Mathf.Min(Between(0, 1, 2, x, z), Between(0, 2, 3, x, z));

        float Between(int i0, int i1, int i2, float x, float z)
        {
            var p = new Vector2(x, z);
            float inside = float.MaxValue, beyond = 0f;
            bool outside = false;
            Side(Peaks[i0], Peaks[i1], Peaks[i2]);
            Side(Peaks[i1], Peaks[i2], Peaks[i0]);
            Side(Peaks[i2], Peaks[i0], Peaks[i1]);
            void Side(Vector2 a, Vector2 b, Vector2 c)
            {
                var side = b - a;
                var normal = new Vector2(side.y, -side.x).normalized;
                if (Vector2.Dot(c - a, normal) > 0f) normal = -normal;      // outward
                float off = Vector2.Dot(p - a, normal);
                if (off > 0f)
                {
                    outside = true;
                    float t = Mathf.Clamp01(Vector2.Dot(p - a, side) / side.sqrMagnitude);
                    beyond = Mathf.Max(beyond, (p - (a + side * t)).magnitude);
                }
                else inside = Mathf.Min(inside, -off);
            }
            const float Reach = 150f;   // how far past the summits' lines the middle reaches
            return outside ? Boundary - Reach + beyond * 2f : Mathf.Max(0f, Boundary - Reach - inside);
        }

        /// <summary>Whose flank makes the ground here: 0 Zirve, 1 Akdoruk, 2 Karadoruk, 3 Gündoğdu.</summary>
        public static int PeakAt(float x, float z)
        {
            float zirve = ZirveBase(x, z), ak = AkBase(x, z), ka = KaBase(x, z), gun = GunBase(x, z);
            if (gun > ak && gun > zirve && gun > ka) return 3;
            if (ka > ak && ka > zirve) return 2;
            return ak > zirve ? 1 : 0;
        }

        /// <summary>Whether Akdoruk's flank, not another's, makes the ground here.</summary>
        public static bool OnAkdoruk(float x, float z) => PeakAt(x, z) == 1;

        Vector2 InRound(Vector2 at, Vector2 centre)
        {
            var out_ = at - centre;
            return out_.magnitude <= Boundary ? at : centre + out_.normalized * Boundary;
        }

        public override Vector2 Inside(Vector2 at)
        {
            if (EdgeDistance(at.x, at.y) <= Boundary) return at;
            var resort = InRound(at, Vector2.zero);
            // Just past the middle valley's edge: stepped back toward the middle of the peaks.
            var middle = Between(0, 1, 2, at.x, at.y) < Between(0, 2, 3, at.x, at.y) ? (Peaks[0] + Peaks[1] + Peaks[2]) / 3f : (Peaks[0] + Peaks[2] + Peaks[3]) / 3f;
            if (MiddleEdge(at.x, at.y) < Boundary + 200f)
            {
                var back = at;
                for (int i = 0; i < 40 && MiddleEdge(back.x, back.y) > Boundary - 1f; i++)
                    back = Vector2.MoveTowards(back, middle, 5f);
                if ((at - back).sqrMagnitude < (at - resort).sqrMagnitude) resort = back;
            }
            foreach (var peak in OtherPeaks)
            {
                var west = InRound(at, peak);
                if ((at - west).sqrMagnitude < (at - resort).sqrMagnitude) resort = west;
            }
            if (Heli == null) return resort;
            var heli = Heli.ClampInside(at);
            return (at - heli).sqrMagnitude < (at - resort).sqrMagnitude ? heli : resort;
        }

        /// <summary>A run that winds outward from near the summit.</summary>
        static Piste Spoke(string name, Grade grade, float angle, float halfWidth, float wiggle, float rough,
                           float length = 800f, float from = 0f)
        {
            var points = new List<Vector2>();
            for (float r = from; r <= length; r += 25f)
            {
                float swing = wiggle * Mathf.Sin((r - 40f) * 0.017f) * Mathf.InverseLerp(40f, 160f, r);
                points.Add(Polar(angle + swing, r));
            }
            return new Piste(name, grade, halfWidth, rough, points.ToArray());
        }

        /// <summary>Where a spoke's middle is at a radius (the same winding Spoke draws).</summary>
        static float SpokeAngle(float angle, float wiggle, float radius) =>
            angle + wiggle * Mathf.Sin((radius - 40f) * 0.017f) * Mathf.InverseLerp(40f, 160f, radius);

        /// <summary>
        /// A linking run from one spoke down to another, shaped as a piste builder would: it
        /// peels off down the fall line, swings across the face, and joins the next run
        /// pointing downhill again, losing height the whole way.
        /// </summary>
        static Piste Link(string name, (float angle, float wiggle) from, float fromRadius, (float angle, float wiggle) to, float toRadius)
        {
            float a = SpokeAngle(from.angle, from.wiggle, fromRadius), b = SpokeAngle(to.angle, to.wiggle, toRadius);
            float turn = Mathf.DeltaAngle(a, b);
            var points = new List<Vector2>();
            const int steps = 18;
            for (int i = 0; i <= steps; i++)
            {
                float t = i / (float)steps;
                // Gentler than a straight smooth step in the middle, so it never levels out there.
                float across = Mathf.Lerp(t, t * t * (3f - 2f * t), 0.65f);
                // A couple of easy bends on the way.
                float bend = Mathf.Sin(t * Mathf.PI * 3f) * Mathf.Sin(t * Mathf.PI) * 2.6f;
                points.Add(Polar(a + turn * across + bend, Mathf.Lerp(fromRadius, toRadius, t)));
            }
            return new Piste(name, Grade.Road, 13f, 0.06f, points.ToArray());
        }

        static Vector2 Around(Vector2 peak, float angle, float metres) =>
            peak + new Vector2(Mathf.Sin(angle * Mathf.Deg2Rad), Mathf.Cos(angle * Mathf.Deg2Rad)) * metres;
        static Vector2 AkPolar(float angle, float metres) => Around(AkPeak, angle, metres);
        static Vector2 KaPolar(float angle, float metres) => Around(KaPeak, angle, metres);

        /// <summary>A run down Akdoruk: sets out on one bearing, arrives on another, winding on the way.</summary>
        static Piste AkRun(string name, Grade grade, float angle, float arriving, float halfWidth, float wiggle,
                           float rough, float length, float from = 60f) =>
            PeakRun(AkPeak, name, grade, angle, arriving, halfWidth, wiggle, rough, length, from);

        /// <summary>A run down one of the western mountains.</summary>
        static Piste PeakRun(Vector2 peak, string name, Grade grade, float angle, float arriving, float halfWidth, float wiggle,
                             float rough, float length, float from = 60f)
        {
            var points = new List<Vector2>();
            for (float r = from; r < length + 1f; r += 30f)
            {
                float t = Mathf.InverseLerp(from, length, r);
                float swing = wiggle * Mathf.Sin((r - 40f) * 0.0125f) * Mathf.InverseLerp(60f, 230f, r);
                points.Add(Around(peak, Mathf.LerpAngle(angle, arriving, t * t * (3f - 2f * t)) + swing, r));
            }
            return new Piste(name, grade, halfWidth, rough, points.ToArray());
        }

        static Piste AkRoad(string name, Piste from, float fromRadius, float toAngle, float toRadius) =>
            PeakRoad(AkPeak, name, from, fromRadius, toAngle, toRadius);

        /// <summary>A road across a western mountain from part way down one run to the foot of a lift.</summary>
        static Piste PeakRoad(Vector2 peak, string name, Piste from, float fromRadius, float toAngle, float toRadius)
        {
            // Where the run it leaves crosses that distance from the summit.
            float along = 0f;
            while (along < from.Length && (from.PointAt(along) - peak).magnitude < fromRadius) along += 4f;
            var start = from.PointAt(along) - peak;
            float a = Mathf.Atan2(start.x, start.y) * Mathf.Rad2Deg, turn = Mathf.DeltaAngle(a, toAngle);
            var points = new List<Vector2>();
            const int steps = 18;
            for (int i = 0; i <= steps; i++)
            {
                float t = i / (float)steps;
                float across = Mathf.Lerp(t, t * t * (3f - 2f * t), 0.65f);
                float bend = Mathf.Sin(t * Mathf.PI * 3f) * Mathf.Sin(t * Mathf.PI) * 1.6f;
                points.Add(Around(peak, a + turn * across + bend, Mathf.Lerp(start.magnitude, toRadius, t)));
            }
            return new Piste(name, Grade.Road, 13f, 0.06f, points.ToArray()) { Lit = false };
        }

        /// <summary>
        /// Karadoruk's runs: long and steep, two blacks off the horn. None is floodlit: the
        /// mountain closes at dusk.
        /// </summary>
        static Piste[] KaPistes()
        {
            var gecit = PeakRun(KaPeak, "Geçit", Grade.Blue, 55f, 72f, 28f, 9f, 0.14f, 1150f);
            var karakis = PeakRun(KaPeak, "Karakış", Grade.Black, 122f, 126f, 16f, 6f, 0.7f, 1100f, 70f);
            var cig = PeakRun(KaPeak, "Çığ Yolu", Grade.Red, 162f, 168f, 21f, 8f, 0.32f, 1150f);
            var vadi = PeakRun(KaPeak, "Uzun Vadi", Grade.Red, 240f, 248f, 22f, 10f, 0.28f, 1170f);
            var duvar = PeakRun(KaPeak, "Kuzey Duvarı", Grade.Black, 326f, 330f, 16f, 5f, 0.72f, 1090f, 70f);
            var all = new[]
            {
                gecit, karakis, cig, vadi, duvar,
                PeakRoad(KaPeak, "Geçit Yolu", gecit, 660f, 25f, 1085f),
                PeakRoad(KaPeak, "Karakış Yolu", karakis, 700f, 95f, 1085f),
                PeakRoad(KaPeak, "Çığ Yolu Geçişi", cig, 660f, 195f, 1085f),
                PeakRoad(KaPeak, "Vadi Geçişi", vadi, 660f, 280f, 1085f),
                PeakRoad(KaPeak, "Duvar Yolu", duvar, 700f, 290f, 1085f)
            };
            foreach (var run in all) run.Lit = false;
            return all;
        }

        /// <summary>Akdoruk's runs; only the long way down to the saddle is floodlit.</summary>
        static Piste[] AkPistes()
        {
            var bogaz = AkRun("Boğaz", Grade.Blue, 66f, 86f, 28f, 4f, 0.12f, 1270f);
            var gok = AkRun("Gökyüzü", Grade.Blue, 24f, 18f, 24f, 8f, 0.14f, 1150f);
            var yuva = AkRun("Kartal Yuvası", Grade.Black, 318f, 316f, 16f, 6f, 0.65f, 1090f, 70f);
            var ayi = AkRun("Ayı Deresi", Grade.Red, 232f, 236f, 21f, 9f, 0.3f, 1150f);
            var buzul = AkRun("Buzul", Grade.Black, 198f, 196f, 17f, 7f, 0.6f, 940f, 70f);
            var kuzgun = AkRun("Kuzgun", Grade.Red, 136f, 134f, 20f, 8f, 0.28f, 1130f);
            var all = new[]
            {
                bogaz, gok, yuva, ayi, buzul, kuzgun,
                AkRoad("Gökyüzü Yolu", gok, 660f, 352f, 1085f),
                AkRoad("Yuva Yolu", yuva, 720f, 348f, 1085f),
                AkRoad("Dere Yolu", ayi, 660f, 256f, 1085f),
                AkRoad("Buzul Yolu", buzul, 600f, 170f, 1080f),
                AkRoad("Kuzgun Yolu", kuzgun, 660f, 166f, 1080f)
            };
            for (int i = 1; i < all.Length; i++) all[i].Lit = false;
            return all;
        }

        public ZirveMap()
        {
            Pistes = new[]
            {
                // The first four keep their old places: stations 2-5 and the park depend on them.
                Spoke("Güneş", Grade.Blue, 0f, 28f, 7f, 0.12f),
                Spoke("Kartal", Grade.Red, 90f, 22f, 9f, 0.25f),
                Spoke("Uçurum", Grade.Black, 180f, 17f, 11f, 0.6f),
                Spoke("Snow Park", Grade.Park, 270f, 30f, 2f, 0.05f),
                Spoke("Vadi", Grade.Blue, 135f, 24f, 8f, 0.14f),
                Spoke("Orman", Grade.Red, 225f, 20f, 8f, 0.3f),
                Spoke("Doruk", Grade.Black, 68f, 15f, 5f, 0.65f, 640f, 70f),
                Spoke("Rüzgar", Grade.Blue, 338f, 22f, 6f, 0.12f, 760f, 60f),
                Link("Güneş–Doruk Bağlantısı", (0f, 7f), 150f, (68f, 5f), 430f),
                Link("Kartal–Vadi Bağlantısı", (90f, 9f), 250f, (135f, 8f), 520f),
                Link("Vadi–Uçurum Bağlantısı", (135f, 8f), 330f, (180f, 11f), 610f),
                Link("Uçurum–Orman Bağlantısı", (180f, 11f), 190f, (225f, 8f), 450f),
                Link("Orman–Park Bağlantısı", (225f, 8f), 500f, (270f, 2f), 745f),
                Link("Güneş–Rüzgar Bağlantısı", (0f, 7f), 330f, (338f, 6f), 600f)
            };
            int akFirst = Pistes.Length;
            var ak = AkPistes();
            System.Array.Resize(ref Pistes, akFirst + ak.Length);
            ak.CopyTo(Pistes, akFirst);
            int kaFirst = Pistes.Length;
            var ka = KaPistes();
            System.Array.Resize(ref Pistes, kaFirst + ka.Length);
            ka.CopyTo(Pistes, kaFirst);
            Lifts = new[]
            {
                new LiftDef("Zirve Gondolu", LiftKind.Gondola, Polar(45f, 780f), Polar(45f, 25f)),
                new LiftDef("Park T-bar", LiftKind.TBar, Polar(312f, 440f), Polar(312f, 26f)),
                new LiftDef("Vadi Telesiyej", LiftKind.Chair, Polar(113f, 720f), Polar(113f, 27f)),
                new LiftDef("Orman Telesiyej", LiftKind.Chair, Polar(247f, 680f), Polar(247f, 27f)),
                new LiftDef("Güney Telesiyej", LiftKind.Chair, Polar(157f, 760f), Polar(157f, 300f)),
                new LiftDef("Kuzey T-bar", LiftKind.TBar, Polar(22f, 600f), Polar(22f, 250f)),
                new LiftDef("Batı Tabak Lifti", LiftKind.Platter, Polar(293f, 520f), Polar(293f, 255f)),
                new LiftDef("Acemi İpi", LiftKind.RopeTow, Polar(11f, 205f), Polar(11f, 105f)),
                new LiftDef("Akdoruk Gondolu", LiftKind.Gondola, AkPolar(95f, 1290f), AkPolar(95f, 32f)),
                new LiftDef("Boğaz Telesiyej", LiftKind.Chair, Polar(281f, 755f), Polar(281f, 27f)),
                new LiftDef("Buz Telesiyej", LiftKind.Chair, AkPolar(350f, 1085f), AkPolar(350f, 32f)),
                new LiftDef("Dere Telesiyej", LiftKind.Chair, AkPolar(261f, 1085f), AkPolar(261f, 32f)),
                new LiftDef("Kuzgun Telesiyej", LiftKind.Chair, AkPolar(168f, 1080f), AkPolar(168f, 32f)),
                new LiftDef("Karadoruk Gondolu", LiftKind.Gondola, KaPolar(90f, 1085f), KaPolar(90f, 32f)),
                new LiftDef("Kara Telesiyej", LiftKind.Chair, KaPolar(20f, 1085f), KaPolar(20f, 32f)),
                new LiftDef("Çığ Telesiyej", LiftKind.Chair, KaPolar(200f, 1085f), KaPolar(200f, 32f)),
                new LiftDef("Batı Telesiyej", LiftKind.Chair, KaPolar(285f, 1085f), KaPolar(285f, 32f)),
                new LiftDef("Taşköy Gondolu", LiftKind.Gondola, Gun(0f, 805f), Gun(8f, 205f)),
                new LiftDef("Dereboyu Telesiyej", LiftKind.Chair, Gun(-48f, 142f), Gun(-208f, -398f)),
                new LiftDef("Sarp Telesiyej", LiftKind.Chair, Gun(-236f, -432f), Gun(-352f, -806f)),
                new LiftDef("Çayır Telesiyej", LiftKind.Chair, Gun(54f, 110f), Gun(34f, -176f)),
                new LiftDef("Yayla Telesiyej", LiftKind.Chair, Gun(-12f, -196f), Gun(84f, -568f)),
                new LiftDef("Çamlık Telesiyej", LiftKind.Chair, Gun(112f, 142f), Gun(363f, -524f)),
                new LiftDef("Köprü Telesiyej", LiftKind.Chair, Gun(165f, 292f), Gun(492f, -160f)),
                new LiftDef("Kuytu Telesiyej", LiftKind.Chair, Gun(86f, 462f), Gun(452f, 318f)),
                new LiftDef("Eski T-bar", LiftKind.TBar, Gun(-135f, 165f), Gun(-285f, -112f)),
                new LiftDef("Çocuk Tabak Lifti", LiftKind.Platter, Gun(-196f, 334f), Gun(-252f, 232f)),
                new LiftDef("Kuytu Tabak Lifti", LiftKind.Platter, Gun(318f, 605f), Gun(196f, 552f)),
                new LiftDef("Yayla Acemi İpi", LiftKind.RopeTow, Gun(-62f, 232f), Gun(-132f, 196f)),
                // From one village's side of the world to the other's: up on to Zirve's flank, and back down by cabin.
                new LiftDef("Köyler Gondolu", LiftKind.Gondola, Gun(48f, 946f), Polar(146f, 250f))
            };
            Kickers = new[] { (0, 150f), (0, 330f), (1, 300f), (4, 420f), (7, 330f), (3, 95f), (3, 150f), (3, 515f), (3, 640f),
                              (akFirst, 520f), (akFirst + 3, 430f), (kaFirst, 560f), (kaFirst + 3, 480f) };
            ParkPiste = 3;
            Summits = new[] { ("Akdoruk", AkPolar(76f, 9f), 70f), ("Karadoruk", KaPolar(60f, 9f), 55f), ("Gündoğdu", Gun(60f, -552f), 0f) };
            Spawn = new Vector2(0f, 7f);
            Village = Polar(45f, 882f);
            VillageYaw = 225f;          // the street faces back up toward the lift
            Sites = new[] { new VillageSite("Zirve Köyü", Village, VillageRadius, VillageYaw, false), new VillageSite(OldTownName, Gun(0f, 870f), 72f, 180f, true) };
            Helipad = Village + new Vector2(94f, -33f);
            EastExtra = 1248f;
            WestExtra = -AkPeak.x;
            SouthExtra = -GunPeak.y;
            var outlet = new Vector2(1120f * Mathf.Sin(110f * Mathf.Deg2Rad), 1120f * Mathf.Cos(110f * Mathf.Deg2Rad));
            Heli = new HeliMountain(outlet, 110f, 30f, 860f, HeliMountain.ZirveKnots, 45f, 50f, 220f, ResortBase);
            HeliDrop = Heli.Drop;
            Courses = new[]
            {
                new CourseDef("Vadi Slalomu", CourseKind.Slalom, 4, 480f, 760f),
                new CourseDef("Boğaz Dev Slalomu", CourseKind.GiantSlalom, akFirst, 600f, 1180f),
                new CourseDef("Karadoruk Süper-G", CourseKind.SuperG, kaFirst + 2, 140f, 1320f)
            };
            // Exit points for the wingsuit: the edge of a horn, with a long open face below.
            AkdorukPark();
            int gun = Pistes.Length;
            AddParks(GunPistes());
            Kickers = Add(Kickers, (gun, 210f), (gun + 6, 300f), (gun + 4, 260f));
            Courses = Add(Courses, new CourseDef("Yayla Slalomu", CourseKind.Slalom, gun, 300f, 620f), new CourseDef("Kurt Boğazı Dev Slalomu", CourseKind.GiantSlalom, gun + 3, 220f, 900f));
            PlanParks();
            SetPlaces((OldTownName, Gun(0f, 848f), 180f, "Taş evli eski dağ köyü||The old mountain village of stone houses"),
                      ("Karadoruk Wingsuit Çıkışı", KaPolar(140f, 45f), 140f, "Wingsuit: I ile atla, Boşluk ile paraşütü aç||Wingsuit: jump with I, open the parachute with Space"),
                      ("Akdoruk Wingsuit Çıkışı", AkPolar(215f, 40f), 215f, "Wingsuit: I ile atla, Boşluk ile paraşütü aç||Wingsuit: jump with I, open the parachute with Space"));
        }

        /// <summary>The parks beside the first: a small one by the Park T-bar, a long one on Akdoruk and one on Karadoruk.</summary>
        void AkdorukPark()
        {
            var mini = new List<Vector2>();
            for (float r = 110f; r <= 430f; r += 25f) mini.Add(Polar(Mathf.Lerp(325f, 320f, Mathf.InverseLerp(110f, 430f, r)), r));
            var ak = AkRun("Akdoruk Park", Grade.Park, 289f, 290f, 27f, 2f, 0.05f, 1000f, 110f);
            var ka = PeakRun(KaPeak, "Karadoruk Park", Grade.Park, 303f, 302f, 25f, 2f, 0.05f, 930f, 130f);
            ak.Lit = ka.Lit = false;
            var akRoad = AkRoad("Akdoruk Park Yolu", ak, 900f, 267f, 1085f);
            AddParks(new Piste("Mini Park", Grade.Park, 14f, 0.05f, mini.ToArray()), ak, ka, akRoad);
        }

        static float ZirveBase(float x, float z)
        {
            float r = Mathf.Sqrt(x * x + z * z);
            float y = -Gradient * SlopeDistance(r, RunOutStart, RunOutEnd);
            // Natural alpine pitches & benches (steeper upper face, breathing mid terrace, steeper lower pitch)
            // plus broad glacial valleys and spurs, kept calm at the summit and village run-out.
            float env = TerrainNoise.Smooth01((r - 95f) / 140f) * (1f - TerrainNoise.Smooth01((r - 820f) / 220f));
            if (env > 0f)
            {
                float az = Mathf.Atan2(x, z);
                float pitch = Mathf.Sin((r - 120f) * (Mathf.PI * 2f / 420f)) * 5.2f;
                float ribs = (Mathf.Cos(az * 4f + 0.55f) * 0.65f + Mathf.Sin(az * 7f - 0.8f) * 0.35f) * 4.4f;
                y += (pitch + ribs) * env;
            }
            return y;
        }

        static float AkBase(float x, float z) => PeakBase(x, z, AkPeak, AkRise, AkHorn, 460f, AkGradient, 0.4f);
        static float KaBase(float x, float z) => PeakBase(x, z, KaPeak, KaRise, KaHorn, KaHornReach, KaGradient, 1.9f);

        static float PeakBase(float x, float z, Vector2 peak, float rise, float hornHeight, float hornReach, float gradient, float phase)
        {
            float dx = x - peak.x, dz = z - peak.y;
            float radius = Mathf.Sqrt(dx * dx + dz * dz);
            float horn = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(30f, hornReach, radius));
            // Far past its own foot it sinks away, so it never lifts the ground round the others.
            float sink = 0.1f * Mathf.Max(0f, radius - 1470f);
            float y = rise + hornHeight * horn - gradient * SlopeDistance(radius, AkRunOutStart, AkRunOutEnd) - sink;

            // Radiating alpine arêtes & glacial cirques on the upper pyramidal horn (clear of the summit plateau and lower roads).
            float hornEnv = TerrainNoise.Smooth01((radius - 58f) / 85f) * (1f - TerrainNoise.Smooth01((radius - 420f) / 180f));
            if (hornEnv > 0f)
            {
                float az = Mathf.Atan2(dx, dz);
                float warp = TerrainNoise.SNoise(x * 0.0028f + phase * 3.1f, z * 0.0028f + phase * 5.7f) * 0.35f;
                float aretes = Mathf.Pow(Mathf.Abs(Mathf.Cos((az + warp) * 2.5f + phase)), 1.6f) * 2f - 1f;
                y += aretes * 13.5f * hornEnv;
            }
            // Broad pitch terraces on the mid-lower flanks (gentle enough to keep every road dropping steadily).
            float flankEnv = TerrainNoise.Smooth01((radius - 130f) / 150f) * (1f - TerrainNoise.Smooth01((radius - 1080f) / 240f));
            if (flankEnv > 0f)
                y += Mathf.Sin((radius - 150f) * (Mathf.PI * 2f / 460f)) * 5.0f * flankEnv;
            return y;
        }

        /// <summary>The higher of two flanks, the crease between them rounded into a saddle.</summary>
        static float SaddleMax(float a, float b)
        {
            float h = Mathf.Max(0f, Saddle - Mathf.Abs(a - b)) / Saddle;
            return Mathf.Max(a, b) + h * h * Saddle * 0.25f;
        }

        static float ResortBase(float x, float z) => SaddleMax(SaddleMax(SaddleMax(ZirveBase(x, z), AkBase(x, z)), KaBase(x, z)), GunBase(x, z));

        protected override float ResortHeight(float x, float z) => ResortBase(x, z);

        /// <summary>Horizontal distance that counts as sloped: flat summit, easing out into the valley.</summary>
        static float SlopeDistance(float radius, float runOutStart, float runOutEnd)
        {
            if (radius <= SummitRadius) return 0f;
            const float blend = 40f;
            float d = radius - SummitRadius;
            float eased = d < blend ? d * d / (2f * blend) : d - blend * 0.5f;
            if (radius <= runOutStart) return eased;
            float run = runOutEnd - runOutStart;
            float t = Mathf.Min(radius - runOutStart, run);
            return runOutStart - SummitRadius - blend * 0.5f + t - t * t / (2f * run);
        }

        static float From(Vector2 peak, float x, float z) => new Vector2(x - peak.x, z - peak.y).magnitude;

        public override float EdgeDistance(float x, float z)
        {
            float resort = Mathf.Min(Mathf.Sqrt(x * x + z * z), Mathf.Min(From(AkPeak, x, z), Mathf.Min(From(KaPeak, x, z), From(GunPeak, x, z))));
            resort = Mathf.Min(resort, MiddleEdge(x, z));
            return Heli != null ? Mathf.Min(resort, Heli.EdgeDistance(x, z, Boundary)) : resort;
        }

        public override float RoughFade(float x, float z)
        {
            int peak = PeakAt(x, z);
            if (peak == 3) return Mathf.Lerp(1f, 0.2f, Mathf.InverseLerp(560f * Scale, 760f * Scale, z - GunPeak.y));
            float radius = From(SummitOf(x, z), x, z);
            return Mathf.InverseLerp(SummitRadius + 8f, 90f, radius)
                   * Mathf.Lerp(1f, 0.25f, peak > 0 ? Mathf.InverseLerp(1170f, 1330f, radius) : Mathf.InverseLerp(RunOutStart, RunOutEnd, radius));
        }

        public override float Altitude(float y) => 2400f + y;

        /// <summary>How far a spot lies from the valley way between the two villages, m.</summary>
        float ValleyWay(float x, float z)
        {
            Vector2 a = Sites[0].At, b = Sites[1].At, p = new(x, z), way = b - a;
            float t = Mathf.Clamp01(Vector2.Dot(p - a, way) / way.sqrMagnitude);
            return (p - a - way * t).magnitude;
        }

        public override bool Treeline(float x, float z)
        {
            // Organic alpine treeline: climbs higher in sheltered hollows and warm south aspects,
            // retreats lower on exposed rocky ribs and north-facing spurs.
            int peak = PeakAt(x, z);
            if (peak == 3) return GunTrees(x - GunPeak.x, z - GunPeak.y);
            var summit = SummitOf(x, z);
            float dx = x - summit.x, dz = z - summit.y;
            float radius = Mathf.Sqrt(dx * dx + dz * dz);
            float wander = TerrainNoise.Fbm(x * 0.0026f + 13.4f, z * 0.0026f + 47.2f, 3) * 85f;
            // Warm south-facing flanks (-z) hold trees slightly higher up the slope.
            float aspect = radius > 1f ? (dz / radius) * 32f : 0f;
            float start = peak switch { 1 => 305f, 2 => 345f, _ => 185f } + wander + aspect;
            if (radius > start && radius < PlayEdge + 60f) return true;
            // Groves in the open valleys between the mountains, below them all.
            if (radius >= PlayEdge + 60f && (MiddleEdge(x, z) < Boundary + 350f || ValleyWay(x, z) < 620f)) return true;
            if (Heli != null)
            {
                Heli.Polar(x, z, out float d, out float phi);
                float hWander = TerrainNoise.SNoise(x * 0.0032f + 22.1f, z * 0.0032f + 9.4f) * 65f;
                if (d > 80f && d < Heli.Crest * 0.44f + hWander && Mathf.Abs(phi) < Heli.Beta + 0.12f) return true;
                // Lower wooded apron around the full heli massif's outer base.
                float rMassif = (new Vector2(x, z) - Heli.PeakAt).magnitude;
                if (rMassif > 540f + hWander && rMassif < 1020f) return true;
            }
            return false;
        }
    }

    /// <summary>
    /// Gündoğdu, the fourth mountain, south-east of the others across a wooded valley: a long ridge with two summits, broad
    /// runs down its north side and an old stone village at its foot. Drawn in a space of its own (south is up), set down at GunPeak.
    /// </summary>
    public partial class ZirveMap
    {
        public static readonly Vector2 GunPeak = new(1250f, -3000f);       // the middle of the mountain, not its top
        public const string OldTownName = "Taşköy";
        const float GunHeightScale = 1.2f, GunLift = 257f;                  // its valley floor comes level with Zirve's

        static Vector2 Gun(float x, float z) => GunPeak + new Vector2(x, z) * Scale;

        static T[] Add<T>(T[] to, params T[] more) { var all = new List<T>(to); all.AddRange(more); return all.ToArray(); }

        // Height along the mountain's north-south line: z, y. South (negative z) is up.
        static readonly Vector2[] Profile =
        {
            new(-1060f, -35f), new(-880f, 0f), new(-650f, -100f), new(-400f, -215f), new(-150f, -300f),
            new(150f, -375f), new(480f, -445f), new(720f, -505f), new(800f, -516f), new(1060f, -518f)
        };

        static Piste Run(string name, Grade grade, float halfWidth, float rough, params Vector2[] points) =>
            new(name, grade, halfWidth, rough, points);

        static Piste[] GunPistes()
        {
            static Vector2 G(float x, float z) => Gun(x, z);
            return new[]
            {
                Run("Yayla 1", Grade.Blue, 24f, 0.1f, G(60,-560), G(20,-470), G(80,-360), G(30,-230), G(75,-100), G(25,40), G(8,140)),
                Run("Yayla 2", Grade.Red, 19f, 0.28f, G(60,-560), G(150,-450), G(115,-300), G(165,-160), G(88,-8), G(38,92), G(28,138)),
                Run("Sarp", Grade.Red, 19f, 0.28f, G(-324,-840), G(-312,-826), G(-250,-765), G(-305,-645), G(-215,-540), G(-195,-420)),
                Run("Kurt Boğazı", Grade.Black, 17f, 0.55f, G(-362,-842), G(-386,-826), G(-430,-740), G(-405,-600), G(-305,-470), G(-325,-300), G(-215,-150), G(-105,40), G(-22,140)),
                Run("Dereboyu", Grade.Red, 19f, 0.25f, G(-192,-400), G(-150,-290), G(-205,-160), G(-122,-30), G(-112,62), G(-98,150), G(-40,188)),
                Run("Şahin", Grade.Red, 17f, 0.3f, G(-330,-842), G(-312,-820), G(-230,-690), G(-112,-560), G(-122,-430), G(-62,-300), G(-112,-180), G(-62,-40), G(-12,130)),
                Run("Çamlık 1", Grade.Blue, 20f, 0.1f, G(342,-502), G(445,-430), G(382,-300), G(432,-170), G(302,-80), G(252,40), G(132,112), G(42,150)),
                Run("Çamlık 2", Grade.Blue, 20f, 0.12f, G(336,-505), G(240,-420), G(305,-270), G(212,-160), G(192,-20), G(100,90), G(26,148)),
                Run("Gözcü", Grade.Red, 17f, 0.35f, G(470,-150), G(525,-20), G(422,80), G(352,200), G(200,232), G(55,180)),
                Run("Eski Pist", Grade.Red, 15f, 0.3f, G(0,185), G(-85,290), G(-25,415), G(42,482)),
                Run("Kuytu 1", Grade.Red, 17f, 0.25f, G(432,332), G(330,388), G(232,428), G(140,478), G(52,498)),
                Run("Kuytu 2", Grade.Red, 16f, 0.32f, G(438,340), G(446,452), G(332,522), G(200,532), G(60,505)),
                Run("Köy Yolu", Grade.Road, 9f, 0.05f, G(0,185), G(105,262), G(-25,335), G(-150,432), G(-50,522), G(88,602), G(-58,692), G(-12,784)),
                Run("Sarp Bağlantısı", Grade.Road, 10f, 0.05f, G(55,-562), G(-45,-515), G(-135,-480), G(-193,-418)),
                Run("Çamlık Bağlantısı", Grade.Road, 9f, 0.05f, G(240,-420), G(150,-350), G(105,-290), G(32,-232)),
                Run("Ulu Orman", Grade.Red, 16f, 0.3f, G(-262,-122), G(-305,38), G(-185,155), G(-42,168)),
                Run("Eski Park", Grade.Park, 24f, 0.05f, G(-335,-262), G(-368,-185), G(-418,-105), G(-462,-35), G(-462,50), G(-400,135), G(-285,184), G(-152,188)),
                Run("Çamlık Park", Grade.Park, 20f, 0.05f, G(480,-425), G(570,-398), G(638,-330), G(652,-250), G(608,-185), G(528,-152)),
                Run("Yayla Park", Grade.Park, 24f, 0.05f, G(-215,352), G(-270,430), G(-285,530), G(-250,630), G(-180,718), G(-72,782))
            };
        }

        static float GunBase(float x, float z)
        {
            x -= GunPeak.x; z -= GunPeak.y;
            // Past its own edge it sinks away, so the long ridge does not run on behind the other mountains.
            float past = Mathf.Max(0f, Mathf.Sqrt(x * x + z * z) - 1200f), sink = 0.5f * past * past / (past + 160f);
            if (past > 2200f) return -900f;
            // The shape is drawn at the first size, then stretched with the map; height a
            // little less than distance, so slopes stay as skiable as before.
            float sx = x / Scale;
            float sz = z / Scale;
            int i = 0;
            while (i < Profile.Length - 2 && sz > Profile[i + 1].x) i++;
            Vector2 a = Profile[i], b = Profile[i + 1];
            // Smoothed corners between the straight parts of the profile.
            float y = Spline(i, Mathf.InverseLerp(a.x, b.x, sz));

            // The two summits stand above the line of the ridge (Sarp west, Çamlık east).
            y += 52f * Peak(sx, sz, -345f, -860f, 155f) + 34f * Peak(sx, sz, 380f, -560f, 175f);

            // A 3D valley-and-ridge character across the east-west axis: broad 
            // glacial basin down the centre framed by rising western Todorka and eastern
            // Shiligarnik-Strazhite ridges, fading cleanly before the meadow so lower cat-tracks
            // never climb out of a hollow.
            float valleyEnv = TerrainNoise.Smooth01((sz + 820f) / 170f) * (1f - TerrainNoise.Smooth01((sz + 40f) / 180f));
            if (valleyEnv > 0f)
            {
                float dTodorka = Mathf.Sqrt((sx + 352f) * (sx + 352f) + (sz + 806f) * (sz + 806f));
                float calm = TerrainNoise.Smooth01((dTodorka - 45f) / 70f);
                // Framing shoulders east and west (strictly >= 0 so fading downhill toward the meadow always descends).
                float westWall = 20f * TerrainNoise.Smooth01((-sx - 210f) / 340f);
                float eastShoulder = 16f * TerrainNoise.Smooth01((sx - 230f) / 340f);
                float pitch = Mathf.Sin((sz + 550f) * (Mathf.PI * 2f / 360f)) * 3.8f;
                y += (westWall + eastShoulder + pitch) * valleyEnv * calm;
            }
            return y * GunHeightScale + GunLift - sink;
        }

        static float Spline(int i, float t)
        {
            float y0 = Profile[Mathf.Max(0, i - 1)].y, y1 = Profile[i].y, y2 = Profile[i + 1].y,
                  y3 = Profile[Mathf.Min(Profile.Length - 1, i + 2)].y;
            float linear = Mathf.Lerp(y1, y2, t);
            float curved = 0.5f * (2f * y1 + (y2 - y0) * t + (2f * y0 - 5f * y1 + 4f * y2 - y3) * t * t
                                   + (3f * y1 - y0 - 3f * y2 + y3) * t * t * t);
            return Mathf.Lerp(linear, curved, 0.5f);
        }

        static float Peak(float x, float z, float px, float pz, float size)
        {
            float d = ((x - px) * (x - px) + (z - pz) * (z - pz)) / (size * size);
            return Mathf.Exp(-d);
        }

        static bool GunTrees(float x, float z)
        {
            // The tree line climbs the sheltered gully in the middle and keeps lower on the wind-swept ribs.
            float wander = TerrainNoise.Fbm(x * 0.0024f + 7.2f, z * 0.0024f + 31.8f, 3) * 115f;
            float valleyBoost = -65f * Mathf.Exp(-(x * x) / (360f * 360f));
            return z > -515f * Scale + wander + valleyBoost && z < 1320f;
        }
    }
}
