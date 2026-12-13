using System.Collections.Generic;
using UnityEngine;

namespace Mountain
{
    public enum MapId { Zirve, Bansko }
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
        public readonly float HalfWidth;    // m
        public readonly float Roughness;    // 0 groomed .. 1 as rough as off-piste
        public readonly Vector2[] Points;   // evenly spaced, top first
        public readonly float Length;
        public bool Lit = true;             // floodlit for night skiing

        readonly float spacing;

        public Piste(string name, Grade grade, float halfWidth, float roughness, params Vector2[] controls)
        {
            Name = name;
            Grade = grade;
            HalfWidth = halfWidth;
            Roughness = roughness;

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
            spacing = total / (count - 1);
            Points = new Vector2[count];
            Points[0] = curve[0];
            float walked = 0f;
            int segment = 1;
            for (int i = 1; i < count; i++)
            {
                float want = i * spacing;
                while (segment < curve.Count - 1 && walked + Vector2.Distance(curve[segment - 1], curve[segment]) < want)
                {
                    walked += Vector2.Distance(curve[segment - 1], curve[segment]);
                    segment++;
                }
                float length = Vector2.Distance(curve[segment - 1], curve[segment]);
                Points[i] = Vector2.Lerp(curve[segment - 1], curve[segment], length > 0f ? (want - walked) / length : 0f);
            }
            Length = total;
        }

        public Vector2 PointAt(float distance)
        {
            float f = Mathf.Clamp(distance / spacing, 0f, Points.Length - 1.001f);
            int i = (int)f;
            return Vector2.Lerp(Points[i], Points[i + 1], f - i);
        }

        public Vector2 DirectionAt(float distance)
        {
            int i = Mathf.Clamp((int)(distance / spacing), 0, Points.Length - 2);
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
                along = (i + t) * spacing;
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
        public int ParkPiste = -1;          // the run with the halfpipe and rails, if any

        public Vector2 Spawn;
        public float SpawnHeading;
        public string SpawnName = "Zirve";
        public Vector2 Village;             // the base village, on a levelled pad
        public float VillageRadius = 67f;
        public float VillageYaw;            // which way the village street faces, deg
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
        protected void SetPlaces(params (string, Vector2, float, string)[] own)
        {
            var list = new List<(string, Vector2, float, string)>();
            var toVillage = Village - Helipad;
            var nearPad = Helipad + (toVillage.sqrMagnitude > 1f ? toVillage.normalized : Vector2.up) * 16f;
            list.Add((HelipadPlace, nearPad, Mathf.Atan2(-toVillage.x, -toVillage.y) * Mathf.Rad2Deg, "Helikopter kalkış noktası"));
            if (Heli != null)
            {
                var down = Heli.Outlet - HeliDrop;
                list.Add((HeliDropPlace, HeliDrop, Mathf.Atan2(down.x, down.y) * Mathf.Rad2Deg, "Pist dışı zirve, derin toz kar"));
            }
            foreach (var course in Courses)
            {
                var run = Pistes[course.Piste];
                float at = Mathf.Max(0f, course.From - 14f);
                var way = run.DirectionAt(at);
                list.Add((course.Name, run.PointAt(at), Mathf.Atan2(way.x, way.y) * Mathf.Rad2Deg,
                          $"{RaceGates.Title(course.Kind)} parkuru, {run.Name} pistinde: kapılardan geçin, sürenizi yenin"));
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
    public class ZirveMap : MapDefinition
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
        static readonly Vector2[] Peaks = { Vector2.zero, AkPeak, KaPeak }, WestPeaks = { AkPeak, KaPeak };

        public override Vector2[] Rounds => Peaks;

        public override Vector2 SummitOf(float x, float z) => PeakAt(x, z) switch { 1 => AkPeak, 2 => KaPeak, _ => Vector2.zero };

        public override bool InResort(Vector2 at) =>
            at.magnitude < Boundary || (at - AkPeak).magnitude < Boundary || (at - KaPeak).magnitude < Boundary
            || MiddleEdge(at.x, at.y) < Boundary;

        /// <summary>
        /// The valley held between the three peaks belongs to the resort too: as round fields
        /// alone, a hole was left in the middle that the net shut off. Measured like the rounds'
        /// distance (less than the boundary is inside): deep inside the triangle of the summits,
        /// rising to the boundary a short way past its sides.
        /// </summary>
        float MiddleEdge(float x, float z)
        {
            var p = new Vector2(x, z);
            float inside = float.MaxValue;
            bool outside = false;
            float beyond = 0f;
            for (int i = 0; i < 3; i++)
            {
                var a = Peaks[i];
                var b = Peaks[(i + 1) % 3];
                var c = Peaks[(i + 2) % 3];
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

        /// <summary>Whose flank makes the ground here: 0 Zirve, 1 Akdoruk, 2 Karadoruk.</summary>
        public static int PeakAt(float x, float z)
        {
            float zirve = ZirveBase(x, z), ak = AkBase(x, z), ka = KaBase(x, z);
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
            var middle = (Peaks[0] + Peaks[1] + Peaks[2]) / 3f;
            if (MiddleEdge(at.x, at.y) < Boundary + 200f)
            {
                var back = at;
                for (int i = 0; i < 40 && MiddleEdge(back.x, back.y) > Boundary - 1f; i++)
                    back = Vector2.MoveTowards(back, middle, 5f);
                if ((at - back).sqrMagnitude < (at - resort).sqrMagnitude) resort = back;
            }
            foreach (var peak in WestPeaks)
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
                new LiftDef("Batı Telesiyej", LiftKind.Chair, KaPolar(285f, 1085f), KaPolar(285f, 32f))
            };
            Kickers = new[] { (0, 150f), (0, 330f), (1, 300f), (4, 420f), (7, 330f), (3, 95f), (3, 150f), (3, 515f), (3, 640f),
                              (akFirst, 520f), (akFirst + 3, 430f), (kaFirst, 560f), (kaFirst + 3, 480f) };
            ParkPiste = 3;
            Summits = new[] { ("Akdoruk", AkPolar(76f, 9f), 70f), ("Karadoruk", KaPolar(60f, 9f), 55f) };
            Spawn = new Vector2(0f, 7f);
            Village = Polar(45f, 882f);
            VillageYaw = 225f;          // the street faces back up toward the lift
            Helipad = Village + new Vector2(94f, -33f);
            EastExtra = 960f;
            WestExtra = -AkPeak.x;
            SouthExtra = -KaPeak.y;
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
            SetPlaces(("Karadoruk Wingsuit Çıkışı", KaPolar(140f, 45f), 140f, "Wingsuit: I ile atla, Boşluk ile paraşütü aç"),
                      ("Akdoruk Wingsuit Çıkışı", AkPolar(215f, 40f), 215f, "Wingsuit: I ile atla, Boşluk ile paraşütü aç"));
        }

        static float ZirveBase(float x, float z) =>
            -Gradient * SlopeDistance(Mathf.Sqrt(x * x + z * z), RunOutStart, RunOutEnd);

        static float AkBase(float x, float z) => PeakBase(x, z, AkPeak, AkRise, AkHorn, 460f, AkGradient);
        static float KaBase(float x, float z) => PeakBase(x, z, KaPeak, KaRise, KaHorn, KaHornReach, KaGradient);

        static float PeakBase(float x, float z, Vector2 peak, float rise, float hornHeight, float hornReach, float gradient)
        {
            float dx = x - peak.x, dz = z - peak.y;
            float radius = Mathf.Sqrt(dx * dx + dz * dz);
            float horn = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(30f, hornReach, radius));
            // Far past its own foot it sinks away, so it never lifts the ground round the others.
            float sink = 0.1f * Mathf.Max(0f, radius - 1470f);
            return rise + hornHeight * horn - gradient * SlopeDistance(radius, AkRunOutStart, AkRunOutEnd) - sink;
        }

        /// <summary>The higher of two flanks, the crease between them rounded into a saddle.</summary>
        static float SaddleMax(float a, float b)
        {
            float h = Mathf.Max(0f, Saddle - Mathf.Abs(a - b)) / Saddle;
            return Mathf.Max(a, b) + h * h * Saddle * 0.25f;
        }

        static float ResortBase(float x, float z) => SaddleMax(SaddleMax(ZirveBase(x, z), AkBase(x, z)), KaBase(x, z));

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
            float resort = Mathf.Min(Mathf.Sqrt(x * x + z * z), Mathf.Min(From(AkPeak, x, z), From(KaPeak, x, z)));
            resort = Mathf.Min(resort, MiddleEdge(x, z));
            return Heli != null ? Mathf.Min(resort, Heli.EdgeDistance(x, z, Boundary)) : resort;
        }

        public override float RoughFade(float x, float z)
        {
            int peak = PeakAt(x, z);
            float radius = From(SummitOf(x, z), x, z);
            return Mathf.InverseLerp(SummitRadius + 8f, 90f, radius)
                   * Mathf.Lerp(1f, 0.25f, peak > 0 ? Mathf.InverseLerp(1170f, 1330f, radius) : Mathf.InverseLerp(RunOutStart, RunOutEnd, radius));
        }

        public override float Altitude(float y) => 2400f + y;

        public override bool Treeline(float x, float z)
        {
            // The western tops are bare rock and snow far further down than Zirve's.
            int peak = PeakAt(x, z);
            float radius = From(SummitOf(x, z), x, z);
            if (radius > peak switch { 1 => 300f, 2 => 340f, _ => 180f } && radius < PlayEdge + 60f) return true;
            if (Heli != null)
            {
                Heli.Polar(x, z, out float d, out float phi);
                if (d > 80f && d < Heli.Crest * 0.42f && Mathf.Abs(phi) < Heli.Beta) return true;
            }
            return false;
        }
    }

    /// <summary>
    /// Modelled on Bansko in Bulgaria: the town at the bottom, the long gondola up to
    /// Banderishka Polyana, chairlifts above it and runs under their real names. It keeps
    /// the layout's character at a size that fits a game; it is not a survey.
    /// </summary>
    public class BanskoMap : MapDefinition
    {
        public override MapId Id => MapId.Bansko;
        public override string Name => "Bansko";
        public override string SceneName => "Bansko";

        // Height along the mountain's north-south line: z, y. South (negative z) is up.
        static readonly Vector2[] Profile =
        {
            new(-1060f, -35f), new(-880f, 0f), new(-650f, -100f), new(-400f, -215f), new(-150f, -300f),
            new(150f, -375f), new(480f, -445f), new(720f, -505f), new(800f, -516f), new(1060f, -518f)
        };

        static Vector2 P(float x, float z) => new(x * Scale, z * Scale);

        public override Vector2 Inside(Vector2 at)
        {
            if (EdgeDistance(at.x, at.y) <= Boundary) return at;
            var resort = new Vector2(Mathf.Clamp(at.x, -Boundary, Boundary), Mathf.Clamp(at.y, -Boundary, Boundary));
            if (Heli == null) return resort;
            var heli = Heli.ClampInside(at);
            return (at - heli).sqrMagnitude < (at - resort).sqrMagnitude ? heli : resort;
        }
        static Piste Run(string name, Grade grade, float halfWidth, float rough, params Vector2[] points) =>
            new(name, grade, halfWidth, rough, points);

        public BanskoMap()
        {
            Pistes = new[]
            {
                Run("Plato 1", Grade.Blue, 24f, 0.1f, P(60,-560), P(20,-470), P(80,-360), P(30,-230), P(75,-100), P(25,40), P(8,140)),
                Run("Plato 2", Grade.Red, 19f, 0.28f, P(60,-560), P(150,-450), P(115,-300), P(165,-160), P(88,-8), P(38,92), P(28,138)),
                Run("Todorka", Grade.Red, 19f, 0.28f, P(-324,-840), P(-312,-826), P(-250,-765), P(-305,-645), P(-215,-540), P(-195,-420)),
                Run("Tomba", Grade.Black, 17f, 0.55f, P(-362,-842), P(-386,-826), P(-430,-740), P(-405,-600), P(-305,-470), P(-325,-300), P(-215,-150), P(-105,40), P(-22,140)),
                Run("Banderitsa", Grade.Red, 19f, 0.25f, P(-192,-400), P(-150,-290), P(-205,-160), P(-122,-30), P(-112,62), P(-98,150), P(-40,188)),
                Run("Balkaniada", Grade.Red, 17f, 0.3f, P(-330,-842), P(-312,-820), P(-230,-690), P(-112,-560), P(-122,-430), P(-62,-300), P(-112,-180), P(-62,-40), P(-12,130)),
                Run("Shiligarnik 1", Grade.Blue, 20f, 0.1f, P(342,-502), P(445,-430), P(382,-300), P(432,-170), P(302,-80), P(252,40), P(132,112), P(42,150)),
                Run("Shiligarnik 2", Grade.Blue, 20f, 0.12f, P(336,-505), P(240,-420), P(305,-270), P(212,-160), P(192,-20), P(100,90), P(26,148)),
                Run("Strazhite", Grade.Red, 17f, 0.35f, P(470,-150), P(525,-20), P(422,80), P(352,200), P(200,232), P(55,180)),
                Run("Stara Pista", Grade.Red, 15f, 0.3f, P(0,185), P(-85,290), P(-25,415), P(42,482)),
                Run("Chalin Valog 1", Grade.Red, 17f, 0.25f, P(432,332), P(330,388), P(232,428), P(140,478), P(52,498)),
                Run("Chalin Valog 2", Grade.Red, 16f, 0.32f, P(438,340), P(446,452), P(332,522), P(200,532), P(60,505)),
                Run("Kayak Yolu", Grade.Road, 9f, 0.05f, P(0,185), P(105,262), P(-25,335), P(-150,432), P(-50,522), P(88,602), P(-58,692), P(-12,784)),
                Run("Todorka Bağlantısı", Grade.Road, 10f, 0.05f, P(55,-562), P(-45,-515), P(-135,-480), P(-193,-418)),
                Run("Shiligarnik Bağlantısı", Grade.Road, 9f, 0.05f, P(240,-420), P(150,-350), P(105,-290), P(32,-232)),
                Run("Ulen", Grade.Red, 16f, 0.3f, P(-262,-122), P(-305,38), P(-185,155), P(-42,168))
            };
            Lifts = new[]
            {
                new LiftDef("Bansko Gondolu", LiftKind.Gondola, P(0,805), P(8,205)),
                new LiftDef("Banderitsa 1", LiftKind.Chair, P(-48,142), P(-208,-398)),
                new LiftDef("Todorka", LiftKind.Chair, P(-236,-432), P(-352,-806)),
                new LiftDef("Banderitsa 2", LiftKind.Chair, P(54,110), P(34,-176)),
                new LiftDef("Plato", LiftKind.Chair, P(-12,-196), P(84,-568)),
                new LiftDef("Shiligarnik", LiftKind.Chair, P(112,142), P(363,-524)),
                new LiftDef("Mosta", LiftKind.Chair, P(165,292), P(492,-160)),
                new LiftDef("Chalin Valog", LiftKind.Chair, P(86,462), P(452,318)),
                new LiftDef("Stara Kotva", LiftKind.TBar, P(-135,165), P(-285,-112)),
                new LiftDef("Detska Kotva", LiftKind.Platter, P(-196,334), P(-252,232)),
                new LiftDef("Chalin Pulley", LiftKind.Platter, P(318,605), P(196,552)),
                new LiftDef("Polyana Acemi İpi", LiftKind.RopeTow, P(-62,232), P(-132,196))
            };
            Kickers = new[] { (0, 210f), (6, 300f), (4, 260f) };
            Village = P(0, 870);
            VillageRadius = 72f;
            VillageYaw = 180f;          // the street faces up toward the gondola
            Spawn = P(0, 848);
            SpawnHeading = 180f;
            SpawnName = "Bansko Çarşı";
            Helipad = Village + new Vector2(99f, 12f);
            EastExtra = 960f;
            Heli = new HeliMountain(new Vector2(560f, 820f), 115f, 28f, 1400f, HeliMountain.BanskoKnots, 55f, 55f, 260f, ResortBase);
            HeliDrop = Heli.Drop;
            Courses = new[]
            {
                new CourseDef("Plato Slalomu", CourseKind.Slalom, 0, 300f, 620f),
                new CourseDef("Tomba Dev Slalomu", CourseKind.GiantSlalom, 3, 220f, 900f)
            };
            SetPlaces();
        }

        static float ResortBase(float x, float z)
        {
            // The shape is drawn at the first size, then stretched with the map; height a
            // little less than distance, so slopes stay as skiable as before.
            x /= Scale;
            z /= Scale;
            int i = 0;
            while (i < Profile.Length - 2 && z > Profile[i + 1].x) i++;
            Vector2 a = Profile[i], b = Profile[i + 1];
            // Smoothed corners between the straight parts of the profile.
            float y = Spline(i, Mathf.InverseLerp(a.x, b.x, z));

            // The two summits stand above the line of the ridge.
            y += 48f * Peak(x, z, -345f, -860f, 150f) + 30f * Peak(x, z, 380f, -560f, 170f);
            return y * HeightScale;
        }

        protected override float ResortHeight(float x, float z) => ResortBase(x, z);

        const float HeightScale = 1.2f;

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

        public override float EdgeDistance(float x, float z)
        {
            float resort = Mathf.Max(Mathf.Abs(x), Mathf.Abs(z));
            return Heli != null ? Mathf.Min(resort, Heli.EdgeDistance(x, z, Boundary)) : resort;
        }

        public override float RoughFade(float x, float z) => Mathf.Lerp(1f, 0.2f, Mathf.InverseLerp(560f * Scale, 760f * Scale, z));

        // The town is at 940 m and Todorka's shoulder at about 2540 m.
        public override float Altitude(float y) => 940f + (y / HeightScale + 518f) * 3.09f;

        public override bool Treeline(float x, float z)
        {
            if (z > -520f * Scale && z < 800f * Scale && Mathf.Abs(x) < PlayEdge + 60f) return true;
            if (Heli != null)
            {
                Heli.Polar(x, z, out float d, out float phi);
                if (d > 80f && d < Heli.Crest * 0.45f && Mathf.Abs(phi) < Heli.Beta) return true;
            }
            return false;
        }
    }
}
