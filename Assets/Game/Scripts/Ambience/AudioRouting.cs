using System;
using UnityEngine;
using UnityEngine.Audio;

namespace Mountain
{
    /// <summary>
    /// Mixer buses in Assets/Game/Audio/Main.mixer.
    /// </summary>
    public enum AudioBus
    {
        Master = 0,
        Music = 1,
        SFX = 2,
        Ambience = 3,
        UI = 4,
        Voice = 5
    }

    /// <summary>
    /// Acoustic mixer snapshots in Assets/Game/Audio/Main.mixer.
    /// </summary>
    public enum AudioSnapshotKind
    {
        Outdoor = 0,
        Indoor = 1,
        Gondola = 2,
        Paused = 3,
        DeepPowder = 4
    }

    /// <summary>
    /// Per-snapshot target attenuation duck (dB) and Lowpass Simple cutoff (Hz) for each world bus.
    /// Shared by Main.mixer asset generation, runtime snapshot transitions, and EditMode tests.
    /// </summary>
    public readonly struct AudioSnapshotProfile
    {
        public readonly AudioSnapshotKind Kind;
        public readonly float TransitionSeconds;
        public readonly float MusicDuckDb, SfxDuckDb, AmbienceDuckDb, VoiceDuckDb;
        public readonly float MusicCutoffHz, SfxCutoffHz, AmbienceCutoffHz, VoiceCutoffHz;

        public AudioSnapshotProfile(AudioSnapshotKind kind, float transitionSeconds,
                                    float musicDuckDb, float sfxDuckDb, float ambienceDuckDb, float voiceDuckDb,
                                    float musicCutoffHz, float sfxCutoffHz, float ambienceCutoffHz, float voiceCutoffHz)
        {
            Kind = kind;
            TransitionSeconds = transitionSeconds;
            MusicDuckDb = musicDuckDb;
            SfxDuckDb = sfxDuckDb;
            AmbienceDuckDb = ambienceDuckDb;
            VoiceDuckDb = voiceDuckDb;
            MusicCutoffHz = musicCutoffHz;
            SfxCutoffHz = sfxCutoffHz;
            AmbienceCutoffHz = ambienceCutoffHz;
            VoiceCutoffHz = voiceCutoffHz;
        }

        public float DuckDb(AudioBus bus) => bus switch
        {
            AudioBus.Music => MusicDuckDb,
            AudioBus.SFX => SfxDuckDb,
            AudioBus.Ambience => AmbienceDuckDb,
            AudioBus.Voice => VoiceDuckDb,
            _ => 0f
        };

        public float CutoffHz(AudioBus bus) => bus switch
        {
            AudioBus.Music => MusicCutoffHz,
            AudioBus.SFX => SfxCutoffHz,
            AudioBus.Ambience => AmbienceCutoffHz,
            AudioBus.Voice => VoiceCutoffHz,
            _ => 22000f
        };
    }

    /// <summary>
    /// Central Unity AudioMixer router for the entire project.
    /// Loads Assets/Game/Audio/Main.mixer, exposes slider-driven bus volumes, manages
    /// Outdoor/Indoor/Gondola/Paused/DeepPowder snapshots (lowpass + duck), routes all
    /// AudioSources to the right group, and enforces dopplerLevel = 0 everywhere.
    /// Zero per-frame allocations on the hot path.
    /// </summary>
    public static class AudioRouting
    {
        /// <summary>A moment of nothing, for a source that only holds a filter.</summary>
        public static AudioClip Silence => silence ? silence : silence = AudioClip.Create("Silence", 64, 1, 44100, false);
        static AudioClip silence;

        public const string MixerAssetPath = "Assets/Game/Audio/Main.mixer";
        public const string ConfigResourcePath = "AudioMixerConfig";
        public const string ConfigAssetPath = "Assets/Game/Audio/Resources/AudioMixerConfig.asset";
        public const float MinDb = -80f;
        public const float MaxDb = 0f;

        public const int BusCount = 6;
        public const int SnapshotCount = 5;

        public static readonly string[] GroupNames =
        {
            "Master", "Music", "SFX", "Ambience", "UI", "Voice"
        };

        public static readonly string[] VolumeParamNames =
        {
            "MasterVolume", "MusicVolume", "SFXVolume", "AmbienceVolume", "UIVolume", "VoiceVolume"
        };

        public static readonly string[] SnapshotNames =
        {
            "Outdoor", "Indoor", "Gondola", "Paused", "DeepPowder"
        };

        static readonly AudioSnapshotProfile[] Profiles =
        {
            // Outdoor: full open alpine brightness, zero ducking.
            new(AudioSnapshotKind.Outdoor, 0.55f,
                musicDuckDb: 0f, sfxDuckDb: 0f, ambienceDuckDb: 0f, voiceDuckDb: 0f,
                musicCutoffHz: 22000f, sfxCutoffHz: 22000f, ambienceCutoffHz: 22000f, voiceCutoffHz: 22000f),

            // Indoor: chalet/cafe/casino shelter muffles exterior ambience while keeping music, voice and interior SFX clear.
            new(AudioSnapshotKind.Indoor, 0.45f,
                musicDuckDb: 0f, sfxDuckDb: -2f, ambienceDuckDb: -9f, voiceDuckDb: -1f,
                musicCutoffHz: 18000f, sfxCutoffHz: 14000f, ambienceCutoffHz: 1800f, voiceCutoffHz: 16000f),

            // Gondola: closed cabin enclosure (maps gercek-ses 1.5 kHz exterior cap + cabin isolation).
            new(AudioSnapshotKind.Gondola, 0.50f,
                musicDuckDb: -8f, sfxDuckDb: -6f, ambienceDuckDb: -8f, voiceDuckDb: -5f,
                musicCutoffHz: 1600f, sfxCutoffHz: 2800f, ambienceCutoffHz: 1500f, voiceCutoffHz: 3000f),

            // Paused: heavy duck + warm lowpass on all world buses; UI stays untouched at 0 dB.
            new(AudioSnapshotKind.Paused, 0.20f,
                musicDuckDb: -10f, sfxDuckDb: -18f, ambienceDuckDb: -20f, voiceDuckDb: -18f,
                musicCutoffHz: 1200f, sfxCutoffHz: 900f, ambienceCutoffHz: 900f, voiceCutoffHz: 1000f),

            // DeepPowder: untracked snowpack absorbs highs and hushes world ambience (maps gercek-ses deep-snow muffle).
            new(AudioSnapshotKind.DeepPowder, 0.55f,
                musicDuckDb: -4f, sfxDuckDb: -2f, ambienceDuckDb: -4f, voiceDuckDb: -3f,
                musicCutoffHz: 4500f, sfxCutoffHz: 5200f, ambienceCutoffHz: 3800f, voiceCutoffHz: 4800f)
        };

        static AudioMixer mixer;
        static bool searched;
        static readonly AudioMixerGroup[] groups = new AudioMixerGroup[BusCount];
        static readonly AudioMixerSnapshot[] snapshots = new AudioMixerSnapshot[SnapshotCount];
        static readonly float[] currentDuckDb = new float[BusCount];
        static readonly float[] startDuckDb = new float[BusCount];
        static readonly float[] targetDuckDb = new float[BusCount];
        static readonly float[] lastPushedDb = { float.NaN, float.NaN, float.NaN, float.NaN, float.NaN, float.NaN };
        static AudioSnapshotKind currentSnapshot = AudioSnapshotKind.Outdoor;
        static float duckDuration, duckElapsed = 1f;
        static bool ducking;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            mixer = null;
            verified = false;
            searched = false;
            Array.Clear(groups, 0, groups.Length);
            Array.Clear(snapshots, 0, snapshots.Length);
            Array.Clear(currentDuckDb, 0, currentDuckDb.Length);
            Array.Clear(startDuckDb, 0, startDuckDb.Length);
            Array.Clear(targetDuckDb, 0, targetDuckDb.Length);
            for (int i = 0; i < lastPushedDb.Length; i++) lastPushedDb[i] = float.NaN;
            currentSnapshot = AudioSnapshotKind.Outdoor;
            duckDuration = 0f;
            duckElapsed = 1f;
            ducking = false;
        }

        /// <summary>Clears cached mixer lookup so tests or asset rebuilds can reload Main.mixer.</summary>
        public static void Reload()
        {
            ResetStatics();
            EnsureLoaded();
        }

        public static AudioSnapshotProfile ProfileFor(AudioSnapshotKind kind) => Profiles[(int)kind];
        public static string GroupName(AudioBus bus) => GroupNames[(int)bus];
        public static string VolumeParam(AudioBus bus) => VolumeParamNames[(int)bus];
        public static string SnapshotName(AudioSnapshotKind kind) => SnapshotNames[(int)kind];
        public static AudioSnapshotKind CurrentSnapshot => currentSnapshot;

        /// <summary>The loaded Main.mixer asset, or null if absent.</summary>
        public static AudioMixer Mixer
        {
            get
            {
                EnsureLoaded();
                return mixer;
            }
        }

        /// <summary>True when Main.mixer is loaded and its Master group is available.</summary>
        public static bool IsActive => EnsureLoaded() && HasAllGroupsAndParams();

        static bool verified;

        static bool HasAllGroupsAndParams()
        {
            if (verified && mixer) return true;
            for (int i = 0; i < BusCount; i++)
            {
                if (groups[i] == null || groups[i].name != GroupNames[i]) return false;
                if (!mixer.GetFloat(VolumeParamNames[i], out _)) return false;
            }
            verified = true;
            return true;
        }

        static bool EnsureLoaded()
        {
            if (mixer) return true;
            if (searched) return false;
            searched = true;

            var config = Resources.Load<AudioMixerConfig>(ConfigResourcePath);
            if (config && config.mainMixer)
                mixer = config.mainMixer;
#if UNITY_EDITOR
            if (!mixer)
                mixer = UnityEditor.AssetDatabase.LoadAssetAtPath<AudioMixer>(MixerAssetPath);
#endif
            if (!mixer) return false;

            for (int i = 0; i < BusCount; i++)
            {
                var found = mixer.FindMatchingGroups(GroupNames[i]);
                if (found != null)
                {
                    for (int g = 0; g < found.Length; g++)
                    {
                        if (found[g] && found[g].name == GroupNames[i])
                        {
                            groups[i] = found[g];
                            break;
                        }
                    }
                    if (!groups[i] && found.Length > 0)
                        groups[i] = found[0];
                }
            }

            for (int i = 0; i < SnapshotCount; i++)
                snapshots[i] = mixer.FindSnapshot(SnapshotNames[i]);

            return true;
        }

        public static AudioMixerGroup Group(AudioBus bus)
        {
            if (!EnsureLoaded()) return null;
            return groups[(int)bus] ?? groups[(int)AudioBus.Master];
        }

        public static AudioMixerSnapshot Snapshot(AudioSnapshotKind kind)
        {
            if (!EnsureLoaded()) return null;
            return snapshots[(int)kind];
        }

        /// <summary>Converts 0..1 linear slider gain to decibels (-80..0 dB).</summary>
        public static float LinearToDb(float linear)
        {
            if (linear <= 0.0001f) return MinDb;
            return Mathf.Clamp(20f * Mathf.Log10(linear), MinDb, MaxDb);
        }

        /// <summary>Converts decibels (-80..0 dB) back to linear gain (0..1).</summary>
        public static float DbToLinear(float db) => db <= MinDb ? 0f : Mathf.Pow(10f, db / 20f);

        /// <summary>
        /// Routes an AudioSource to the specified mixer group and enforces dopplerLevel = 0
        /// so teleports, station transitions and camera cuts never produce a jet roar.
        /// </summary>
        public static AudioSource Route(AudioSource source, AudioBus bus)
        {
            if (!source) return null;
            source.dopplerLevel = 0f;
            var group = Group(bus);
            if (group) source.outputAudioMixerGroup = group;
            return source;
        }

        /// <summary>Creates, configures and routes an AudioSource in a single call.</summary>
        public static AudioSource CreateSource(GameObject host, AudioBus bus, bool spatial = false,
                                               bool loop = false, AudioClip clip = null)
        {
            if (!host) return null;
            var source = host.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.spatialBlend = spatial ? 1f : 0f;
            source.loop = loop;
            source.clip = clip;
            return Route(source, bus);
        }

        /// <summary>
        /// Returns 1 when the source is routed through the active AudioMixer (the mixer bus already
        /// applies the player's volume slider), or the legacy GameSettings multiplier as fallback.
        /// Prevents double-attenuation.
        /// </summary>
        public static float SourceScale(AudioBus bus, AudioSource source = null)
        {
            if (IsActive && (!source || source.outputAudioMixerGroup != null))
                return 1f;
            return SliderValue(bus);
        }

        public static float SliderValue(AudioBus bus) => bus switch
        {
            AudioBus.Master => GameSettings.Volume,
            AudioBus.Music => GameSettings.Music,
            AudioBus.SFX => GameSettings.Effects,
            AudioBus.Ambience => GameSettings.Ambience,
            AudioBus.UI => GameSettings.UiAudio ? GameSettings.UiVolume : 0f,
            AudioBus.Voice => GameSettings.Voice,
            _ => 1f
        };

        /// <summary>
        /// Deterministic bus classification for Voice3D callers and auto-discovered scene AudioSources
        /// (UI, ResortAudioKit music speakers, crowd/kids voices, ambient beds, SFX one-shots).
        /// </summary>
        public static AudioBus InferBus(string sourceName, bool ambienceHint = false, bool ignoreListenerPause = false)
        {
            if (ignoreListenerPause) return AudioBus.UI;
            if (!string.IsNullOrEmpty(sourceName))
            {
                if (ContainsAny(sourceName, "UI Audio", "UI Sound", "MenuAudio"))
                    return AudioBus.UI;

                if (ContainsAny(sourceName, "Music", "Speaker", "Radio", "Apres"))
                    return AudioBus.Music;

                // Check ice chatter and animal breath before general voice rules.
                if (ContainsAny(sourceName, "IceChatter", "Ice Chatter"))
                    return AudioBus.SFX;

                if (ContainsAny(sourceName, "Horse Breath"))
                    return AudioBus.Ambience;

                if (ContainsAny(sourceName, "Talk", "Voice", "Breath", "Child", "Kids", "Cheer"))
                    return AudioBus.Voice;

                if (ContainsAny(sourceName, "Beep", "Klaxon", "Horn", "Latch", "Gate",
                                "Pole Hit", "Casino Sound", "Stomp", "Hazard", "Sluff",
                                "Passing Skis", "Their Boots", "Carrier", "Knock",
                                "Snowcat Diesel", "Their Snow", "Their Engine", "Stroke"))
                    return AudioBus.SFX;

                if (ContainsAny(sourceName, "Wind", "Forest", "Stillness", "Cabin", "Fire", "Crackle",
                                "Flag", "Rotor", "Station", "Distant Motor", "Cable", "Cannon",
                                "Murmur", "Ambience"))
                    return AudioBus.Ambience;
            }
            return ambienceHint ? AudioBus.Ambience : AudioBus.SFX;
        }

        /// <summary>
        /// Infers the right bus for an existing AudioSource by checking Voice3D metadata,
        /// pause-ignore flag, GameObject name, and parent name.
        /// </summary>
        public static AudioBus InferBus(AudioSource source)
        {
            if (!source) return AudioBus.SFX;
            if (source.TryGetComponent<Voice3D>(out var voice))
                return voice.Bus;
            if (source.transform.parent && source.transform.parent.TryGetComponent<Voice3D>(out var parentVoice))
                return parentVoice.Bus;
            if (source.ignoreListenerPause)
                return AudioBus.UI;

            var inferred = InferBus(source.gameObject.name, ambienceHint: false, ignoreListenerPause: false);
            if (inferred == AudioBus.SFX && source.transform.parent)
            {
                var parentBus = InferBus(source.transform.parent.name, ambienceHint: false, ignoreListenerPause: false);
                if (parentBus != AudioBus.SFX) return parentBus;
            }
            return inferred;
        }

        /// <summary>
        /// Finds any AudioSources in loaded scenes (and DontDestroyOnLoad) that do not yet have
        /// an outputAudioMixerGroup and routes them automatically with dopplerLevel = 0.
        /// </summary>
        public static int RouteUnassigned()
        {
            if (!IsActive) return 0;
            var all = UnityEngine.Object.FindObjectsByType<AudioSource>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            int routed = 0;
            for (int i = 0; i < all.Length; i++)
            {
                var src = all[i];
                if (!src) continue;
                if (src.dopplerLevel != 0f) src.dopplerLevel = 0f;
                if (src.outputAudioMixerGroup != null) continue;
                Route(src, InferBus(src));
                routed++;
            }
            return routed;
        }

        /// <summary>
        /// Pure snapshot priority selector mapping AcousticEnvironment and pause state to one of
        /// the five mixer snapshots: Paused > Gondola > Indoor > DeepPowder > Outdoor.
        /// </summary>
        public static AudioSnapshotKind SelectSnapshot(bool paused, bool inCabin, bool indoors,
                                                       float deepSnowMuffle, float sinkDepth)
        {
            if (paused) return AudioSnapshotKind.Paused;
            if (inCabin) return AudioSnapshotKind.Gondola;
            if (indoors) return AudioSnapshotKind.Indoor;
            if (deepSnowMuffle >= 0.45f || sinkDepth >= 0.16f) return AudioSnapshotKind.DeepPowder;
            return AudioSnapshotKind.Outdoor;
        }

        /// <summary>
        /// Transitions Main.mixer to the requested snapshot (driving real Lowpass Simple DSP filters)
        /// and blends per-bus ducking offsets additively with GameSettings slider volumes.
        /// </summary>
        public static void SetSnapshot(AudioSnapshotKind kind, float transitionSeconds = -1f)
        {
            var profile = ProfileFor(kind);
            float duration = transitionSeconds >= 0f ? transitionSeconds : profile.TransitionSeconds;
            currentSnapshot = kind;

            var snap = Snapshot(kind);
            if (snap) snap.TransitionTo(Mathf.Max(0f, duration));

            for (int i = 0; i < BusCount; i++)
            {
                startDuckDb[i] = currentDuckDb[i];
                targetDuckDb[i] = profile.DuckDb((AudioBus)i);
            }

            if (duration <= 0.001f)
            {
                for (int i = 0; i < BusCount; i++) currentDuckDb[i] = targetDuckDb[i];
                ducking = false;
                duckElapsed = 1f;
                duckDuration = 0f;
                PushVolumes(force: false);
            }
            else
            {
                duckDuration = duration;
                duckElapsed = 0f;
                ducking = true;
            }
        }

        /// <summary>Advances smoothed snapshot ducking using unscaled delta time (no-op when settled).</summary>
        public static void StepDucking(float unscaledDt)
        {
            if (!ducking || unscaledDt <= 0f) return;
            duckElapsed += unscaledDt;
            float t = duckDuration > 0.001f ? Mathf.Clamp01(duckElapsed / duckDuration) : 1f;
            float smooth = t * t * (3f - 2f * t);
            for (int i = 0; i < BusCount; i++)
                currentDuckDb[i] = Mathf.Lerp(startDuckDb[i], targetDuckDb[i], smooth);
            if (t >= 1f) ducking = false;
            PushVolumes(force: false);
        }

        /// <summary>Returns the current active duck offset in dB for a bus (for diagnostics & tests).</summary>
        public static float CurrentDuckDb(AudioBus bus) => currentDuckDb[(int)bus];

        /// <summary>
        /// Pushes all six GameSettings audio sliders (combined with active snapshot ducking)
        /// into Main.mixer exposed parameters. Returns true if Main.mixer was updated.
        /// </summary>
        public static bool ApplySettings()
        {
            if (!IsActive) return false;
            PushVolumes(force: true);
            return true;
        }

        static void PushVolumes(bool force)
        {
            if (!mixer || !HasAllGroupsAndParams()) return;
            for (int i = 0; i < BusCount; i++)
            {
                var bus = (AudioBus)i;
                float baseDb = LinearToDb(SliderValue(bus));
                float db = baseDb <= MinDb ? MinDb : Mathf.Clamp(baseDb + currentDuckDb[i], MinDb, MaxDb);
                if (!force && !float.IsNaN(lastPushedDb[i]) && Mathf.Abs(db - lastPushedDb[i]) < 0.02f)
                    continue;
                if (mixer.SetFloat(VolumeParamNames[i], db))
                    lastPushedDb[i] = db;
            }
        }

        static bool ContainsAny(string text, params string[] needles)
        {
            for (int i = 0; i < needles.Length; i++)
                if (text.IndexOf(needles[i], StringComparison.OrdinalIgnoreCase) >= 0)
                    return true;
            return false;
        }
    }
}
