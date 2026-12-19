using UnityEngine;

namespace Mountain
{
    /// <summary>
    /// Procedural resort audio clips synthesized once on demand (zero external downloads, zero
    /// runtime allocations after creation): RFID ticket-gate scan beep, lift stop klaxon & restart
    /// chime, safety bar latch clank, snowcat backup beep, snow cannon hiss loop, ski-boot stomps,
    /// and a warm looping alpine apres-ski music track.
    /// </summary>
    public static class ResortAudioKit
    {
        const int Rate = 22050;     // crisp and light on memory for ambient world voices

        static AudioClip gateBeep, liftStopHorn, liftStartChime, barLatch;
        static AudioClip snowcatBeep, snowCannonLoop, bootStomp, apresSkiMusic;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            gateBeep = liftStopHorn = liftStartChime = barLatch = null;
            snowcatBeep = snowCannonLoop = bootStomp = apresSkiMusic = null;
        }

        static AudioClip MakeClip(string name, float[] samples)
        {
            var clip = AudioClip.Create(name, samples.Length, 1, Rate, false);
            clip.SetData(samples, 0);
            return clip;
        }

        /// <summary>Crisp twin-tone RFID ski-pass scanner beep ("di-di!").</summary>
        public static AudioClip GateBeep()
        {
            if (gateBeep) return gateBeep;
            var data = new float[(int)(Rate * 0.24f)];
            for (int i = 0; i < data.Length; i++)
            {
                float t = i / (float)Rate;
                float env = 0f;
                float freq = 2480f;
                if (t < 0.085f)
                {
                    env = Mathf.Sin(t / 0.085f * Mathf.PI);
                    freq = 2350f;
                }
                else if (t >= 0.115f && t < 0.215f)
                {
                    env = Mathf.Sin((t - 0.115f) / 0.10f * Mathf.PI);
                    freq = 3120f;
                }
                float sig = Mathf.Sin(2f * Mathf.PI * freq * t) + 0.25f * Mathf.Sin(4f * Mathf.PI * freq * t);
                data[i] = sig * env * 0.42f;
            }
            return gateBeep = MakeClip("GateBeep", data);
        }

        /// <summary>Short low-mid mechanical station stop klaxon when a lift pauses for a top fall.</summary>
        public static AudioClip LiftStopHorn()
        {
            if (liftStopHorn) return liftStopHorn;
            var data = new float[(int)(Rate * 0.65f)];
            for (int i = 0; i < data.Length; i++)
            {
                float t = i / (float)Rate;
                float env = Mathf.Min(1f, t / 0.03f) * Mathf.Clamp01((0.65f - t) / 0.12f);
                float tone = Mathf.Sin(2f * Mathf.PI * 390f * t) * 0.6f
                           + Mathf.Sin(2f * Mathf.PI * 520f * t) * 0.4f
                           + Mathf.Sin(2f * Mathf.PI * 780f * t) * 0.22f;
                data[i] = Mathf.Clamp(tone * 1.15f, -1f, 1f) * env * 0.48f;
            }
            return liftStopHorn = MakeClip("LiftStopHorn", data);
        }

        /// <summary>Warm double bell chime when a paused lift resumes.</summary>
        public static AudioClip LiftStartChime()
        {
            if (liftStartChime) return liftStartChime;
            var data = new float[(int)(Rate * 0.55f)];
            for (int i = 0; i < data.Length; i++)
            {
                float t = i / (float)Rate;
                float s = 0f;
                if (t < 0.26f)
                    s += Mathf.Sin(2f * Mathf.PI * 660f * t) * Mathf.Exp(-t * 11f) * Mathf.Min(1f, t / 0.01f);
                if (t > 0.18f)
                {
                    float u = t - 0.18f;
                    s += Mathf.Sin(2f * Mathf.PI * 880f * u) * Mathf.Exp(-u * 9f) * Mathf.Min(1f, u / 0.01f);
                }
                data[i] = s * 0.46f;
            }
            return liftStartChime = MakeClip("LiftStartChime", data);
        }

        /// <summary>Metallic chairlift safety bar latch click/clank.</summary>
        public static AudioClip BarLatch()
        {
            if (barLatch) return barLatch;
            var rng = new System.Random(101);
            var data = new float[(int)(Rate * 0.22f)];
            for (int i = 0; i < data.Length; i++)
            {
                float t = i / (float)Rate;
                float n = (float)(rng.NextDouble() * 2.0 - 1.0);
                float env = Mathf.Exp(-t * 28f);
                float clank = (Mathf.Sin(2f * Mathf.PI * 240f * t) * 0.5f
                             + Mathf.Sin(2f * Mathf.PI * 615f * t) * 0.35f
                             + n * 0.35f) * env;
                data[i] = clank * 0.5f;
            }
            return barLatch = MakeClip("BarLatch", data);
        }

        /// <summary>Rhythmic snowcat (ratrac) warning beep (1.15 kHz pulse).</summary>
        public static AudioClip SnowcatBeep()
        {
            if (snowcatBeep) return snowcatBeep;
            var data = new float[(int)(Rate * 0.34f)];
            for (int i = 0; i < data.Length; i++)
            {
                float t = i / (float)Rate;
                float env = Mathf.Min(1f, t / 0.012f) * Mathf.Clamp01((0.34f - t) / 0.025f);
                float sig = Mathf.Sin(2f * Mathf.PI * 1160f * t) * 0.72f
                          + Mathf.Sin(2f * Mathf.PI * 2320f * t) * 0.22f;
                data[i] = sig * env * 0.42f;
            }
            return snowcatBeep = MakeClip("SnowcatBeep", data);
        }

        /// <summary>Seamless compressed-air and fan-turbine snow cannon roar loop.</summary>
        public static AudioClip SnowCannonLoop()
        {
            if (snowCannonLoop) return snowCannonLoop;
            const float secs = 2.0f;
            int len = (int)(Rate * secs);
            var data = new float[len];
            var rng = new System.Random(773);
            float lp1 = 0f, lp2 = 0f;
            for (int i = 0; i < len; i++)
            {
                float t = i / (float)Rate;
                float white = (float)(rng.NextDouble() * 2.0 - 1.0);
                // Band-shaped compressed air rush + soft turbine hum (loop-aligned harmonics).
                lp1 += (white - lp1) * 0.24f;
                lp2 += (lp1 - lp2) * 0.045f;
                float rush = lp1 - lp2;
                float turbine = Mathf.Sin(2f * Mathf.PI * 136f * t) * 0.10f
                              + Mathf.Sin(2f * Mathf.PI * 272f * t) * 0.06f;
                data[i] = (rush * 0.55f + turbine) * 0.65f;
            }
            // Crossfade loop seam smoothly over 80 ms.
            int fade = (int)(Rate * 0.08f);
            for (int i = 0; i < fade; i++)
            {
                float u = i / (float)fade;
                data[i] = Mathf.Lerp(data[len - fade + i], data[i], u);
            }
            return snowCannonLoop = MakeClip("SnowCannonLoop", data);
        }

        /// <summary>Double ski-boot stomp knocking snow off on wooden terrace steps.</summary>
        public static AudioClip BootStomp()
        {
            if (bootStomp) return bootStomp;
            var rng = new System.Random(309);
            var data = new float[(int)(Rate * 0.52f)];
            float[] hits = { 0.02f, 0.24f };
            for (int h = 0; h < hits.Length; h++)
            {
                int start = (int)(hits[h] * Rate);
                float lp = 0f;
                for (int i = 0; start + i < data.Length && i < (int)(Rate * 0.22f); i++)
                {
                    float t = i / (float)Rate;
                    float n = (float)(rng.NextDouble() * 2.0 - 1.0);
                    lp += (n - lp) * 0.14f;
                    // Hollow wooden deck thump + stiff ski-boot shell clack.
                    float thud = Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(135f, 68f, Mathf.Clamp01(t * 9f)) * t) * Mathf.Exp(-t * 22f);
                    float clack = Mathf.Sin(2f * Mathf.PI * 410f * t) * Mathf.Exp(-t * 55f) * 0.35f;
                    float snow = lp * Mathf.Exp(-t * 18f) * 0.5f;
                    data[start + i] += (thud * 0.72f + clack + snow) * (h == 0 ? 0.62f : 0.52f);
                }
            }
            return bootStomp = MakeClip("BootStomp", data);
        }

        /// <summary>
        /// Seamless 8-bar (16-beat at ~118 BPM) warm alpine apres-ski lounge groove:
        /// deep four-on-the-floor kick, soft offbeat hat, warm bass progression (Am - F - C - G),
        /// and cheerful accordion/electric-piano alpine chords.
        /// </summary>
        public static AudioClip ApresSkiMusic()
        {
            if (apresSkiMusic) return apresSkiMusic;
            const float bpm = 118f;
            const float beatSec = 60f / bpm;
            const int beats = 16; // 4 bars seamless loop
            float totalSec = beats * beatSec;
            int len = Mathf.RoundToInt(Rate * totalSec);
            var data = new float[len];
            var rng = new System.Random(4242);

            // Am, F, C, G (root Hz and chord triad Hz)
            float[] bassRoot = { 110.00f, 87.31f, 130.81f, 98.00f };
            float[][] chords =
            {
                new[] { 220.00f, 261.63f, 329.63f, 440.00f },
                new[] { 174.61f, 220.00f, 261.63f, 349.23f },
                new[] { 196.00f, 261.63f, 329.63f, 392.00f },
                new[] { 196.00f, 246.94f, 293.66f, 392.00f }
            };
            // Catchy alpine folk-pop melody over 16 eighth-note steps per 2 bars (32 eighth notes total)
            float[] melody =
            {
                440f, 0f, 523.25f, 493.88f, 440f, 392f, 329.63f, 0f,
                349.23f, 0f, 440f, 392f, 349.23f, 329.63f, 261.63f, 0f,
                523.25f, 0f, 587.33f, 523.25f, 493.88f, 440f, 392f, 0f,
                392f, 440f, 493.88f, 0f, 440f, 392f, 329.63f, 0f
            };

            float hatState = 0f;
            for (int i = 0; i < len; i++)
            {
                float t = i / (float)Rate;
                float beatPos = t / beatSec;
                int beatIdx = (int)beatPos;
                float inBeat = beatPos - beatIdx;
                int bar = (beatIdx / 4) % 4;

                // 1) Warm muffled club kick on every beat
                float kickEnv = Mathf.Exp(-inBeat * 13f);
                float kickFreq = Mathf.Lerp(118f, 46f, Mathf.Clamp01(inBeat * 7f));
                float kick = Mathf.Sin(2f * Mathf.PI * kickFreq * inBeat * beatSec) * kickEnv * 0.34f;

                // 2) Soft clap/shaker on offbeats (beats 1 & 3) and eighth-note hat
                float n = (float)(rng.NextDouble() * 2.0 - 1.0);
                hatState += (n - hatState) * 0.45f;
                float hp = n - hatState;
                float offPos = Mathf.Repeat(beatPos + 0.5f, 1f);
                float hat = hp * Mathf.Exp(-offPos * 32f) * 0.08f;
                float clap = (beatIdx % 2 == 1) ? hp * Mathf.Exp(-inBeat * 22f) * 0.11f : 0f;

                // 3) Pumping warm bass on offbeat/groove
                float bFreq = bassRoot[bar];
                float bassEnv = Mathf.Clamp01(inBeat * 6f) * Mathf.Exp(-inBeat * 2.6f);
                float bass = (Mathf.Sin(2f * Mathf.PI * bFreq * t) * 0.7f
                            + Mathf.Sin(4f * Mathf.PI * bFreq * t) * 0.25f) * bassEnv * 0.24f;

                // 4) Warm accordion/pad stabs on the offbeat
                float padEnv = Mathf.Sin(Mathf.Clamp01(offPos * 2.2f) * Mathf.PI) * 0.65f + 0.22f;
                var chord = chords[bar];
                float pad = 0f;
                for (int c = 0; c < chord.Length; c++)
                    pad += Mathf.Sin(2f * Mathf.PI * chord[c] * t) + 0.18f * Mathf.Sin(6f * Mathf.PI * chord[c] * t);
                pad *= padEnv * 0.055f;

                // 5) Bright alpine synth/accordion hook
                int step = Mathf.FloorToInt(beatPos * 2f) % melody.Length;
                float inStep = Mathf.Repeat(beatPos * 2f, 1f);
                float mFreq = melody[step];
                float lead = 0f;
                if (mFreq > 1f)
                {
                    float leadEnv = Mathf.Min(1f, inStep * 14f) * Mathf.Exp(-inStep * 3.8f);
                    // Gentle vibrato like a squeezebox / warm synth lead
                    float vib = 1f + 0.004f * Mathf.Sin(2f * Mathf.PI * 5.2f * t);
                    lead = (Mathf.Sin(2f * Mathf.PI * mFreq * vib * t) * 0.65f
                          + Mathf.Sin(4f * Mathf.PI * mFreq * vib * t) * 0.22f) * leadEnv * 0.14f;
                }

                data[i] = Mathf.Clamp((kick + hat + clap + bass + pad + lead) * 0.92f, -0.95f, 0.95f);
            }

            // Smooth tiny seam fade so loop clicks never happen.
            int seam = Mathf.Min(256, len / 16);
            for (int i = 0; i < seam; i++)
            {
                float u = i / (float)seam;
                data[i] *= u;
                data[len - 1 - i] *= u;
            }
            return apresSkiMusic = MakeClip("ApresSkiMusic", data);
        }
    }
}
