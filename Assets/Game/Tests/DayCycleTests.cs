using NUnit.Framework;
using UnityEngine;

namespace Mountain.Tests
{
    public class DayCycleTests
    {
        [Test]
        public void KeyTimesPreserveExactOriginalFourLooks()
        {
            var sunrise = SkyState.Compose(TimeOfDay.Sunrise, Weather.Clear);
            var day = SkyState.Compose(TimeOfDay.Day, Weather.Clear);
            var sunset = SkyState.Compose(TimeOfDay.Sunset, Weather.Clear);
            var night = SkyState.Compose(TimeOfDay.Night, Weather.Clear);

            Assert.AreEqual(11f, sunrise.SunElevation, 0.01f);
            Assert.AreEqual(105f, sunrise.SunAzimuth, 0.01f);
            Assert.AreEqual(0.95f, sunrise.SunIntensity, 1e-3f);
            Assert.AreEqual(0f, sunrise.Night, 1e-4f);
            Assert.AreEqual(new Vector4(1f, 0f, 0f, 0f), sunrise.Hour);

            Assert.AreEqual(40f, day.SunElevation, 0.01f);
            Assert.AreEqual(-50f, day.SunAzimuth, 0.01f);
            Assert.AreEqual(1.15f, day.SunIntensity, 1e-3f);
            Assert.AreEqual(0f, day.Night, 1e-4f);
            Assert.AreEqual(new Vector4(0f, 1f, 0f, 0f), day.Hour);

            Assert.AreEqual(8f, sunset.SunElevation, 0.01f);
            Assert.AreEqual(-105f, sunset.SunAzimuth, 0.01f);
            Assert.AreEqual(1f, sunset.SunIntensity, 1e-3f);
            Assert.AreEqual(0f, sunset.Night, 1e-4f);
            Assert.AreEqual(new Vector4(0f, 0f, 1f, 0f), sunset.Hour);

            Assert.AreEqual(38f, night.SunElevation, 0.01f);
            Assert.AreEqual(40f, night.SunAzimuth, 0.01f);
            Assert.AreEqual(0.32f, night.SunIntensity, 1e-3f);
            Assert.AreEqual(1f, night.Night, 1e-4f);
            Assert.AreEqual(new Vector4(0f, 0f, 0f, 1f), night.Hour);

            // Composing by key hour matches composing by enum identically.
            var byHour = SkyState.Compose(SkyState.SunsetHour, Weather.Clear);
            Assert.AreEqual(sunset.SunIntensity, byHour.SunIntensity, 1e-5f);
            Assert.AreEqual(sunset.Sky.r, byHour.Sky.r, 1e-5f);
            Assert.AreEqual(sunset.SunAzimuth, byHour.SunAzimuth, 1e-5f);
        }

        [Test]
        public void ClockWrapsCleanlyAcrossMidnightAndAdvancesAtDefaultPace()
        {
            Assert.AreEqual(0f, SkyState.WrapHour(24f), 1e-5f);
            Assert.AreEqual(23f, SkyState.WrapHour(-1f), 1e-5f);
            Assert.AreEqual(1.5f, SkyState.WrapHour(25.5f), 1e-5f);
            Assert.AreEqual(0f, SkyState.WrapHour(-1e-8f), 1e-5f);

            var clock = DayClock.At(12f);
            // Default pace is 24 real minutes per full day (1 real minute = 1 game hour).
            clock.Step(60f);
            Assert.AreEqual(13f, clock.Hours, 1e-3f);

            // Stepping the remaining 23 real minutes wraps right back to 12:00.
            for (int i = 0; i < 23; i++) clock.Step(60f);
            Assert.AreEqual(12f, clock.Hours, 1e-3f);

            // Midnight rollover works smoothly.
            var late = DayClock.At(23.5f);
            late.Step(60f);
            Assert.AreEqual(0.5f, late.Hours, 1e-3f);

            // Stopped or zero dt leaves clock unchanged.
            late.Step(0f);
            late.Step(60f, running: false);
            Assert.AreEqual(0.5f, late.Hours, 1e-3f);
        }

        [Test]
        public void FastForwardNextGlidesSmoothlyThroughKeyTimesAndKeepsRunning()
        {
            var clock = DayClock.At(TimeOfDay.Day);
            var target = clock.FastForwardNext(2.5f);
            Assert.AreEqual(TimeOfDay.Sunset, target);
            Assert.IsTrue(clock.FastForwarding);
            Assert.AreEqual(TimeOfDay.Sunset, clock.EffectiveTime);

            // Must glide smoothly without jumping straight to 16:45 on the first frame.
            float prev = clock.Hours;
            for (int i = 0; i < 24; i++)
            {
                clock.Step(0.1f);
                Assert.Greater(clock.Hours, prev, "hours advance monotonically during fast-forward");
                Assert.Less(clock.Hours, SkyState.SunsetHour, "still mid-sweep before 2.5 s");
                prev = clock.Hours;
            }
            clock.Step(0.15f);
            Assert.IsFalse(clock.FastForwarding);
            Assert.AreEqual(SkyState.SunsetHour, clock.Hours, 0.02f);

            // After landing, normal clock continues running forward from 16:45.
            float landed = clock.Hours;
            clock.Step(60f);
            Assert.Greater(clock.Hours, landed + 0.95f);

            // Fast-forwarding from Night (22:00) wraps forward across midnight to Sunrise (07:30).
            var night = DayClock.At(TimeOfDay.Night);
            Assert.AreEqual(TimeOfDay.Sunrise, night.FastForwardNext(2.5f));
            night.Step(1.25f);
            Assert.AreEqual(2.75f, night.Hours, 0.05f, "midpoint of 22:00 -> 07:30 is 02:45");
            night.Step(1.25f);
            Assert.IsFalse(night.FastForwarding);
            Assert.AreEqual(SkyState.SunriseHour, night.Hours, 1e-3f);

            // Pressing T again mid-sweep advances to the key time after the current target.
            var doubleTap = DayClock.At(TimeOfDay.Day);
            Assert.AreEqual(TimeOfDay.Sunset, doubleTap.FastForwardNext(2.5f));
            doubleTap.Step(0.3f);
            Assert.AreEqual(TimeOfDay.Night, doubleTap.FastForwardNext(2.5f));
            for (int i = 0; i < 26; i++) doubleTap.Step(0.1f);
            Assert.IsFalse(doubleTap.FastForwarding);
            Assert.AreEqual(SkyState.NightHour, doubleTap.Hours, 0.02f);
        }

        [Test]
        public void SunFollowsLowWinterArcAndHandsOffToMoonWhileDark()
        {
            // Morning climb: elevation rises strictly from horizon to 40 deg at noon, azimuth sweeps monotonically.
            float prevElev = -1f, prevAzim = 200f;
            for (float h = SkyState.SunHorizonRise; h <= SkyState.DayHour; h += 0.25f)
            {
                SkyState.EvaluateArc(h, out float elev, out float azim, out _, out _, out bool isMoon);
                Assert.IsFalse(isMoon);
                Assert.GreaterOrEqual(elev, prevElev - 1e-3f);
                Assert.LessOrEqual(azim, prevAzim + 1e-3f);
                prevElev = elev;
                prevAzim = azim;
            }
            SkyState.EvaluateArc(SkyState.DayHour, out float noonElev, out _, out _, out _, out bool noonMoon);
            Assert.IsFalse(noonMoon);
            Assert.AreEqual(40f, noonElev, 0.01f, "winter sun peaks at 40 deg");

            // Afternoon descent: elevation drops monotonically to horizon while azimuth keeps sweeping west.
            for (float h = SkyState.DayHour + 0.25f; h <= SkyState.SunHorizonSet; h += 0.25f)
            {
                SkyState.EvaluateArc(h, out float elev, out float azim, out _, out _, out bool isMoon);
                Assert.IsFalse(isMoon);
                Assert.LessOrEqual(elev, prevElev + 1e-3f);
                Assert.LessOrEqual(azim, prevAzim + 1e-3f);
                prevElev = elev;
                prevAzim = azim;
            }
            Assert.Less(prevElev, 3f);

            // Twilight handoff gaps: directional light is dark and disc invisible when switching between sun and moon.
            foreach (float gapHour in new[] { 6.48f, 17.50f })
            {
                var gap = SkyState.Compose(gapHour, Weather.Clear);
                Assert.AreEqual(0f, gap.SunIntensity, 1e-4f, $"dark pivot at {gapHour:0.00}");
                Assert.AreEqual(0f, gap.DiscVisibility, 1e-4f, $"disc hidden at {gapHour:0.00}");
                Assert.AreEqual(0f, gap.DirectShadowStrength, 1e-4f, $"no horizon shadow artifact at {gapHour:0.00}");
            }

            // Moon climbs high around midnight and has zero daytime sun visibility.
            SkyState.EvaluateArc(0f, out float moonElev, out _, out float moonDisc, out float moonSunVis, out bool midnightMoon);
            Assert.IsTrue(midnightMoon);
            Assert.Greater(moonElev, 38f);
            Assert.AreEqual(1f, moonDisc, 1e-3f);
            Assert.AreEqual(0f, moonSunVis, 1e-4f);
        }

        [Test]
        public void DawnAndDuskBlueHourAreDistinctTwilightPhases()
        {
            var sunset = SkyState.Compose(TimeOfDay.Sunset, Weather.Clear);
            var duskBlue = SkyState.Compose(17.92f, Weather.Clear);
            var night = SkyState.Compose(TimeOfDay.Night, Weather.Clear);
            var dawnBlue = SkyState.Compose(6.25f, Weather.Clear);
            var sunrise = SkyState.Compose(TimeOfDay.Sunrise, Weather.Clear);

            // Blue hours have cool cobalt sky and ambient (blue clearly dominant over red).
            Assert.Greater(duskBlue.Sky.b, duskBlue.Sky.r * 1.8f);
            Assert.Greater(dawnBlue.Sky.b, dawnBlue.Sky.r * 1.8f);
            Assert.Greater(duskBlue.Ambient.b, duskBlue.Ambient.r * 1.6f);
            Assert.Greater(dawnBlue.Ambient.b, dawnBlue.Ambient.r * 1.6f);

            // Sky brightness sits strictly between full night and sunset/sunrise.
            Assert.That(duskBlue.Sky.grayscale, Is.InRange(night.Sky.grayscale + 0.08f, sunset.Sky.grayscale - 0.1f));
            Assert.That(dawnBlue.Sky.grayscale, Is.InRange(night.Sky.grayscale + 0.08f, sunrise.Sky.grayscale - 0.1f));

            // Intermediate darkness and emerging stars during blue hour.
            Assert.That(duskBlue.Night, Is.InRange(0.35f, 0.85f));
            Assert.That(dawnBlue.Night, Is.InRange(0.35f, 0.85f));
            Assert.That(duskBlue.Stars, Is.InRange(0.1f, 0.9f));
            Assert.That(dawnBlue.Stars, Is.InRange(0.1f, 0.9f));
        }

        [Test]
        public void SkyBlendsContinuouslyAroundFull24HourLoopWithNoJumps()
        {
            const float step = 1f / 12f; // 5 game minutes
            var prev = SkyState.Compose(0f, Weather.Clear);
            for (int i = 1; i <= 288; i++)
            {
                float h = (i * step) % 24f;
                var cur = SkyState.Compose(h, Weather.Clear);

                Assert.Less(Mathf.Abs(cur.Sky.r - prev.Sky.r) + Mathf.Abs(cur.Sky.g - prev.Sky.g) + Mathf.Abs(cur.Sky.b - prev.Sky.b),
                            0.18f, $"smooth sky transition at {SkyState.FormatClock(h)}");
                Assert.Less(Mathf.Abs(cur.Ambient.r - prev.Ambient.r) + Mathf.Abs(cur.Ambient.g - prev.Ambient.g) + Mathf.Abs(cur.Ambient.b - prev.Ambient.b),
                            0.12f, $"smooth ambient transition at {SkyState.FormatClock(h)}");
                Assert.Less(Mathf.Abs(cur.Night - prev.Night), 0.12f, $"smooth night mask at {SkyState.FormatClock(h)}");
                Assert.Less(Mathf.Abs(cur.SunIntensity - prev.SunIntensity), 0.26f, $"smooth light intensity at {SkyState.FormatClock(h)}");
                Assert.Less(Mathf.Abs(cur.DirectShadowStrength - prev.DirectShadowStrength), 0.26f, $"smooth shadow strength at {SkyState.FormatClock(h)}");
                Assert.Less(Mathf.Abs(cur.SnowHardness - prev.SnowHardness), 0.08f, $"smooth snow hardness at {SkyState.FormatClock(h)}");
                Assert.AreEqual(1f, cur.Hour.x + cur.Hour.y + cur.Hour.z + cur.Hour.w, 1e-3f, "Hour mix stays normalised");
                prev = cur;
            }
        }

        [Test]
        public void ShadowsSoftenAtLowSunTwilightNightAndBadWeather()
        {
            var noon = SkyState.Compose(TimeOfDay.Day, Weather.Clear);
            var sunset = SkyState.Compose(TimeOfDay.Sunset, Weather.Clear);
            var twilight = SkyState.Compose(17.48f, Weather.Clear);
            var night = SkyState.Compose(TimeOfDay.Night, Weather.Clear);
            var blizzard = SkyState.Compose(TimeOfDay.Day, Weather.Blizzard);

            Assert.Greater(noon.DirectShadowStrength, sunset.DirectShadowStrength);
            Assert.Greater(sunset.DirectShadowStrength, night.DirectShadowStrength);
            Assert.AreEqual(0f, twilight.DirectShadowStrength, 1e-4f);
            Assert.Less(blizzard.DirectShadowStrength, noon.DirectShadowStrength * 0.2f);
            Assert.Greater(sunset.ShadowSoftness, noon.ShadowSoftness);
            Assert.Greater(night.ShadowSoftness, sunset.ShadowSoftness);
        }

        [Test]
        public void LampsAndWarmWindowsFadeSmoothlyWithContinuousDarkness()
        {
            var day = SkyState.Compose(TimeOfDay.Day, Weather.Clear);
            var sunset = SkyState.Compose(TimeOfDay.Sunset, Weather.Clear);
            var dusk = SkyState.Compose(17.92f, Weather.Clear);
            var night = SkyState.Compose(TimeOfDay.Night, Weather.Clear);
            var dawn = SkyState.Compose(6.25f, Weather.Clear);

            // Piste floodlights and street lamps stay off by day, glow partway in twilight, full at night.
            Assert.AreEqual(0f, PisteLighting.LampGlow(day.Night), 1e-4f);
            Assert.That(PisteLighting.LampGlow(dusk.Night), Is.InRange(0.4f, 0.95f));
            Assert.AreEqual(1f, PisteLighting.LampGlow(night.Night), 1e-4f);
            Assert.That(PisteLighting.LampGlow(dawn.Night), Is.InRange(0.3f, 0.9f));

            Assert.AreEqual(0f, WarmSnowLights.StreetLampGlow(day), 1e-4f);
            Assert.Greater(WarmSnowLights.StreetLampGlow(dusk), 0.4f);
            Assert.AreEqual(1f, WarmSnowLights.StreetLampGlow(night), 1e-4f);

            // Chalet windows warm up already at sunset, brighten through dusk blue hour to full at night.
            Assert.AreEqual(0f, WarmSnowLights.WindowGlow(day), 1e-4f);
            Assert.That(WarmSnowLights.WindowGlow(sunset), Is.InRange(0.5f, 0.65f));
            Assert.Greater(WarmSnowLights.WindowGlow(dusk), WarmSnowLights.WindowGlow(sunset));
            Assert.AreEqual(1f, WarmSnowLights.WindowGlow(night), 1e-4f);
        }

        [Test]
        public void NearestTimeOfDayAndNextKeyTimeCoverAllHours()
        {
            Assert.AreEqual(TimeOfDay.Sunrise, SkyState.NearestTimeOfDay(SkyState.SunriseHour));
            Assert.AreEqual(TimeOfDay.Day, SkyState.NearestTimeOfDay(SkyState.DayHour));
            Assert.AreEqual(TimeOfDay.Sunset, SkyState.NearestTimeOfDay(SkyState.SunsetHour));
            Assert.AreEqual(TimeOfDay.Night, SkyState.NearestTimeOfDay(SkyState.NightHour));
            Assert.AreEqual(TimeOfDay.Night, SkyState.NearestTimeOfDay(0f));

            // Pressing T right before Sunset (16:40) skips to Night rather than crawling 5 minutes.
            Assert.AreEqual(TimeOfDay.Night, SkyState.NextKeyTime(16.67f));
            Assert.AreEqual(TimeOfDay.Sunrise, SkyState.NextKeyTime(22f));
            Assert.AreEqual(TimeOfDay.Sunrise, SkyState.NextKeyTime(2f));
            Assert.AreEqual(TimeOfDay.Day, SkyState.NextKeyTime(7.5f));
            Assert.AreEqual(TimeOfDay.Sunset, SkyState.NextKeyTime(12f));
        }

        [Test]
        public void WeatherProfileBlendsSmoothlyWithoutDisturbingSolarArc()
        {
            var clear = WeatherProfile.For(Weather.Clear);
            var blizzard = WeatherProfile.For(Weather.Blizzard);
            var half = WeatherProfile.Lerp(clear, blizzard, 0.5f);

            var sClear = SkyState.Compose(14f, clear);
            var sHalf = SkyState.Compose(14f, half);
            var sBlizz = SkyState.Compose(14f, blizzard);

            Assert.AreEqual(sClear.SunElevation, sHalf.SunElevation, 1e-4f);
            Assert.AreEqual(sClear.SunAzimuth, sHalf.SunAzimuth, 1e-4f);
            Assert.That(sHalf.FogEnd, Is.InRange(sBlizz.FogEnd, sClear.FogEnd));
            Assert.That(sHalf.SnowPerSecond, Is.InRange(sClear.SnowPerSecond, sBlizz.SnowPerSecond));
            Assert.That(sHalf.SunIntensity, Is.InRange(sBlizz.SunIntensity, sClear.SunIntensity));
            Assert.That(sHalf.SnowHardness, Is.InRange(sBlizz.SnowHardness, sClear.SnowHardness));
        }
    }
}
