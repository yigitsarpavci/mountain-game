// Presses through the hours of the day and reports the slowest frames on the way, with what they spent.
using System.Collections.Generic; using System.Linq; using System.Text; using System.Threading.Tasks;
using UnityEditor.Profiling; using UnityEditorInternal; using UnityEngine;
public static class Press
{
    public static async Task<string> Run(string arg)
    {
        var env = Object.FindAnyObjectByType<Mountain.EnvironmentController>(); if (!env) return "no environment";
        var sb = new StringBuilder();
        foreach (Mountain.TimeOfDay to in System.Enum.GetValues(typeof(Mountain.TimeOfDay)).Cast<Mountain.TimeOfDay>().Concat(new[] { (Mountain.TimeOfDay)0 }))
        {
            ProfilerDriver.ClearAllFrames(); ProfilerDriver.profileEditor = false; ProfilerDriver.enabled = true;
            float t0 = Time.realtimeSinceStartup; while (Time.realtimeSinceStartup - t0 < 1f) await Task.Delay(5);
            int at = ProfilerDriver.lastFrameIndex; env.FastForwardTo(to); bool ran = false;
            t0 = Time.realtimeSinceStartup;
            while (Time.realtimeSinceStartup - t0 < 20f) { await Task.Delay(5); if (env.FastForwarding) ran = true; else if (ran) break; }
            t0 = Time.realtimeSinceStartup; while (Time.realtimeSinceStartup - t0 < 1f) await Task.Delay(5);
            ProfilerDriver.enabled = false;
            var all = new List<(float ms, int f)>();
            for (int f = ProfilerDriver.firstFrameIndex + 1; f < ProfilerDriver.lastFrameIndex; f++)
                using (var v = ProfilerDriver.GetHierarchyFrameDataView(f, 0, HierarchyFrameDataView.ViewModes.MergeSamplesWithTheSameName, HierarchyFrameDataView.columnTotalTime, false))
                    if (v != null && v.valid) all.Add((v.frameTimeMs, f - at));
            if (all.Count == 0) { sb.Append(to + " no frames\n"); continue; }
            var slow = all.OrderByDescending(x => x.ms).ToList();
            sb.Append($"{to}: {all.Count} frames, median {slow[slow.Count / 2].ms:0.0}, worst {string.Join(" ", slow.Take(7).Select(x => x.ms.ToString("0") + "@" + x.f))}\n");
            using var view = ProfilerDriver.GetHierarchyFrameDataView(slow[0].f + at, 0, HierarchyFrameDataView.ViewModes.MergeSamplesWithTheSameName, HierarchyFrameDataView.columnTotalTime, false);
            var self = new Dictionary<string, double>(); var todo = new Stack<int>(); todo.Push(view.GetRootItemID()); var kids = new List<int>();
            while (todo.Count > 0) { int id = todo.Pop(); view.GetItemChildren(id, kids); foreach (int k in kids) todo.Push(k); string n = view.GetItemName(id); self.TryGetValue(n, out var v); self[n] = v + view.GetItemColumnDataAsDouble(id, HierarchyFrameDataView.columnSelfTime); }
            foreach (var r in self.OrderByDescending(x => x.Value).Take(5)) sb.Append($"   {r.Value:0.0} {r.Key}\n");
        }
        return sb.ToString();
    }
}
