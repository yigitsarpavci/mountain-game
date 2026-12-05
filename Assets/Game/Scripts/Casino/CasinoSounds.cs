using System.Collections.Generic;
using UnityEngine;

namespace Mountain
{
    /// <summary>
    /// The casino's sounds, made from noise and tones when first needed, so no sound files
    /// are used: chips, cards, the roulette ball, a slot machine, a win, and the murmur of the room.
    /// </summary>
    public static class CasinoSounds
    {
        public enum Kind { Chip, Chips, Card, Flip, Ball, SlotSpin, Win, Note }

        const int Rate = 22050;
        static readonly Dictionary<Kind, AudioClip> clips = new();

        public static AudioClip Clip(Kind kind)
        {
            if (kind is Kind.Chip or Kind.Chips) return SoundBank.Get(kind == Kind.Chip ? "chips1" : "chips-pour");
            if (!clips.TryGetValue(kind, out var clip) || !clip) clips[kind] = clip = Make(kind);
            return clip;
        }

        /// <summary>The sound of a roomful of people talking, as a seamless loop.</summary>
        public static AudioClip Murmur => SoundBank.Get("crowd-bar");

        // ----- building blocks -----
        /// <summary>Adds one short knock to a sound: noise through a one-pole filter, and a tone, both dying away.</summary>
        static void Click(float[] data, float at, float length, float brightness, float decay,
                          float tone, float toneDecay, float toneLevel, float gain, System.Random random)
        {
            int start = (int)(at * Rate), count = (int)(length * Rate);
            float low = 0f;
            for (int i = 0; i < count && start + i < data.Length; i++)
            {
                float t = i / (float)Rate;
                low += ((float)random.NextDouble() * 2f - 1f - low) * brightness;
                float sample = low * Mathf.Exp(-t * decay) / Mathf.Sqrt(brightness);
                if (tone > 0f) sample += Mathf.Sin(t * 2f * Mathf.PI * tone) * Mathf.Exp(-t * toneDecay) * toneLevel;
                data[start + i] += sample * Mathf.Min(1f, i / 18f) * gain;
            }
        }

        /// <summary>A bell-like note: the tone and one overtone, ringing out.</summary>
        static void Bell(float[] data, float at, float pitch, float length, float gain)
        {
            int start = (int)(at * Rate), count = (int)(length * Rate);
            for (int i = 0; i < count && start + i < data.Length; i++)
            {
                float t = i / (float)Rate;
                float sample = Mathf.Sin(t * 2f * Mathf.PI * pitch) + 0.35f * Mathf.Sin(t * 2f * Mathf.PI * pitch * 2.76f) * Mathf.Exp(-t * 9f);
                data[start + i] += sample * Mathf.Exp(-t * 5.5f) * Mathf.Min(1f, i / 30f) * gain;
            }
        }

        static AudioClip Finish(string name, float[] data, float peak)
        {
            SoundKit.Room(data, 0.12f, 0.6f, Rate);        // heard in the room, not in a vacuum
            for (int i = 0; i < data.Length; i++)
            {
                float fade = Mathf.Min(1f, (data.Length - 1 - i) / 300f);
                data[i] = Mathf.Clamp(data[i] * fade, -peak, peak);
            }
            var clip = AudioClip.Create(name, data.Length, 1, Rate, false);
            clip.SetData(data, 0);
            return clip;
        }

        static AudioClip Make(Kind kind)
        {
            var random = new System.Random(900 + (int)kind);
            float F() => (float)random.NextDouble();
            switch (kind)
            {
                case Kind.Card:
                {
                    var data = new float[(int)(Rate * 0.22f)];
                    Click(data, 0f, 0.15f, 0.3f, 26f, 0f, 0f, 0f, 0.35f, random);          // the swish across the cloth
                    Click(data, 0.11f, 0.08f, 0.2f, 60f, 190f, 70f, 0.25f, 0.4f, random);      // and the tap as it lands
                    return Finish("CasinoCard", data, 0.7f);
                }
                case Kind.Flip:
                {
                    var data = new float[(int)(Rate * 0.16f)];
                    Click(data, 0f, 0.12f, 0.45f, 36f, 0f, 0f, 0f, 0.3f, random);
                    Click(data, 0.07f, 0.07f, 0.25f, 70f, 240f, 80f, 0.2f, 0.3f, random);
                    return Finish("CasinoFlip", data, 0.6f);
                }
                case Kind.Ball:
                {
                    // The ball runs round the rim, slowing, then rattles into its pocket (RouletteStation.SpinTime long).
                    const float Length = 4.6f;
                    var data = new float[(int)(Rate * Length)];
                    float low = 0f;
                    for (int i = 0; i < data.Length; i++)
                    {
                        float u = i / (float)data.Length;
                        low += ((float)random.NextDouble() * 2f - 1f - low) * 0.025f;
                        data[i] += low * 0.9f * (1f - u) * Mathf.Min(1f, u * 20f);            // the wheel's whirr
                    }
                    float t = 0.1f;
                    while (t < 4.3f)
                    {
                        float u = t / 4.3f;
                        Click(data, t, 0.05f, 0.6f, 60f, 2600f + F() * 800f, 80f, 0.25f, 0.4f * (1f - u * 0.4f), random);
                        t += (0.035f + 0.28f * Mathf.Pow(u, 2.2f)) * (0.8f + 0.4f * F());
                    }
                    for (float r = 2.8f; r < 4.2f; r += 0.1f + F() * 0.1f)                     // bouncing between the pockets
                        Click(data, r, 0.08f, 0.4f, 45f, 1200f + F() * 500f, 50f, 0.3f, 0.5f, random);
                    Click(data, 4.4f, 0.14f, 0.3f, 30f, 900f, 40f, 0.3f, 0.4f, random);       // and settles
                    return Finish("CasinoBall", data, 0.8f);
                }
                case Kind.SlotSpin:
                {
                    // Ticking reels that stop one after another (SlotStation: 1.1 s, then every 0.45 s).
                    var data = new float[(int)(Rate * 2.2f)];
                    float[] stops = { 1.1f, 1.55f, 2f };
                    for (float t = 0f; t < 2f; t += 0.065f)
                    {
                        int running = 0;
                        foreach (float stop in stops) if (t < stop) running++;
                        Click(data, t, 0.04f, 0.5f, 90f, 700f + 120f * running, 120f, 0.2f, 0.12f + 0.1f * running, random);
                    }
                    foreach (float stop in stops) Click(data, stop, 0.16f, 0.2f, 16f, 150f, 20f, 0.6f, 0.7f, random);
                    return Finish("CasinoSlotSpin", data, 0.8f);
                }
                case Kind.Win:
                {
                    var data = new float[(int)(Rate * 1.5f)];
                    float[] notes = { 523.25f, 659.25f, 783.99f, 1046.5f, 1318.5f };
                    for (int i = 0; i < notes.Length; i++) Bell(data, i * 0.09f, notes[i], 0.9f, 0.22f);
                    for (int i = 0; i < 5; i++) Click(data, 0.45f + F() * 0.5f, 0.12f, 0.5f, 40f, 2000f + F() * 1800f, 55f, 0.3f, 0.22f, random);
                    return Finish("CasinoWin", data, 0.7f);
                }
                default:
                {
                    var data = new float[(int)(Rate * 0.4f)];
                    Click(data, 0f, 0.3f, 0.55f, 11f, 0f, 0f, 0f, 0.22f, random);
                    Click(data, 0.12f, 0.2f, 0.5f, 14f, 0f, 0f, 0f, 0.15f, random);
                    return Finish("CasinoNote", data, 0.6f);
                }
            }
        }

        /// <summary>
        /// A roomful of talk with no word to be made out: many throats, each a rough buzz shaped
        /// by two moving resonances of a mouth, in a reverberant room with a glass now and then.
        /// </summary>
    }
}
