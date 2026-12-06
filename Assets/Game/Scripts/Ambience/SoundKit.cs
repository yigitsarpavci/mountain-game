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
        static int Wrap(int i, int length) => ((i % length) + length) % length;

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
            for (int i = Samples(at); i < data.Length; i++)
            {
                float t = (i - Samples(at)) / (float)Rate;
                data[i] += Mathf.Sin(t * 2f * Mathf.PI * hertz + phase) * Mathf.Exp(-t * decay) * level * Mathf.Min(1f, t / 0.0015f);
            }
        }

        /// <summary>A blow whose pitch drops as it dies: weight meeting the ground.</summary>
        static void Sweep(float[] data, float at, float from, float to, float decay, float level)
        {
            float phase = 0f;
            for (int i = Samples(at); i < data.Length; i++)
            {
                float t = (i - Samples(at)) / (float)Rate;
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
                var line = new float[(int)(rate * seconds)];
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
