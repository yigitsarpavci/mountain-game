using UnityEngine;

namespace Mountain
{
    /// <summary>
    /// The few sounds made rather than recorded: heavy blows, put together from recorded snow
    /// under a deep thud, and the crack of a slalom pole.
    /// </summary>
    public static class SoundKit
    {
        public const int Rate = 44100;

        /// <summary>Coming down on snow: a deep blow, then the snow breaking and settling under you.</summary>
        public static AudioClip Landing(string name, int seed, float weight)
        {
            var random = new System.Random(seed);
            var data = Burst(random, Samples(0.62f), Biquad.Low(90f + 35f * Next(random)), 0.003f, 0.02f, 15f / weight);
            Sweep(data, 0f, 78f / weight, 38f, 19f, 0.5f);
            Crush(data, random, 0f, 1.1f, 0.62f);
            Crush(data, random, 0.018f, 0.8f, 0.8f);
            Crush(data, random, 0.07f, 0.45f, 0.95f);
            Room(data, 0.05f, 0.45f);
            return Shot(name, data, 0.8f);
        }

        /// <summary>A body going over: blows of differing weight with snow between them.</summary>
        public static AudioClip Tumble(string name, int seed)
        {
            var random = new System.Random(seed);
            var data = new float[Samples(0.85f)];
            float at = 0f;
            for (int hit = 0; hit < 3; hit++)
            {
                float force = hit == 0 ? 1f : 0.35f + 0.4f * Next(random);
                Add(data, Burst(random, data.Length, Biquad.Low(100f + 70f * Next(random)), at, 0.008f, 24f), 0.9f * force);
                Crush(data, random, at, 0.9f * force, 0.6f + 0.25f * Next(random));
                Crush(data, random, at + 0.05f, 0.5f * force, 0.9f + 0.2f * Next(random));
                at += 0.11f + 0.12f * Next(random);
            }
            Room(data, 0.05f, 0.45f);
            return Shot(name, data, 0.76f);
        }

        /// <summary>One recorded boot in snow, slowed to the weight of a whole body.</summary>
        static void Crush(float[] data, System.Random random, float at, float level, float speed)
        {
            var steps = SoundBank.Set("step-snow");
            if (steps.Length == 0) return;
            var clip = steps[random.Next(steps.Length)];
            int channels = Mathf.Max(1, clip.channels);
            var from = new float[clip.samples * channels];
            if (!clip.GetData(from, 0)) return;
            // Step frame by frame and read the first channel: stepping through interleaved
            // stereo samples blended left and right at random and buzzed.
            float step = speed * clip.frequency / Rate;
            int frames = clip.samples;
            int start = Samples(at);
            for (int i = 0; start + i < data.Length; i++)
            {
                float x = i * step;
                int k = (int)x;
                if (k + 1 >= frames) break;
                data[start + i] += Mathf.Lerp(from[k * channels], from[(k + 1) * channels], x - k) * level;
            }
        }

        /// <summary>Skis or arm against a pole: a hollow plastic crack.</summary>
        public static AudioClip PoleHit(string name, int seed)
        {
            var random = new System.Random(seed);
            var data = Burst(random, Samples(0.3f), Biquad.High(1800f), 0f, 0.0005f, 150f);
            Scale(data, 0.5f);
            Ring(data, random, 0f, 175f + 60f * Next(random), 30f, 0.4f);
            Ring(data, random, 0f, 468f + 90f * Next(random), 52f, 0.26f);
            Ring(data, random, 0f, 1240f + 220f * Next(random), 90f, 0.13f);
            Add(data, Burst(random, data.Length, Biquad.Band(900f, 1.5f), 0f, 0.001f, 75f), 0.6f);
            Room(data, 0.08f, 0.5f);
            return Shot(name, data, 0.78f);
        }

        /// <summary>Two skis clacking together (wood/fiberglass core + crisp steel edge ping).</summary>
        public static AudioClip SkiClack(string name, int seed)
        {
            var random = new System.Random(seed);
            var data = Burst(random, Samples(0.18f), Biquad.Band(2600f + 600f * Next(random), 1.4f), 0f, 0.0004f, 95f);
            Scale(data, 0.65f);
            Ring(data, random, 0f, 410f + 70f * Next(random), 48f, 0.42f);
            Ring(data, random, 0f, 980f + 160f * Next(random), 68f, 0.30f);
            Ring(data, random, 0f, 2240f + 320f * Next(random), 95f, 0.16f);
            // Tiny high steel-edge click.
            Ring(data, random, 0.001f, 4700f + 500f * Next(random), 140f, 0.10f);
            // Subtle secondary rattle ~28 ms later as the tips rebound.
            Add(data, Burst(random, data.Length, Biquad.Band(2200f, 1.6f), 0.026f + 0.012f * Next(random), 0.0006f, 110f), 0.25f);
            return Shot(name, data, 0.72f);
        }

        /// <summary>Stiff ski boot striking metal stairs, grates or a lift platform.</summary>
        public static AudioClip MetalBootStep(string name, int seed)
        {
            var random = new System.Random(seed);
            var data = Burst(random, Samples(0.26f), Biquad.Band(1100f + 300f * Next(random), 1.2f), 0f, 0.0006f, 55f);
            Scale(data, 0.45f);
            Sweep(data, 0f, 210f + 30f * Next(random), 115f, 32f, 0.42f);
            Ring(data, random, 0f, 520f + 90f * Next(random), 26f, 0.34f);
            Ring(data, random, 0f, 1180f + 190f * Next(random), 34f, 0.25f);
            Ring(data, random, 0f, 2450f + 380f * Next(random), 48f, 0.16f);
            Ring(data, random, 0f, 3900f + 450f * Next(random), 68f, 0.08f);
            // Heel-toe double click characteristic of rigid plastic ski boots.
            Add(data, Burst(random, data.Length, Biquad.Band(1900f, 1.5f), 0.032f + 0.01f * Next(random), 0.0008f, 80f), 0.22f);
            Room(data, 0.06f, 0.35f);
            return Shot(name, data, 0.74f);
        }

        /// <summary>Entry clank when ski edges lock onto a metal park rail.</summary>
        public static AudioClip RailClank(string name, int seed)
        {
            var random = new System.Random(seed);
            var data = Burst(random, Samples(0.32f), Biquad.Band(2400f, 1.2f), 0f, 0.0004f, 70f);
            Scale(data, 0.55f);
            Ring(data, random, 0f, 340f + 50f * Next(random), 18f, 0.38f);
            Ring(data, random, 0f, 890f + 120f * Next(random), 24f, 0.32f);
            Ring(data, random, 0f, 1960f + 240f * Next(random), 32f, 0.24f);
            Ring(data, random, 0f, 3680f + 320f * Next(random), 46f, 0.14f);
            return Shot(name, data, 0.80f);
        }

        /// <summary>Thin wind-crust snow snapping and crackling under a ski.</summary>
        public static AudioClip CrustCrackle(string name, int seed)
        {
            var random = new System.Random(seed);
            var data = new float[Samples(0.24f)];
            int snaps = 3 + random.Next(3);
            for (int s = 0; s < snaps; s++)
            {
                float at = s * 0.028f + Next(random) * 0.022f;
                float freq = 2200f + 3200f * Next(random);
                float level = (0.45f + 0.55f * Next(random)) * (1f - s * 0.12f);
                Add(data, Burst(random, data.Length, Biquad.Band(freq, 1.8f), at, 0.0005f, 95f + 55f * Next(random)), level);
            }
            Add(data, Burst(random, data.Length, Biquad.Low(900f), 0f, 0.004f, 22f), 0.25f);
            return Shot(name, data, 0.68f);
        }

        /// <summary>Waterproof nylon ski jacket/pants rustle swish during body movement.</summary>
        public static AudioClip NylonRustle(string name, int seed)
        {
            var random = new System.Random(seed);
            int len = Samples(0.28f + 0.10f * Next(random));
            var data = new float[len];
            var fHigh = Biquad.Band(2600f + 900f * Next(random), 1.3f);
            var fMid = Biquad.Band(950f + 250f * Next(random), 1.1f);
            float peakAt = 0.28f + 0.22f * Next(random);
            for (int i = 0; i < len; i++)
            {
                float u = i / (float)len;
                float env = u < peakAt
                    ? Mathf.Sin((u / peakAt) * Mathf.PI * 0.5f)
                    : Mathf.Sin(((1f - u) / Mathf.Max(0.01f, 1f - peakAt)) * Mathf.PI * 0.5f);
                // Slight fabric crease ripple.
                float ripple = 0.72f + 0.28f * Mathf.Sin(u * Mathf.PI * (5f + 3f * (seed & 3)));
                float w = White(random);
                data[i] = (fHigh.Step(w) * 0.75f + fMid.Step(w) * 0.45f) * env * env * ripple;
            }
            return Shot(name, data, 0.55f);
        }

        /// <summary>Natural cold-air breathing stroke (soft inhale or longer, warmer exhale).</summary>
        public static AudioClip Breath(string name, int seed, bool exhale)
        {
            var random = new System.Random(seed);
            float dur = exhale ? 0.58f + 0.16f * Next(random) : 0.42f + 0.12f * Next(random);
            int len = Samples(dur);
            var data = new float[len];
            var f1 = Biquad.Band(exhale ? 460f + 70f * Next(random) : 580f + 90f * Next(random), 1.6f);
            var f2 = Biquad.Band(exhale ? 1250f + 180f * Next(random) : 1750f + 220f * Next(random), 1.8f);
            var air = Biquad.Band(exhale ? 2600f : 3100f, 1.2f);
            float peakAt = exhale ? 0.24f : 0.46f;
            for (int i = 0; i < len; i++)
            {
                float u = i / (float)len;
                float env = u < peakAt
                    ? Mathf.SmoothStep(0f, 1f, u / peakAt)
                    : Mathf.SmoothStep(0f, 1f, (1f - u) / Mathf.Max(0.01f, 1f - peakAt));
                float w = White(random);
                float body = f1.Step(w) * (exhale ? 0.65f : 0.45f)
                           + f2.Step(w) * (exhale ? 0.48f : 0.55f)
                           + air.Step(w) * (exhale ? 0.28f : 0.22f);
                data[i] = body * env;
            }
            return Shot(name, data, 0.42f);
        }

        /// <summary>
        /// Seamless loop of the delicate, high-altitude "ringing silence" heard on calm,
        /// sub-zero clear alpine nights: gossamer frosty air floor with an ultra-subtle
        /// crystalline shimmer.
        /// </summary>
        public static AudioClip ColdNightStillness(string name, int seed)
        {
            var random = new System.Random(seed);
            const float seconds = 4.0f;
            int len = Samples(seconds);
            var data = new float[len];
            var airLo = Biquad.Band(320f, 0.8f);
            var airHi = Biquad.Band(4600f, 2.2f);
            // Integer cycles over 4.0 s guarantee a click-free seamless loop.
            float fA = 3420f, fB = 5140f, fC = 6820f;
            float pA = Next(random) * Mathf.PI * 2f;
            float pB = Next(random) * Mathf.PI * 2f;
            float pC = Next(random) * Mathf.PI * 2f;
            for (int i = 0; i < len; i++)
            {
                float t = i / (float)Rate;
                float slowMod = 0.75f + 0.25f * Mathf.Sin(t * (Mathf.PI * 2f / seconds) * 2f + pA);
                float shimmer = (Mathf.Sin(t * 2f * Mathf.PI * fA + pA) * 0.42f
                               + Mathf.Sin(t * 2f * Mathf.PI * fB + pB) * 0.26f
                               + Mathf.Sin(t * 2f * Mathf.PI * fC + pC) * 0.14f) * 0.055f * slowMod;
                float w = White(random);
                float frostyAir = airLo.Step(w) * 0.16f + airHi.Step(w) * 0.24f;
                data[i] = frostyAir + shimmer;
            }
            // Crossfade loop seam over 0.25 s.
            int xf = Samples(0.25f);
            for (int i = 0; i < xf; i++)
            {
                float u = i / (float)xf;
                int tail = len - xf + i;
                data[i] = data[i] * u + data[tail] * (1f - u);
            }
            int trimmed = len - xf;
            var loop = new float[trimmed];
            float top = 1e-5f;
            for (int i = 0; i < trimmed; i++) top = Mathf.Max(top, Mathf.Abs(data[i]));
            for (int i = 0; i < trimmed; i++) loop[i] = data[i] * (0.30f / top);
            var clip = AudioClip.Create(name, trimmed, 1, Rate, false);
            clip.SetData(loop, 0);
            return clip;
        }

        // ===================================================================== the workshop

        /// <summary>A two-pole filter (after R. Bristow-Johnson's recipes).</summary>
        public struct Biquad
        {
            float b0, b1, b2, a1, a2, z1, z2;

            static Biquad Make(float b0, float b1, float b2, float a0, float a1, float a2) =>
                new() { b0 = b0 / a0, b1 = b1 / a0, b2 = b2 / a0, a1 = a1 / a0, a2 = a2 / a0 };

            static (float cos, float alpha) Angle(float hertz, float q)
            {
                float w = 2f * Mathf.PI * Mathf.Clamp(hertz, 10f, Rate * 0.45f) / Rate;
                return (Mathf.Cos(w), Mathf.Sin(w) / (2f * q));
            }

            public static Biquad Low(float hertz, float q = 0.707f)
            {
                var (c, a) = Angle(hertz, q);
                return Make((1f - c) * 0.5f, 1f - c, (1f - c) * 0.5f, 1f + a, -2f * c, 1f - a);
            }

            public static Biquad High(float hertz, float q = 0.707f)
            {
                var (c, a) = Angle(hertz, q);
                return Make((1f + c) * 0.5f, -(1f + c), (1f + c) * 0.5f, 1f + a, -2f * c, 1f - a);
            }

            public static Biquad Band(float hertz, float q)
            {
                var (c, a) = Angle(hertz, q);
                return Make(a, 0f, -a, 1f + a, -2f * c, 1f - a);
            }

            /// <summary>New settings without losing what is ringing inside.</summary>
            public void Retune(Biquad to)
            {
                b0 = to.b0; b1 = to.b1; b2 = to.b2; a1 = to.a1; a2 = to.a2;
            }

            public float Step(float x)
            {
                float y = b0 * x + z1;
                z1 = b1 * x - a1 * y + z2;
                z2 = b2 * x - a2 * y;
                return y;
            }
        }

        static int Samples(float seconds) => (int)(Rate * seconds);
        static float Next(System.Random random) => (float)random.NextDouble();
        static float White(System.Random random) => (float)random.NextDouble() * 2f - 1f;

        /// <summary>A puff of filtered noise that comes up quickly and dies away.</summary>
        static float[] Burst(System.Random random, int length, Biquad filter, float at, float rise, float decay)
        {
            var data = new float[length];
            int start = Samples(at);
            for (int i = start; i < length; i++) data[i] = filter.Step(White(random));
            float peak = 1e-4f;
            for (int i = start; i < length; i++)
            {
                float t = (i - start) / (float)Rate;
                data[i] *= Mathf.Min(1f, t / Mathf.Max(1e-4f, rise)) * Mathf.Exp(-t * decay);
                peak = Mathf.Max(peak, Mathf.Abs(data[i]));
            }
            for (int i = start; i < length; i++) data[i] *= 0.6f / peak;       // every puff the same size to begin with
            return data;
        }

        /// <summary>One resonance of something struck.</summary>
        static void Ring(float[] data, System.Random random, float at, float hertz, float decay, float level)
        {
            float phase = Next(random) * 0.4f;
            int start = Samples(at);
            for (int i = start; i < data.Length; i++)
            {
                float t = (i - start) / (float)Rate;
                data[i] += Mathf.Sin(t * 2f * Mathf.PI * hertz + phase) * Mathf.Exp(-t * decay) * level * Mathf.Min(1f, t / 0.0015f);
            }
        }

        /// <summary>A blow whose pitch drops as it dies: weight meeting the ground.</summary>
        static void Sweep(float[] data, float at, float from, float to, float decay, float level)
        {
            float phase = 0f;
            int start = Samples(at);
            for (int i = start; i < data.Length; i++)
            {
                float t = (i - start) / (float)Rate;
                phase += Mathf.Lerp(from, to, 1f - Mathf.Exp(-t * 22f)) / Rate;
                data[i] += Mathf.Sin(phase * 2f * Mathf.PI) * Mathf.Exp(-t * decay) * level * Mathf.Min(1f, t / 0.004f);
            }
        }

        /// <summary>A little of the place: echoes from close by, each duller than the last.</summary>
        public static void Room(float[] data, float mix, float hold, int rate = Rate)
        {
            var wet = new float[data.Length];
            foreach (float seconds in new[] { 0.0297f, 0.0371f, 0.0411f, 0.0437f })
            {
                var line = new float[Mathf.Max(1, (int)(rate * seconds))];
                float damp = 0f;
                for (int i = 0; i < data.Length; i++)
                {
                    float echo = line[i % line.Length];
                    damp += (echo - damp) * 0.45f;
                    line[i % line.Length] = data[i] + damp * hold;
                    wet[i] += echo * 0.5f;
                }
            }
            for (int i = 0; i < data.Length; i++) data[i] += wet[i] * mix;
        }

        static void Add(float[] data, float[] more, float level)
        {
            for (int i = 0; i < data.Length; i++) data[i] += more[i] * level;
        }

        static void Scale(float[] data, float by)
        {
            for (int i = 0; i < data.Length; i++) data[i] *= by;
        }

        static AudioClip Shot(string name, float[] data, float peak)
        {
            float top = 1e-5f;
            foreach (float v in data) top = Mathf.Max(top, Mathf.Abs(v));
            for (int i = 0; i < data.Length; i++)
                data[i] *= peak / top * Mathf.Min(1f, i / 30f) * Mathf.Min(1f, (data.Length - 1 - i) / 900f);
            var clip = AudioClip.Create(name, data.Length, 1, Rate, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}
