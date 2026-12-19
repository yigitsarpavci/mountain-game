using NUnit.Framework;
using UnityEngine;

namespace Mountain.Tests
{
    public class RealisticAudioTests
    {
        [Test]
        public void TemperatureDropsWithAltitudeAndNightAndProducesColdSqueak()
        {
            float warmVillageDay = AcousticEnvironment.EstimateTemperatureC(14.5f, 0f, 0.2f, 0f, 1f);
            float coldSummitNight = AcousticEnvironment.EstimateTemperatureC(4.5f, 900f, 0.9f, 0f, 1f);

            Assert.Less(coldSummitNight, warmVillageDay - 10f);
            Assert.Less(coldSummitNight, -12f);

            Assert.Less(AcousticEnvironment.ColdSqueakFactor(-2f), 0.01f);
            Assert.Greater(AcousticEnvironment.ColdSqueakFactor(-14f), 0.95f);

            Assert.Greater(AcousticEnvironment.WetSlushFactor(1f, 0.15f, 0f), 0.7f);
            Assert.Less(AcousticEnvironment.WetSlushFactor(-12f, 0.85f, 0f), 0.05f);
        }

        [Test]
        public void SnowLayerProfileMatchesSnowTypesAndTemperature()
        {
            Assert.AreEqual(SnowAudioKind.Ice, RiderAudio.ClassifySnow(1f, 0f, 0.6f, 0.9f, -10f));
            Assert.AreEqual(SnowAudioKind.Powder, RiderAudio.ClassifySnow(0f, 0.7f, 0f, 0.5f, -8f));
            Assert.AreEqual(SnowAudioKind.Slush, RiderAudio.ClassifySnow(0.8f, 0f, 0f, 0.15f, 1f));
            Assert.AreEqual(SnowAudioKind.Crust, RiderAudio.ClassifySnow(0.1f, 0.1f, 0f, 0.75f, -8f));
            Assert.AreEqual(SnowAudioKind.Groomed, RiderAudio.ClassifySnow(0.9f, 0f, 0f, 0.6f, -6f));

            RiderAudio.SnowLayerProfile(SnowAudioKind.Groomed, 15f, 0.7f, 0f, -2f,
                out float gVolMild, out float gPitchMild, out float gCutMild, out float gEdge, out float gIce);
            RiderAudio.SnowLayerProfile(SnowAudioKind.Groomed, 15f, 0.7f, 0f, -15f,
                out _, out float gPitchCold, out float gCutCold, out _, out _);
            RiderAudio.SnowLayerProfile(SnowAudioKind.Powder, 15f, 0.7f, 0f, -8f,
                out float pVol, out float pPitch, out float pCut, out float pEdge, out _);
            RiderAudio.SnowLayerProfile(SnowAudioKind.Ice, 15f, 0.7f, 0.2f, -10f,
                out _, out float iPitch, out float iCut, out _, out float iChatter);

            Assert.Greater(gPitchCold, gPitchMild, "sub-zero cold snow should sound higher/squeakier");
            Assert.Greater(gCutCold, gCutMild);
            Assert.Less(pCut, 3200f);
            Assert.Less(pCut, gCutMild);
            Assert.Less(pEdge, gEdge * 0.4f);
            Assert.Less(pVol, gVolMild);
            Assert.Less(pPitch, gPitchMild);
            Assert.Greater(iPitch, gPitchMild);
            Assert.Greater(iCut, gCutMild);
            Assert.AreEqual(0f, gIce, 1e-5f);
            Assert.Greater(iChatter, 0.5f);

            float lowEdgeMod = RiderAudio.IceChatterModulation(0.01f, 15f, 0.1f);
            float highEdgeMod = RiderAudio.IceChatterModulation(0.01f, 15f, 0.9f);
            Assert.That(lowEdgeMod, Is.InRange(0.5f, 1.1f));
            Assert.That(highEdgeMod, Is.InRange(0.5f, 1.1f));
            Assert.That(RiderAudio.CorduroyModulation(0.05f, 14f), Is.InRange(0.9f, 1.1f));
        }

        [Test]
        public void WindHeadHelmetProfileRespondsToSideHeadAngleHelmetAndCabin()
        {
            var vel = new Vector3(0f, 0f, 18f);
            var wind = Vector3.zero;

            // Looking straight into oncoming air.
            RiderAudio.WindHeadHelmetProfile(18f, vel, wind, Vector3.forward, Vector3.right,
                wearingHelmet: false, firstPerson: true, inCabin: false,
                out float straightLight, out float straightStrong, out float straightCut, out float straightPan);

            // Turning head 90 deg sideways so air hits right ear.
            RiderAudio.WindHeadHelmetProfile(18f, vel, wind, Vector3.left, Vector3.forward,
                wearingHelmet: false, firstPerson: true, inCabin: false,
                out float sideLight, out float sideStrong, out float sideCut, out float sidePan);

            Assert.Greater(sideStrong, straightStrong);
            Assert.Greater(sideCut, straightCut + 1000f);
            Assert.AreEqual(0f, straightPan, 1e-3f);
            Assert.Greater(Mathf.Abs(sidePan), 0.25f);

            // Helmet attenuates and low-passes wind (more strongly in FPV than 3rd person).
            RiderAudio.WindHeadHelmetProfile(18f, vel, wind, Vector3.forward, Vector3.right,
                wearingHelmet: true, firstPerson: true, inCabin: false,
                out _, out float helmetFpvStrong, out float helmetFpvCut, out _);
            RiderAudio.WindHeadHelmetProfile(18f, vel, wind, Vector3.forward, Vector3.right,
                wearingHelmet: true, firstPerson: false, inCabin: false,
                out _, out float helmetThirdStrong, out float helmetThirdCut, out _);

            Assert.Less(helmetFpvStrong, straightStrong * 0.7f);
            Assert.Less(helmetFpvCut, straightCut);
            Assert.Less(helmetFpvCut, helmetThirdCut);
            Assert.Less(helmetFpvStrong, helmetThirdStrong);

            // Gondola cabin drops exterior wind strongly and low-passes to 1.5 kHz.
            RiderAudio.WindHeadHelmetProfile(18f, vel, wind, Vector3.forward, Vector3.right,
                wearingHelmet: false, firstPerson: true, inCabin: true,
                out float cabinLight, out float cabinStrong, out float cabinCut, out float cabinPan);

            Assert.Less(cabinLight, straightLight * 0.3f);
            Assert.Less(cabinStrong, straightStrong * 0.3f);
            Assert.LessOrEqual(cabinCut, 1500f);
            Assert.AreEqual(0f, cabinPan, 1e-5f);
        }

        [Test]
        public void WorldMuffleDampensSnowfallDeepPowderAndCabin()
        {
            AcousticEnvironment.ComputeWorldMuffle(0f, 0f, 0f, false, false, false, false,
                out float clearGain, out float clearCut, out float clearSnow, out float clearDeep);
            AcousticEnvironment.ComputeWorldMuffle(1400f, 0f, 0f, false, false, false, false,
                out float snowGain, out float snowCut, out float snowMuffle, out _);
            AcousticEnvironment.ComputeWorldMuffle(0f, 0.9f, 0.4f, false, false, false, false,
                out float powderGain, out float powderCut, out _, out float deepMuffle);
            AcousticEnvironment.ComputeWorldMuffle(0f, 0f, 0f, true, false, false, false,
                out float cabinGain, out float cabinCut, out _, out _);

            Assert.AreEqual(1f, clearGain, 1e-4f);
            Assert.AreEqual(21000f, clearCut, 1e-2f);
            Assert.AreEqual(0f, clearSnow, 1e-4f);
            Assert.AreEqual(0f, clearDeep, 1e-4f);

            Assert.Greater(snowMuffle, 0.9f);
            Assert.Less(snowGain, 0.7f);
            Assert.Less(snowCut, 5500f);

            Assert.Greater(deepMuffle, 0.7f);
            Assert.Less(powderGain, clearGain);
            Assert.Less(powderCut, 7500f);

            Assert.Less(cabinGain, 0.3f);
            Assert.LessOrEqual(cabinCut, 1500f);

            // Voice3D honours weather muffle outdoors, ignores outdoor weather when both are indoors, and walls muffle hardest.
            Voice3D.EffectiveMuffle(10f, false, false, snowCut, snowGain, out float outCut, out float outGain);
            Voice3D.EffectiveMuffle(10f, false, true, snowCut, snowGain, out float inCut, out float inGain);
            Voice3D.EffectiveMuffle(10f, true, false, clearCut, clearGain, out float wallCut, out float wallGain);

            Assert.LessOrEqual(outCut, snowCut + 1f);
            Assert.AreEqual(snowGain, outGain, 1e-4f);
            Assert.Greater(inCut, outCut);
            Assert.AreEqual(1f, inGain, 1e-4f);
            Assert.AreEqual(750f, wallCut, 1e-2f);
            Assert.AreEqual(0.18f, wallGain, 1e-4f);
        }

        [Test]
        public void ColdClearNightStillnessOnlyPeaksOnCalmFreezingClearNights()
        {
            float coldClearNight = AcousticEnvironment.ComputeColdNightStillness(1f, 1f, -14f, 0.8f, 0f, false, false);
            float sunnyDay = AcousticEnvironment.ComputeColdNightStillness(0f, 1f, -14f, 0.8f, 0f, false, false);
            float snowingNight = AcousticEnvironment.ComputeColdNightStillness(1f, 0.2f, -14f, 4f, 800f, false, false);
            float windyNight = AcousticEnvironment.ComputeColdNightStillness(1f, 1f, -14f, 9f, 0f, false, false);
            float indoorsNight = AcousticEnvironment.ComputeColdNightStillness(1f, 1f, -14f, 0.8f, 0f, true, false);

            Assert.Greater(coldClearNight, 0.9f);
            Assert.AreEqual(0f, sunnyDay, 1e-4f);
            Assert.AreEqual(0f, snowingNight, 1e-4f);
            Assert.AreEqual(0f, windyNight, 1e-4f);
            Assert.AreEqual(0f, indoorsNight, 1e-4f);

            float stopped = AcousticEnvironment.StillnessPresence(coldClearNight, 0f);
            float skiingFast = AcousticEnvironment.StillnessPresence(coldClearNight, 12f);
            Assert.Greater(stopped, 0.9f);
            Assert.AreEqual(0f, skiingFast, 1e-4f);
        }

        [Test]
        public void ReverbProfileMatchesEnvironmentsAndSnowfallDamping()
        {
            var open = AcousticEnvironment.ComputeReverbProfile(0f, 0f, 0f, 0f, 0f, false, false);
            var forest = AcousticEnvironment.ComputeReverbProfile(1f, 0f, 0f, 0f, 0f, false, false);
            var cliff = AcousticEnvironment.ComputeReverbProfile(0f, 1f, 0f, 0f, 0f, false, false);
            var cabin = AcousticEnvironment.ComputeReverbProfile(0f, 0f, 0f, 0f, 0f, true, false);
            var forestSnowing = AcousticEnvironment.ComputeReverbProfile(1f, 0f, 0f, 1f, 0f, false, false);

            Assert.That(open.DecayTime, Is.InRange(0.3f, 0.6f));
            Assert.LessOrEqual(open.WetLevelDb, -18f);

            Assert.That(forest.DecayTime, Is.InRange(0.8f, 1.4f));
            Assert.Greater(forest.DecayTime, open.DecayTime);
            Assert.AreEqual(4000f, forest.WetCutoffHz, 200f);

            Assert.Greater(cliff.DecayTime, forest.DecayTime);
            Assert.Greater(cliff.PreDelay, forest.PreDelay);

            Assert.That(cabin.DecayTime, Is.InRange(0.15f, 0.3f));

            // Fresh snowfall multiplies decay by ~0.6 and cuts wet by -3 dB.
            Assert.AreEqual(forest.DecayTime * 0.6f, forestSnowing.DecayTime, 0.05f);
            Assert.AreEqual(forest.WetLevelDb - 3f, forestSnowing.WetLevelDb, 0.1f);
        }

        [Test]
        public void BootSurfaceClassifiesSnowWoodAndMetal()
        {
            Assert.AreEqual(BootSurface.Snow, AcousticEnvironment.ClassifyBootSurface(false, "Terrain", "World", "SnowTerrain"));
            Assert.AreEqual(BootSurface.Wood, AcousticEnvironment.ClassifyBootSurface(true, "Floor", "Chalet", "Plaster"));
            Assert.AreEqual(BootSurface.Wood, AcousticEnvironment.ClassifyBootSurface(false, "TerraceDeck", "Village", "StationWood"));
            Assert.AreEqual(BootSurface.Metal, AcousticEnvironment.ClassifyBootSurface(false, "MetalStairs", "LiftStation", "LampSteel"));
            Assert.AreEqual(BootSurface.Metal, AcousticEnvironment.ClassifyBootSurface(false, "Grate", "Gondola", "RailSteel"));
        }

        [Test]
        public void ExertionClothAndForestWindRespondRealistically()
        {
            float tired = 0f;
            for (int i = 0; i < 60; i++)
                tired = RiderAudio.StepExertion(tired, 14f, 0.85f, 0.35f, false, false, false, 600f, 0.1f);
            Assert.Greater(tired, 0.5f);

            float rested = tired;
            for (int i = 0; i < 120; i++)
                rested = RiderAudio.StepExertion(rested, 0f, 0f, 0f, false, false, false, 0f, 0.1f);
            Assert.Less(rested, tired * 0.4f);

            float tightSlow = RiderAudio.ClothRustleLevel(3f, 0f, false, 0f, 0f);
            float baggyFast = RiderAudio.ClothRustleLevel(22f, 4f, false, 0f, 1f);
            Assert.Greater(baggyFast, tightSlow + 0.4f);

            WorldSounds.ForestWindLevel(0f, 10f, 1.2f, false, false, out float openBed, out float openSwell, out _);
            WorldSounds.ForestWindLevel(0.9f, 10f, 1.2f, false, false, out float treeBed, out float treeSwell, out float treeCut);
            WorldSounds.ForestWindLevel(0.9f, 10f, 1.2f, true, false, out float indoorBed, out float indoorSwell, out _);

            Assert.AreEqual(0f, openBed, 1e-5f);
            Assert.AreEqual(0f, openSwell, 1e-5f);
            Assert.Greater(treeBed, 0.15f);
            Assert.Greater(treeSwell, 0.20f);
            Assert.Greater(treeCut, 2000f);
            Assert.AreEqual(0f, indoorBed, 1e-5f);
            Assert.AreEqual(0f, indoorSwell, 1e-5f);
        }

        [Test]
        public void SoundKitProceduralClipsHaveValidNonSilentSamplesAndVoice3DKeepsZeroDoppler()
        {
            AudioClip[] clips =
            {
                SoundKit.SkiClack("TestClack", 1),
                SoundKit.MetalBootStep("TestMetal", 2),
                SoundKit.RailClank("TestRail", 3),
                SoundKit.CrustCrackle("TestCrust", 4),
                SoundKit.NylonRustle("TestNylon", 5),
                SoundKit.Breath("TestIn", 6, false),
                SoundKit.Breath("TestOut", 7, true),
                SoundKit.ColdNightStillness("TestStill", 8)
            };
            var holder = new GameObject("AudioTestHolder");
            try
            {
                foreach (var clip in clips)
                {
                    Assert.IsNotNull(clip);
                    Assert.Greater(clip.samples, 100);
                    var buf = new float[clip.samples];
                    Assert.IsTrue(clip.GetData(buf, 0));
                    float peak = 0f;
                    for (int i = 0; i < buf.Length; i++)
                    {
                        Assert.IsFalse(float.IsNaN(buf[i]) || float.IsInfinity(buf[i]));
                        peak = Mathf.Max(peak, Mathf.Abs(buf[i]));
                    }
                    Assert.Greater(peak, 0.05f, clip.name + " should not be silent");
                    Assert.LessOrEqual(peak, 1.0f, clip.name + " should not clip");
                }

                var voice = Voice3D.Make("TestVoice", holder.transform, Vector3.zero, clips[0], 75f);
                var src = voice.GetComponent<AudioSource>();
                Assert.AreEqual(0f, src.dopplerLevel, 1e-5f, "Voice3D must keep dopplerLevel = 0");
            }
            finally
            {
                Object.DestroyImmediate(holder);
                foreach (var clip in clips)
                    if (clip) Object.DestroyImmediate(clip);
            }
        }
    }
}
