using UnityEngine;
using UnityEngine.SceneManagement;

namespace Mountain
{
    /// <summary>
    /// Lightweight runtime driver for Main.mixer:
    /// - applies GameSettings audio sliders to exposed mixer parameters,
    /// - selects Outdoor / Indoor / Gondola / Paused / DeepPowder snapshots from AcousticEnvironment + pause state,
    /// - runs on unscaled time so Paused transitions work while Time.timeScale == 0,
    /// - periodically sweeps unassigned AudioSources so newly created sources are routed automatically.
    /// Zero per-frame allocations.
    /// </summary>
    public class AudioMixerDriver : MonoBehaviour
    {
        const float SweepIntervalSeconds = 1.5f;
        const float DeepPowderExitHoldSeconds = 0.25f;

        static AudioMixerDriver instance;

        AudioSnapshotKind activeSnapshot = AudioSnapshotKind.Outdoor;
        float nextSweepAt;
        float deepPowderHold;
        bool initialized;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            instance = null;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (instance) return;
            var go = new GameObject("Audio Mixer Driver") { hideFlags = HideFlags.DontSave };
            DontDestroyOnLoad(go);
            instance = go.AddComponent<AudioMixerDriver>();
        }

        void OnEnable()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
            GameSettings.Changed -= OnSettingsChanged;
            GameSettings.Changed += OnSettingsChanged;
            InitializeNow();
        }

        void OnDisable()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            GameSettings.Changed -= OnSettingsChanged;
        }

        void OnDestroy()
        {
            if (instance == this) instance = null;
        }

        void InitializeNow()
        {
            if (!AudioRouting.IsActive) return;
            AudioRouting.ApplySettings();
            AudioRouting.RouteUnassigned();
            if (!initialized)
            {
                initialized = true;
                activeSnapshot = AudioSnapshotKind.Outdoor;
                AudioRouting.SetSnapshot(AudioSnapshotKind.Outdoor, 0f);
            }
            nextSweepAt = Time.unscaledTime + SweepIntervalSeconds;
        }

        void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            AudioRouting.ApplySettings();
            AudioRouting.RouteUnassigned();
            nextSweepAt = Time.unscaledTime + 0.35f;
        }

        void OnSettingsChanged()
        {
            AudioRouting.ApplySettings();
        }

        void Update()
        {
            if (!AudioRouting.IsActive) return;

            float dt = Time.unscaledDeltaTime;
            bool paused = AudioListener.pause || Time.timeScale <= 0.001f;
            var env = AcousticEnvironment.Current;
            var wanted = AudioRouting.SelectSnapshot(paused, env.InCabin, env.Indoors, env.DeepSnowMuffle, env.SinkDepth);

            // Tiny hysteresis leaving DeepPowder so brief crests do not flutter the snapshot.
            if (wanted == AudioSnapshotKind.DeepPowder)
            {
                deepPowderHold = DeepPowderExitHoldSeconds;
            }
            else if (activeSnapshot == AudioSnapshotKind.DeepPowder && wanted == AudioSnapshotKind.Outdoor && deepPowderHold > 0f)
            {
                deepPowderHold -= dt;
                wanted = AudioSnapshotKind.DeepPowder;
            }
            else
            {
                deepPowderHold = 0f;
            }

            if (wanted != activeSnapshot)
            {
                activeSnapshot = wanted;
                AudioRouting.SetSnapshot(wanted);
            }

            AudioRouting.StepDucking(dt);

            if (Time.unscaledTime >= nextSweepAt)
            {
                nextSweepAt = Time.unscaledTime + SweepIntervalSeconds;
                AudioRouting.RouteUnassigned();
            }
        }
    }
}
