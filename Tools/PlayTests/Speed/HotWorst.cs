// The most expensive functions on the main thread in one place, from the profiler's own frames.
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using UnityEditor.Profiling;
using UnityEditorInternal;
using UnityEngine;

public static class HotWorst
{
    public static async Task<string> Run(string where)
    {
        var m = Object.FindAnyObjectByType<Mountain.RiderMotor>();
        if (!m) return "no rider";
        m.TravelTo(where == "village" ? Mountain.Stations.VillageIndex : int.Parse(where));
        float t0 = Time.realtimeSinceStartup; while (Time.realtimeSinceStartup - t0 < 4f) await Task.Delay(10);
        bool was = ProfilerDriver.enabled;
        ProfilerDriver.ClearAllFrames();
        ProfilerDriver.profileEditor = false;
        ProfilerDriver.enabled = true;
        t0 = Time.realtimeSinceStartup; while (Time.realtimeSinceStartup - t0 < 8f) await Task.Delay(10);
        ProfilerDriver.enabled = was;
        var self = new Dictionary<string, (double self, double total, double gc, double calls)>();
        int n = 0;
        var slow = new List<(float ms, int f)>();
        for (int f = ProfilerDriver.firstFrameIndex + 1; f < ProfilerDriver.lastFrameIndex; f++)
            using (var v = ProfilerDriver.GetHierarchyFrameDataView(f, 0, HierarchyFrameDataView.ViewModes.MergeSamplesWithTheSameName, HierarchyFrameDataView.columnTotalTime, false))
                if (v != null && v.valid) slow.Add((v.frameTimeMs, f));
        slow = slow.OrderByDescending(x => x.ms).ToList();
        where += " worst " + string.Join(" ", slow.Take(10).Select(x => x.ms.ToString("0"))) + " of " + slow.Count;
        foreach (var (ms, f) in slow.Take(4))
        {
            using var view = ProfilerDriver.GetHierarchyFrameDataView(f, 0, HierarchyFrameDataView.ViewModes.MergeSamplesWithTheSameName, HierarchyFrameDataView.columnTotalTime, false);
            if (view == null || !view.valid) continue;
            n++;
            var todo = new Stack<int>(); todo.Push(view.GetRootItemID());
            var kids = new List<int>();
            while (todo.Count > 0)
            {
                int id = todo.Pop();
                view.GetItemChildren(id, kids); foreach (int k in kids) todo.Push(k);
                string name = view.GetItemName(id);
                self.TryGetValue(name, out var v);
                self[name] = (v.self + view.GetItemColumnDataAsDouble(id, HierarchyFrameDataView.columnSelfTime), v.total + view.GetItemColumnDataAsDouble(id, HierarchyFrameDataView.columnTotalTime),
                              v.gc + view.GetItemColumnDataAsDouble(id, HierarchyFrameDataView.columnGcMemory), v.calls + view.GetItemColumnDataAsDouble(id, HierarchyFrameDataView.columnCalls));
            }
        }
        if (n == 0) return "no frames";
        var sb = new StringBuilder($"{where}: {n} frames\nSCRIPTS by total\n");
        foreach (var r in self.Where(x => x.Key.EndsWith("()") || x.Key.Contains("Invoke]")).OrderByDescending(x => x.Value.total).Take(8)) sb.Append($"{r.Value.total / n:0.00} ms (self {r.Value.self / n:0.00}) x{r.Value.calls / n:0} {r.Value.gc / n / 1024:0.0} KB {r.Key}\n");
        sb.Append("SELF\n");
        foreach (var r in self.OrderByDescending(x => x.Value.self).Take(20)) sb.Append($"{r.Value.self / n:0.00} ms x{r.Value.calls / n:0} {r.Key}\n");
        return sb.ToString();
    }
}
