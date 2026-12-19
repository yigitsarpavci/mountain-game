using System;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.Audio;

namespace Mountain.Tests
{
    public class AudioMixerRoutingTests
    {
        const BindingFlags AnyBinding = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;

        [SetUp]
        public void SetUp()
        {
            AudioRouting.Reload();
        }

        [TearDown]
        public void TearDown()
        {
            AudioRouting.SetSnapshot(AudioSnapshotKind.Outdoor, 0f);
            AudioRouting.ApplySettings();
        }

        [Test]
        public void MainMixerAssetExistsWithExpectedGroupsSnapshotsAndExposedVolumes()
        {
            var mixer = AssetDatabase.LoadAssetAtPath<AudioMixer>(AudioRouting.MixerAssetPath);
            Assert.IsNotNull(mixer, "Expected AudioMixer at " + AudioRouting.MixerAssetPath);

            var config = Resources.Load<AudioMixerConfig>(AudioRouting.ConfigResourcePath);
            Assert.IsNotNull(config, "Expected Resources/AudioMixerConfig.asset");
            Assert.AreSame(mixer, config.mainMixer, "AudioMixerConfig.mainMixer must point to Main.mixer");
            Assert.IsTrue(AudioRouting.IsActive, "AudioRouting should load Main.mixer cleanly");
            Assert.AreSame(mixer, AudioRouting.Mixer);

            // Verify all 6 required groups exist.
            foreach (AudioBus bus in Enum.GetValues(typeof(AudioBus)))
            {
                var grp = AudioRouting.Group(bus);
                Assert.IsNotNull(grp, "Missing AudioMixerGroup: " + bus);
                Assert.AreEqual(AudioRouting.GroupName(bus), grp.name);
            }

            // Verify all 5 required snapshots exist.
            foreach (AudioSnapshotKind snapKind in Enum.GetValues(typeof(AudioSnapshotKind)))
            {
                var snap = AudioRouting.Snapshot(snapKind);
                Assert.IsNotNull(snap, "Missing AudioMixerSnapshot: " + snapKind);
                Assert.AreEqual(AudioRouting.SnapshotName(snapKind), snap.name);
            }

            // Verify all 6 exposed volume parameters exist on the AudioMixerController.
            var mixerCtrlType = typeof(Editor).Assembly.GetType("UnityEditor.Audio.AudioMixerController");
            Assert.IsNotNull(mixerCtrlType);
            var exposed = (Array)mixerCtrlType.GetProperty("exposedParameters", AnyBinding).GetValue(mixer);
            Assert.AreEqual(AudioRouting.BusCount, exposed.Length, "All 6 bus volumes should be exposed");

            foreach (AudioBus bus in Enum.GetValues(typeof(AudioBus)))
            {
                string wanted = AudioRouting.VolumeParam(bus);
                bool found = false;
                foreach (var entry in exposed)
                {
                    var name = (string)entry.GetType().GetField("name", AnyBinding).GetValue(entry);
                    if (name == wanted) { found = true; break; }
                }
                Assert.IsTrue(found, "Missing exposed parameter: " + wanted);
            }
        }

        [Test]
        public void SnapshotsConfigureExpectedLowpassCutoffsAndDuckLevels()
        {
            var mixer = AssetDatabase.LoadAssetAtPath<AudioMixer>(AudioRouting.MixerAssetPath);
            Assert.IsNotNull(mixer);

            var editorAsm = typeof(Editor).Assembly;
            var mixerCtrlType = editorAsm.GetType("UnityEditor.Audio.AudioMixerController");
            var groupCtrlType = editorAsm.GetType("UnityEditor.Audio.AudioMixerGroupController");
            var effectCtrlType = editorAsm.GetType("UnityEditor.Audio.AudioMixerEffectController");
            var effectDefsType = editorAsm.GetType("UnityEditor.Audio.MixerEffectDefinitions");

            effectDefsType.GetMethod("Refresh", AnyBinding)?.Invoke(null, null);
            string cutoffParam = "Cutoff freq";
            var paramArr = effectDefsType.GetMethod("GetEffectParameters", AnyBinding)?.Invoke(null, new object[] { "Lowpass Simple" }) as Array;
            if (paramArr != null)
            {
                foreach (var p in paramArr)
                {
                    var n = p.GetType().GetField("name", AnyBinding)?.GetValue(p) as string;
                    if (!string.IsNullOrEmpty(n) && n.IndexOf("cutoff", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        cutoffParam = n;
                        break;
                    }
                }
            }

            var getVol = groupCtrlType.GetMethod("GetValueForVolume", AnyBinding);
            var effectsProp = groupCtrlType.GetProperty("effects", AnyBinding);
            var effectNameProp = effectCtrlType.GetProperty("effectName", AnyBinding);
            var getEffectParam = effectCtrlType.GetMethod("GetValueForParameter", AnyBinding);

            // World buses have Lowpass Simple; UI bus stays unfiltered.
            foreach (AudioBus bus in new[] { AudioBus.Music, AudioBus.SFX, AudioBus.Ambience, AudioBus.Voice })
            {
                var grp = AudioRouting.Group(bus);
                var effects = (Array)effectsProp.GetValue(grp);
                object lowpass = null;
                foreach (var fx in effects)
                    if ((string)effectNameProp.GetValue(fx) == "Lowpass Simple") { lowpass = fx; break; }
                Assert.IsNotNull(lowpass, bus + " group must have a Lowpass Simple effect");

                foreach (AudioSnapshotKind kind in Enum.GetValues(typeof(AudioSnapshotKind)))
                {
                    var snap = AudioRouting.Snapshot(kind);
                    var profile = AudioRouting.ProfileFor(kind);
                    float volDb = (float)getVol.Invoke(grp, new object[] { mixer, snap });
                    float cutHz = (float)getEffectParam.Invoke(lowpass, new object[] { mixer, snap, cutoffParam });

                    Assert.AreEqual(profile.DuckDb(bus), volDb, 0.1f, $"{kind}/{bus} duck dB mismatch");
                    Assert.AreEqual(profile.CutoffHz(bus), cutHz, 5f, $"{kind}/{bus} lowpass cutoff mismatch");
                }
            }

            // UI group must never be ducked or lowpassed in any snapshot (including Paused).
            var uiGroup = AudioRouting.Group(AudioBus.UI);
            var uiEffects = (Array)effectsProp.GetValue(uiGroup);
            foreach (var fx in uiEffects)
                Assert.AreNotEqual("Lowpass Simple", (string)effectNameProp.GetValue(fx), "UI must not be lowpassed");
            foreach (AudioSnapshotKind kind in Enum.GetValues(typeof(AudioSnapshotKind)))
            {
                float uiDb = (float)getVol.Invoke(uiGroup, new object[] { mixer, AudioRouting.Snapshot(kind) });
                Assert.AreEqual(0f, uiDb, 0.05f, $"UI must stay at 0 dB in snapshot {kind}");
            }

            // Acoustic sanity against gercek-ses-RAPOR.md:
            var gondola = AudioRouting.ProfileFor(AudioSnapshotKind.Gondola);
            var deepPowder = AudioRouting.ProfileFor(AudioSnapshotKind.DeepPowder);
            var indoor = AudioRouting.ProfileFor(AudioSnapshotKind.Indoor);
            var paused = AudioRouting.ProfileFor(AudioSnapshotKind.Paused);

            Assert.LessOrEqual(gondola.AmbienceCutoffHz, 1600f);
            Assert.Less(gondola.AmbienceDuckDb, -5f);
            Assert.Less(deepPowder.AmbienceCutoffHz, 5000f);
            Assert.Less(deepPowder.SfxCutoffHz, 6000f);
            Assert.Less(indoor.AmbienceDuckDb, -6f);
            Assert.AreEqual(0f, indoor.MusicDuckDb, 0.01f);
            Assert.LessOrEqual(paused.AmbienceDuckDb, -15f);
            Assert.LessOrEqual(paused.SfxCutoffHz, 1200f);
        }

        [Test]
        public void Voice3DRoutesResortAudioKitUsersAndPreservesDopplerAndSettleSeconds()
        {
            Assert.AreEqual(1.5f, Voice3D.SettleSeconds, 1e-5f, "Voice3D.SettleSeconds must stay 1.5s");

            var root = new GameObject("Voice3DRoutingTestRoot");
            try
            {
                var cases = new (string name, bool ambience, AudioBus expected)[]
                {
                    ("Mehana Speaker Music", true, AudioBus.Music),
                    ("Hub Terrace Speaker Music", true, AudioBus.Music),
                    ("Bar Talk", true, AudioBus.Voice),
                    ("Ski School Kids", true, AudioBus.Voice),
                    ("Child", true, AudioBus.Voice),
                    ("Snow Cannon Roar", true, AudioBus.Ambience),
                    ("Rotor Noise", true, AudioBus.Ambience),
                    ("Crackle", true, AudioBus.Ambience),
                    ("Horse Breath", true, AudioBus.Ambience),
                    ("Gondola Bottom Station", true, AudioBus.Ambience),
                    ("Ticket Gate Beep", true, AudioBus.SFX),
                    ("Station Klaxon", true, AudioBus.SFX),
                    ("Bar Latch", false, AudioBus.SFX),
                    ("Snowcat Diesel", true, AudioBus.SFX),
                    ("Snowcat Beep", true, AudioBus.SFX),
                    ("Boot Stomp", true, AudioBus.SFX),
                    ("Snow Hazard SFX", false, AudioBus.SFX),
                };

                foreach (var (name, amb, expected) in cases)
                {
                    var voice = Voice3D.Make(name, root.transform, Vector3.zero, null, 76f, loop: false, ambience: amb);
                    var src = voice.GetComponent<AudioSource>();
                    Assert.AreEqual(expected, voice.Bus, $"Voice3D bus mismatch for '{name}'");
                    Assert.AreSame(AudioRouting.Group(expected), src.outputAudioMixerGroup, $"Mixer group mismatch for '{name}'");
                    Assert.AreEqual(0f, src.dopplerLevel, 1e-5f, $"dopplerLevel must be 0 for '{name}'");
                }
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        [Test]
        public void RouteUnassignedAutomaticallyRoutesSceneSourcesAndEnforcesZeroDoppler()
        {
            var root = new GameObject("AutoRouteRoot");
            try
            {
                AudioSource MakeRaw(string name, bool ignorePause = false)
                {
                    var go = new GameObject(name);
                    go.transform.SetParent(root.transform, false);
                    var src = go.AddComponent<AudioSource>();
                    src.dopplerLevel = 1f;
                    src.ignoreListenerPause = ignorePause;
                    return src;
                }

                var uiSrc = MakeRaw("UI Audio", ignorePause: true);
                var casinoSfx = MakeRaw("Casino Sound");
                var casinoAmb = MakeRaw("Casino Murmur");
                var poleHit = MakeRaw("Pole Hits");
                var musicSrc = MakeRaw("Apres Terrace Music");
                var voiceSrc = MakeRaw("Crowd Talk");

                int routed = AudioRouting.RouteUnassigned();
                Assert.GreaterOrEqual(routed, 6);

                Assert.AreSame(AudioRouting.Group(AudioBus.UI), uiSrc.outputAudioMixerGroup);
                Assert.AreSame(AudioRouting.Group(AudioBus.SFX), casinoSfx.outputAudioMixerGroup);
                Assert.AreSame(AudioRouting.Group(AudioBus.Ambience), casinoAmb.outputAudioMixerGroup);
                Assert.AreSame(AudioRouting.Group(AudioBus.SFX), poleHit.outputAudioMixerGroup);
                Assert.AreSame(AudioRouting.Group(AudioBus.Music), musicSrc.outputAudioMixerGroup);
                Assert.AreSame(AudioRouting.Group(AudioBus.Voice), voiceSrc.outputAudioMixerGroup);

                foreach (var src in new[] { uiSrc, casinoSfx, casinoAmb, poleHit, musicSrc, voiceSrc })
                    Assert.AreEqual(0f, src.dopplerLevel, 1e-5f, "Auto-routed source must keep dopplerLevel = 0");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        [Test]
        public void RiderAudioAndWorldSoundsRouteEverySourceWithZeroDoppler()
        {
            var riderGo = new GameObject("RiderAudioTest");
            var worldGo = new GameObject("WorldSoundsTest");
            try
            {
                var riderAudio = riderGo.AddComponent<RiderAudio>();
                typeof(RiderAudio).GetMethod("Start", AnyBinding).Invoke(riderAudio, null);

                var riderSources = riderGo.GetComponentsInChildren<AudioSource>(true);
                Assert.GreaterOrEqual(riderSources.Length, 20, "RiderAudio should create layered channels and shot pool");

                bool hasAmb = false, hasSfx = false, hasVoice = false;
                foreach (var src in riderSources)
                {
                    Assert.IsNotNull(src.outputAudioMixerGroup, "Unrouted RiderAudio source on " + src.gameObject.name);
                    Assert.AreEqual(0f, src.dopplerLevel, 1e-5f, "RiderAudio source must keep dopplerLevel = 0 on " + src.gameObject.name);
                    if (src.outputAudioMixerGroup == AudioRouting.Group(AudioBus.Ambience)) hasAmb = true;
                    if (src.outputAudioMixerGroup == AudioRouting.Group(AudioBus.SFX)) hasSfx = true;
                    if (src.outputAudioMixerGroup == AudioRouting.Group(AudioBus.Voice)) hasVoice = true;
                }
                Assert.IsTrue(hasAmb, "RiderAudio must route wind/stillness/cabin to Ambience");
                Assert.IsTrue(hasSfx, "RiderAudio must route snow/ice/powder/shots/engine to SFX");
                Assert.IsTrue(hasVoice, "RiderAudio must route breathing to Voice");

                var worldSounds = worldGo.AddComponent<WorldSounds>();
                typeof(WorldSounds).GetMethod("SetupForestWind", AnyBinding).Invoke(worldSounds, null);
                var forestSources = worldGo.GetComponentsInChildren<AudioSource>(true);
                Assert.GreaterOrEqual(forestSources.Length, 3);
                foreach (var src in forestSources)
                {
                    Assert.AreSame(AudioRouting.Group(AudioBus.Ambience), src.outputAudioMixerGroup);
                    Assert.AreEqual(0f, src.dopplerLevel, 1e-5f);
                }

                typeof(RiderAudio).GetMethod("OnDestroy", AnyBinding).Invoke(riderAudio, null);
                typeof(WorldSounds).GetMethod("OnDestroy", AnyBinding).Invoke(worldSounds, null);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(riderGo);
                UnityEngine.Object.DestroyImmediate(worldGo);
            }
        }

        [Test]
        public void GameSettingsAudioSlidersClampAndMapToMixerDecibels()
        {
            Assert.AreEqual(AudioRouting.MinDb, AudioRouting.LinearToDb(0f), 1e-4f);
            Assert.AreEqual(0f, AudioRouting.LinearToDb(1f), 1e-4f);
            Assert.AreEqual(-6.0206f, AudioRouting.LinearToDb(0.5f), 0.02f);
            Assert.AreEqual(0.5f, AudioRouting.DbToLinear(AudioRouting.LinearToDb(0.5f)), 1e-3f);

            float prevVol = GameSettings.Volume, prevFx = GameSettings.Effects, prevAmb = GameSettings.Ambience;
            float prevMus = GameSettings.Music, prevVoice = GameSettings.Voice, prevUi = GameSettings.UiVolume;
            bool prevUiOn = GameSettings.UiAudio;
            try
            {
                GameSettings.Music = 2f;
                Assert.AreEqual(1f, GameSettings.Music, 1e-5f);
                GameSettings.Music = -1f;
                Assert.AreEqual(0f, GameSettings.Music, 1e-5f);
                GameSettings.Music = 0.5f;
                Assert.AreEqual(0.5f, AudioRouting.SliderValue(AudioBus.Music), 1e-5f);

                GameSettings.Voice = 0.75f;
                Assert.AreEqual(0.75f, AudioRouting.SliderValue(AudioBus.Voice), 1e-5f);

                GameSettings.UiVolume = 0.6f;
                GameSettings.UiAudio = true;
                Assert.AreEqual(0.6f, AudioRouting.SliderValue(AudioBus.UI), 1e-5f);
                GameSettings.UiAudio = false;
                Assert.AreEqual(0f, AudioRouting.SliderValue(AudioBus.UI), 1e-5f);

                Assert.IsTrue(AudioRouting.ApplySettings());
            }
            finally
            {
                GameSettings.Volume = prevVol;
                GameSettings.Effects = prevFx;
                GameSettings.Ambience = prevAmb;
                GameSettings.Music = prevMus;
                GameSettings.Voice = prevVoice;
                GameSettings.UiVolume = prevUi;
                GameSettings.UiAudio = prevUiOn;
            }
        }

        [Test]
        public void SnapshotSelectionPriorityAndDuckBlendingMatchEnvironmentStates()
        {
            Assert.AreEqual(AudioSnapshotKind.Outdoor, AudioRouting.SelectSnapshot(false, false, false, 0f, 0f));
            Assert.AreEqual(AudioSnapshotKind.DeepPowder, AudioRouting.SelectSnapshot(false, false, false, 0.6f, 0f));
            Assert.AreEqual(AudioSnapshotKind.DeepPowder, AudioRouting.SelectSnapshot(false, false, false, 0.1f, 0.25f));
            Assert.AreEqual(AudioSnapshotKind.Indoor, AudioRouting.SelectSnapshot(false, false, true, 0.8f, 0.3f));
            Assert.AreEqual(AudioSnapshotKind.Gondola, AudioRouting.SelectSnapshot(false, true, true, 0.8f, 0.3f));
            Assert.AreEqual(AudioSnapshotKind.Paused, AudioRouting.SelectSnapshot(true, true, true, 0.8f, 0.3f));

            AudioRouting.SetSnapshot(AudioSnapshotKind.Outdoor, 0f);
            Assert.AreEqual(0f, AudioRouting.CurrentDuckDb(AudioBus.Ambience), 1e-4f);

            AudioRouting.SetSnapshot(AudioSnapshotKind.Gondola, 0.5f);
            AudioRouting.StepDucking(0.25f);
            float midAmb = AudioRouting.CurrentDuckDb(AudioBus.Ambience);
            Assert.Less(midAmb, -1f);
            Assert.Greater(midAmb, AudioRouting.ProfileFor(AudioSnapshotKind.Gondola).AmbienceDuckDb);

            AudioRouting.StepDucking(0.5f);
            Assert.AreEqual(AudioRouting.ProfileFor(AudioSnapshotKind.Gondola).AmbienceDuckDb,
                            AudioRouting.CurrentDuckDb(AudioBus.Ambience), 0.05f);
            Assert.AreEqual(0f, AudioRouting.CurrentDuckDb(AudioBus.UI), 1e-4f);
        }
    }
}
