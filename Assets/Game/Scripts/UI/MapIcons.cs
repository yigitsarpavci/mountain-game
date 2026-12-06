using UnityEngine;

namespace Mountain
{
    /// <summary>
    /// Crisp procedural SDF icon textures for the resort piste map. Generated once and
    /// cached statically so OnGUI never allocates and icons look identical on macOS and WebGL.
    /// </summary>
    public static class MapIcons
    {
        const int Size = 48;
        const int ArrowSize = 64;

        static Texture2D circle, ring;
        static Texture2D gondola, chair, tBar, platter, ropeTow;
        static Texture2D summit, village, casino, cafe, heli, sport;
        static Texture2D playerArrow, compass;

        public static Texture2D Circle => Ensure(ref circle, "MapIcon_Circle", BuildCircle);
        public static Texture2D Ring => Ensure(ref ring, "MapIcon_Ring", BuildRing);
        public static Texture2D Gondola => Ensure(ref gondola, "MapIcon_Gondola", BuildGondola);
        public static Texture2D Chair => Ensure(ref chair, "MapIcon_Chair", BuildChair);
        public static Texture2D TBar => Ensure(ref tBar, "MapIcon_TBar", BuildTBar);
        public static Texture2D Platter => Ensure(ref platter, "MapIcon_Platter", BuildPlatter);
        public static Texture2D RopeTow => Ensure(ref ropeTow, "MapIcon_RopeTow", BuildRopeTow);
        public static Texture2D Summit => Ensure(ref summit, "MapIcon_Summit", BuildSummit);
        public static Texture2D Village => Ensure(ref village, "MapIcon_Village", BuildVillage);
        public static Texture2D Casino => Ensure(ref casino, "MapIcon_Casino", BuildCasino);
        public static Texture2D Cafe => Ensure(ref cafe, "MapIcon_Cafe", BuildCafe);
        public static Texture2D Heli => Ensure(ref heli, "MapIcon_Heli", BuildHeli);
        public static Texture2D Sport => Ensure(ref sport, "MapIcon_Sport", BuildSport);
        public static Texture2D PlayerArrow => Ensure(ref playerArrow, "MapIcon_PlayerArrow", BuildPlayerArrow);
        public static Texture2D Compass => Ensure(ref compass, "MapIcon_Compass", BuildCompass);

        public static Texture2D ForLift(LiftKind kind) => kind switch
        {
            LiftKind.Gondola => Gondola,
            LiftKind.Chair => Chair,
            LiftKind.TBar => TBar,
            LiftKind.Platter => Platter,
            _ => RopeTow
        };

        public static Texture2D ForLandmark(MapLandmarkKind kind) => kind switch
        {
            MapLandmarkKind.Summit => Summit,
            MapLandmarkKind.Village => Village,
            MapLandmarkKind.Casino => Casino,
            MapLandmarkKind.Cafe => Cafe,
            MapLandmarkKind.Sport => Sport,
            _ => Heli
        };

        static Texture2D Ensure(ref Texture2D slot, string name, System.Func<Texture2D> build)
        {
            if (slot) return slot;
            slot = build();
            slot.name = name;
            slot.hideFlags = HideFlags.HideAndDontSave;
            slot.wrapMode = TextureWrapMode.Clamp;
            slot.filterMode = FilterMode.Bilinear;
            return slot;
        }

        // ----- SDF primitives (coordinates in -1..+1, +y = up on screen) -----

        static float SdCircle(Vector2 p, Vector2 c, float r) => (p - c).magnitude - r;

        static float SdBox(Vector2 p, Vector2 c, Vector2 halfSize, float radius = 0f)
        {
            var d = new Vector2(Mathf.Abs(p.x - c.x) - halfSize.x + radius,
                                Mathf.Abs(p.y - c.y) - halfSize.y + radius);
            float outDist = new Vector2(Mathf.Max(d.x, 0f), Mathf.Max(d.y, 0f)).magnitude;
            float inDist = Mathf.Min(Mathf.Max(d.x, d.y), 0f);
            return outDist + inDist - radius;
        }

        static float SdSegment(Vector2 p, Vector2 a, Vector2 b, float thickness)
        {
            var pa = p - a;
            var ba = b - a;
            float len2 = ba.sqrMagnitude;
            float h = len2 > 1e-6f ? Mathf.Clamp01(Vector2.Dot(pa, ba) / len2) : 0f;
            return (pa - ba * h).magnitude - thickness;
        }

        static float SdTriangle(Vector2 p, Vector2 a, Vector2 b, Vector2 c)
        {
            Vector2 e0 = b - a, e1 = c - b, e2 = a - c;
            Vector2 v0 = p - a, v1 = p - b, v2 = p - c;
            Vector2 pq0 = v0 - e0 * Mathf.Clamp01(Vector2.Dot(v0, e0) / Mathf.Max(1e-6f, Vector2.Dot(e0, e0)));
            Vector2 pq1 = v1 - e1 * Mathf.Clamp01(Vector2.Dot(v1, e1) / Mathf.Max(1e-6f, Vector2.Dot(e1, e1)));
            Vector2 pq2 = v2 - e2 * Mathf.Clamp01(Vector2.Dot(v2, e2) / Mathf.Max(1e-6f, Vector2.Dot(e2, e2)));
            float s = Mathf.Sign(e0.x * e2.y - e0.y * e2.x);
            float d0 = Vector2.Dot(pq0, pq0);
            float d1 = Vector2.Dot(pq1, pq1);
            float d2 = Vector2.Dot(pq2, pq2);
            float minD = Mathf.Min(d0, Mathf.Min(d1, d2));
            float inside = Mathf.Min(
                s * (v0.x * e0.y - v0.y * e0.x),
                Mathf.Min(s * (v1.x * e1.y - v1.y * e1.x), s * (v2.x * e2.y - v2.y * e2.x)));
            return -Mathf.Sqrt(minD) * Mathf.Sign(inside);
        }

        static float Coverage(float sd, float aa) => Mathf.Clamp01(0.5f - sd / aa);

        static Texture2D RenderWhiteMask(int size, System.Func<Vector2, float> sdf)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            var pixels = new Color32[size * size];
            float aa = 2.6f / size;
            for (int y = 0; y < size; y++)
            {
                float v = (y + 0.5f) / size * 2f - 1f;
                int row = y * size;
                for (int x = 0; x < size; x++)
                {
                    float u = (x + 0.5f) / size * 2f - 1f;
                    byte a = (byte)Mathf.RoundToInt(Coverage(sdf(new Vector2(u, v)), aa) * 255f);
                    pixels[row + x] = new Color32(255, 255, 255, a);
                }
            }
            tex.SetPixels32(pixels);
            tex.Apply(false, false);
            return tex;
        }

        // ----- Individual icon builders -----

        static Texture2D BuildCircle() =>
            RenderWhiteMask(Size, p => SdCircle(p, Vector2.zero, 0.88f));

        static Texture2D BuildRing() =>
            RenderWhiteMask(Size, p => Mathf.Abs(SdCircle(p, Vector2.zero, 0.78f)) - 0.11f);

        static Texture2D BuildGondola() => RenderWhiteMask(Size, p =>
        {
            // Sloped cable + grip arm + rounded cabin with two cutout windows.
            float cable = SdSegment(p, new Vector2(-0.84f, 0.56f), new Vector2(0.84f, 0.84f), 0.065f);
            float arm = SdSegment(p, new Vector2(0f, 0.70f), new Vector2(0f, 0.28f), 0.065f);
            float body = SdBox(p, new Vector2(0f, -0.22f), new Vector2(0.58f, 0.50f), 0.18f);
            float winL = SdBox(p, new Vector2(-0.24f, -0.06f), new Vector2(0.18f, 0.21f), 0.05f);
            float winR = SdBox(p, new Vector2(0.24f, -0.06f), new Vector2(0.18f, 0.21f), 0.05f);
            float cabin = Mathf.Max(body, -Mathf.Min(winL, winR));
            return Mathf.Min(cabin, Mathf.Min(cable, arm));
        });

        static Texture2D BuildChair() => RenderWhiteMask(Size, p =>
        {
            // Cable + hanger + L-shaped chairlift seat + backrest + footrest.
            float cable = SdSegment(p, new Vector2(-0.84f, 0.58f), new Vector2(0.84f, 0.82f), 0.06f);
            float hanger = SdSegment(p, new Vector2(-0.08f, 0.70f), new Vector2(-0.34f, 0.12f), 0.065f);
            float back = SdSegment(p, new Vector2(-0.36f, 0.18f), new Vector2(-0.36f, -0.34f), 0.095f);
            float seat = SdSegment(p, new Vector2(-0.36f, -0.34f), new Vector2(0.42f, -0.34f), 0.095f);
            float leg = SdSegment(p, new Vector2(0.32f, -0.34f), new Vector2(0.46f, -0.68f), 0.065f);
            float foot = SdSegment(p, new Vector2(0.32f, -0.70f), new Vector2(0.60f, -0.70f), 0.055f);
            return Mathf.Min(Mathf.Min(cable, hanger), Mathf.Min(Mathf.Min(back, seat), Mathf.Min(leg, foot)));
        });

        static Texture2D BuildTBar() => RenderWhiteMask(Size, p =>
        {
            float cable = SdSegment(p, new Vector2(-0.84f, 0.62f), new Vector2(0.84f, 0.82f), 0.065f);
            float stem = SdSegment(p, new Vector2(0f, 0.72f), new Vector2(0f, -0.52f), 0.085f);
            float bar = SdSegment(p, new Vector2(-0.56f, -0.52f), new Vector2(0.56f, -0.52f), 0.11f);
            return Mathf.Min(cable, Mathf.Min(stem, bar));
        });

        static Texture2D BuildPlatter() => RenderWhiteMask(Size, p =>
        {
            float cable = SdSegment(p, new Vector2(-0.84f, 0.62f), new Vector2(0.84f, 0.82f), 0.065f);
            float pole = SdSegment(p, new Vector2(0f, 0.72f), new Vector2(0f, -0.46f), 0.08f);
            float disc = SdBox(p, new Vector2(0f, -0.56f), new Vector2(0.52f, 0.14f), 0.12f);
            return Mathf.Min(cable, Mathf.Min(pole, disc));
        });

        static Texture2D BuildRopeTow() => RenderWhiteMask(Size, p =>
        {
            float rope = SdSegment(p, new Vector2(-0.76f, -0.52f), new Vector2(0.76f, 0.56f), 0.075f);
            float g1 = SdCircle(p, new Vector2(-0.38f, -0.25f), 0.17f);
            float g2 = SdCircle(p, new Vector2(0.02f, 0.03f), 0.17f);
            float g3 = SdCircle(p, new Vector2(0.42f, 0.32f), 0.17f);
            return Mathf.Min(rope, Mathf.Min(g1, Mathf.Min(g2, g3)));
        });

        static Texture2D BuildSummit() => RenderWhiteMask(Size, p =>
        {
            // Twin alpine peaks with crisp snow-line notch.
            float main = SdTriangle(p, new Vector2(-0.78f, -0.66f), new Vector2(0.78f, -0.66f), new Vector2(-0.08f, 0.72f));
            float sub = SdTriangle(p, new Vector2(0.02f, -0.66f), new Vector2(0.88f, -0.66f), new Vector2(0.44f, 0.28f));
            float mtn = Mathf.Min(main, sub);
            // Cut a crisp chevron ribbon across upper slope to suggest snow ridge.
            float notch1 = SdSegment(p, new Vector2(-0.34f, 0.14f), new Vector2(-0.14f, 0.02f), 0.055f);
            float notch2 = SdSegment(p, new Vector2(-0.14f, 0.02f), new Vector2(0.08f, 0.20f), 0.055f);
            float notch3 = SdSegment(p, new Vector2(0.08f, 0.20f), new Vector2(0.24f, 0.04f), 0.055f);
            float ridge = Mathf.Min(notch1, Mathf.Min(notch2, notch3));
            return Mathf.Max(mtn, -ridge);
        });

        static Texture2D BuildSport() => RenderWhiteMask(Size, p =>
        {
            // A snowflake: three bars through the middle, each with a pair of short twigs.
            float d = float.MaxValue;
            for (int k = 0; k < 3; k++)
            {
                float a = k * Mathf.PI / 3f + Mathf.PI * 0.5f;
                var u = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
                d = Mathf.Min(d, SdSegment(p, -u * 0.8f, u * 0.8f, 0.09f));
                foreach (float end in new[] { 1f, -1f })
                {
                    var at = u * (0.5f * end);
                    var side = new Vector2(-u.y, u.x);
                    d = Mathf.Min(d, SdSegment(p, at, at + (u * end + side) * 0.24f, 0.07f));
                    d = Mathf.Min(d, SdSegment(p, at, at + (u * end - side) * 0.24f, 0.07f));
                }
            }
            return Mathf.Min(d, SdCircle(p, Vector2.zero, 0.16f));
        });

        static Texture2D BuildVillage() => RenderWhiteMask(Size, p =>
        {
            // Alpine chalet: pitched roof + chimney + walls + arched door + lit window cutouts.
            float roof = SdTriangle(p, new Vector2(-0.82f, 0.02f), new Vector2(0.82f, 0.02f), new Vector2(0f, 0.76f));
            float chimney = SdBox(p, new Vector2(0.42f, 0.48f), new Vector2(0.11f, 0.24f), 0.02f);
            float walls = SdBox(p, new Vector2(0f, -0.32f), new Vector2(0.58f, 0.38f), 0.04f);
            float door = SdBox(p, new Vector2(0f, -0.48f), new Vector2(0.14f, 0.22f), 0.03f);
            float winL = SdBox(p, new Vector2(-0.33f, -0.26f), new Vector2(0.11f, 0.11f), 0.02f);
            float winR = SdBox(p, new Vector2(0.33f, -0.26f), new Vector2(0.11f, 0.11f), 0.02f);
            float house = Mathf.Min(Mathf.Min(roof, chimney), walls);
            return Mathf.Max(house, -Mathf.Min(door, Mathf.Min(winL, winR)));
        });

        static Texture2D BuildCasino() => RenderWhiteMask(Size, p =>
        {
            // Crisp playing-card diamond emblem with inner facet cutout and accent dots.
            float outer = Mathf.Abs(p.x) * 1.15f + Mathf.Abs(p.y) * 0.92f - 0.74f;
            float ringCut = Mathf.Abs(Mathf.Abs(p.x) * 1.15f + Mathf.Abs(p.y) * 0.92f - 0.42f) - 0.06f;
            float diamond = Mathf.Max(outer, -ringCut);
            float dotL = SdCircle(p, new Vector2(-0.68f, 0f), 0.10f);
            float dotR = SdCircle(p, new Vector2(0.68f, 0f), 0.10f);
            return Mathf.Min(diamond, Mathf.Min(dotL, dotR));
        });

        static Texture2D BuildCafe() => RenderWhiteMask(Size, p =>
        {
            // Coffee / hot chocolate cup + handle + saucer + two steam curls.
            float cup = SdBox(p, new Vector2(-0.10f, -0.20f), new Vector2(0.44f, 0.36f), 0.14f);
            float handleOuter = SdCircle(p, new Vector2(0.40f, -0.16f), 0.26f);
            float handleInner = SdCircle(p, new Vector2(0.40f, -0.16f), 0.13f);
            float handle = Mathf.Max(handleOuter, -handleInner);
            float saucer = SdSegment(p, new Vector2(-0.64f, -0.68f), new Vector2(0.52f, -0.68f), 0.075f);
            float steam1 = SdSegment(p, new Vector2(-0.24f, 0.32f), new Vector2(-0.16f, 0.68f), 0.065f);
            float steam2 = SdSegment(p, new Vector2(0.08f, 0.34f), new Vector2(0.16f, 0.72f), 0.065f);
            return Mathf.Min(Mathf.Min(cup, handle), Mathf.Min(saucer, Mathf.Min(steam1, steam2)));
        });

        static Texture2D BuildHeli() => RenderWhiteMask(Size, p =>
        {
            float ring = Mathf.Abs(SdCircle(p, Vector2.zero, 0.80f)) - 0.095f;
            float left = SdSegment(p, new Vector2(-0.28f, -0.40f), new Vector2(-0.28f, 0.40f), 0.10f);
            float right = SdSegment(p, new Vector2(0.28f, -0.40f), new Vector2(0.28f, 0.40f), 0.10f);
            float mid = SdSegment(p, new Vector2(-0.28f, 0f), new Vector2(0.28f, 0f), 0.095f);
            return Mathf.Min(ring, Mathf.Min(mid, Mathf.Min(left, right)));
        });

        /// <summary>
        /// Pre-coloured navigation arrow pointing UP (+y in texture space = Heading 0 = North).
        /// Dark navy outer border, warm gold fill, sunlit left bevel.
        /// </summary>
        static Texture2D BuildPlayerArrow()
        {
            var tex = new Texture2D(ArrowSize, ArrowSize, TextureFormat.RGBA32, false);
            var pixels = new Color32[ArrowSize * ArrowSize];
            float aa = 2.6f / ArrowSize;

            var tip = new Vector2(0f, 0.84f);
            var wingL = new Vector2(-0.60f, -0.68f);
            var wingR = new Vector2(0.60f, -0.68f);
            var notch = new Vector2(0f, -0.34f);

            var borderCol = new Color(0.06f, 0.09f, 0.15f, 1f);
            var goldLeft = new Color(1.00f, 0.88f, 0.24f, 1f);
            var goldRight = new Color(0.95f, 0.68f, 0.08f, 1f);

            for (int y = 0; y < ArrowSize; y++)
            {
                float v = (y + 0.5f) / ArrowSize * 2f - 1f;
                int row = y * ArrowSize;
                for (int x = 0; x < ArrowSize; x++)
                {
                    float u = (x + 0.5f) / ArrowSize * 2f - 1f;
                    var p = new Vector2(u, v);
                    float leftTri = SdTriangle(p, tip, wingL, notch);
                    float rightTri = SdTriangle(p, tip, notch, wingR);
                    float sd = Mathf.Min(leftTri, rightTri);

                    float outerA = Coverage(sd - 0.12f, aa);
                    float fillA = Coverage(sd + 0.01f, aa);
                    var fill = u < 0f ? goldLeft : goldRight;
                    var rgb = Color.Lerp(borderCol, fill, fillA);
                    rgb.a = outerA;
                    pixels[row + x] = rgb;
                }
            }
            tex.SetPixels32(pixels);
            tex.Apply(false, false);
            return tex;
        }

        /// <summary>Pre-coloured alpine compass rose pointing North (+y = top).</summary>
        static Texture2D BuildCompass()
        {
            var tex = new Texture2D(ArrowSize, ArrowSize, TextureFormat.RGBA32, false);
            var pixels = new Color32[ArrowSize * ArrowSize];
            float aa = 2.6f / ArrowSize;

            var northCol = new Color(0.88f, 0.18f, 0.16f, 1f);
            var southCol = new Color(0.76f, 0.83f, 0.92f, 0.92f);
            var ringCol = new Color(0.86f, 0.91f, 0.98f, 0.72f);

            for (int y = 0; y < ArrowSize; y++)
            {
                float v = (y + 0.5f) / ArrowSize * 2f - 1f;
                int row = y * ArrowSize;
                for (int x = 0; x < ArrowSize; x++)
                {
                    float u = (x + 0.5f) / ArrowSize * 2f - 1f;
                    var p = new Vector2(u, v);
                    float outerRing = Mathf.Abs(SdCircle(p, Vector2.zero, 0.86f)) - 0.045f;
                    float tickW = SdSegment(p, new Vector2(-0.84f, 0f), new Vector2(-0.56f, 0f), 0.032f);
                    float tickE = SdSegment(p, new Vector2(0.56f, 0f), new Vector2(0.84f, 0f), 0.032f);
                    float north = SdTriangle(p, new Vector2(0f, 0.78f), new Vector2(-0.22f, 0f), new Vector2(0.22f, 0f));
                    float south = SdTriangle(p, new Vector2(0f, -0.78f), new Vector2(0.22f, 0f), new Vector2(-0.22f, 0f));
                    float hub = SdCircle(p, Vector2.zero, 0.11f);

                    var c = new Color(0f, 0f, 0f, 0f);
                    float rA = Coverage(Mathf.Min(outerRing, Mathf.Min(tickW, tickE)), aa);
                    if (rA > 0f) c = BlendOver(c, new Color(ringCol.r, ringCol.g, ringCol.b, ringCol.a * rA));
                    float sA = Coverage(south, aa);
                    if (sA > 0f) c = BlendOver(c, new Color(southCol.r, southCol.g, southCol.b, southCol.a * sA));
                    float nA = Coverage(north, aa);
                    if (nA > 0f) c = BlendOver(c, new Color(northCol.r, northCol.g, northCol.b, northCol.a * nA));
                    float hA = Coverage(hub, aa);
                    if (hA > 0f) c = BlendOver(c, new Color(0.98f, 0.98f, 1f, hA));
                    pixels[row + x] = c;
                }
            }
            tex.SetPixels32(pixels);
            tex.Apply(false, false);
            return tex;
        }

        static Color BlendOver(Color dst, Color src)
        {
            float outA = src.a + dst.a * (1f - src.a);
            if (outA <= 1e-5f) return default;
            return new Color(
                (src.r * src.a + dst.r * dst.a * (1f - src.a)) / outA,
                (src.g * src.a + dst.g * dst.a * (1f - src.a)) / outA,
                (src.b * src.a + dst.b * dst.a * (1f - src.a)) / outA,
                outA);
        }
    }
}
