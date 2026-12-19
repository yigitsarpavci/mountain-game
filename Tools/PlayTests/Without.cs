// What each group of things costs: the frame time with it, and without it.
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Unity.Profiling;
using UnityEngine;

public static class Without
{
    static async Task<(float ms, float gpu, float render, long draws, long tris)> Measure()
    {
        float w = Time.realtimeSinceStartup; while (Time.realtimeSinceStartup - w < 0.4f) await Task.Delay(5);
        using var gpu = ProfilerRecorder.StartNew(ProfilerCategory.Render, "GPU Frame Time", 300);
        using var rt = ProfilerRecorder.StartNew(ProfilerCategory.Render, "CPU Render Thread Frame Time", 300);
        using var dr = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Draw Calls Count", 4);
        using var tr = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Triangles Count", 4);
        var t = new List<float>(); int last = Time.frameCount; float t0 = Time.realtimeSinceStartup;
        while (Time.realtimeSinceStartup - t0 < 2.2f) { await Task.Delay(1); if (Time.frameCount != last) { last = Time.frameCount; t.Add(Time.unscaledDeltaTime * 1000f); } }
        t.Sort();
        float Avg(ProfilerRecorder r) { double a = 0; for (int i = 0; i < r.Count; i++) a += r.GetSample(i).Value; return r.Count == 0 ? -1 : (float)(a / r.Count / 1e6); }
        return (t[t.Count / 2], Avg(gpu), Avg(rt), dr.LastValue, tr.LastValue);
    }

    public static async Task<string> Run(string where)
    {
        var m = Object.FindAnyObjectByType<Mountain.RiderMotor>();
        if (!m) return "no rider";
        m.TravelTo(where == "village" ? Mountain.Stations.VillageIndex : int.Parse(where));
        float t0 = Time.realtimeSinceStartup; while (Time.realtimeSinceStartup - t0 < 4f) await Task.Delay(10);
        string Root(Transform t) { while (t.parent) t = t.parent; return t.name; }
        var by = Object.FindObjectsByType<Renderer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None).Where(r => r.enabled && !r.forceRenderingOff)
                       .GroupBy(r => r is SkinnedMeshRenderer ? "skinned" : Root(r.transform)).ToDictionary(g => g.Key, g => g.ToList());
        var sb = new StringBuilder();
        void Row(string n, (float ms, float gpu, float render, long draws, long tris) x) => sb.Append($"{x.ms:0.0} ms gpu {x.gpu:0.0} render {x.render:0.0} draws {x.draws} tris {x.tris / 1000}k  {n}\n");
        Row("ALL", await Measure());
        foreach (var g in by.OrderByDescending(g => g.Value.Count(r => r.isVisible)).Take(13))
        {
            foreach (var r in g.Value) if (r) r.forceRenderingOff = true;
            Row($"without {g.Key} ({g.Value.Count})", await Measure());
            foreach (var r in g.Value) if (r) r.forceRenderingOff = false;
        }
        var doc = Object.FindObjectsByType<UnityEngine.UIElements.UIDocument>(FindObjectsSortMode.None);
        foreach (var d in doc) if (d.rootVisualElement != null) d.rootVisualElement.style.display = UnityEngine.UIElements.DisplayStyle.None;
        Row("without interface", await Measure());
        foreach (var d in doc) if (d.rootVisualElement != null) d.rootVisualElement.style.display = UnityEngine.UIElements.DisplayStyle.Flex;
        Row("ALL again", await Measure());
        return sb.ToString();
    }
}
