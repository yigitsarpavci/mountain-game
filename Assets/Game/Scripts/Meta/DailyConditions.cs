using System;
using UnityEngine;

namespace Mountain
{
    /// <summary>
    /// Deterministic, offline daily alpine weather & snow report per map (Idea #19).
    /// Driven by the local calendar date (or an explicit day seed for tests) so every day
    /// offers a distinct mountain mood, snow report and featured piste without requiring a server.
    /// </summary>
    public readonly struct DailyConditionReport
    {
        public readonly int DayKey;
        public readonly int PresetIndex;
        public readonly string TitleTr;
        public readonly string TitleEn;
        public readonly string SummaryTr;
        public readonly string SummaryEn;
        public readonly TimeOfDay StartTime;
        public readonly Weather StartWeather;
        public readonly float StartHour;
        public readonly int FreshSnowCm;
        public readonly int SummitTempC;
        public readonly int WindKmh;
        public readonly int FeaturedPisteIndex;
        public readonly string FeaturedPisteName;
        public readonly float SnowFrictionMod;

        public string Title => GameSettings.T(TitleTr, TitleEn);
        public string Summary => GameSettings.T(SummaryTr, SummaryEn);

        public DailyConditionReport(
            int dayKey, int presetIndex,
            string titleTr, string titleEn,
            string summaryTr, string summaryEn,
            TimeOfDay startTime, Weather startWeather, float startHour,
            int freshSnowCm, int summitTempC, int windKmh,
            int featuredPisteIndex, string featuredPisteName, float snowFrictionMod)
        {
            DayKey = dayKey;
            PresetIndex = presetIndex;
            TitleTr = titleTr;
            TitleEn = titleEn;
            SummaryTr = summaryTr;
            SummaryEn = summaryEn;
            StartTime = startTime;
            StartWeather = startWeather;
            StartHour = startHour;
            FreshSnowCm = freshSnowCm;
            SummitTempC = summitTempC;
            WindKmh = windKmh;
            FeaturedPisteIndex = featuredPisteIndex;
            FeaturedPisteName = featuredPisteName;
            SnowFrictionMod = snowFrictionMod;
        }
    }

    public static class DailyConditions
    {
        struct Preset
        {
            public string TitleTr, TitleEn;
            public string SummaryTr, SummaryEn;
            public TimeOfDay Time;
            public Weather Weather;
            public float Hour;
            public int MinSnowCm, MaxSnowCm;
            public int MinTempC, MaxTempC;
            public int MinWindKmh, MaxWindKmh;
            public float FrictionMod;
        }

        static readonly Preset[] Presets =
        {
            new()
            {
                TitleTr = "Taze Kar",
                TitleEn = "Fresh Powder",
                SummaryTr = "Gece iyi yağdı. Pist dışına çık.",
                SummaryEn = "It dumped overnight. Get off piste.",
                Time = TimeOfDay.Sunrise, Weather = Weather.Snowing, Hour = 7.4f,
                MinSnowCm = 24, MaxSnowCm = 48, MinTempC = -9, MaxTempC = -4, MinWindKmh = 8, MaxWindKmh = 18,
                FrictionMod = 1.06f
            },
            new()
            {
                TitleTr = "Açık Hava",
                TitleEn = "Bluebird Day",
                SummaryTr = "Güneş var, pistler yeni ezildi.",
                SummaryEn = "Sun's out, pistes just groomed.",
                Time = TimeOfDay.Day, Weather = Weather.Clear, Hour = 11.2f,
                MinSnowCm = 4, MaxSnowCm = 12, MinTempC = -5, MaxTempC = -1, MinWindKmh = 4, MaxWindKmh = 12,
                FrictionMod = 0.96f
            },
            new()
            {
                TitleTr = "Sert Zemin",
                TitleEn = "Hardpack",
                SummaryTr = "Kar sert ve hızlı. Rekor günü.",
                SummaryEn = "Firm, fast snow. A day for records.",
                Time = TimeOfDay.Sunrise, Weather = Weather.Clear, Hour = 8.1f,
                MinSnowCm = 0, MaxSnowCm = 6, MinTempC = -12, MaxTempC = -7, MinWindKmh = 6, MaxWindKmh = 15,
                FrictionMod = 0.92f
            },
            new()
            {
                TitleTr = "Gün Batımı",
                TitleEn = "Sunset",
                SummaryTr = "Hafif rüzgâr, zirveler kızıl.",
                SummaryEn = "Light wind, red peaks.",
                Time = TimeOfDay.Sunset, Weather = Weather.Cloudy, Hour = 17.6f,
                MinSnowCm = 8, MaxSnowCm = 20, MinTempC = -7, MaxTempC = -3, MinWindKmh = 10, MaxWindKmh = 20,
                FrictionMod = 1.00f
            },
            new()
            {
                TitleTr = "Tipi",
                TitleEn = "Storm",
                SummaryTr = "Yoğun kar, sert rüzgâr. Önünü görmek zor.",
                SummaryEn = "Heavy snow, strong wind. Hard to see.",
                Time = TimeOfDay.Day, Weather = Weather.Blizzard, Hour = 13.5f,
                MinSnowCm = 35, MaxSnowCm = 65, MinTempC = -15, MaxTempC = -9, MinWindKmh = 32, MaxWindKmh = 52,
                FrictionMod = 1.10f
            },
            new()
            {
                TitleTr = "Gece Kayağı",
                TitleEn = "Night Skiing",
                SummaryTr = "Işıklı pistler, rüzgâr yok.",
                SummaryEn = "Lit pistes, no wind.",
                Time = TimeOfDay.Night, Weather = Weather.Clear, Hour = 21.8f,
                MinSnowCm = 6, MaxSnowCm = 18, MinTempC = -11, MaxTempC = -6, MinWindKmh = 4, MaxWindKmh = 10,
                FrictionMod = 0.95f
            }
        };

        public static int PresetCount => Presets.Length;

        /// <summary>Stable YYYYMMDD integer key for a calendar date.</summary>
        public static int DayKeyFor(DateTime date) => date.Year * 10000 + date.Month * 100 + date.Day;

        /// <summary>Today's report for the currently loaded mountain.</summary>
        public static DailyConditionReport Today() => ForDate(DateTime.Now.Date, MountainShape.Map);

        /// <summary>Deterministic daily report for a specific calendar date and map.</summary>
        public static DailyConditionReport ForDate(DateTime date, MapDefinition map) =>
            ForDayKey(DayKeyFor(date), map);

        /// <summary>Deterministic daily report for an explicit YYYYMMDD key and map (unit-test friendly).</summary>
        public static DailyConditionReport ForDayKey(int dayKey, MapDefinition map)
        {
            int mapSalt = map != null ? ((int)map.Id + 1) * 7919 : 7919;
            uint h = Hash((uint)dayKey ^ (uint)mapSalt);
            int presetIdx = (int)(h % (uint)Presets.Length);
            var p = Presets[presetIdx];

            uint hSnow = Hash(h ^ 0x9E3779B9u);
            uint hTemp = Hash(h ^ 0x85EBCA6Bu);
            uint hWind = Hash(h ^ 0xC2B2AE35u);
            uint hPiste = Hash(h ^ 0x27D4EB2Fu);

            int snowCm = p.MinSnowCm + (int)(hSnow % (uint)(p.MaxSnowCm - p.MinSnowCm + 1));
            int tempC = p.MinTempC + (int)(hTemp % (uint)(p.MaxTempC - p.MinTempC + 1));
            int windKmh = p.MinWindKmh + (int)(hWind % (uint)(p.MaxWindKmh - p.MinWindKmh + 1));

            int featuredIdx = 0;
            string featuredName = "Güneş";
            if (map != null && map.Pistes != null && map.Pistes.Length > 0)
            {
                // Prefer non-road named runs for the daily featured piste.
                int candidates = 0;
                for (int i = 0; i < map.Pistes.Length; i++)
                    if (map.Pistes[i].Grade != Grade.Road) candidates++;
                if (candidates > 0)
                {
                    int pick = (int)(hPiste % (uint)candidates);
                    int seen = 0;
                    for (int i = 0; i < map.Pistes.Length; i++)
                    {
                        if (map.Pistes[i].Grade == Grade.Road) continue;
                        if (seen++ == pick) { featuredIdx = i; break; }
                    }
                }
                else
                {
                    featuredIdx = (int)(hPiste % (uint)map.Pistes.Length);
                }
                featuredName = map.Pistes[featuredIdx].Name;
            }

            return new DailyConditionReport(
                dayKey, presetIdx,
                p.TitleTr, p.TitleEn,
                p.SummaryTr, p.SummaryEn,
                p.Time, p.Weather, p.Hour,
                snowCm, tempC, windKmh,
                featuredIdx, featuredName, p.FrictionMod);
        }

        /// <summary>Applies the daily condition preset cleanly to the scene's EnvironmentController.</summary>
        public static bool Apply(in DailyConditionReport report, EnvironmentController env)
        {
            if (!env) return false;
            env.SetHours(report.StartHour, report.StartWeather);
            UiToast.Show(
                GameSettings.T($"Bugünün havası: {report.TitleTr}", $"Today's conditions: {report.TitleEn}"),
                ToastKind.Success, 3.2f);
            return true;
        }

        static uint Hash(uint x)
        {
            x ^= x >> 16;
            x *= 0x7FEB352Du;
            x ^= x >> 15;
            x *= 0x846CA68Bu;
            x ^= x >> 16;
            return x;
        }
    }
}
