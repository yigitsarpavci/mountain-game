// Which parts of the frame cost the most on the processor in one place: profiler markers, averaged over some seconds.
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Unity.Profiling;
using Unity.Profiling.LowLevel.Unsafe;
using UnityEngine;

public static class Where
{
    public static async Task<string> Run(string where)
    {
        var m = Object.FindAnyObjectByType<Mountain.RiderMotor>();
        if (!m) return "no rider";
        m.TravelTo(where == "village" ? Mountain.Stations.VillageIndex : int.Parse(where));
        float t0 = Time.realtimeSinceStartup; while (Time.realtimeSinceStartup - t0 < 4f) await Task.Delay(10);
        var handles = new List<ProfilerRecorderHandle>();
        ProfilerRecorderHandle.GetAvailable(handles);
        var made = new List<(string name, string cat, ProfilerRecorder r)>();
        foreach (var h in handles)
        {
            var d = ProfilerRecorderHandle.GetDescription(h);
            if (d.UnitType != ProfilerMarkerDataUnit.TimeNanoseconds) continue;
            made.Add((d.Name, d.Category.Name, new ProfilerRecorder(h, 90, ProfilerRecorderOptions.StartImmediately | ProfilerRecorderOptions.SumAllSamplesInFrame | ProfilerRecorderOptions.WrapAroundWhenCapacityReached)));
        }
        var counts = new Dictionary<string, ProfilerRecorder>();
        foreach (var n in new[] { "Batches Count", "SetPass Calls Count", "Draw Calls Count", "Triangles Count", "Shadow Casters Count", "Visible Skinned Meshes Count" })
            counts[n] = ProfilerRecorder.StartNew(ProfilerCategory.Render, n, 8);
        t0 = Time.realtimeSinceStartup; int f0 = Time.frameCount; while (Time.realtimeSinceStartup - t0 < 5f) await Task.Delay(10);
        float ms = 5000f / Mathf.Max(1, Time.frameCount - f0);
        var rows = made.Select(x => { double a = 0; for (int i = 0; i < x.r.Count; i++) a += x.r.GetSample(i).Value; return (x.name, x.cat, ms: x.r.Count == 0 ? 0 : a / x.r.Count / 1e6); }).Where(x => x.ms > 0.35).OrderByDescending(x => x.ms).Take(70).ToList();
        foreach (var x in made) x.r.Dispose();
        var sb = new StringBuilder($"{where}: {ms:0.0} ms a frame with the recorders on\n");
        foreach (var r in rows) sb.Append($"{r.ms:0.00} {r.name} [{r.cat}]\n");
        foreach (var c in counts) { sb.Append($"{c.Key}: {c.Value.LastValue}\n"); c.Value.Dispose(); }
        return sb.ToString();
    }
}
