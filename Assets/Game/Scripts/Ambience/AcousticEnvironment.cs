using UnityEngine;

namespace Mountain
{
    /// <summary>
    /// Ground material under a walking boot for realistic village and mountain footsteps.
    /// </summary>
    public enum BootSurface
    {
        Snow = 0,
        Wood = 1,
        Metal = 2
    }

    /// <summary>
    /// Acoustic snow texture class derived from terrain, hardness and air temperature.
    /// Matches the five acoustic regimes in ses-tasarimi.md.
    /// </summary>
    public enum SnowAudioKind
    {
        Groomed = 0,
        Powder = 1,
        Ice = 2,
        Slush = 3,
        Crust = 4
    }

    /// <summary>
    /// Shared environmental acoustics sampled around the listener: alpine temperature,
    /// snowfall and deep-snow muffling, forest wind cover, cold clear night stillness,
    /// and environment-aware reverb parameters (ses-tasarimi.md §5–§6). Pure maths
    /// helpers live here so EditMode tests can verify every curve without a scene.
    /// </summary>
    public static class AcousticEnvironment
    {
        public struct ReverbProfile
        {
            public float DecayTime;         // s (0.15..2.5)
            public float PreDelay;          // s (0..0.08)
            public float WetLevelDb;        // dB (-30..-8)
            public float DecayHfRatio;      // 0.1..1.0 (lower = snow/pine absorbs highs)
            public float RoomLevelDb;       // dB (-100..0)
            public float WetCutoffHz;       // Hz
        }

        public struct Snapshot
        {
            public float TemperatureC;      // °C (-28..+5)
            public float ColdSqueak;        // 0..1 (< -10 °C peaks)
            public float WetSlush;          // 0..1 (warm wet afternoon snow)
            public float SnowfallMuffle;    // 0..1 (snowing / blizzard absorption)
            public float DeepSnowMuffle;    // 0..1 (deep powder absorption)
            public float WorldGain;         // 0..1 external sound gain (snowfall/cabin/helmet)
            public float WorldCutoffHz;     // Hz external low-pass cap
            public float ForestDensity;     // 0..1 spruce/pine canopy cover
            public float VillageWeight;     // 0..1 base area / chalet proximity
            public float CliffProximity;    // 0..1 rock face echo proximity
            public float NightStillness;    // 0..1 ringing silence on cold clear nights
            public float SinkDepth;         // m rider ski/boot sink depth in deep snow
            public bool Indoors;
            public bool InCabin;
            public bool WearingHelmet;
            public bool FirstPerson;
            public ReverbProfile Reverb;

            public static Snapshot Default => new()
            {
                TemperatureC = -5f,
                ColdSqueak = 0.1f,
                WetSlush = 0f,
                SnowfallMuffle = 0f,
                DeepSnowMuffle = 0f,
                WorldGain = 1f,
                WorldCutoffHz = 21000f,
                ForestDensity = 0f,
                VillageWeight = 0f,
                CliffProximity = 0f,
                NightStillness = 0f,
                SinkDepth = 0f,
                Indoors = false,
                InCabin = false,
                WearingHelmet = false,
                FirstPerson = false,
                Reverb = new ReverbProfile
                {
                    DecayTime = 0.45f,
                    PreDelay = 0.005f,
                    WetLevelDb = -21f,
                    DecayHfRatio = 0.35f,
                    RoomLevelDb = -16f,
                    WetCutoffHz = 5000f
                }
            };
        }

        /// <summary>Latest sampled environment state around the listener (updated by WorldSounds).</summary>
        public static Snapshot Current = Snapshot.Default;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => Current = Snapshot.Default;

        /// <summary>
        /// Estimates air/snow temperature in °C from time of day, elevation above the village,
        /// snow hardness and snowfall/wind chill.
        /// Colder at altitude (~ -6.5 °C / 1000 m) and at night/dawn (< -10 °C -> squeaky snow).
        /// </summary>
        public static float EstimateTemperatureC(float hours, float altitudeAboveVillage, float snowHardness,
                                                 float snowPerSecond, float windSpeed)
        {
            float h = SkyState.WrapHour(hours);
            // Smooth alpine diurnal cycle: coldest around 05:00, warmest around 14:30.
            float phase = (h - 14.5f) * (Mathf.PI * 2f / 24f);
            float diurnal = Mathf.Cos(phase); // +1 at 14:30, -1 at 02:30
            float baseTemp = Mathf.Lerp(-9.5f, -0.5f, diurnal * 0.5f + 0.5f);
            float hardnessShift = Mathf.Lerp(2.4f, -4.8f, Mathf.Clamp01(snowHardness));
            float altitudeDrop = Mathf.Max(0f, altitudeAboveVillage) * 0.0065f;
            float stormCool = Mathf.Clamp01(snowPerSecond / 1500f) * 2.0f + Mathf.InverseLerp(4f, 16f, windSpeed) * 1.5f;
            return Mathf.Clamp(baseTemp + hardnessShift - altitudeDrop - stormCool, -28f, 5f);
        }

        /// <summary>
        /// 0..1 squeaky-snow intensity from temperature: negligible above -4 °C, strong below -10 °C
        /// (ses-tasarimi.md §7: crisp high-frequency squeak in cold dry snow).
        /// </summary>
        public static float ColdSqueakFactor(float temperatureC) =>
            Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(-4f, -13f, temperatureC));

        /// <summary>0..1 wet/slushy spring-snow factor when warm and soft.</summary>
        public static float WetSlushFactor(float temperatureC, float snowHardness, float deepPowder)
        {
            float warm = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(-2.5f, 1.5f, temperatureC));
            float soft = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.42f, 0.14f, snowHardness));
            return Mathf.Clamp01(Mathf.Max(warm * 0.85f, soft * 0.9f) * (1f - Mathf.Clamp01(deepPowder) * 0.7f));
        }

        /// <summary>
        /// External world muffling caused by snowfall curtain, deep powder snowpack,
        /// gondola cabin enclosure, or a ski helmet (ses-tasarimi.md §5.3, §5.4, §6).
        /// </summary>
        public static void ComputeWorldMuffle(float snowPerSecond, float deepPowder, float sinkDepth,
                                              bool inCabin, bool wearingHelmet, bool firstPerson, bool indoors,
                                              out float worldGain, out float worldCutoffHz,
                                              out float snowfallMuffle, out float deepSnowMuffle)
        {
            snowfallMuffle = indoors ? 0f : Mathf.Clamp01(snowPerSecond / 1200f);
            float sunk = Mathf.Clamp01(sinkDepth / 0.45f);
            deepSnowMuffle = indoors ? 0f : Mathf.Clamp01(Mathf.Max(deepPowder * 0.75f, sunk));

            float gainDb = 0f;
            float cutoff = 21000f;

            // Snowfall & blizzard: -4 dB and low-pass 5 kHz (down to ~3.8 kHz in heavy blizzard).
            if (snowfallMuffle > 0.001f)
            {
                gainDb -= 4.0f * snowfallMuffle;
                cutoff = Mathf.Min(cutoff, Mathf.Lerp(16000f, 4200f, snowfallMuffle));
            }

            // Deep untracked snowpack absorbs high reflections and hushes the world.
            if (deepSnowMuffle > 0.001f)
            {
                gainDb -= 2.4f * deepSnowMuffle;
                cutoff = Mathf.Min(cutoff, Mathf.Lerp(15000f, 5200f, deepSnowMuffle));
            }

            // Gondola cabin: exterior -12 dB and low-pass 1.5 kHz (ses-tasarimi.md §6).
            if (inCabin)
            {
                gainDb -= 12f;
                cutoff = Mathf.Min(cutoff, 1500f);
            }

            // Ski helmet: exterior -3 dB and softened top-end (full in FPV, half in 3rd person).
            if (wearingHelmet)
            {
                float helmetScale = firstPerson ? 1f : 0.45f;
                gainDb -= 3.0f * helmetScale;
                cutoff = Mathf.Min(cutoff, Mathf.Lerp(18000f, 8200f, helmetScale));
            }

            worldGain = DbToLinear(gainDb);
            worldCutoffHz = Mathf.Clamp(cutoff, 900f, 21000f);
        }

        /// <summary>
        /// 0..1 intensity of "ringing silence on cold clear nights": peaks outdoors at night under
        /// a clear starlit sky, calm air, zero snowfall and sub-zero cold.
        /// </summary>
        public static float ComputeColdNightStillness(float night, float clearness, float temperatureC,
                                                      float windSpeed, float snowPerSecond,
                                                      bool indoors, bool inCabin)
        {
            if (indoors || inCabin) return 0f;
            float dark = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.55f, 0.92f, night));
            float clear = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.60f, 0.92f, clearness));
            float cold = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(-4f, -11f, temperatureC));
            float calm = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(1.2f, 4.5f, windSpeed));
            float dry = 1f - Mathf.Clamp01(snowPerSecond / 150f);
            return Mathf.Clamp01(dark * clear * cold * calm * dry);
        }

        /// <summary>How much the cold-night ringing silence is felt at a given rider speed.</summary>
        public static float StillnessPresence(float stillness, float riderSpeed)
        {
            float quiet = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.8f, 6.5f, riderSpeed));
            return Mathf.Clamp01(stillness * quiet);
        }

        /// <summary>
        /// Computes alpine acoustic reverb parameters from environment weights and snowfall
        /// (ses-tasarimi.md §6: open slope is dry, forest mid-decay, cliffs echo, cabin tight,
        /// fresh snowfall multiplies decay by 0.6 and trims wet by -3 dB).
        /// </summary>
        public static ReverbProfile ComputeReverbProfile(float forestDensity, float cliffProximity,
                                                         float villageWeight, float snowfallMuffle,
                                                         float deepSnowMuffle, bool inCabin, bool indoors)
        {
            if (inCabin)
            {
                return new ReverbProfile
                {
                    DecayTime = 0.22f,
                    PreDelay = 0.003f,
                    WetLevelDb = -10f,
                    DecayHfRatio = 0.80f,
                    RoomLevelDb = -8f,
                    WetCutoffHz = 6500f
                };
            }

            if (indoors)
            {
                return new ReverbProfile
                {
                    DecayTime = 0.55f,
                    PreDelay = 0.008f,
                    WetLevelDb = -12f,
                    DecayHfRatio = 0.60f,
                    RoomLevelDb = -10f,
                    WetCutoffHz = 6000f
                };
            }

            // Open slope baseline (above treeline): snow absorbs sound -> dry.
            float decay = 0.45f;
            float preDelay = 0.005f;
            float wetDb = -21f;
            float hfRatio = 0.35f;
            float wetCut = 5500f;

            // Blend spruce/pine forest (trunks reflect, pine needles filter highs at ~4 kHz).
            float forest = Mathf.Clamp01(forestDensity);
            if (forest > 0.01f)
            {
                decay = Mathf.Lerp(decay, 1.10f, forest);
                preDelay = Mathf.Lerp(preDelay, 0.018f, forest);
                wetDb = Mathf.Lerp(wetDb, -14f, forest);
                hfRatio = Mathf.Lerp(hfRatio, 0.48f, forest);
                wetCut = Mathf.Lerp(wetCut, 4000f, forest);
            }

            // Blend village / base area building reflections.
            float village = Mathf.Clamp01(villageWeight);
            if (village > 0.01f)
            {
                decay = Mathf.Lerp(decay, 0.80f, village);
                preDelay = Mathf.Lerp(preDelay, 0.010f, village);
                wetDb = Mathf.Lerp(wetDb, -14f, village);
                hfRatio = Mathf.Lerp(hfRatio, 0.58f, village);
                wetCut = Mathf.Lerp(wetCut, 6500f, village);
            }

            // Blend valley / rock cliff reflection (strongest, clearest pre-delayed echo).
            float cliff = Mathf.Clamp01(cliffProximity);
            if (cliff > 0.01f)
            {
                decay = Mathf.Lerp(decay, 1.85f, cliff);
                preDelay = Mathf.Lerp(preDelay, 0.055f, cliff);
                wetDb = Mathf.Lerp(wetDb, -14f, cliff);
                hfRatio = Mathf.Lerp(hfRatio, 0.78f, cliff);
                wetCut = Mathf.Lerp(wetCut, 8000f, cliff);
            }

            // Fresh falling snow and deep powder absorb acoustic energy (ses-tasarimi.md §6: decay * 0.6, wet -3 dB).
            float snowAbsorb = Mathf.Clamp01(Mathf.Max(snowfallMuffle, deepSnowMuffle * 0.5f));
            decay *= Mathf.Lerp(1f, 0.60f, snowAbsorb);
            wetDb -= 3.0f * snowAbsorb;
            hfRatio *= Mathf.Lerp(1f, 0.72f, snowAbsorb);

            return new ReverbProfile
            {
                DecayTime = Mathf.Clamp(decay, 0.15f, 2.5f),
                PreDelay = Mathf.Clamp(preDelay, 0f, 0.08f),
                WetLevelDb = Mathf.Clamp(wetDb, -30f, -8f),
                DecayHfRatio = Mathf.Clamp(hfRatio, 0.15f, 0.95f),
                RoomLevelDb = Mathf.Clamp(wetDb + 4f, -26f, -4f),
                WetCutoffHz = Mathf.Clamp(wetCut, 1500f, 10000f)
            };
        }

        /// <summary>
        /// Classifies the walking surface under a boot (snow, wood or metal) using indoor state,
        /// collider/parent names and renderer material names (no allocations).
        /// </summary>
        public static BootSurface ClassifyBootSurface(bool indoors, string colliderName, string parentName, string materialName)
        {
            if (ContainsAny(materialName, "steel", "metal", "iron", "grate", "rail")
                || ContainsAny(colliderName, "steel", "metal", "iron", "grate", "stair", "catwalk", "platform", "ramp")
                || ContainsAny(parentName, "lift", "gondola", "chair", "tower", "rail", "metal"))
            {
                if (!ContainsAny(materialName, "wood", "plank", "timber", "deck", "beam")
                    && !ContainsAny(colliderName, "snow"))
                    return BootSurface.Metal;
            }

            if (indoors
                || ContainsAny(materialName, "wood", "plank", "timber", "deck", "beam", "board", "floor", "parq", "door")
                || ContainsAny(colliderName, "deck", "wood", "plank", "terrace", "porch", "balcony", "floor", "bridge", "chalet"))
                return BootSurface.Wood;

            return BootSurface.Snow;
        }

        /// <summary>Convenience runtime overload inspecting a Unity Collider without allocating.</summary>
        public static BootSurface ClassifyBootSurface(bool indoors, Collider ground)
        {
            if (!ground) return indoors ? BootSurface.Wood : BootSurface.Snow;
            string colName = ground.name;
            string parentName = ground.transform.parent ? ground.transform.parent.name : null;
            string matName = null;
            if (ground.TryGetComponent<MeshRenderer>(out var mr) && mr.sharedMaterial)
                matName = mr.sharedMaterial.name;
            return ClassifyBootSurface(indoors, colName, parentName, matName);
        }

        /// <summary>Computes nearest cliff proximity 0..1 around an XZ world coordinate.</summary>
        public static float CliffProximityAt(float x, float z)
        {
            var cliffs = Cliffs.Current;
            if (cliffs == null || cliffs.Length == 0) return 0f;
            float bestSq = 85f * 85f;
            float bestHeight = 0f;
            for (int i = 0; i < cliffs.Length; i++)
            {
                float dx = cliffs[i].Position.x - x;
                float dz = cliffs[i].Position.y - z;
                float d2 = dx * dx + dz * dz;
                if (d2 < bestSq)
                {
                    bestSq = d2;
                    bestHeight = cliffs[i].Height;
                }
            }
            if (bestHeight <= 0f) return 0f;
            float dist = Mathf.Sqrt(bestSq);
            float prox = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(18f, 85f, dist));
            return Mathf.Clamp01(prox * Mathf.InverseLerp(3f, 14f, bestHeight));
        }

        /// <summary>Converts decibels to linear amplitude gain.</summary>
        public static float DbToLinear(float db) => db <= -80f ? 0f : Mathf.Pow(10f, db / 20f);

        static bool ContainsAny(string text, params string[] needles)
        {
            if (string.IsNullOrEmpty(text)) return false;
            for (int i = 0; i < needles.Length; i++)
                if (text.IndexOf(needles[i], System.StringComparison.OrdinalIgnoreCase) >= 0)
                    return true;
            return false;
        }
    }
}
