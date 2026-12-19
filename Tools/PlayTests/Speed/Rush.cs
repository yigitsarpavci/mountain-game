// Skis straight down a run, picking up speed: frame times by speed, and what the slowest frames spent their time on.
using System.Collections.Generic; using System.Linq; using System.Text; using System.Threading.Tasks;
using UnityEditor.Profiling; using UnityEditorInternal; using UnityEngine; using Mountain;
public static class Rush
{
    public static async Task<string> Run(string arg)          // "<seconds>", with " plain" (no profiler) and " fly" (wingsuit and rocket, low over the mountain)
    {
        var m = Object.FindAnyObjectByType<RiderMotor>(); var r = Object.FindAnyObjectByType<KeyboardInputReader>(); if (!m) return "no rider";
        var parts = arg.Split(' '); float seconds = float.Parse(parts[0]); bool plain = parts.Contains("plain"), fly = parts.Contains("fly");
        async Task Wait(float s) { float e = Time.realtimeSinceStartup + s; while (Time.realtimeSinceStartup < e) await Task.Delay(4); }
        var run = MountainShape.Pistes.OrderByDescending(p => p.Length).First();
        float d = 60f; var at = NpcSpacing.OnRun(run, d, 0f); var down = NpcSpacing.Downhill(run, d);
        m.PlaceOnSnow(SnowSurface.OnSnow(at), Mathf.Atan2(down.x, down.y) * Mathf.Rad2Deg); await Wait(3f);
        for (int go = 0; go < 4 && m.Kind != MoveKind.Ski; go++) { r.Override = new RiderInput { ToggleSkiPressed = true }; await Task.Yield(); await Wait(0.06f); r.Override = new RiderInput(); await Wait(0.6f); }
        m.PlaceOnSnow(SnowSurface.OnSnow(at), Mathf.Atan2(down.x, down.y) * Mathf.Rad2Deg); await Wait(1f);
        if (fly)
        {
            m.Body.position += Vector3.up * 120f; m.transform.position = m.Body.position; m.Body.linearVelocity = Quaternion.Euler(0f, m.Heading, 0f) * Vector3.forward * 38f; await Wait(0.1f);
            r.Override = new RiderInput { ToggleWingsuitPressed = true }; await Wait(0.03f); r.Override = new RiderInput(); await Wait(0.6f);
        }
        var sb = new StringBuilder($"scale {GameSettings.Adaptive:0.00} relief {GameSettings.Relief} vsync {QualitySettings.vSyncCount} {Screen.width}x{Screen.height}\n");
        if (!plain) { ProfilerDriver.ClearAllFrames(); ProfilerDriver.profileEditor = false; ProfilerDriver.enabled = true; }
        var t = new List<(float ms, float v)>(); int last = Time.frameCount; float t0 = Time.realtimeSinceStartup; float ahead = 18f;
        try
        {
            while (Time.realtimeSinceStartup - t0 < seconds)
            {
                await Task.Delay(1); if (Time.frameCount == last) continue; last = Time.frameCount;
                t.Add((Time.unscaledDeltaTime * 1000f, m.Body.linearVelocity.magnitude * 3.6f));
                if (fly)
                {
                    // Skims the slopes at about 70 m, weaving, with the rocket lit.
                    m.RocketFuel = 99f; var p3 = m.transform.position; var v3 = m.Body.linearVelocity; var next = p3 + v3 * 1.5f;
                    float high = next.y - MountainShape.Height(next.x, next.z);
                    bool edge = Mathf.Abs(next.x) > 1500f || Mathf.Abs(next.z) > 1500f;
                    r.Override = new RiderInput { Throttle = Mathf.Clamp((high - 70f) / 60f, -1f, 0.6f), Steer = edge ? 1f : Mathf.Sin(Time.time * 0.5f) * 0.35f, Sprint = true };
                    continue;
                }
                var here = new Vector2(m.transform.position.x, m.transform.position.z);
                while (d < run.Length - 30f && Vector2.Distance(NpcSpacing.OnRun(run, d, 0f), here) < ahead) d += 2f;
                var to = NpcSpacing.OnRun(run, d, 0f) - here;
                float off = Mathf.DeltaAngle(m.Heading, Mathf.Atan2(to.x, to.y) * Mathf.Rad2Deg);
                r.Override = new RiderInput { Throttle = 1, Steer = Mathf.Clamp(off / 14f, -0.8f, 0.8f), Sprint = true };
            }
        }
        finally { r.Override = null; ProfilerDriver.enabled = false; }
        foreach (var g in t.GroupBy(x => (int)(x.v / 25f)).OrderBy(g => g.Key)) { var l = g.Select(x => x.ms).OrderBy(x => x).ToList(); sb.Append($"{g.Key * 25}-{g.Key * 25 + 25} km/h: {l.Count} frames median {l[l.Count / 2]:0.0} p95 {l[(int)(l.Count * .95f)]:0.0} worst {l[^1]:0}\n"); }
        sb.Append($"end: scale {GameSettings.Adaptive:0.00} relief {GameSettings.Relief} vsync {QualitySettings.vSyncCount}\n");
        if (plain) return sb.ToString();
        var all = new List<(float ms, int f)>();
        for (int f = ProfilerDriver.firstFrameIndex + 1; f < ProfilerDriver.lastFrameIndex; f++)
            using (var v = ProfilerDriver.GetHierarchyFrameDataView(f, 0, HierarchyFrameDataView.ViewModes.MergeSamplesWithTheSameName, HierarchyFrameDataView.columnTotalTime, false))
                if (v != null && v.valid)
                {
                    // Less what the editor and the profiler take for themselves: none of that is in the game.
                    double own = 0; var look = new Stack<int>(); look.Push(v.GetRootItemID()); var under = new List<int>();
                    while (look.Count > 0) { int id = look.Pop(); v.GetItemChildren(id, under); foreach (int k in under) { string n = v.GetItemName(k); if (n == "EditorLoop" || n.StartsWith("Profiler.")) own += v.GetItemColumnDataAsDouble(k, HierarchyFrameDataView.columnTotalTime); else look.Push(k); } }
                    all.Add((v.frameTimeMs - (float)own, f));
                }
        all = all.OrderByDescending(x => x.ms).ToList();
        void Spend(string title, IEnumerable<int> frames)
        {
            var self = new Dictionary<string, (double s, double t)>(); int n = 0;
            foreach (int f in frames)
            {
                using var view = ProfilerDriver.GetHierarchyFrameDataView(f, 0, HierarchyFrameDataView.ViewModes.MergeSamplesWithTheSameName, HierarchyFrameDataView.columnTotalTime, false);
                n++; var todo = new Stack<int>(); todo.Push(view.GetRootItemID()); var kids = new List<int>();
                while (todo.Count > 0) { int id = todo.Pop(); view.GetItemChildren(id, kids); foreach (int k in kids) todo.Push(k); string name = view.GetItemName(id); self.TryGetValue(name, out var v);
                    self[name] = (v.s + view.GetItemColumnDataAsDouble(id, HierarchyFrameDataView.columnSelfTime), v.t + view.GetItemColumnDataAsDouble(id, HierarchyFrameDataView.columnTotalTime)); }
            }
            sb.Append(title + "\n  self: "); foreach (var x in self.OrderByDescending(x => x.Value.s).Where(x => x.Key != "EditorLoop" && !x.Key.StartsWith("Profiler.")).Take(8)) sb.Append($"{x.Value.s / n:0.00} {x.Key.Replace("Mountain.Runtime.dll!Mountain::", "").Replace(" [Invoke]", "")} | ");
            sb.Append("\n  scripts: "); foreach (var x in self.Where(x => x.Key.EndsWith("()") || x.Key.Contains("Invoke]")).OrderByDescending(x => x.Value.t).Take(7)) sb.Append($"{x.Value.t / n:0.00} {x.Key.Replace("Mountain.Runtime.dll!Mountain::", "").Replace(" [Invoke]", "")} | ");
            sb.Append("\n");
        }
        sb.Append($"without the editor: median {all[all.Count / 2].ms:0.0} p95 {all[all.Count / 20].ms:0.0}\nslowest: " + string.Join(" ", all.Take(12).Select(x => x.ms.ToString("0"))) + " of " + all.Count + "\n");
        foreach (var x in all.Where(x => x.f > all.Min(y => y.f) + 10).Take(6)) Spend($"frame {x.ms:0.0} ms", new[] { x.f });
        Spend("typical", all.Skip(all.Count / 2).Take(6).Select(x => x.f));
        return sb.ToString();
    }
}
