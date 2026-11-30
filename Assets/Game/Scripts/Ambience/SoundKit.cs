using UnityEngine;

namespace Mountain
{
    /// <summary>Sounds made from noise and a few tones, so no sound files are needed.</summary>
    public static class SoundKit
    {
        public const int Rate = 22050;

        /// <summary>
        /// A short knock: noise through a one-pole filter, with a low tone under it, both
        /// dying away. Bright, dull, long and low are all had from the numbers.
        /// </summary>
        public static AudioClip Knock(string name, int seed, float seconds, float brightness,
                                      float noiseDecay, float tone, float toneDecay, float toneLevel, float grain = 0f)
        {
            var data = new float[(int)(Rate * seconds)];
            var random = new System.Random(seed);
            float low = 0f, crackle = 1f;
            for (int i = 0; i < data.Length; i++)
            {
                float t = i / (float)Rate;
                low += ((float)random.NextDouble() * 2f - 1f - low) * brightness;
                // Packed snow gives in many small breaks, not one smooth rush.
                if (grain > 0f && i % 90 == 0) crackle = 1f - grain + grain * 2f * (float)random.NextDouble();
                float sample = low * crackle * Mathf.Exp(-t * noiseDecay) / Mathf.Sqrt(brightness)
                               + Mathf.Sin(t * 2f * Mathf.PI * tone) * Mathf.Exp(-t * toneDecay) * toneLevel;
                // A short fade at each end, so there is no click.
                sample *= Mathf.Min(1f, i / 40f) * Mathf.Min(1f, (data.Length - 1 - i) / 200f);
                data[i] = Mathf.Clamp(sample, -1f, 1f);
            }
            var clip = AudioClip.Create(name, data.Length, 1, Rate, false);
            clip.SetData(data, 0);
            return clip;
        }

        /// <summary>A seamless loop of snow under an edge: how bright, and how grainy.</summary>
        public static AudioClip Grit(string name, int seed, float brightness, float highPass, float grain, int grainLength, float level)
        {
            int length = Rate * 3, fade = Rate / 5;
            var raw = new float[length + fade];
            var random = new System.Random(seed);
            float low = 0f, body = 0f, crackle = 1f, wanted = 1f;
            for (int i = 0; i < raw.Length; i++)
            {
                low += ((float)random.NextDouble() * 2f - 1f - low) * brightness;
                body += (low - body) * 0.08f;
                if (i % grainLength == 0) wanted = 1f - grain + grain * 2f * (float)random.NextDouble() * (float)random.NextDouble() * 2f;
                crackle += (wanted - crackle) * 0.12f;
                raw[i] = Mathf.Clamp((low - body * highPass) * crackle * level, -1f, 1f);
            }
            var data = new float[length];
            System.Array.Copy(raw, data, length);
            for (int i = 0; i < fade; i++)      // blend the tail into the start for a seamless loop
                data[i] = Mathf.Lerp(raw[length + i], raw[i], i / (float)fade);
            var clip = AudioClip.Create(name, length, 1, Rate, false);
            clip.SetData(data, 0);
            return clip;
        }

        /// <summary>A strong wind whistling past: two wavering notes in a breath of noise.</summary>
        public static AudioClip Howl()
        {
            int length = Rate * 4;
            var data = new float[length];
            var random = new System.Random(77);
            float a = 0f, b = 0f;
            for (int i = 0; i < length; i++)
            {
                // Each wavers a whole number of times in the loop, so it joins up cleanly.
                float u = i / (float)length;
                float first = 340f + 70f * Mathf.Sin(u * Mathf.PI * 6f) + 25f * Mathf.Sin(u * Mathf.PI * 14f);
                float second = 515f + 90f * Mathf.Sin(u * Mathf.PI * 4f + 1.3f);
                a += first / Rate;
                b += second / Rate;
                float hush = 0.55f + 0.45f * Mathf.Sin(u * Mathf.PI * 10f);
                float noise = (float)random.NextDouble() * 2f - 1f;
                data[i] = (Mathf.Sin(a * 2f * Mathf.PI) * 0.1f + Mathf.Sin(b * 2f * Mathf.PI) * 0.055f * hush)
                          * (0.75f + 0.25f * noise) * Mathf.Min(1f, Mathf.Min(i, length - 1 - i) / 600f);
            }
            var clip = AudioClip.Create("Howl", length, 1, Rate, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}
