using UnityEngine;

namespace Mountain
{
    public enum TimeOfDay { Sunrise, Day, Sunset, Night }
    public enum Weather { Clear, Cloudy, Snowing, Blizzard, Foggy }

    /// <summary>Weather-driven modifiers, smoothed independently of the sun/moon clock.</summary>
    public struct WeatherProfile
    {
        public float Light, Grey, FogStart, FogEnd, SnowPerSecond, WindSpeed, SnowFriction;
        public float OvercastBlend, SnowSoften;
        public float FlatLight, Whiteout, PeakCloudCover, TemperatureOffsetC;

        public static WeatherProfile For(Weather weather) => weather switch
        {
            Weather.Clear => new() { Light = 1f, Grey = 0f, FogStart = 600f, FogEnd = 3900f, SnowPerSecond = 0f, WindSpeed = 1f, SnowFriction = 1f, OvercastBlend = 0f, SnowSoften = 0f, FlatLight = 0f, Whiteout = 0f, PeakCloudCover = 0.12f, TemperatureOffsetC = 0f },
            Weather.Cloudy => new() { Light = 0.5f, Grey = 0.65f, FogStart = 300f, FogEnd = 2100f, SnowPerSecond = 0f, WindSpeed = 4f, SnowFriction = 1f, OvercastBlend = 0.5f, SnowSoften = 0f, FlatLight = 0.72f, Whiteout = 0.08f, PeakCloudCover = 0.78f, TemperatureOffsetC = -0.5f },
            Weather.Snowing => new() { Light = 0.48f, Grey = 0.7f, FogStart = 45f, FogEnd = 420f, SnowPerSecond = 800f, WindSpeed = 4f, SnowFriction = 1.25f, OvercastBlend = 0f, SnowSoften = 1f, FlatLight = 0.80f, Whiteout = 0.30f, PeakCloudCover = 0.88f, TemperatureOffsetC = -2.5f },
            Weather.Blizzard => new() { Light = 0.28f, Grey = 0.88f, FogStart = 6f, FogEnd = 130f, SnowPerSecond = 1500f, WindSpeed = 14f, SnowFriction = 1.35f, OvercastBlend = 0f, SnowSoften = 1f, FlatLight = 0.96f, Whiteout = 0.90f, PeakCloudCover = 1.0f, TemperatureOffsetC = -6.5f },
            _ => new() { Light = 0.55f, Grey = 0.82f, FogStart = 5f, FogEnd = 105f, SnowPerSecond = 0f, WindSpeed = 1f, SnowFriction = 1.05f, OvercastBlend = 0.5f, SnowSoften = 0f, FlatLight = 0.86f, Whiteout = 0.45f, PeakCloudCover = 0.92f, TemperatureOffsetC = -1.2f }
        };

        public static WeatherProfile Lerp(in WeatherProfile a, in WeatherProfile b, float t) => new()
        {
            Light = Mathf.Lerp(a.Light, b.Light, t),
            Grey = Mathf.Lerp(a.Grey, b.Grey, t),
            FogStart = Mathf.Lerp(a.FogStart, b.FogStart, t),
            FogEnd = Mathf.Lerp(a.FogEnd, b.FogEnd, t),
            SnowPerSecond = Mathf.Lerp(a.SnowPerSecond, b.SnowPerSecond, t),
            WindSpeed = Mathf.Lerp(a.WindSpeed, b.WindSpeed, t),
            SnowFriction = Mathf.Lerp(a.SnowFriction, b.SnowFriction, t),
            OvercastBlend = Mathf.Lerp(a.OvercastBlend, b.OvercastBlend, t),
            SnowSoften = Mathf.Lerp(a.SnowSoften, b.SnowSoften, t),
            FlatLight = Mathf.Lerp(a.FlatLight, b.FlatLight, t),
            Whiteout = Mathf.Lerp(a.Whiteout, b.Whiteout, t),
            PeakCloudCover = Mathf.Lerp(a.PeakCloudCover, b.PeakCloudCover, t),
            TemperatureOffsetC = Mathf.Lerp(a.TemperatureOffsetC, b.TemperatureOffsetC, t)
        };
    }

    /// <summary>
    /// Continuous 24-hour clock that ticks while playing and smoothly fast-forwards
    /// along the day arc to the next key hour (sunrise, day, sunset, night) when requested.
    /// </summary>
    public struct DayClock
    {
        public const float DefaultDayDurationSeconds = 24f * 60f;   // 24 real minutes per mountain day
        public const float DefaultFastForwardSeconds = 2.5f;        // smooth T-key sweep

        public float Hours;
        public int DayIndex;
        public bool FastForwarding;
        float ffStart, ffSpan, ffElapsed, ffDuration;
        int ffStartDay;
        TimeOfDay ffTargetTime;

        public TimeOfDay NearestTime => SkyState.NearestTimeOfDay(Hours);

        /// <summary>Target key time while fast-forwarding, otherwise the nearest time of day.</summary>
        public TimeOfDay EffectiveTime => FastForwarding ? ffTargetTime : NearestTime;

        public static DayClock At(float hours) => new() { Hours = SkyState.WrapHour(hours) };
        public static DayClock At(TimeOfDay time) => At(SkyState.HourOf(time));

        public void Snap(float hours)
        {
            Hours = SkyState.WrapHour(hours);
            FastForwarding = false;
            ffElapsed = 0f;
            ffTargetTime = NearestTime;
        }

        public void Snap(TimeOfDay time)
        {
            Hours = SkyState.HourOf(time);
            FastForwarding = false;
            ffElapsed = 0f;
            ffTargetTime = time;
        }

        /// <summary>Smoothly fast-forwards forward along the 24h clock to the next key time.</summary>
        public TimeOfDay FastForwardNext(float durationSeconds = DefaultFastForwardSeconds)
        {
            float anchor = FastForwarding ? SkyState.WrapHour(ffStart + ffSpan) : Hours;
            var next = SkyState.NextKeyTime(anchor);
            FastForwardTo(next, durationSeconds);
            return next;
        }

        /// <summary>Smoothly fast-forwards forward along the 24h clock to a key time.</summary>
        public void FastForwardTo(TimeOfDay target, float durationSeconds = DefaultFastForwardSeconds)
        {
            float targetHour = SkyState.HourOf(target);
            float signed = SkyState.SignedDelta(Hours, targetHour);
            if (Mathf.Abs(signed) < 0.05f)
            {
                Snap(target);
                return;
            }
            FastForwardToHour(targetHour, durationSeconds);
            ffTargetTime = target;
        }

        /// <summary>Smoothly fast-forwards forward along the 24h clock to any target hour 0..24.</summary>
        public void FastForwardToHour(float targetHour, float durationSeconds = DefaultFastForwardSeconds)
        {
            float target = SkyState.WrapHour(targetHour);
            float span = SkyState.ForwardDelta(Hours, target);
            if (durationSeconds <= 1e-4f || span <= 1e-4f)
            {
                Snap(target);
                return;
            }
            ffStart = Hours;
            ffStartDay = DayIndex;
            ffSpan = span;
            ffElapsed = 0f;
            ffDuration = durationSeconds;
            ffTargetTime = SkyState.NearestTimeOfDay(target);
            FastForwarding = true;
        }

        /// <summary>Advances either the fast-forward sweep or the normal day clock by dt seconds.</summary>
        public void Step(float dt, float dayDurationSeconds = DefaultDayDurationSeconds, bool running = true)
        {
            if (dt <= 0f) return;
            if (FastForwarding)
            {
                ffElapsed += dt;
                if (ffElapsed >= ffDuration)
                {
                    float total = ffStart + ffSpan;
                    DayIndex = ffStartDay + Mathf.FloorToInt(total / SkyState.DayHours);
                    Hours = SkyState.WrapHour(total);
                    FastForwarding = false;
                    float extra = ffElapsed - ffDuration;
                    if (running && extra > 0f && dayDurationSeconds > 0f)
                    {
                        float next = Hours + extra * (SkyState.DayHours / dayDurationSeconds);
                        if (next >= SkyState.DayHours) DayIndex += Mathf.FloorToInt(next / SkyState.DayHours);
                        Hours = SkyState.WrapHour(next);
                    }
                    return;
                }
                float u = ffElapsed / ffDuration;
                float eased = u * u * (3f - 2f * u);
                float swept = ffStart + ffSpan * eased;
                DayIndex = ffStartDay + Mathf.FloorToInt(swept / SkyState.DayHours);
                Hours = SkyState.WrapHour(swept);
                return;
            }
            if (!running || dayDurationSeconds <= 0f) return;
            float advanced = Hours + dt * (SkyState.DayHours / dayDurationSeconds);
            if (advanced >= SkyState.DayHours) DayIndex += Mathf.FloorToInt(advanced / SkyState.DayHours);
            Hours = SkyState.WrapHour(advanced);
        }
    }

    /// <summary>Everything the time of day and the weather decide. No scene needed.</summary>
    public struct SkyState
    {
        public const float DayHours = 24f;
        public const float SunriseHour = 7.5f;      // 07:30
        public const float DayHour = 12f;           // 12:00
        public const float SunsetHour = 16.75f;     // 16:45
        public const float NightHour = 22f;         // 22:00

        // Sun & moon horizon crossings (calibrated to hit exact baked keyframe elevations at 07:30, 12:00, 16:45, 22:00).
        public const float SunHorizonRise = 6.53f;      // ~06:32
        public const float SunHorizonSet = 17.4484f;    // ~17:27
        public const float MoonHorizonRise = 17.55f;    // ~17:33
        public const float MoonHorizonSet = 6.43f;      // ~06:26

        public Color Sun, Ambient, Sky;
        public float SunIntensity, SunElevation, SunAzimuth, ShadowStrength;
        public float FogStart, FogEnd;
        public float SnowPerSecond, WindSpeed, SnowFriction;    // friction is a multiplier
        public float SnowHardness;                              // 0 soft and wet .. 1 frozen hard
        public float Night;                                     // 0 day .. 1 night
        public Vector4 Hour;                                    // how much of sunrise, day, sunset, night
        public float Exposure, Contrast, Saturation;            // URP ColorAdjustments
        public float Temperature, Tint;                         // URP WhiteBalance
        public Color ShadowTone, HighlightTone;                 // URP SplitToning
        public float ToneBalance, BloomIntensity;

        // Continuous cycle extensions.
        public float Hours;                                     // 0..24 clock hour
        public float Stars;                                     // 0..1 star/Milky Way visibility before weather
        public float DiscVisibility;                            // 0..1 celestial disc visibility near horizon
        public float SunVisibility;                             // 0..1 daytime sun visibility (flare/shafts/sparkles)
        public float DirectShadowStrength;                      // 0..1 effective directional shadow strength
        public float ShadowSoftness;                            // 0 crisp .. 1 fully soft/diffuse

        // Alpine realism extensions (Section C).
        public float BaseAirTempC;                              // air temperature (C) at 1600 m reference elevation
        public float ValleyInversion;                           // 0..1 morning valley fog / cloud inversion
        public float FlatLight;                                 // 0..1 diffuse shadowless overcast flat light
        public float Whiteout;                                  // 0..1 storm/blizzard whiteout visibility collapse
        public float PeakCloudCover;                            // 0..1 cloud wreaths wrapping mountain peaks
        public float Alpenglow;                                 // 0..1 pink/coral peak glow at sunset & dawn
        public Color AlpenglowColor;                            // alpenglow tint applied to sky & distant peaks
        public float SunHalo;                                   // 0..1 22-degree ice-crystal halo on cold days
        public float SunDogStrength;                            // 0..1 parhelia (sun dogs) flanking a low icy sun
        public float MoonPhase;                                 // 0..1 lunar cycle (0 = new, 0.5 = full)
        public float MoonIllumination;                          // 0..1 fraction of lunar disc illuminated
        public bool IsMoon;                                     // true while moon owns the directional disc

        public static string Name(TimeOfDay time) => time switch
        {
            TimeOfDay.Sunrise => GameSettings.T("Gün doğumu", "Sunrise"), TimeOfDay.Day => GameSettings.T("Gündüz", "Day"),
            TimeOfDay.Sunset => GameSettings.T("Gün batımı", "Sunset"), _ => GameSettings.T("Gece", "Night")
        };

        public static string Name(Weather weather) => weather switch
        {
            Weather.Clear => GameSettings.T("Açık", "Clear"), Weather.Cloudy => GameSettings.T("Bulutlu", "Cloudy"), Weather.Snowing => GameSettings.T("Kar yağışlı", "Snowing"),
            Weather.Blizzard => GameSettings.T("Tipi", "Blizzard"), _ => GameSettings.T("Sisli", "Foggy")
        };

        public static float WrapHour(float hours)
        {
            float h = hours % DayHours;
            if (h < 0f) h += DayHours;
            return h >= DayHours ? 0f : h;
        }

        public static float HourOf(TimeOfDay time) => time switch
        {
            TimeOfDay.Sunrise => SunriseHour,
            TimeOfDay.Day => DayHour,
            TimeOfDay.Sunset => SunsetHour,
            _ => NightHour
        };

        /// <summary>Nearest discrete phase for a continuous 0..24 hour.</summary>
        public static TimeOfDay NearestTimeOfDay(float hours)
        {
            float h = WrapHour(hours);
            if (h >= 6f && h < 9.5f) return TimeOfDay.Sunrise;
            if (h >= 9.5f && h < 15f) return TimeOfDay.Day;
            if (h >= 15f && h < 18.25f) return TimeOfDay.Sunset;
            return TimeOfDay.Night;
        }

        /// <summary>Forward clock distance in [0, 24) from one hour to another.</summary>
        public static float ForwardDelta(float fromHour, float toHour)
        {
            float d = WrapHour(toHour) - WrapHour(fromHour);
            if (Mathf.Abs(d) < 1e-4f) return 0f;
            return d < 0f ? d + DayHours : d;
        }

        /// <summary>Shortest signed clock difference in (-12, 12] from fromHour to toHour.</summary>
        public static float SignedDelta(float fromHour, float toHour)
        {
            float d = WrapHour(toHour) - WrapHour(fromHour);
            if (d > 12f) d -= DayHours;
            else if (d <= -12f) d += DayHours;
            return d;
        }

        /// <summary>Next key time strictly further than minLeadHours forward on the 24h clock.</summary>
        public static TimeOfDay NextKeyTime(float hours, float minLeadHours = 0.25f)
        {
            float h = WrapHour(hours);
            var best = TimeOfDay.Sunrise;
            float bestDelta = float.MaxValue;
            for (int i = 0; i < 4; i++)
            {
                var candidate = (TimeOfDay)i;
                float delta = ForwardDelta(h, HourOf(candidate));
                if (delta <= minLeadHours) delta += DayHours;
                if (delta < bestDelta)
                {
                    bestDelta = delta;
                    best = candidate;
                }
            }
            return best;
        }

        public static string FormatClock(float hours)
        {
            float h = WrapHour(hours);
            int totalMinutes = Mathf.FloorToInt(h * 60f) % (24 * 60);
            return $"{totalMinutes / 60:00}:{totalMinutes % 60:00}";
        }

        readonly struct KeyFrame
        {
            public readonly float HourOfDay;
            public readonly Color Sun, Ambient, Sky;
            public readonly float SunIntensity, Night, SnowHardness, HazeScale;
            public readonly Vector4 HourMix;
            public readonly float Exposure, Contrast, Saturation, Temperature, Tint;
            public readonly Color ShadowTone, HighlightTone;
            public readonly float ToneBalance, BloomIntensity;

            public KeyFrame(float hourOfDay, Color sun, float intensity, Color ambient, Color sky,
                            float night, float snowHardness, float hazeScale, Vector4 hourMix,
                            float exposure, float contrast, float saturation, float temperature, float tint,
                            Color shadowTone, Color highlightTone, float toneBalance, float bloomIntensity)
            {
                HourOfDay = hourOfDay;
                Sun = sun; SunIntensity = intensity; Ambient = ambient; Sky = sky;
                Night = night; SnowHardness = snowHardness; HazeScale = hazeScale; HourMix = hourMix;
                Exposure = exposure; Contrast = contrast; Saturation = saturation;
                Temperature = temperature; Tint = tint;
                ShadowTone = shadowTone; HighlightTone = highlightTone;
                ToneBalance = toneBalance; BloomIntensity = bloomIntensity;
            }
        }

        // Chronological 24-hour key frames anchored on the exact 4 original looks (07:30, 12:00, 16:45, 22:00)
        // with crisp alpine morning/afternoon and cool cobalt dawn/dusk blue hours between them.
        static readonly KeyFrame[] Frames =
        {
            // 05:00 — Pre-dawn deep night (coldest snow before dawn)
            new(5.0f, new(0.55f, 0.68f, 1f), 0.32f, new(0.13f, 0.18f, 0.32f), new(0.045f, 0.075f, 0.16f),
                1f, 0.90f, 0.94f, new(0f, 0f, 0f, 1f),
                0.24f, 16f, 6f, -14f, -2f, new(0.36f, 0.44f, 0.62f), new(0.66f, 0.54f, 0.40f), 35f, 0.68f),

            // 06:15 — Dawn blue hour (crisp cobalt-indigo twilight before sunrise)
            new(6.25f, new(0.62f, 0.70f, 0.96f), 0.24f, new(0.24f, 0.30f, 0.49f), new(0.24f, 0.31f, 0.52f),
                0.56f, 0.86f, 0.90f, new(0.30f, 0f, 0f, 0.70f),
                0.22f, 13f, 9f, -9f, 2f, new(0.37f, 0.44f, 0.64f), new(0.66f, 0.55f, 0.46f), 24f, 0.60f),

            // 06:50 — First light (sun clears the horizon, rose-lavender sky over blue snow)
            new(6.83f, new(1f, 0.58f, 0.36f), 0.65f, new(0.35f, 0.37f, 0.55f), new(0.68f, 0.55f, 0.58f),
                0.16f, 0.82f, 0.90f, new(0.80f, 0f, 0f, 0.20f),
                0.21f, 12f, 10f, 4f, 5f, new(0.40f, 0.45f, 0.64f), new(0.68f, 0.56f, 0.45f), 18f, 0.58f),

            // 07:30 — Sunrise key frame (exact original Sunrise look)
            new(SunriseHour, new(1f, 0.66f, 0.42f), 0.95f, new(0.44f, 0.43f, 0.58f), new(0.94f, 0.72f, 0.64f),
                0f, 0.78f, 0.90f, new(1f, 0f, 0f, 0f),
                0.2f, 11f, 10f, 11f, 6f, new(0.42f, 0.46f, 0.64f), new(0.68f, 0.56f, 0.44f), 15f, 0.56f),

            // 09:30 — Crisp alpine morning
            new(9.5f, new(1f, 0.90f, 0.78f), 1.10f, new(0.45f, 0.53f, 0.68f), new(0.68f, 0.76f, 0.88f),
                0f, 0.60f, 0.96f, new(0.15f, 0.85f, 0f, 0f),
                0.19f, 12.5f, 7f, 0f, 0.5f, new(0.44f, 0.50f, 0.63f), new(0.62f, 0.57f, 0.49f), 23f, 0.38f),

            // 12:00 — Day key frame (exact original Day look)
            new(DayHour, new(1f, 0.95f, 0.86f), 1.15f, new(0.45f, 0.55f, 0.7f), new(0.62f, 0.75f, 0.9f),
                0f, 0.42f, 1f, new(0f, 1f, 0f, 0f),
                0.18f, 13f, 6f, -3f, -1f, new(0.45f, 0.51f, 0.62f), new(0.60f, 0.57f, 0.51f), 25f, 0.32f),

            // 14:45 — Bright winter afternoon, slight warmth and softening snow
            new(14.75f, new(1f, 0.85f, 0.68f), 1.08f, new(0.44f, 0.50f, 0.66f), new(0.71f, 0.71f, 0.80f),
                0f, 0.30f, 0.96f, new(0f, 0.80f, 0.20f, 0f),
                0.19f, 13.5f, 8f, 4f, 2f, new(0.43f, 0.48f, 0.62f), new(0.64f, 0.56f, 0.47f), 20f, 0.42f),

            // 16:45 — Sunset key frame (exact original Sunset look)
            new(SunsetHour, new(1f, 0.47f, 0.24f), 1f, new(0.4f, 0.34f, 0.52f), new(0.87f, 0.51f, 0.41f),
                0f, 0.22f, 0.90f, new(0f, 0f, 1f, 0f),
                0.2f, 15f, 14f, 18f, 9f, new(0.38f, 0.42f, 0.62f), new(0.72f, 0.53f, 0.38f), 10f, 0.62f),

            // 17:25 — Civil dusk (alpenglow softening into violet-rose as sun drops behind ridges)
            new(17.42f, new(0.96f, 0.40f, 0.28f), 0.45f, new(0.29f, 0.28f, 0.48f), new(0.50f, 0.35f, 0.48f),
                0.28f, 0.36f, 0.89f, new(0f, 0f, 0.72f, 0.28f),
                0.21f, 15f, 12f, 4f, 6f, new(0.37f, 0.42f, 0.63f), new(0.70f, 0.53f, 0.39f), 16f, 0.64f),

            // 17:55 — Dusk blue hour (deep twilight blue snow, warm village & piste lamps glowing)
            new(17.92f, new(0.58f, 0.68f, 0.98f), 0.26f, new(0.21f, 0.26f, 0.45f), new(0.20f, 0.27f, 0.49f),
                0.65f, 0.54f, 0.90f, new(0f, 0f, 0.30f, 0.70f),
                0.22f, 15.5f, 10f, -10f, 2f, new(0.36f, 0.43f, 0.64f), new(0.67f, 0.54f, 0.40f), 26f, 0.66f),

            // 19:15 — Early alpine night (stars out, snow refreezing)
            new(19.25f, new(0.55f, 0.68f, 1f), 0.32f, new(0.13f, 0.18f, 0.32f), new(0.045f, 0.075f, 0.16f),
                1f, 0.76f, 0.94f, new(0f, 0f, 0f, 1f),
                0.24f, 16f, 6f, -14f, -2f, new(0.36f, 0.44f, 0.62f), new(0.66f, 0.54f, 0.40f), 35f, 0.68f),

            // 22:00 — Night key frame (exact original Night look)
            new(NightHour, new(0.55f, 0.68f, 1f), 0.32f, new(0.13f, 0.18f, 0.32f), new(0.045f, 0.075f, 0.16f),
                1f, 0.88f, 0.94f, new(0f, 0f, 0f, 1f),
                0.24f, 16f, 6f, -14f, -2f, new(0.36f, 0.44f, 0.62f), new(0.66f, 0.54f, 0.40f), 35f, 0.68f)
        };

        public static SkyState Compose(TimeOfDay time, Weather weather) =>
            Compose(HourOf(time), WeatherProfile.For(weather), AlpineAtmosphere.DefaultMoonPhase);

        public static SkyState Compose(float hours, Weather weather) =>
            Compose(hours, WeatherProfile.For(weather), AlpineAtmosphere.DefaultMoonPhase);

        public static SkyState Compose(float hours, in WeatherProfile weather) =>
            Compose(hours, weather, AlpineAtmosphere.DefaultMoonPhase);

        public static SkyState Compose(float hours, in WeatherProfile weather, float moonPhase)
        {
            float h = WrapHour(hours);
            float phase = Mathf.Repeat(moonPhase, 1f);
            float moonIllum = AlpineAtmosphere.MoonIlluminationForPhase(phase);
            SampleFrames(h, out var a, out var b, out float t);

            EvaluateArc(h, out float elev, out float azim, out float discVis, out float sunVis, out bool isMoon);
            // Smoothly fade direct sun/moon intensity down to zero as the disc dips to the horizon,
            // so the directional light switches cleanly between sun and moon in the dark twilight gap.
            float elevIntensity = SmoothRange(0.2f, 5.5f, elev);
            // At night, moonlight scales naturally with lunar phase (new moon dim, full moon 1.0x).
            float moonLightScale = isMoon ? Mathf.Lerp(0.28f, 1f, moonIllum) : 1f;

            var s = new SkyState
            {
                Hours = h,
                Sun = Color.Lerp(a.Sun, b.Sun, t),
                SunIntensity = Mathf.Lerp(a.SunIntensity, b.SunIntensity, t) * elevIntensity * moonLightScale,
                SunElevation = elev,
                SunAzimuth = azim,
                Ambient = Color.Lerp(a.Ambient, b.Ambient, t),
                Sky = Color.Lerp(a.Sky, b.Sky, t),
                Night = Mathf.Lerp(a.Night, b.Night, t),
                Hour = Vector4.Lerp(a.HourMix, b.HourMix, t),
                Exposure = Mathf.Lerp(a.Exposure, b.Exposure, t),
                Contrast = Mathf.Lerp(a.Contrast, b.Contrast, t),
                Saturation = Mathf.Lerp(a.Saturation, b.Saturation, t),
                Temperature = Mathf.Lerp(a.Temperature, b.Temperature, t),
                Tint = Mathf.Lerp(a.Tint, b.Tint, t),
                ShadowTone = Color.Lerp(a.ShadowTone, b.ShadowTone, t),
                HighlightTone = Color.Lerp(a.HighlightTone, b.HighlightTone, t),
                ToneBalance = Mathf.Lerp(a.ToneBalance, b.ToneBalance, t),
                BloomIntensity = Mathf.Lerp(a.BloomIntensity, b.BloomIntensity, t),
                DiscVisibility = discVis,
                SunVisibility = sunVis,
                MoonPhase = phase,
                MoonIllumination = moonIllum,
                IsMoon = isMoon
            };

            float light = weather.Light;
            float grey = weather.Grey;
            float haze = Mathf.Lerp(a.HazeScale, b.HazeScale, t);

            s.SunIntensity *= light;
            s.ShadowStrength = light * light;                    // weather clearness (under cloud shadows all but vanish)
            // High midday sun casts crisp shadows; low dawn/dusk sun and moonlight soften them,
            // and near the horizon shadows dissolve cleanly into diffuse twilight light.
            float elevCrisp = Mathf.Lerp(0.72f, 0.88f, Mathf.InverseLerp(6f, 38f, elev));
            float horizonShadow = SmoothRange(1f, 7f, elev);
            s.DirectShadowStrength = s.ShadowStrength * Mathf.Lerp(elevCrisp, 0.18f, isMoon ? 1f : s.Night) * horizonShadow;
            s.ShadowSoftness = 1f - s.DirectShadowStrength;

            // Darker new-moon nights reveal slightly richer starfields; full moon matches legacy 1.0x.
            float starBoost = Mathf.Lerp(1.16f, 1f, moonIllum);
            s.Stars = Mathf.Clamp01(SmoothRange(0.32f, 0.90f, s.Night) * starBoost);
            s.Sky = Greyed(s.Sky, grey);
            s.Ambient = Greyed(s.Ambient, grey * 0.6f);
            s.FogStart = weather.FogStart * haze;
            s.FogEnd = weather.FogEnd * haze;
            s.SnowPerSecond = weather.SnowPerSecond;
            s.WindSpeed = weather.WindSpeed;
            s.SnowFriction = weather.SnowFriction;

            // Alpine atmosphere fields: diurnal temperature, valley inversion, flat light,
            // whiteout, peak clouds, sunset/dawn alpenglow, and 22-degree ice halo / sun dogs.
            s.BaseAirTempC = AlpineAtmosphere.BaseAirTemperatureC(h, weather.TemperatureOffsetC);
            s.ValleyInversion = AlpineAtmosphere.EvaluateValleyInversion(h, weather);
            s.FlatLight = weather.FlatLight * (1f - s.Night * 0.65f);
            s.Whiteout = weather.Whiteout;
            s.PeakCloudCover = weather.PeakCloudCover;
            s.Alpenglow = AlpineAtmosphere.EvaluateAlpenglow(h, elev, s.ShadowStrength, out s.AlpenglowColor);
            s.SunHalo = AlpineAtmosphere.EvaluateIceHalo(elev, s.ShadowStrength, s.BaseAirTempC, s.Night, out s.SunDogStrength);

            // Frozen hard overnight and at dawn, softened by the sun through the day; under
            // cloud it stays as it was, and falling snow lays a soft layer over everything.
            float hardness = Mathf.Lerp(a.SnowHardness, b.SnowHardness, t);
            hardness = Mathf.Lerp(hardness, 0.6f, weather.OvercastBlend);
            hardness *= Mathf.Lerp(1f, 0.35f, weather.SnowSoften);
            s.SnowHardness = hardness;

            // Overcast, snowfall and fog mute the grade and cool it slightly; flat light further
            // flattens visual contrast so terrain undulations lose crisp shadow relief.
            s.Contrast = Mathf.Lerp(s.Contrast, 8f, grey * 0.45f);
            s.Contrast = Mathf.Lerp(s.Contrast, -2f, s.FlatLight * 0.65f);
            s.Saturation = Mathf.Lerp(s.Saturation, -6f, grey * 0.6f);
            s.Temperature = Mathf.Lerp(s.Temperature, Mathf.Min(s.Temperature, -4f), grey * 0.55f);
            s.Tint = Mathf.Lerp(s.Tint, 0f, grey * 0.6f);
            s.BloomIntensity = Mathf.Lerp(s.BloomIntensity, 0.35f, grey * 0.4f);
            return s;
        }

        /// <summary>
        /// Evaluates the continuous winter solar arc by day and lunar arc by night, passing
        /// through the exact baked sun angles at 07:30, 12:00, 16:45 and the moon at 22:00.
        /// </summary>
        public static void EvaluateArc(float hours, out float elevation, out float azimuth,
                                       out float discVisibility, out float sunVisibility, out bool isMoon)
        {
            float h = WrapHour(hours);
            if (h >= SunHorizonRise && h <= SunHorizonSet)
            {
                isMoon = false;
                if (h <= DayHour)
                {
                    float u = (h - SunHorizonRise) / (DayHour - SunHorizonRise);
                    elevation = 40f * Mathf.Sin(u * Mathf.PI * 0.5f);
                }
                else
                {
                    float u = (h - DayHour) / (SunHorizonSet - DayHour);
                    elevation = 40f * Mathf.Cos(u * Mathf.PI * 0.5f);
                }

                // Monotonic C1 sweep from east-side sunrise (+105) across the low winter sky (-50) to west-side sunset (-105).
                if (h < SunriseHour)
                {
                    azimuth = 105f + (h - SunriseHour) * -24f;
                }
                else if (h <= DayHour)
                {
                    const float span = DayHour - SunriseHour;
                    azimuth = Hermite(105f, -50f, -24f * span, -17.33f * span, (h - SunriseHour) / span);
                }
                else if (h <= SunsetHour)
                {
                    const float span = SunsetHour - DayHour;
                    azimuth = Hermite(-50f, -105f, -17.33f * span, -11.58f * span, (h - DayHour) / span);
                }
                else
                {
                    azimuth = -105f + (h - SunsetHour) * -11.58f;
                }

                discVisibility = SmoothRange(0.3f, 4.5f, elevation);
                sunVisibility = SmoothRange(0.5f, 6f, elevation);
                return;
            }

            if (h >= MoonHorizonRise || h <= MoonHorizonSet)
            {
                isMoon = true;
                float unwrapped = h < 12f ? h + DayHours : h;
                const float moonSpan = (MoonHorizonSet + DayHours) - MoonHorizonRise;
                const float uNight = (NightHour - MoonHorizonRise) / moonSpan;
                const float moonPeak = 42.96237f; // 38 / sin(pi * uNight) -> hits 38 deg at 22:00
                float u = Mathf.Clamp01((unwrapped - MoonHorizonRise) / moonSpan);
                elevation = moonPeak * Mathf.Sin(u * Mathf.PI);
                azimuth = 40f - 168f * (u - uNight);
                discVisibility = SmoothRange(0.5f, 5f, elevation);
                sunVisibility = 0f;
                return;
            }

            // Brief twilight pivot gap (~6 game minutes): both discs are below the horizon and dark.
            elevation = 0f;
            discVisibility = 0f;
            sunVisibility = 0f;
            if (h < 12f)
            {
                isMoon = h < 6.48f;
                azimuth = isMoon ? -70f : 128.3f;
            }
            else
            {
                isMoon = h >= 17.50f;
                azimuth = isMoon ? 98f : -113.1f;
            }
        }

        static void SampleFrames(float h, out KeyFrame a, out KeyFrame b, out float t)
        {
            int last = Frames.Length - 1;
            float u;
            if (h < Frames[0].HourOfDay || h >= Frames[last].HourOfDay)
            {
                a = Frames[last];
                b = Frames[0];
                float span = (b.HourOfDay + DayHours) - a.HourOfDay;
                float dist = h >= a.HourOfDay ? h - a.HourOfDay : h + DayHours - a.HourOfDay;
                u = Mathf.Clamp01(dist / span);
            }
            else
            {
                int idx = 0;
                for (int i = 0; i < last; i++)
                {
                    if (h >= Frames[i].HourOfDay && h < Frames[i + 1].HourOfDay) { idx = i; break; }
                }
                a = Frames[idx];
                b = Frames[idx + 1];
                u = Mathf.Clamp01((h - a.HourOfDay) / Mathf.Max(b.HourOfDay - a.HourOfDay, 1e-4f));
            }
            // Gently rounded corners without stalling velocity through intermediate twilight keyframes.
            t = Mathf.Lerp(u, u * u * (3f - 2f * u), 0.35f);
        }

        static float SmoothRange(float edge0, float edge1, float x) =>
            Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(edge0, edge1, x));

        static float Hermite(float y0, float y1, float m0, float m1, float t)
        {
            float t2 = t * t, t3 = t2 * t;
            return (2f * t3 - 3f * t2 + 1f) * y0
                 + (t3 - 2f * t2 + t) * m0
                 + (-2f * t3 + 3f * t2) * y1
                 + (t3 - t2) * m1;
        }

        static Color Greyed(Color colour, float amount)
        {
            float v = colour.grayscale;
            return Color.Lerp(colour, new Color(v * 0.97f, v, v * 1.05f), amount);
        }

        public static SkyState Lerp(in SkyState a, in SkyState b, float t) => new()
        {
            Sun = Color.Lerp(a.Sun, b.Sun, t), Ambient = Color.Lerp(a.Ambient, b.Ambient, t),
            Sky = Color.Lerp(a.Sky, b.Sky, t),
            SunIntensity = Mathf.Lerp(a.SunIntensity, b.SunIntensity, t),
            SunElevation = Mathf.Lerp(a.SunElevation, b.SunElevation, t),
            SunAzimuth = Mathf.LerpAngle(a.SunAzimuth, b.SunAzimuth, t),
            ShadowStrength = Mathf.Lerp(a.ShadowStrength, b.ShadowStrength, t),
            FogStart = Mathf.Lerp(a.FogStart, b.FogStart, t), FogEnd = Mathf.Lerp(a.FogEnd, b.FogEnd, t),
            SnowPerSecond = Mathf.Lerp(a.SnowPerSecond, b.SnowPerSecond, t),
            WindSpeed = Mathf.Lerp(a.WindSpeed, b.WindSpeed, t),
            SnowFriction = Mathf.Lerp(a.SnowFriction, b.SnowFriction, t),
            SnowHardness = Mathf.Lerp(a.SnowHardness, b.SnowHardness, t),
            Night = Mathf.Lerp(a.Night, b.Night, t),
            Hour = Vector4.Lerp(a.Hour, b.Hour, t),
            Exposure = Mathf.Lerp(a.Exposure, b.Exposure, t),
            Contrast = Mathf.Lerp(a.Contrast, b.Contrast, t),
            Saturation = Mathf.Lerp(a.Saturation, b.Saturation, t),
            Temperature = Mathf.Lerp(a.Temperature, b.Temperature, t),
            Tint = Mathf.Lerp(a.Tint, b.Tint, t),
            ShadowTone = Color.Lerp(a.ShadowTone, b.ShadowTone, t),
            HighlightTone = Color.Lerp(a.HighlightTone, b.HighlightTone, t),
            ToneBalance = Mathf.Lerp(a.ToneBalance, b.ToneBalance, t),
            BloomIntensity = Mathf.Lerp(a.BloomIntensity, b.BloomIntensity, t),
            Hours = WrapHour(a.Hours + SignedDelta(a.Hours, b.Hours) * t),
            Stars = Mathf.Lerp(a.Stars, b.Stars, t),
            DiscVisibility = Mathf.Lerp(a.DiscVisibility, b.DiscVisibility, t),
            SunVisibility = Mathf.Lerp(a.SunVisibility, b.SunVisibility, t),
            DirectShadowStrength = Mathf.Lerp(a.DirectShadowStrength, b.DirectShadowStrength, t),
            ShadowSoftness = Mathf.Lerp(a.ShadowSoftness, b.ShadowSoftness, t),
            BaseAirTempC = Mathf.Lerp(a.BaseAirTempC, b.BaseAirTempC, t),
            ValleyInversion = Mathf.Lerp(a.ValleyInversion, b.ValleyInversion, t),
            FlatLight = Mathf.Lerp(a.FlatLight, b.FlatLight, t),
            Whiteout = Mathf.Lerp(a.Whiteout, b.Whiteout, t),
            PeakCloudCover = Mathf.Lerp(a.PeakCloudCover, b.PeakCloudCover, t),
            Alpenglow = Mathf.Lerp(a.Alpenglow, b.Alpenglow, t),
            AlpenglowColor = Color.Lerp(a.AlpenglowColor, b.AlpenglowColor, t),
            SunHalo = Mathf.Lerp(a.SunHalo, b.SunHalo, t),
            SunDogStrength = Mathf.Lerp(a.SunDogStrength, b.SunDogStrength, t),
            MoonPhase = Mathf.Lerp(a.MoonPhase, b.MoonPhase, t),
            MoonIllumination = Mathf.Lerp(a.MoonIllumination, b.MoonIllumination, t),
            IsMoon = t < 0.5f ? a.IsMoon : b.IsMoon
        };
    }
}
