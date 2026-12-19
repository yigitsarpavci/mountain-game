using System.IO;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Mountain.Tests
{
    public class AlpineWeatherTests
    {
        [Test]
        public void AltitudeAndNightTemperatureDriveHardnessVapourAndFrost()
        {
            float dawnBase = AlpineAtmosphere.BaseAirTemperatureC(5f, 0f);
            float afternoonBase = AlpineAtmosphere.BaseAirTemperatureC(14.5f, 0f);
            Assert.Less(dawnBase, afternoonBase - 6f, "pre-dawn should be much colder than mid-afternoon");

            float valleyTemp = AlpineAtmosphere.AirTemperatureAt(afternoonBase, 1000f);
            float summitTemp = AlpineAtmosphere.AirTemperatureAt(afternoonBase, 2600f);
            Assert.Less(summitTemp, valleyTemp - 9f, "summit is significantly colder than valley");

            // Colder altitude air freezes snow harder and produces more breath vapour & goggle frost.
            float warmHardness = AlpineAtmosphere.AltitudeSnowHardness(0.5f, valleyTemp, 0f);
            float coldHardness = AlpineAtmosphere.AltitudeSnowHardness(0.5f, summitTemp, 0f);
            Assert.Greater(coldHardness, warmHardness);

            Assert.Greater(AlpineAtmosphere.BreathVapourStrength(summitTemp),
                           AlpineAtmosphere.BreathVapourStrength(valleyTemp));
            Assert.AreEqual(0f, AlpineAtmosphere.BreathVapourStrength(5f), 1e-4f);

            float warmFrost = AlpineAtmosphere.GoggleFrostTarget(1f, 2f, 0f);
            float coldStormFrost = AlpineAtmosphere.GoggleFrostTarget(-12f, 12f, 1000f);
            Assert.AreEqual(0f, warmFrost, 1e-4f);
            Assert.Greater(coldStormFrost, 0.45f);
        }

        [Test]
        public void MorningValleyInversionFormsAtDawnAndBurnsOffByMidday()
        {
            var clear = WeatherProfile.For(Weather.Clear);
            var blizzard = WeatherProfile.For(Weather.Blizzard);

            float morning = AlpineAtmosphere.EvaluateValleyInversion(7f, clear);
            float noon = AlpineAtmosphere.EvaluateValleyInversion(12.5f, clear);
            float stormMorning = AlpineAtmosphere.EvaluateValleyInversion(7f, blizzard);

            Assert.Greater(morning, 0.7f, "calm alpine sunrise should hold a strong valley inversion");
            Assert.Less(noon, 0.05f, "valley inversion should burn off by midday");
            Assert.Less(stormMorning, 0.1f, "blizzard winds disperse thermal valley inversions");

            float inValley = AlpineAtmosphere.EvaluateValleyFogImmersion(100f, 160f, morning);
            float onSummit = AlpineAtmosphere.EvaluateValleyFogImmersion(420f, 160f, morning);
            Assert.Greater(inValley, 0.6f);
            Assert.AreEqual(0f, onSummit, 1e-4f);
        }

        [Test]
        public void FlatLightReducesContrastUnderOvercastAndBlizzard()
        {
            var clear = SkyState.Compose(TimeOfDay.Day, Weather.Clear);
            var cloudy = SkyState.Compose(TimeOfDay.Day, Weather.Cloudy);
            var blizzard = SkyState.Compose(TimeOfDay.Day, Weather.Blizzard);

            Assert.AreEqual(0f, clear.FlatLight, 1e-4f);
            Assert.Greater(cloudy.FlatLight, 0.6f);
            Assert.Greater(blizzard.FlatLight, cloudy.FlatLight);
            Assert.Less(cloudy.Contrast, clear.Contrast - 4f, "overcast flat light reduces visual contrast");
            Assert.Less(blizzard.Contrast, cloudy.Contrast);

            Assert.AreEqual(0f, clear.Whiteout, 1e-4f);
            Assert.Greater(blizzard.Whiteout, 0.8f);
            Assert.Greater(cloudy.PeakCloudCover, clear.PeakCloudCover);
        }

        [Test]
        public void OrographicSnowfallAndWindIncreaseWithAltitudeAndRidgeConvexity()
        {
            float valleySnow = AlpineAtmosphere.AltitudeSnowfallMultiplier(1000f);
            float summitSnow = AlpineAtmosphere.AltitudeSnowfallMultiplier(2600f);
            Assert.Greater(summitSnow, valleySnow * 1.8f);

            float valleyWind = AlpineAtmosphere.AltitudeWindMultiplier(1000f);
            float summitWind = AlpineAtmosphere.AltitudeWindMultiplier(2600f);
            Assert.Greater(summitWind, valleyWind * 1.5f);

            float ridge = AlpineAtmosphere.RidgeExposure(104f, 100f, 100f, 101f, 101f, 12f);
            float flat = AlpineAtmosphere.RidgeExposure(100f, 100f, 100f, 100f, 100f, 12f);
            float gully = AlpineAtmosphere.RidgeExposure(97f, 100f, 100f, 100f, 100f, 12f);
            Assert.Greater(ridge, 0.7f);
            Assert.AreEqual(0f, flat, 1e-4f);
            Assert.AreEqual(0f, gully, 1e-4f);
        }

        [Test]
        public void AlpenglowPeaksAtSunsetAndDawnAndVanishesUnderOvercast()
        {
            var sunset = SkyState.Compose(17.05f, Weather.Clear);
            var dawn = SkyState.Compose(7.05f, Weather.Clear);
            var noon = SkyState.Compose(TimeOfDay.Day, Weather.Clear);
            var night = SkyState.Compose(TimeOfDay.Night, Weather.Clear);
            var stormSunset = SkyState.Compose(17.05f, Weather.Blizzard);

            Assert.Greater(sunset.Alpenglow, 0.55f);
            Assert.Greater(dawn.Alpenglow, 0.25f);
            Assert.AreEqual(0f, noon.Alpenglow, 1e-4f);
            Assert.AreEqual(0f, night.Alpenglow, 1e-4f);
            Assert.Less(stormSunset.Alpenglow, 0.1f);
            Assert.Greater(sunset.AlpenglowColor.r, sunset.AlpenglowColor.g);
        }

        [Test]
        public void IceHaloAndSunDogsAppearOnColdClearDaysAndHideAtNightOrOvercast()
        {
            float coldMorningHalo = AlpineAtmosphere.EvaluateIceHalo(14f, 1f, -11f, 0f, out float dogs);
            float warmHalo = AlpineAtmosphere.EvaluateIceHalo(14f, 1f, 1f, 0f, out float warmDogs);
            float nightHalo = AlpineAtmosphere.EvaluateIceHalo(35f, 1f, -15f, 1f, out float nightDogs);
            float stormHalo = AlpineAtmosphere.EvaluateIceHalo(14f, 0.08f, -15f, 0f, out float stormDogs);

            Assert.Greater(coldMorningHalo, 0.7f);
            Assert.Greater(dogs, 0.6f);
            Assert.AreEqual(0f, warmHalo, 1e-4f);
            Assert.AreEqual(0f, warmDogs, 1e-4f);
            Assert.AreEqual(0f, nightHalo, 1e-4f);
            Assert.AreEqual(0f, nightDogs, 1e-4f);
            Assert.AreEqual(0f, stormHalo, 1e-4f);
            Assert.AreEqual(0f, stormDogs, 1e-4f);
        }

        [Test]
        public void MoonPhaseControlsIlluminationAndAdvancesAcrossDays()
        {
            Assert.AreEqual(0f, AlpineAtmosphere.MoonIlluminationForPhase(0f), 1e-4f);
            Assert.AreEqual(0.5f, AlpineAtmosphere.MoonIlluminationForPhase(0.25f), 1e-4f);
            Assert.AreEqual(1f, AlpineAtmosphere.MoonIlluminationForPhase(0.5f), 1e-4f);
            Assert.AreEqual(0.5f, AlpineAtmosphere.MoonIlluminationForPhase(0.75f), 1e-4f);

            var clear = WeatherProfile.For(Weather.Clear);
            var fullNight = SkyState.Compose(SkyState.NightHour, clear, 0.5f);
            var newNight = SkyState.Compose(SkyState.NightHour, clear, 0.0f);
            Assert.IsTrue(fullNight.IsMoon);
            Assert.Greater(fullNight.SunIntensity, newNight.SunIntensity * 2.5f);
            Assert.AreEqual(0.32f, fullNight.SunIntensity, 1e-3f, "full moon matches legacy night intensity");

            var clock = DayClock.At(23.5f);
            Assert.AreEqual(0, clock.DayIndex);
            clock.Step(60f); // +1 game hour -> crosses midnight to 00:30
            Assert.AreEqual(1, clock.DayIndex);
            float day0Phase = AlpineAtmosphere.MoonPhaseForDay(0, 0.25f);
            float day1Phase = AlpineAtmosphere.MoonPhaseForDay(1, 0.25f);
            Assert.Greater(day1Phase, day0Phase);
        }

        [Test]
        public void NightReflectionIntensityStaysDimmedForGondolaGlass()
        {
            Assert.AreEqual(1f, EnvironmentController.ReflectionIntensityForNight(0f), 1e-4f);
            Assert.LessOrEqual(EnvironmentController.ReflectionIntensityForNight(1f), 0.061f);
            Assert.Less(EnvironmentController.ReflectionIntensityForNight(0.5f), 0.6f);
        }

        [Test]
        public void PolyHavenHdriSelectorAndAssetsAreValid()
        {
            var clear = WeatherProfile.For(Weather.Clear);
            var cloudy = WeatherProfile.For(Weather.Cloudy);

            AlpineAtmosphere.SelectHdriBlend(12f, clear, 0f, out int dayA, out _, out _, out float dayW, out float dayExp);
            AlpineAtmosphere.SelectHdriBlend(22f, clear, 1f, out int nightA, out _, out _, out float nightW, out float nightExp);
            AlpineAtmosphere.SelectHdriBlend(12f, cloudy, 0f, out _, out int ovB, out float ovBlend, out _, out _);

            Assert.AreEqual(AlpineAtmosphere.HdriDay, dayA);
            Assert.AreEqual(AlpineAtmosphere.HdriNight, nightA);
            Assert.AreEqual(AlpineAtmosphere.HdriOvercast, ovB);
            Assert.Greater(ovBlend, 0.5f);
            Assert.Greater(dayW, 0.2f);
            Assert.Greater(nightW, 0.1f);
            Assert.Less(nightExp, dayExp * 0.45f, "night HDRI exposure must stay low");

            string dir = "Assets/Game/Resources/HDRI";
            Assert.IsTrue(File.Exists(Path.Combine(dir, "LICENSE.md")), "HDRI LICENSE.md missing");
            foreach (var name in new[]
            {
                // Pure-sky panoramas only: ground-level photos put giant trees on the horizon.
                "qwantani_dusk_2_puresky_2k.hdr", "rogland_moonlit_night_2k.hdr"
            })
            {
                string path = Path.Combine(dir, name);
                Assert.IsTrue(File.Exists(path), "Missing Poly Haven HDRI: " + path);
                Assert.Greater(new FileInfo(path).Length, 1_000_000, "HDRI file looks truncated: " + path);
            }
        }

        [Test]
        public void WeatherShadersCompileAndEffectGeometryIsWellFormed()
        {
            foreach (var shaderName in new[]
            {
                "Mountain/Sky", "Mountain/DistantPeaks", "Mountain/HeadlampBeam", "Mountain/ValleyCloud"
            })
            {
                var shader = Shader.Find(shaderName);
                Assert.IsNotNull(shader, shaderName + " not found");
                Assert.IsFalse(ShaderUtil.ShaderHasError(shader), shaderName + " has compile errors");
            }

            var cone = HeadlampBeamEffect.BuildConeMesh(0.05f, 8f, 18f, 16, 4);
            try
            {
                Assert.Greater(cone.vertexCount, 50);
                Assert.Greater(cone.triangles.Length, 100);
            }
            finally
            {
                Object.DestroyImmediate(cone);
            }

            Assert.AreEqual(0f, GoggleFrostEffect.FrostAlpha(0f, 0f), 1e-4f, "centre of goggles must stay clear");
            Assert.Greater(GoggleFrostEffect.FrostAlpha(0.96f, 0.96f), 0.25f, "outer corners gather frost rime");
        }
    }
}
