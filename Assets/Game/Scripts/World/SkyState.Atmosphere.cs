using UnityEngine;

namespace Mountain
{
    /// <summary>
    /// Pure, scene-free alpine atmosphere & weather physics helpers:
    /// altitude temperature lapse rate, snow hardness & breath/frost response,
    /// orographic snowfall/wind scaling, ridge spindrift exposure, morning valley
    /// inversion, sunset alpenglow, 22-degree ice halo + sun dogs, lunar phase,
    /// and Poly Haven HDRI sky blending.
    /// </summary>
    public static class AlpineAtmosphere
    {
        public const float ReferenceAltitudeM = 1600f;
        public const float LapseRateCPerM = 0.0065f;        // standard alpine lapse: -6.5 C per 1000 m
        public const float SynodicMonthDays = 29.53059f;
        public const float DefaultMoonPhase = 0.5f;         // full moon preserves legacy 0.32 night intensity

        // HDRI texture slot indices used by EnvironmentController & MountainSky.shader.
        public const int HdriSunrise = 0;
        public const int HdriDay = 1;
        public const int HdriSunset = 2;
        public const int HdriNight = 3;
        public const int HdriOvercast = 4;

        static readonly Color SunsetAlpenglow = new(1f, 0.42f, 0.48f);
        static readonly Color DawnAlpenglow = new(1f, 0.56f, 0.50f);

        /// <summary>
        /// Diurnal alpine air temperature (degrees C) at <see cref="ReferenceAltitudeM"/> (1600 m).
        /// Coldest just before dawn (~05:00) and mildest in mid-afternoon (~14:30).
        /// </summary>
        public static float BaseAirTemperatureC(float hours, float weatherOffsetC)
        {
            float h = SkyState.WrapHour(hours);
            // Smooth cosine diurnal wave: trough at 05:00 (-10.5 C), peak at 14:30 (-1.5 C).
            float phase = (h - 14.5f) * (Mathf.PI * 2f / SkyState.DayHours);
            float diurnal = Mathf.Cos(phase);
            float baseC = Mathf.Lerp(-10.5f, -1.5f, diurnal * 0.5f + 0.5f);
            return baseC + weatherOffsetC;
        }

        /// <summary>Local air temperature (degrees C) at a given real-world altitude in metres.</summary>
        public static float AirTemperatureAt(float baseTempC, float altitudeMetres) =>
            baseTempC - (altitudeMetres - ReferenceAltitudeM) * LapseRateCPerM;

        /// <summary>
        /// Adjusts snow hardness [0..1] for local air temperature: colder alpine air at altitude
        /// and night freezes snow firmer, while near-freezing valley air softens it toward slush.
        /// Fresh snowfall still keeps the top layer soft.
        /// </summary>
        public static float AltitudeSnowHardness(float baseHardness, float airTempC, float freshSnowSoften)
        {
            float coldFirm = SmoothRange(-4f, -16f, airTempC) * 0.22f;
            float warmThaw = SmoothRange(-2f, 3.5f, airTempC) * 0.28f;
            float adjusted = baseHardness + (coldFirm - warmThaw) * (1f - Mathf.Clamp01(freshSnowSoften) * 0.65f);
            return Mathf.Clamp01(adjusted);
        }

        /// <summary>0..1 condensation strength of visible breath vapour in cold mountain air.</summary>
        public static float BreathVapourStrength(float airTempC) =>
            SmoothRange(2.5f, -12f, airTempC);

        /// <summary>
        /// 0..1 tendency for frost rime to creep in around goggle edges in freezing air,
        /// amplified by wind chill and blowing snow.
        /// </summary>
        public static float GoggleFrostTarget(float airTempC, float windSpeed, float snowRate)
        {
            // Frost needs genuinely sub-zero air; wind chill and blowing snow accelerate rime buildup.
            float effectiveC = airTempC - Mathf.Clamp(windSpeed, 0f, 25f) * 0.22f;
            float cold = SmoothRange(-4.5f, -17f, effectiveC);
            if (cold <= 0f) return 0f;
            float moisture = Mathf.Clamp01(0.32f + Mathf.Clamp01(snowRate / 1200f) * 0.48f + SmoothRange(3f, 16f, windSpeed) * 0.25f);
            return Mathf.Clamp01(cold * moisture);
        }

        /// <summary>
        /// Orographic snowfall multiplier by altitude: valleys receive lighter precipitation while
        /// upper bowls and summits get significantly heavier snowfall.
        /// </summary>
        public static float AltitudeSnowfallMultiplier(float altitudeMetres) =>
            Mathf.Lerp(0.62f, 1.65f, Mathf.InverseLerp(950f, 2750f, altitudeMetres));

        /// <summary>Exposed upper ridges and summits experience stronger winds than sheltered valleys.</summary>
        public static float AltitudeWindMultiplier(float altitudeMetres) =>
            Mathf.Lerp(0.70f, 1.50f, Mathf.InverseLerp(950f, 2750f, altitudeMetres));

        /// <summary>
        /// 0..1 ridge/crest convexity from a 5-point height stencil. Positive values identify exposed
        /// crests and shoulders where wind rips spindrift plumes off the snow.
        /// </summary>
        public static float RidgeExposure(float centerY, float northY, float southY, float eastY, float westY, float sampleRadius = 12f)
        {
            float avgNeighbors = 0.25f * (northY + southY + eastY + westY);
            float convexity = (centerY - avgNeighbors) / Mathf.Max(sampleRadius, 1f);
            return SmoothRange(0.015f, 0.14f, convexity);
        }

        /// <summary>
        /// 0..1 morning valley fog / thermal cloud inversion strength.
        /// Strongest in calm pre-dawn and sunrise hours (05:00..09:00), burning off by late morning;
        /// high blizzard winds mix the boundary layer and break the inversion apart.
        /// </summary>
        public static float EvaluateValleyInversion(float hours, in WeatherProfile weather)
        {
            float h = SkyState.WrapHour(hours);
            // Builds overnight after 03:30, peaks 06:00..08:15, burns off smoothly by 11:15.
            float build = SmoothRange(3.2f, 6.2f, h);
            float burnOff = 1f - SmoothRange(8.2f, 11.4f, h);
            float morning = build * burnOff;
            // Calm air holds an inversion; howling storm winds tear it up.
            float windMix = 1f - SmoothRange(6f, 13f, weather.WindSpeed);
            float weatherFloor = weather.FogEnd < 160f ? 0.45f * windMix : 0f;
            return Mathf.Clamp01(Mathf.Max(morning * 0.92f * windMix, weatherFloor));
        }

        /// <summary>
        /// Extra fog thickening [0..1] when the viewer drops below the valley inversion ceiling,
        /// leaving the upper mountain crystal clear above the sea of clouds.
        /// </summary>
        public static float EvaluateValleyFogImmersion(float viewerY, float valleyCeilingY, float inversionStrength, float transitionSpan = 55f)
        {
            if (inversionStrength <= 0.001f) return 0f;
            float below = 1f - SmoothRange(valleyCeilingY - transitionSpan, valleyCeilingY + transitionSpan * 0.35f, viewerY);
            return Mathf.Clamp01(below * inversionStrength);
        }

        /// <summary>
        /// 0..1 alpine sunset/sunrise alpenglow ("Enrosadira") intensity and coral-rose tint.
        /// Peaks sharply as the sun grazes the western ridges at sunset (16:25..17:40) and
        /// softly at first light (06:40..07:25), suppressed under heavy cloud cover.
        /// </summary>
        public static float EvaluateAlpenglow(float hours, float sunElevation, float clearness, out Color glowColor)
        {
            float h = SkyState.WrapHour(hours);
            // Sunset alpenglow window: strongest 16:40..17:32 (including civil dusk after sun dips low).
            float sunsetRise = SmoothRange(15.6f, 16.85f, h);
            float sunsetFade = 1f - SmoothRange(17.28f, 17.85f, h);
            float sunsetWindow = sunsetRise * sunsetFade;

            // Dawn first-light alpenglow: softer pink/peach on high peaks before 07:45.
            float dawnRise = SmoothRange(6.35f, 6.95f, h);
            float dawnFade = 1f - SmoothRange(7.35f, 8.15f, h);
            float dawnWindow = dawnRise * dawnFade * 0.65f;

            // Sun must be low (below ~18 deg) for long atmospheric red/rose path length.
            float lowFactor = 1f - SmoothRange(10f, 22f, sunElevation);
            float raw = Mathf.Max(sunsetWindow, dawnWindow) * (0.45f + 0.55f * lowFactor);
            float strength = Mathf.Clamp01(raw * Mathf.Clamp01(clearness));
            glowColor = sunsetWindow >= dawnWindow ? SunsetAlpenglow : DawnAlpenglow;
            return strength;
        }

        /// <summary>
        /// Evaluates 22-degree ice-crystal solar halo and parhelia (sun dogs) on cold, clear-to-lightly-hazy days.
        /// Diamond dust / high cirrus hexagonal ice plates refract low winter sunlight into a 22-degree ring
        /// and twin bright prismatic spots horizontally flanking the sun.
        /// </summary>
        public static float EvaluateIceHalo(float sunElevation, float clearness, float airTempC, float night, out float sunDogs)
        {
            float dayMask = 1f - Mathf.Clamp01(night);
            if (dayMask <= 0.01f || sunElevation <= 1.5f)
            {
                sunDogs = 0f;
                return 0f;
            }
            // Needs cold air (below -3 C, strongest below -9 C) and clear or thin-haze sun.
            float cold = SmoothRange(-2f, -11f, airTempC);
            float skyClear = SmoothRange(0.30f, 0.92f, clearness);
            float elevVis = SmoothRange(2f, 8f, sunElevation) * (1f - SmoothRange(36f, 55f, sunElevation) * 0.45f);
            float halo = Mathf.Clamp01(cold * skyClear * elevVis * dayMask);

            // Sun dogs (parhelia) are brightest when the sun is fairly low (4..28 deg).
            float dogElev = SmoothRange(3f, 9f, sunElevation) * (1f - SmoothRange(24f, 38f, sunElevation));
            sunDogs = Mathf.Clamp01(halo * dogElev * 1.15f);
            return halo;
        }

        /// <summary>Illuminated fraction [0..1] of the lunar disc for a phase in [0, 1): 0 = New, 0.5 = Full.</summary>
        public static float MoonIlluminationForPhase(float phase)
        {
            float p = Mathf.Repeat(phase, 1f);
            return 0.5f * (1f - Mathf.Cos(p * Mathf.PI * 2f));
        }

        /// <summary>Advances lunar phase smoothly across mountain days.</summary>
        public static float MoonPhaseForDay(int dayIndex, float initialPhase = DefaultMoonPhase) =>
            Mathf.Repeat(initialPhase + dayIndex / SynodicMonthDays, 1f);

        /// <summary>
        /// Selects two Poly Haven CC0 HDRI panoramas to cross-fade in MountainSky.shader,
        /// along with blend factor, sky mix weight, and safe exposure (kept low at night).
        /// </summary>
        public static void SelectHdriBlend(float hours, in WeatherProfile weather, float night,
                                           out int primarySlot, out int secondarySlot,
                                           out float blend, out float weight, out float exposure)
        {
            float h = SkyState.WrapHour(hours);

            // Clear-sky diurnal progression: Night -> Sunrise -> Day -> Sunset -> Night.
            int clearA, clearB;
            float clearT;
            if (h < 6.0f)
            {
                clearA = HdriNight; clearB = HdriNight; clearT = 0f;
            }
            else if (h < 7.6f)
            {
                clearA = HdriNight; clearB = HdriSunrise; clearT = SmoothRange(6.0f, 7.6f, h);
            }
            else if (h < 10.2f)
            {
                clearA = HdriSunrise; clearB = HdriDay; clearT = SmoothRange(7.8f, 10.2f, h);
            }
            else if (h < 15.0f)
            {
                clearA = HdriDay; clearB = HdriDay; clearT = 0f;
            }
            else if (h < 17.2f)
            {
                clearA = HdriDay; clearB = HdriSunset; clearT = SmoothRange(15.0f, 17.2f, h);
            }
            else if (h < 18.8f)
            {
                clearA = HdriSunset; clearB = HdriNight; clearT = SmoothRange(17.2f, 18.8f, h);
            }
            else
            {
                clearA = HdriNight; clearB = HdriNight; clearT = 0f;
            }

            // Under overcast / snow / fog / blizzard, transition toward the snowy overcast HDRI
            // while keeping night dark.
            float overcastMix = SmoothRange(0.28f, 0.78f, weather.Grey) * (1f - night * 0.85f);
            if (overcastMix > 0.5f)
            {
                primarySlot = clearT >= 0.5f ? clearB : clearA;
                secondarySlot = HdriOvercast;
                blend = overcastMix;
            }
            else if (overcastMix > 0.05f && clearA == clearB)
            {
                primarySlot = clearA;
                secondarySlot = HdriOvercast;
                blend = overcastMix;
            }
            else
            {
                primarySlot = clearA;
                secondarySlot = clearB;
                blend = clearT;
            }

            // Keep procedural sky horizon/sun/halo/stars crisp while letting real HDRI clouds and
            // luminance enrich the sky dome and reflection cubemap. Reduce in deep whiteout.
            float whiteoutDamp = 1f - weather.Whiteout * 0.55f;
            weight = Mathf.Lerp(0.52f, 0.36f, night) * whiteoutDamp;
            // Exposure stays gently scaled by day and low at night so reflections never glow.
            exposure = Mathf.Lerp(0.72f, 0.22f, night) * Mathf.Lerp(1f, 0.78f, weather.Grey);
        }

        public static float SmoothRange(float edge0, float edge1, float x) =>
            Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(edge0, edge1, x));
    }
}
