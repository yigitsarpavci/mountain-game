// Where an editor frame's time goes while playing: the game's own player loop, or the editor around it.
using System.Threading.Tasks;
using Unity.Profiling;
using UnityEngine;
using System.Text;

public static class Lag
{
    public static async Task<string> Run()
    {
        Mountain.RiderMotor m = null;
        for (int i = 0; i < 200 && (!Application.isPlaying || !(m = Object.FindAnyObjectByType<Mountain.RiderMotor>())); i++) await Task.Delay(100);
        if (!m) return "no rider";
        var sb = new StringBuilder($"game view {Screen.width}x{Screen.height} vsync {QualitySettings.vSyncCount} cap {Application.targetFrameRate} sceneviews {UnityEditor.SceneView.sceneViews.Count}");
        foreach (UnityEditor.EditorWindow w in Resources.FindObjectsOfTypeAll<UnityEditor.EditorWindow>()) sb.Append(" | " + w.GetType().Name + (w.hasFocus ? "*" : ""));
        foreach (int place in new[] { Mountain.Stations.VillageIndex, 1 })
        {
            m.TravelTo(place);
            float t0 = Time.realtimeSinceStartup; while (Time.realtimeSinceStartup - t0 < 4f) await Task.Delay(10);
            using var main = ProfilerRecorder.StartNew(ProfilerCategory.Internal, "Main Thread", 600);
            using var loop = ProfilerRecorder.StartNew(ProfilerCategory.Internal, "PlayerLoop", 600);
            using var gpu = ProfilerRecorder.StartNew(ProfilerCategory.Render, "GPU Frame Time", 600);
            using var gc = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocated In Frame", 600);
            var times = new System.Collections.Generic.List<float>();
            int last = Time.frameCount; t0 = Time.realtimeSinceStartup;
            while (Time.realtimeSinceStartup - t0 < 12f) { await Task.Delay(1); if (Time.frameCount != last) { last = Time.frameCount; times.Add(Time.unscaledDeltaTime * 1000f); } }
            times.Sort();
            float sum = 0f; foreach (var x in times) sum += x;
            float Avg(ProfilerRecorder r) { double a = 0; for (int i = 0; i < r.Count; i++) a += r.GetSample(i).Value; return r.Count == 0 ? -1f : (float)(a / r.Count / 1e6); }
            sb.Append($"\nplace {place}: avg {sum / times.Count:0.0} ms, median {times[times.Count / 2]:0.0}, 99% {times[(int)(times.Count * 0.99f)]:0.0}, worst {times[^1]:0.0}, over 33ms {times.FindAll(x => x > 33f).Count}/{times.Count}; main {Avg(main):0.0} loop {Avg(loop):0.0} gpu {Avg(gpu):0.0} ms; garbage {Avg(gc) * 1000f:0} KB/frame");
        }
        return sb.ToString();
    }
}
