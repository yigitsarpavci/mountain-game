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
        public float MinX => -HalfSize;
        public float MaxX => HalfSize + EastExtra;
        public float MinZ => -HalfSize;
        public float MaxZ => HalfSize;
        public float PlayEdge = 1190f;      // runs and woods stay inside this
        public float Boundary = 1225f;      // nobody can go further than this
        public HeliMountain Heli;           // unpisted backcountry peak east of the resort

        /// <summary>The nearest point that is still inside the boundary.</summary>
        public abstract Vector2 Inside(Vector2 at);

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

    /// <summary>The first mountain: one summit that can be skied down in every direction.</summary>
    public class ZirveMap : MapDefinition
    {
        public const float Gradient = 0.36f, SummitRadius = 22f, RunOutStart = 1000f, RunOutEnd = 1115f;

        public override MapId Id => MapId.Zirve;
        public override string Name => "Zirve Dağı";
        public override string SceneName => "Zirve";

        static Vector2 Polar(float angle, float radius) =>
            new(Mathf.Sin(angle * Mathf.Deg2Rad) * radius * Scale, Mathf.Cos(angle * Mathf.Deg2Rad) * radius * Scale);

        public override Vector2 Inside(Vector2 at)
        {
            if (EdgeDistance(at.x, at.y) <= Boundary) return at;
            var resort = at.magnitude <= Boundary ? at : at.normalized * Boundary;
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
            Lifts = new[]
            {
                new LiftDef("Zirve Gondolu", LiftKind.Gondola, Polar(45f, 780f), Polar(45f, 25f)),
                new LiftDef("Park T-bar", LiftKind.TBar, Polar(312f, 440f), Polar(312f, 26f)),
                new LiftDef("Vadi Telesiyej", LiftKind.Chair, Polar(113f, 720f), Polar(113f, 27f)),
                new LiftDef("Orman Telesiyej", LiftKind.Chair, Polar(247f, 680f), Polar(247f, 27f)),
                new LiftDef("Güney Telesiyej", LiftKind.Chair, Polar(157f, 760f), Polar(157f, 300f)),
                new LiftDef("Kuzey T-bar", LiftKind.TBar, Polar(22f, 600f), Polar(22f, 250f)),
                new LiftDef("Batı Tabak Lifti", LiftKind.Platter, Polar(293f, 520f), Polar(293f, 255f)),
                new LiftDef("Acemi İpi", LiftKind.RopeTow, Polar(11f, 205f), Polar(11f, 105f))
            };
            Kickers = new[] { (0, 150f), (0, 330f), (1, 300f), (4, 420f), (7, 330f), (3, 95f), (3, 150f), (3, 515f), (3, 640f) };
            ParkPiste = 3;
            Spawn = new Vector2(0f, 7f);
            Village = Polar(45f, 882f);
            VillageYaw = 225f;          // the street faces back up toward the lift
            Helipad = Village + new Vector2(94f, -33f);
            EastExtra = 960f;
            var outlet = new Vector2(1120f * Mathf.Sin(110f * Mathf.Deg2Rad), 1120f * Mathf.Cos(110f * Mathf.Deg2Rad));
            Heli = new HeliMountain(outlet, 110f, 30f, 860f, HeliMountain.ZirveKnots, 45f, 50f, 220f, ResortBase);
            HeliDrop = Heli.Drop;
        }

        static float ResortBase(float x, float z)
        {
            float radius = Mathf.Sqrt(x * x + z * z);
            return -Gradient * SlopeDistance(radius);
        }

        protected override float ResortHeight(float x, float z) => ResortBase(x, z);

        /// <summary>Horizontal distance that counts as sloped: flat summit, easing out into the valley.</summary>
        static float SlopeDistance(float radius)
        {
            if (radius <= SummitRadius) return 0f;
            const float blend = 40f;
            float d = radius - SummitRadius;
            float eased = d < blend ? d * d / (2f * blend) : d - blend * 0.5f;
            if (radius <= RunOutStart) return eased;
            float run = RunOutEnd - RunOutStart;
            float t = Mathf.Min(radius - RunOutStart, run);
            return RunOutStart - SummitRadius - blend * 0.5f + t - t * t / (2f * run);
        }

        public override float EdgeDistance(float x, float z)
        {
            float resort = Mathf.Sqrt(x * x + z * z);
            return Heli != null ? Mathf.Min(resort, Heli.EdgeDistance(x, z, Boundary)) : resort;
        }

        public override float RoughFade(float x, float z)
        {
            float radius = Mathf.Sqrt(x * x + z * z);
            return Mathf.InverseLerp(SummitRadius + 8f, 90f, radius)
                   * Mathf.Lerp(1f, 0.25f, Mathf.InverseLerp(RunOutStart, RunOutEnd, radius));
        }

        public override float Altitude(float y) => 2400f + y;

        public override bool Treeline(float x, float z)
        {
            float radius = Mathf.Sqrt(x * x + z * z);
            if (radius > 180f && radius < PlayEdge + 60f) return true;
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
