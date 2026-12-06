using System.IO;
using UnityEngine;

namespace Mountain
{
    /// <summary>
    /// Measures a built game's frame rate when started with "-measure-fps": after a short
    /// warm-up it records every frame time for a while, writes the average, the 1% low and
    /// the worst frame to fps.txt beside the save data and to the log, then quits.
    /// </summary>
    public class FrameMeter : MonoBehaviour
    {
        const float WarmUp = 8f, Span = 20f;

        readonly System.Collections.Generic.List<float> frames = new(4096);
        float started;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void StartIfAsked()
        {
            if (System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-measure-fps") < 0) return;
            var go = new GameObject("Frame Meter");
            DontDestroyOnLoad(go);
            go.AddComponent<FrameMeter>();
        }

        void Start() => started = Time.realtimeSinceStartup;

        void Update()
        {
            // Uncapped while measuring, so the figure shows the headroom and not the screen's refresh.
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = -1;
            float since = Time.realtimeSinceStartup - started;
            if (since < WarmUp) return;
            frames.Add(Time.unscaledDeltaTime);
            if (since < WarmUp + Span) return;
            Report();
            enabled = false;
            Application.Quit();
        }

        void Report()
        {
            frames.Sort();
            float sum = 0f;
            foreach (float f in frames) sum += f;
            float average = sum / Mathf.Max(1, frames.Count);
            // The slowest one percent of frames, averaged: what a stutter feels like.
            int slowCount = Mathf.Max(1, frames.Count / 100);
            float slow = 0f;
            for (int i = frames.Count - slowCount; i < frames.Count; i++) slow += frames[i];
            slow /= slowCount;
            string line = $"frames={frames.Count} avg_fps={1f / average:F1} avg_ms={average * 1000f:F2} " +
                          $"low1_fps={1f / slow:F1} worst_ms={frames[frames.Count - 1] * 1000f:F1} " +
                          $"screen={Screen.width}x{Screen.height} quality={QualitySettings.names[QualitySettings.GetQualityLevel()]}";
            Debug.Log("[FrameMeter] " + line);
            File.WriteAllText(Path.Combine(Application.persistentDataPath, "fps.txt"), line + "\n");
        }
    }
}
