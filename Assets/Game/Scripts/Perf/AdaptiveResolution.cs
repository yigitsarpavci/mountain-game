using UnityEngine;

namespace Mountain
{
    /// <summary>
    /// Keeps the frame rate smooth on a weaker GPU (an M2 laptop in the editor, say): when the
    /// frames run long the picture is drawn at a smaller size and the upscaler fills the rest;
    /// when there is room again it grows back. Steps are small and rare, so the switch is not felt.
    /// Far shadows and far models are touched only when that was not enough, or when the processor is what is slow:
    /// the upscaler hides a smaller picture far better than anything hides a missing shadow.
    /// </summary>
    public class AdaptiveResolution : MonoBehaviour
    {
        const float Window = 1.0f;          // s of frames averaged before a decision
        const float Cooldown = 2.0f;        // s between two changes
        const float Step = 0.06f, Lowest = 0.68f;

        /// <summary>Set by the perf harness: measurements need a fixed picture size.</summary>
        public static bool Paused;

        float elapsed, sinceChange = 99f, gpuSum, cpuSum, workSum;
        int frames, gpuFrames;
        readonly float[] lengths = new float[512], sorted = new float[512];
        int slowWindows, fastWindows;
        readonly FrameTiming[] timing = new FrameTiming[1];

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Create()
        {
            if (!Application.isPlaying) return;
            if (FindAnyObjectByType<AdaptiveResolution>()) return;
            var go = new GameObject("Adaptive Resolution") { hideFlags = HideFlags.DontSave };
            DontDestroyOnLoad(go);
            go.AddComponent<AdaptiveResolution>();
        }

        void OnDestroy() { GameSettings.Adaptive = 1f; GameSettings.Relief = 0; }

        int easy;

        /// <summary>The next thing to give up: picture size, and far detail only after it.</summary>
        /// <param name="processorBound">The processor is what is slow: a smaller picture would not help it.</param>
        public static (float scale, int relief) Lower(float scale, int relief, bool processorBound)
        {
            if (relief < GameSettings.MostRelief && (processorBound || scale <= Lowest + 1e-3f)) return (scale, relief + 1);
            return (Mathf.Max(Lowest, scale - Step), relief);
        }

        void Update()
        {
            if (Paused) return;
            float dt = Time.unscaledDeltaTime;
            // The first seconds after a load or a teleport are not representative.
            if (Time.timeSinceLevelLoad < 4f || dt > 0.5f) { elapsed = 0f; frames = gpuFrames = 0; gpuSum = cpuSum = workSum = 0f; return; }
            elapsed += dt; sinceChange += dt; cpuSum += dt;
            if (frames < lengths.Length) lengths[frames] = dt;
            frames++;
            FrameTimingManager.CaptureFrameTimings();
            if (FrameTimingManager.GetLatestTimings(1, timing) > 0 && timing[0].gpuFrameTime > 0) { gpuSum += (float)timing[0].gpuFrameTime; workSum += (float)System.Math.Max(timing[0].cpuMainThreadFrameTime, timing[0].cpuRenderThreadFrameTime); gpuFrames++; }
            if (elapsed < Window) return;

            // The usual frame, not the average: a few long stops (the Editor counting its memory ten times a second, a
            // file being read) are not the picture's fault, and a smaller or plainer one would not shorten them.
            int counted = Mathf.Min(frames, lengths.Length);
            System.Array.Copy(lengths, sorted, counted);
            System.Array.Sort(sorted, 0, counted);
            float frame = sorted[counted * 6 / 10] * 1000f;                 // ms between frames, as the player sees them
            float gpu = gpuFrames > 0 ? gpuSum / gpuFrames : frame;         // ms the GPU needed for one
            float work = gpuFrames > 0 ? workSum / gpuFrames : 0f;          // ms the busier of the two processor threads needed
            workSum = 0f;
            float budget = 1000f / Mathf.Clamp(Screen.currentResolution.refreshRateRatio.value > 1 ? (float)Screen.currentResolution.refreshRateRatio.value : 60f, 30f, 120f);
            if (GameSettings.FrameCapMs > 0f) budget = Mathf.Max(budget, GameSettings.FrameCapMs);
            elapsed = 0f; frames = gpuFrames = 0; gpuSum = cpuSum = 0f;
            if (sinceChange < Cooldown) return;

            // Below the screen rate with vSync on, frames alternate one and two refreshes (16, 33, 16,
            // 50 ms...), which reads as judder far more than a steady lower rate. When even the smallest
            // picture cannot keep up, draw every second refresh instead: an even 30 on a 60 Hz panel.
            if (GameSettings.Frames == GameSettings.FrameLimit.ScreenSync)
            {
                bool behind = frame > budget * 1.12f && GameSettings.Adaptive <= Lowest + 1e-3f && GameSettings.Relief >= GameSettings.MostRelief;
                slowWindows = behind ? slowWindows + 1 : 0;
                fastWindows = QualitySettings.vSyncCount == 2 && Mathf.Max(gpu, work) < budget * 0.85f ? fastWindows + 1 : 0;
                if (QualitySettings.vSyncCount == 1 && slowWindows >= 3) { QualitySettings.vSyncCount = 2; sinceChange = 0f; slowWindows = 0; return; }
                if (QualitySettings.vSyncCount == 2 && fastWindows >= 5) { QualitySettings.vSyncCount = 1; sinceChange = 0f; fastWindows = 0; return; }
                if (QualitySettings.vSyncCount == 2) budget *= 2f;     // judge the picture size against the half rate
            }

            float scale = GameSettings.Adaptive;
            // The GPU timer alone over-reports (it also counts waits), so only frames that really miss the budget lower the scale.
            if (frame > budget * 1.12f)
            {
                easy = 0;
                int relief;
                (scale, relief) = Lower(scale, GameSettings.Relief, work > gpu);
                if (relief != GameSettings.Relief) { GameSettings.Relief = relief; sinceChange = 0f; }
            }
            else if ((gpu < budget * 0.62f || frame < budget * 0.8f) && frame < budget * 1.05f)
            {
                // The way back is slower than the way down, or it would swing between the two.
                if (GameSettings.Relief > 0 && work < budget * 0.6f)
                {
                    if (++easy >= 4) { easy = 0; GameSettings.Relief--; sinceChange = 0f; return; }
                }
                else if (GameSettings.Relief == 0) scale = Mathf.Min(1f, scale + Step * 0.5f);
            }
            else easy = 0;
            if (Mathf.Approximately(scale, GameSettings.Adaptive)) return;
            sinceChange = 0f;
            GameSettings.Adaptive = scale;
        }
    }
}
