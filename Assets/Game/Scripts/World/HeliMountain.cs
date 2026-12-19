using System;
using UnityEngine;

namespace Mountain
{
    /// <summary>
    /// A full unpisted backcountry alpine massif east of the resort, reached by helicopter.
    /// Features a summit horn and serrated crest ridge, flanking sub-peaks, four distinct faces
    /// descending to a grounded valley base, sweeping alpine bowls, curved couloirs, spines,
    /// wind lips and apron rollers. Lines down the central funnel still run back to the resort;
    /// lines on the flanks end in hollow basins with a flat, flagged heli pickup pad (see
    /// <see cref="Pickups"/>), like real heli terrain where the helicopter collects you.
    /// </summary>
    public class HeliMountain
    {
        public readonly Vector2 Outlet, Axis, Side, PeakAt, Drop;
        public readonly float Beta, RidgeAt, Crest, Ridge, PeakH, PeakS, Reach;
        public readonly float BaseO, PadY;

        // Flanking alpine sub-peaks and rear buttresses that give the massif a true 360° silhouette.
        public readonly Vector2 NorthPeak, SouthPeak, EastButtress;
        readonly float summitHeight;

        readonly (float d, float slope)[] knots;
        readonly float[] cum;

        /// <summary>A flat pad at the bottom of a side basin where a heli line ends and the helicopter collects you.</summary>
        public readonly struct Pickup
        {
            public readonly string Name;
            public readonly Vector2 At;          // pad centre (world XZ)
            public readonly float FloorY;        // flat floor height of the pad
            public readonly float Depth;         // how far the basin is sunk below the slope (m)
            public Pickup(string name, Vector2 at, float floorY, float depth) { Name = name; At = at; FloorY = floorY; Depth = depth; }
        }

        /// <summary>Radius of the flat landing pad (m); the basin rim reaches <see cref="PickupBasinRadius"/>.</summary>
        public const float PickupPadRadius = 9f, PickupBasinFloor = 16f, PickupBasinRadius = 38f;

        /// <summary>Distance from a pickup pad centre within which the rider can call the helicopter.</summary>
        public const float PickupCallRadius = PickupPadRadius + 6f;

        /// <summary>
        /// Touchdown offset from a pickup pad centre (world XZ, m): stays inside the flat pad
        /// (<see cref="PickupPadRadius"/>) while keeping rotor tips clear of the centre flag mast and east sign.
        /// </summary>
        public static readonly Vector2 PickupLandingOffset = new(-5.8f, 0f);

        /// <summary>Heli pickup pads at the ends of the flank lines. Interaction hook: Air/HeliSki offers
        /// pickup call and flight back to the heli base or summit drop within <see cref="PickupCallRadius"/>.</summary>
        public Pickup[] Pickups = System.Array.Empty<Pickup>();

        /// <summary>Flat touchdown point (world XZ) for a pickup pad, clear of its flag mast and sign.</summary>
        public Vector2 PickupLandingSpot(int index) =>
            index >= 0 && index < Pickups.Length ? Pickups[index].At + PickupLandingOffset : Vector2.zero;

        // Flank basins: fraction of crest distance and compass offset (deg, + is to the right looking up the axis).
        static readonly (string name, float f, float phiDeg)[] PickupSpecs =
        {
            ("Kuzey Çanağı Heli Noktası", 0.25f, -22f),
            ("Güney Çanağı Heli Noktası", 0.27f, 22f)
        };

        /// <summary>The pickup pad nearest to a point, or -1 when none lies within <paramref name="radius"/>.</summary>
        public int NearestPickup(float x, float z, float radius)
        {
            int best = -1;
            float bestD = radius * radius;
            for (int i = 0; i < Pickups.Length; i++)
            {
                float dx = x - Pickups[i].At.x, dz = z - Pickups[i].At.y;
                float d2 = dx * dx + dz * dz;
                if (d2 <= bestD) { bestD = d2; best = i; }
            }
            return best;
        }

        // Curved alpine couloirs carved down the upper and middle skiable face.
        static readonly (float ang, float depth, float half, float f0, float f1, float curve)[] Couloirs =
        {
            (-21f, 12f, 15f, 0.48f, 0.93f,  0.65f),
            (-6f,   9f, 11f, 0.55f, 0.90f, -0.55f),
            (17f,  13f, 15f, 0.45f, 0.94f,  0.60f)
        };

        // Prominent snow spines & rocky ribs separating the couloirs and bowls.
        static readonly (float ang, float height, float half, float f0, float f1, float curve)[] Spines =
        {
            (-14f, 6.0f,  9.5f, 0.55f, 0.90f, -0.45f),
            (5f,   7.0f, 10.5f, 0.50f, 0.88f,  0.50f),
            (26f,  6.0f,  9.5f, 0.50f, 0.86f, -0.50f)
        };

        // Broad glacial bowls on the mid-upper west face (gentle concave hollows that collect powder).
        static readonly (float ang, float depth, float halfDeg, float f0, float f1)[] Bowls =
        {
            (-15f, 5.5f, 10f, 0.60f, 0.89f),
            (13f,  6.0f, 11f, 0.58f, 0.89f)
        };

        public static readonly (float f, float slope)[] ZirveKnots =
        {
            (0f, .07f), (.19f, .10f), (.30f, .18f), (.40f, .34f), (.49f, .45f), (.55f, .70f),
            (.63f, .85f), (.67f, .50f), (.72f, .42f), (.77f, .75f), (.86f, .90f), (.91f, .40f),
            (.955f, .12f), (1f, .08f), (1.045f, -.75f), (1.45f, -.75f), (1.75f, -.20f)
        };

        public HeliMountain(Vector2 outlet, float compassDeg, float betaDeg, float crest,
                            (float f, float slope)[] normalizedKnots, float ridge,
                            float peakH, float peakS, Func<float, float, float> resortBase)
        {
            Outlet = outlet;
            float a = compassDeg * Mathf.Deg2Rad;
            Axis = new Vector2(Mathf.Sin(a), Mathf.Cos(a));
            Side = new Vector2(Axis.y, -Axis.x);    // to the right looking up the axis
            Beta = betaDeg * Mathf.Deg2Rad;
            RidgeAt = Beta + 5f * Mathf.Deg2Rad;
            Crest = crest;

            knots = new (float d, float slope)[normalizedKnots.Length];
            cum = new float[normalizedKnots.Length];
            for (int i = 0; i < normalizedKnots.Length; i++)
                knots[i] = (normalizedKnots[i].f * crest, normalizedKnots[i].slope);
            cum[0] = 0f;
            for (int i = 1; i < knots.Length; i++)
            {
                var (d0, s0) = knots[i - 1];
                var (d1, s1) = knots[i];
                cum[i] = cum[i - 1] + (s0 + s1) * 0.5f * (d1 - d0);
            }

            Ridge = ridge;
            PeakH = peakH;
            PeakS = peakS;
            PeakAt = Outlet + Axis * (crest + 30f);
            Drop = Outlet + Axis * (crest - 40f);
            Reach = crest + 1150f;

            // Flanking alpine peaks set outside the skiable bowl's framing ridges to form a true
            // horseshoe cirque, serrated summit ridge, and 4-face alpine massif.
            float subPhi = RidgeAt + 6f * Mathf.Deg2Rad;
            float cosSub = Mathf.Cos(subPhi), sinSub = Mathf.Sin(subPhi);
            NorthPeak = Outlet + Axis * (crest * 1.04f * cosSub) - Side * (crest * 1.04f * sinSub);
            SouthPeak = Outlet + Axis * (crest * 1.07f * cosSub) + Side * (crest * 1.07f * sinSub);
            EastButtress = PeakAt + Axis * 260f - Side * (crest * 0.16f);

            BaseO = resortBase(Outlet.x, Outlet.y);
            summitHeight = Profile(crest) + PeakH;
            PadY = EvalWithoutPad(Drop.x, Drop.y, resortBase(Drop.x, Drop.y), out _);

            // Flank basins: sunk deeper than the local slope drops across their radius so the fall line
            // genuinely ends on a flat floor (a dead end) instead of running on to the village.
            var pads = new Pickup[PickupSpecs.Length];
            for (int i = 0; i < pads.Length; i++)
            {
                var spec = PickupSpecs[i];
                float dd = spec.f * crest;
                float ph = spec.phiDeg * Mathf.Deg2Rad;
                var at = Outlet + Axis * (dd * Mathf.Cos(ph)) + Side * (dd * Mathf.Sin(ph));
                float depth = Slope(dd) * PickupBasinRadius * 1.6f + 4f;
                float natural = EvalWithoutPad(at.x, at.y, resortBase(at.x, at.y), out _);
                pads[i] = new Pickup(spec.name, at, natural - depth, depth);
            }
            Pickups = pads;
        }

        static float Smooth01(float t)
        {
            t = Mathf.Clamp01(t);
            return t * t * (3f - 2f * t);
        }

        static float SmoothMax(float a, float b, float k)
        {
            float h = Mathf.Max(0f, k - Mathf.Abs(a - b)) / k;
            return Mathf.Max(a, b) + h * h * k * 0.25f;
        }

        float Slope(float d)
        {
            if (d <= knots[0].d) return knots[0].slope;
            for (int i = 1; i < knots.Length; i++)
            {
                if (d <= knots[i].d)
                {
                    float t = (d - knots[i - 1].d) / (knots[i].d - knots[i - 1].d);
                    return knots[i - 1].slope + (knots[i].slope - knots[i - 1].slope) * t;
                }
            }
            return knots[knots.Length - 1].slope;
        }

        float Profile(float d)
        {
            if (d <= knots[0].d) return knots[0].slope * d;
            for (int i = 1; i < knots.Length; i++)
            {
                if (d <= knots[i].d)
                {
                    var (d0, s0) = knots[i - 1];
                    var (d1, s1) = knots[i];
                    float t = d - d0;
                    float sl = s0 + (s1 - s0) * t / (d1 - d0);
                    return cum[i - 1] + (s0 + sl) * 0.5f * t;
                }
            }
            var last = knots[knots.Length - 1];
            return cum[cum.Length - 1] + last.slope * (d - last.d);
        }

        public void Polar(float x, float z, out float d, out float phi)
        {
            float px = x - Outlet.x, pz = z - Outlet.y;
            float u = px * Axis.x + pz * Axis.y;
            float v = px * Side.x + pz * Side.y;
            d = Mathf.Sqrt(u * u + v * v);
            phi = Mathf.Atan2(v, u);
        }

        /// <summary>0..1 presence of the broader 360-degree massif footprint around PeakAt and its sub-peaks.</summary>
        public float MassifWeight(float x, float z)
        {
            var p = new Vector2(x, z);
            float wMain = 1f - Smooth01(((p - PeakAt).magnitude - 580f) / 360f);
            float wNorth = 1f - Smooth01(((p - NorthPeak).magnitude - 360f) / 260f);
            float wSouth = 1f - Smooth01(((p - SouthPeak).magnitude - 340f) / 250f);
            float wEast = 1f - Smooth01(((p - EastButtress).magnitude - 520f) / 360f);
            return Mathf.Max(Mathf.Max(wMain, wEast), Mathf.Max(wNorth, wSouth));
        }

        float Window(float x, float z, float d, float phi)
        {
            // Organic ridge meander so the skiable bowl's flanks follow natural spurs.
            float warp = (Mathf.PerlinNoise(x * 0.0024f + 19.3f, z * 0.0024f + 7.1f) - 0.5f) * 0.22f
                       + (Mathf.PerlinNoise(x * 0.0065f + 53.7f, z * 0.0065f + 41.2f) - 0.5f) * 0.09f;
            float edge = RidgeAt + warp * Smooth01((d - 120f) / 260f);
            float over = (Mathf.Abs(phi) - edge) * d;
            if (over <= 0f) return 1f;
            float width = 95f + 0.58f * d;
            return 1f - Smooth01(over / width);
        }

        /// <summary>
        /// Height above BaseO contributed by the full 360-degree alpine massif: main horn, curved
        /// summit ridge connecting north/south sub-peaks, east rear buttress, radiating arêtes,
        /// glacial cirque gullies and geological rock-band ledges descending smoothly to the valley.
        /// </summary>
        float MassifHeight(float x, float z, out float footWeight)
        {
            footWeight = MassifWeight(x, z);
            if (footWeight <= 0f) return 0f;

            var p = new Vector2(x, z);
            float dx = x - PeakAt.x, dz = z - PeakAt.y;
            float dMain = Mathf.Sqrt(dx * dx + dz * dz);
            float dNorth = (p - NorthPeak).magnitude;
            float dSouth = (p - SouthPeak).magnitude;
            float dEast = (p - EastButtress).magnitude;

            // Main horn + flanking sub-peaks with concave glacial valley aprons grounded cleanly
            // within each peak's footprint (staying clear of resort runs and lifts).
            float ConeProfile(float dist, float peakElev, float hornBoost, float hornSpan, float slopeRate, float footRadius)
            {
                if (dist >= footRadius) return 0f;
                float horn = hornBoost * (1f - Smooth01((dist - 20f) / hornSpan));
                float raw = Mathf.Max(0f, peakElev + horn - dist * slopeRate);
                float fade = 1f - Smooth01((dist - footRadius * 0.62f) / (footRadius * 0.38f));
                return raw * fade;
            }

            float hMain = ConeProfile(dMain, summitHeight * 0.90f, PeakH * 1.15f, 300f, 0.50f, 940f);
            float hNorth = ConeProfile(dNorth, summitHeight * 0.78f, PeakH * 0.85f, 240f, 0.56f, 620f);
            float hSouth = ConeProfile(dSouth, summitHeight * 0.75f, PeakH * 0.80f, 230f, 0.58f, 590f);
            float hEast = ConeProfile(dEast, summitHeight * 0.72f, PeakH * 0.70f, 260f, 0.52f, 880f);

            // Sharp arête ridge lines connecting PeakAt to NorthPeak, SouthPeak and EastButtress.
            float RidgeLine(Vector2 a, Vector2 b, float crestH, float halfWidth)
            {
                var ab = b - a;
                float len2 = ab.sqrMagnitude;
                float t = len2 > 1f ? Mathf.Clamp01(Vector2.Dot(p - a, ab) / len2) : 0f;
                var proj = a + ab * t;
                float perp = (p - proj).magnitude;
                if (perp > halfWidth * 2.6f) return 0f;
                float saddleDip = 1f - 0.14f * Mathf.Sin(t * Mathf.PI);
                float falloff = Mathf.Exp(-(perp * perp) / (halfWidth * halfWidth));
                return crestH * saddleDip * falloff;
            }

            float ridgeN = RidgeLine(PeakAt, NorthPeak, summitHeight * 0.88f, 170f);
            float ridgeS = RidgeLine(PeakAt, SouthPeak, summitHeight * 0.86f, 165f);
            float ridgeE = RidgeLine(PeakAt, EastButtress, summitHeight * 0.84f, 175f);

            float h = SmoothMax(hMain, hNorth, 40f);
            h = SmoothMax(h, hSouth, 40f);
            h = SmoothMax(h, hEast, 36f);
            h = SmoothMax(h, ridgeN, 28f);
            h = SmoothMax(h, ridgeS, 28f);
            h = SmoothMax(h, ridgeE, 26f);

            // Radiating alpine spurs and cirque couloirs carved on the north, south and east faces.
            float az = Mathf.Atan2(dz, dx);
            float radialWarp = TerrainNoise.SNoise(x * 0.0022f + 14.3f, z * 0.0022f + 37.9f) * 0.42f;
            float spurs = Mathf.Sin((az + radialWarp) * 7f + 0.5f) * 0.55f
                        + Mathf.Sin((az - radialWarp * 0.7f) * 13f + 2.1f) * 0.30f;
            float flankEnv = Smooth01((dMain - 55f) / 130f) * footWeight;

            // Domain-warped ridged multifractal + subtle rock-strata stepping on the outer faces.
            float ridged = TerrainNoise.WarpedRidged(x, z, 0.0024f, 4, 0.55f, 0.45f, 7.3f);
            float gullies = TerrainNoise.WarpedRidged(x, z, 0.0055f, 3, 0.45f, 0.5f, 19.1f);
            float strata = TerrainNoise.StrataBand(h, x, z, 28f);

            float alpineDetail = (ridged - 0.38f) * 52f + spurs * 22f - gullies * 16f + strata * 4.2f;
            h += alpineDetail * flankEnv * Smooth01(h / 90f);

            return Mathf.Max(0f, h * footWeight);
        }

        void Raise(float x, float z, out float h, out float w, out float wild, out float d, out float phi)
        {
            Polar(x, z, out d, out phi);

            // 1. Evaluate the full 360-degree massif (gives north/south/east faces, summit ridge, base).
            float massifH = MassifHeight(x, z, out float massifW);

            // 2. Evaluate the skiable west bowl & couloirs facing Outlet.
            float bowlW = (d <= Reach && Mathf.Abs(phi) <= 2.2f) ? Window(x, z, d, phi) : 0f;
            float bowlH = 0f;
            if (bowlW > 0f)
            {
                float outerCrest = Smooth01((d / Crest - 0.97f) / 0.16f);
                float outerSide = Smooth01((Mathf.Abs(phi) - Beta * 0.92f) / (Beta * 0.30f));
                float outer = Mathf.Max(outerCrest, outerSide);
                float nLarge = Mathf.PerlinNoise(x * 0.0028f + 11.7f, z * 0.0028f + 29.4f) - 0.5f;
                float nMed = Mathf.PerlinNoise(x * 0.0085f + 67.2f, z * 0.0085f + 13.8f) - 0.5f;
                float crestWarp = 1f + outer * (0.16f * Mathf.Sin(phi * 2.9f + 0.7f) + 0.14f * nLarge);
                float effD = d / crestWarp;
                float f = effD / Crest;
                float tilt = 1f + 0.08f * Mathf.Sin(phi * 3.1f + 0.6f) + 0.05f * outer * nLarge;
                bowlH = Profile(effD) * tilt;

                // Side ridges climbing organically to the north & south sub-peaks so the bowl
                // funnels every skier inward toward the outlet.
                float cs = f < 1f ? Ridge * Smooth01(f) : Ridge * Mathf.Max(0f, 1f - (f - 1f) * 2.0f);
                float spur = Smooth01((Mathf.Abs(phi) - 11f * Mathf.Deg2Rad) / (RidgeAt - 11f * Mathf.Deg2Rad));
                bowlH += cs * spur * (1f + 0.20f * outer * nLarge);

                // Main summit horn just behind the heli drop.
                float dxp = x - PeakAt.x, dzp = z - PeakAt.y;
                bowlH += PeakH * Mathf.Exp(-(dxp * dxp + dzp * dzp) / (PeakS * PeakS));

                // Broad upper alpine bowls (gentle concave pockets holding deep powder).
                for (int i = 0; i < Bowls.Length; i++)
                {
                    var b = Bowls[i];
                    float angDiff = (phi - b.ang * Mathf.Deg2Rad) / (b.halfDeg * Mathf.Deg2Rad);
                    float env = Smooth01((f - b.f0) / 0.14f) * Smooth01((b.f1 - f) / 0.08f);
                    bowlH -= b.depth * env * Mathf.Exp(-angDiff * angDiff);
                }

                // Curved couloirs and prominent spines down the main face.
                float steep = Mathf.Clamp01(Slope(effD));
                for (int i = 0; i < Couloirs.Length; i++)
                {
                    var c = Couloirs[i];
                    float bend = Mathf.Sin(f * Mathf.PI * 2.2f + i * 1.4f) * c.curve * 9f;
                    float m = d * (phi - c.ang * Mathf.Deg2Rad) + bend + nMed * 7f;
                    float env = Smooth01((f - c.f0) / 0.12f) * Smooth01((c.f1 - f) / 0.06f);
                    bowlH -= c.depth * env * Mathf.Exp(-(m * m) / (c.half * c.half));
                }
                for (int i = 0; i < Spines.Length; i++)
                {
                    var sp = Spines[i];
                    float bend = Mathf.Sin(f * Mathf.PI * 2.0f + i * 1.1f) * sp.curve * 7f;
                    float m = d * (phi - sp.ang * Mathf.Deg2Rad) + bend - nMed * 6f;
                    float env = Smooth01((f - sp.f0) / 0.10f) * Smooth01((sp.f1 - f) / 0.10f);
                    bowlH += sp.height * env * Mathf.Exp(-(m * m) / (sp.half * sp.half));
                }

                // Natural alpine rollers, wind lips along the upper ridge & snow pillows.
                float apron = Smooth01((f - 0.22f) / 0.09f) * Smooth01((0.54f - f) / 0.09f);
                bowlH += apron * 1.15f * Mathf.Sin(d * 2f * Mathf.PI / 46f) * (0.7f + 0.3f * Mathf.Sin(phi * 9f));

                // Subtle wind lips just below the upper crest & along spine flanks (never trapping).
                float lipZone = Smooth01((f - 0.72f) / 0.10f) * Smooth01((0.96f - f) / 0.05f);
                float lipWave = Mathf.Sin(phi * 16f + nLarge * 5f) * 0.5f + 0.5f;
                bowlH += lipZone * lipWave * 1.35f * steep;

                bowlH += (nLarge * (2.4f + 11f * outer) + nMed * (1.3f + 5f * outer)) * Smooth01((f - 0.12f) / 0.25f) * (0.35f + 0.65f * steep);

                float tex = Mathf.Sin(x * 0.071f + z * 0.043f) * 0.8f
                          + Mathf.Sin(x * -0.037f + z * 0.089f + 1.3f) * 0.95f
                          + Mathf.Sin(x * 0.19f + z * -0.13f + 2.1f) * 0.32f;
                bowlH += tex * steep * 1.05f * Mathf.Clamp01(f / 0.15f);

                if (bowlH < 0f) bowlH = 0f;
            }

            // Inside the playable west bowl (d <= Crest, |phi| <= Beta), keep the trap-free bowl
            // surface 100% dominant; past the framing ridges and summit crest, merge seamlessly into
            // the full 360-degree massif so it stands as a complete mountain from every angle.
            float inBowl = bowlW * (1f - Smooth01((d - (Crest - 2f)) / 70f))
                                 * (1f - Smooth01((Mathf.Abs(phi) - Beta) / (6f * Mathf.Deg2Rad)));

            if (inBowl >= 0.999f)
            {
                h = bowlH;
                w = bowlW;
            }
            else if (bowlW <= 0f)
            {
                h = massifH;
                w = massifW;
            }
            else
            {
                float weightedBowl = bowlH * bowlW, weightedMassif = massifH * massifW;
                w = Mathf.Max(bowlW, massifW);
                // SmoothMax lifts two equal heights by up to k / 4 (6 m here) even when both are zero; dividing
                // that by a tiny weight made a ~60 km mound that the weight turned back into a 6 m wall
                // exactly where the bowl's blend switches on. The lift therefore only counts once the
                // weight is real (it grows with the square of the weight, so the quotient still goes to 0).
                float lift = SmoothMax(weightedBowl, weightedMassif, 24f) - Mathf.Max(weightedBowl, weightedMassif);
                float combinedOuter = Mathf.Max(weightedBowl, weightedMassif) + lift * Smooth01(w / 0.25f);
                float outerH = w > 1e-4f ? combinedOuter / w : 0f;
                h = Mathf.Lerp(outerH, bowlH, inBowl);
            }

            // Wild powder mask covers both the skiable west bowl and the upper massif faces.
            float bowlWild = bowlW * Smooth01((d - 60f) / 60f) * (1f - Smooth01((d - (Reach - 220f)) / 220f));
            float massifWild = massifW * Smooth01(h / 45f);
            wild = Mathf.Clamp01(Mathf.Max(bowlWild, massifWild));
            if (h < 0f) h = 0f;
        }

        float EvalWithoutPad(float x, float z, float baseY, out float wild)
        {
            float y = baseY;
            Raise(x, z, out float f, out float w, out wild, out float d, out float phi);
            if (w > 0f)
            {
                float diff = BaseO + f - y;
                float over = Mathf.Max((Mathf.Abs(phi) - Beta) * d, d - Crest);
                float o = Smooth01(over / 30f);
                if (diff < 0f) diff *= 1f - o;
                y += w * diff;
            }
            return y;
        }

        /// <summary>Total base height combining resortBase and the heli-ski massif + landing pad.</summary>
        /// <param name="wild">The same value as <see cref="Wild"/>, got for free along the way.</param>
        public float Total(float x, float z, float baseY, out float wild)
        {
            float y = EvalWithoutPad(x, z, baseY, out wild);
            float dist = Mathf.Sqrt((x - Drop.x) * (x - Drop.x) + (z - Drop.y) * (z - Drop.y));
            float pad = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(9f, 20f, dist));
            if (pad > 0f)
            {
                Polar(x, z, out float d, out _);
                float plane = PadY - 0.05f * (Crest - 40f - d);
                y += (plane - y) * pad;
            }
            for (int i = 0; i < Pickups.Length; i++)
            {
                var pk = Pickups[i];
                float dx = x - pk.At.x, dz = z - pk.At.y;
                float r2 = dx * dx + dz * dz;
                if (r2 >= PickupBasinRadius * PickupBasinRadius) continue;
                float r = Mathf.Sqrt(r2);
                float basin = 1f - Smooth01((r - PickupBasinFloor) / (PickupBasinRadius - PickupBasinFloor));
                y -= pk.Depth * basin;
                float flat = 1f - Smooth01((r - PickupPadRadius) / (PickupPadRadius * 0.6f));
                if (flat > 0f) y += (pk.FloorY - y) * flat;
            }
            return y;
        }

        /// <summary>How fully a spot is on a pickup pad, 0..1: the pad is a hard, swept floor, so no powder lies on it.</summary>
        public float PadShare(float x, float z)
        {
            float share = 0f;
            foreach (var pk in Pickups)
            {
                float r = (new Vector2(x, z) - pk.At).magnitude;
                share = Mathf.Max(share, 1f - Smooth01((r - PickupPadRadius) / (PickupPadRadius * 0.3f)));
            }
            return share;
        }

        /// <summary>0 inside the resort, 1 on the wild powder face and upper massif of the heli mountain.</summary>
        public float Wild(float x, float z)
        {
            Polar(x, z, out float d, out float phi);
            float bowlW = (d <= Reach && Mathf.Abs(phi) <= 2.2f) ? Window(x, z, d, phi) : 0f;
            float bowlWild = bowlW * Smooth01((d - 60f) / 60f) * (1f - Smooth01((d - (Reach - 220f)) / 220f));
            float massifW = MassifWeight(x, z);
            if (massifW <= 0f) return bowlWild;
            float massifH = MassifHeight(x, z, out _);
            return Mathf.Clamp01(Mathf.Max(bowlWild, massifW * Smooth01(massifH / 45f)));
        }

        /// <summary>
        /// Signed distance to the heli mountain's playable boundary (negative inside, positive outside).
        /// Playable corridor spans from the outlet up to just behind the summit drop, between the side ridges.
        /// </summary>
        public float SignedBoundaryDistance(float x, float z)
        {
            Polar(x, z, out float d, out float phi);
            float maxD = Crest + 40f;
            float maxPhi = Beta + 4f * Mathf.Deg2Rad;
            float radialOut = d - maxD;
            float sideOut = (Mathf.Abs(phi) - maxPhi) * Mathf.Max(d, 120f);
            if (d < 40f) sideOut = Mathf.Min(sideOut, -20f);
            float backOut = -d - 20f;
            return Mathf.Max(radialOut, Mathf.Max(sideOut, backOut));
        }

        /// <summary>Effective edge distance matching the resort's Boundary scale.</summary>
        public float EdgeDistance(float x, float z, float resortBoundary) =>
            resortBoundary + SignedBoundaryDistance(x, z);

        /// <summary>Clamps a point into the heli mountain's playable wedge.</summary>
        public Vector2 ClampInside(Vector2 at)
        {
            Polar(at.x, at.y, out float d, out float phi);
            float maxD = Crest + 40f;
            float maxPhi = Beta + 4f * Mathf.Deg2Rad;
            float cd = Mathf.Clamp(d, 0f, maxD);
            float cphi = Mathf.Clamp(phi, -maxPhi, maxPhi);
            return Outlet + Axis * (cd * Mathf.Cos(cphi)) + Side * (cd * Mathf.Sin(cphi));
        }
    }
}
