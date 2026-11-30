using System;
using UnityEngine;

namespace Mountain
{
    /// <summary>
    /// An unpisted backcountry peak east of the resort, reached by helicopter.
    /// Shaped with couloirs, spines, apron rollers and wind-blown snow so every
    /// fall-line descent funnels back into the ski area without trapping the rider.
    /// </summary>
    public class HeliMountain
    {
        public readonly Vector2 Outlet, Axis, Side, PeakAt, Drop;
        public readonly float Beta, RidgeAt, Crest, Ridge, PeakH, PeakS, Reach;
        public readonly float BaseO, PadY;

        readonly (float d, float slope)[] knots;
        readonly float[] cum;

        static readonly (float ang, float depth, float half, float f0, float f1)[] Couloirs =
        {
            (-22f, 11f, 14f, 0.48f, 0.93f),
            (-6f,   8f, 11f, 0.55f, 0.90f),
            (17f,  12f, 15f, 0.45f, 0.94f)
        };

        static readonly (float ang, float height, float half, float f0, float f1)[] Spines =
        {
            (-14f, 5f,  9f, 0.55f, 0.90f),
            (5f,   6f, 10f, 0.50f, 0.88f),
            (27f,  5f,  9f, 0.50f, 0.86f)
        };

        public static readonly (float f, float slope)[] ZirveKnots =
        {
            (0f, .07f), (.19f, .10f), (.30f, .18f), (.40f, .34f), (.49f, .45f), (.55f, .70f),
            (.63f, .85f), (.67f, .50f), (.72f, .42f), (.77f, .75f), (.86f, .90f), (.91f, .40f),
            (.955f, .12f), (1f, .08f), (1.045f, -.75f), (1.45f, -.75f), (1.75f, -.20f)
        };

        public static readonly (float f, float slope)[] BanskoKnots =
        {
            (0f, .08f), (.18f, .11f), (.36f, .16f), (.46f, .26f), (.54f, .35f), (.61f, .50f),
            (.66f, .75f), (.71f, .85f), (.74f, .55f), (.78f, .50f), (.82f, .80f), (.88f, .90f),
            (.92f, .45f), (.955f, .12f), (1f, .08f), (1.03f, -.75f), (1.30f, -.75f), (1.50f, -.20f)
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
            Reach = crest + 700f;
            BaseO = resortBase(Outlet.x, Outlet.y);
            PadY = EvalWithoutPad(Drop.x, Drop.y, resortBase(Drop.x, Drop.y), out _);
        }

        static float Smooth01(float t)
        {
            t = Mathf.Clamp01(t);
            return t * t * (3f - 2f * t);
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

        float Window(float x, float z, float d, float phi)
        {
            // Organic ridge meander so the mountain's flanks aren't straight geometric rays.
            float warp = (Mathf.PerlinNoise(x * 0.0024f + 19.3f, z * 0.0024f + 7.1f) - 0.5f) * 0.22f
                       + (Mathf.PerlinNoise(x * 0.0065f + 53.7f, z * 0.0065f + 41.2f) - 0.5f) * 0.09f;
            float edge = RidgeAt + warp * Smooth01((d - 120f) / 260f);
            float over = (Mathf.Abs(phi) - edge) * d;
            if (over <= 0f) return 1f;
            float width = 75f + 0.52f * d;
            return 1f - Smooth01(over / width);
        }

        void Raise(float x, float z, out float h, out float w, out float wild, out float d, out float phi)
        {
            Polar(x, z, out d, out phi);
            if (d > Reach || Mathf.Abs(phi) > 2.2f)
            {
                h = w = wild = 0f;
                return;
            }
            w = Window(x, z, d, phi);
            if (w <= 0f)
            {
                h = wild = 0f;
                return;
            }
            // Asymmetric alpine crest & outer flanks: warp strongly on the outer ridges and back face
            // so the silhouette is rugged and organic, while keeping the skiable bowl trap-free.
            float outerCrest = Smooth01((d / Crest - 0.97f) / 0.16f);
            float outerSide = Smooth01((Mathf.Abs(phi) - Beta * 0.92f) / (Beta * 0.30f));
            float outer = Mathf.Max(outerCrest, outerSide);
            float nLarge = Mathf.PerlinNoise(x * 0.0028f + 11.7f, z * 0.0028f + 29.4f) - 0.5f;
            float nMed = Mathf.PerlinNoise(x * 0.0085f + 67.2f, z * 0.0085f + 13.8f) - 0.5f;
            float crestWarp = 1f + outer * (0.16f * Mathf.Sin(phi * 2.9f + 0.7f) + 0.14f * nLarge);
            float effD = d / crestWarp;
            float f = effD / Crest;
            float tilt = 1f + 0.09f * Mathf.Sin(phi * 3.1f + 0.6f) + 0.05f * outer * nLarge;
            h = Profile(effD) * tilt;

            // Side ridges climbing organically to asymmetric alpine shoulders.
            float cs = f < 1f ? Ridge * Smooth01(f) : Ridge * Mathf.Max(0f, 1f - (f - 1f) * 2.0f);
            float spur = Smooth01((Mathf.Abs(phi) - 12f * Mathf.Deg2Rad) / (RidgeAt - 12f * Mathf.Deg2Rad));
            h += cs * spur * (1f + 0.22f * outer * nLarge);

            // Main summit plus two outer alpine buttresses behind the crest so the silhouette reads natural.
            float dxp = x - PeakAt.x, dzp = z - PeakAt.y;
            h += PeakH * Mathf.Exp(-(dxp * dxp + dzp * dzp) / (PeakS * PeakS));
            var subL = Outlet + Axis * (Crest * 1.08f) - Side * (Crest * 0.46f);
            var subR = Outlet + Axis * (Crest * 1.14f) + Side * (Crest * 0.40f);
            float dL2 = (x - subL.x) * (x - subL.x) + (z - subL.y) * (z - subL.y);
            float dR2 = (x - subR.x) * (x - subR.x) + (z - subR.y) * (z - subR.y);
            h += outer * (PeakH * 0.65f * Mathf.Exp(-dL2 / (PeakS * PeakS * 0.75f))
                        + PeakH * 0.58f * Mathf.Exp(-dR2 / (PeakS * PeakS * 0.80f)));

            // Couloirs and spines, gently curved by noise so they don't look ruler-straight.
            float steep = Mathf.Clamp01(Slope(effD));
            for (int i = 0; i < Couloirs.Length; i++)
            {
                var c = Couloirs[i];
                float m = d * (phi - c.ang * Mathf.Deg2Rad) + nMed * 7f;
                float env = Smooth01((f - c.f0) / 0.12f) * Smooth01((c.f1 - f) / 0.06f);
                h -= c.depth * env * Mathf.Exp(-(m * m) / (c.half * c.half));
            }
            for (int i = 0; i < Spines.Length; i++)
            {
                var sp = Spines[i];
                float m = d * (phi - sp.ang * Mathf.Deg2Rad) - nMed * 6f;
                float env = Smooth01((f - sp.f0) / 0.10f) * Smooth01((sp.f1 - f) / 0.10f);
                h += sp.height * env * Mathf.Exp(-(m * m) / (sp.half * sp.half));
            }

            // Natural alpine undulations, apron rollers and wind-blown snow pillows.
            float apron = Smooth01((f - 0.24f) / 0.09f) * Smooth01((0.52f - f) / 0.09f);
            h += apron * 1.1f * Mathf.Sin(d * 2f * Mathf.PI / 46f) * (0.7f + 0.3f * Mathf.Sin(phi * 9f));
            h += (nLarge * (2.5f + 12f * outer) + nMed * (1.4f + 5f * outer)) * Smooth01((f - 0.12f) / 0.25f) * (0.35f + 0.65f * steep);

            float tex = Mathf.Sin(x * 0.071f + z * 0.043f) * 0.85f
                      + Mathf.Sin(x * -0.037f + z * 0.089f + 1.3f) * 1.05f
                      + Mathf.Sin(x * 0.19f + z * -0.13f + 2.1f) * 0.35f;
            h += tex * steep * 1.15f * Mathf.Clamp01(f / 0.15f);

            wild = w * Smooth01((d - 60f) / 60f) * (1f - Smooth01((d - (Reach - 180f)) / 180f));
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

        /// <summary>Total base height combining resortBase and the heli-ski mountain + landing pad.</summary>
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
            return y;
        }

        /// <summary>0 inside the resort, 1 on the wild powder face of the heli mountain.</summary>
        public float Wild(float x, float z)
        {
            Polar(x, z, out float d, out float phi);
            if (d > Reach || Mathf.Abs(phi) > 2.2f) return 0f;
            float w = Window(x, z, d, phi);
            if (w <= 0f) return 0f;
            return w * Smooth01((d - 60f) / 60f) * (1f - Smooth01((d - (Reach - 180f)) / 180f));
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
