// Measures how heavy the game is at a few typical places:
//   unity command script run --file Tools/PlayTests/Speed/Perf.cs --entry Perf.Run --timeout 200
using System.Text;
using System.Threading.Tasks;
using Mountain;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.Rendering.Universal;

public static class Perf
{
    static async Task Wait(float s) { float end = Time.realtimeSinceStartup + s; while (Time.realtimeSinceStartup < end) await Task.Delay(5); }

    static async Task<string> Measure(string place)
    {
        await Wait(2.5f);
        using var garbage = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocated In Frame", 600);
        using var main = ProfilerRecorder.StartNew(ProfilerCategory.Internal, "CPU Main Thread Frame Time", 600);
        using var render = ProfilerRecorder.StartNew(ProfilerCategory.Internal, "CPU Render Thread Frame Time", 600);
        using var gpu = ProfilerRecorder.StartNew(ProfilerCategory.Internal, "GPU Frame Time", 600);
        using var batches = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Batches Count", 600);
        using var tris = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Triangles Count", 600);
        int firstFrame = Time.frameCount;
        float began = Time.realtimeSinceStartup;
        double gpuSum = 0, cpuSum = 0; int timed = 0;
        var timings = new FrameTiming[1];
        float until = Time.realtimeSinceStartup + 4f;
        while (Time.realtimeSinceStartup < until)
        {
            FrameTimingManager.CaptureFrameTimings();
            if (FrameTimingManager.GetLatestTimings(1, timings) > 0 && timings[0].gpuFrameTime > 0) { gpuSum += timings[0].gpuFrameTime; cpuSum += timings[0].cpuFrameTime; timed++; }
            await Task.Delay(8);
        }
        float perFrame = (Time.realtimeSinceStartup - began) * 1000f / Mathf.Max(1, Time.frameCount - firstFrame);
        double Average(ProfilerRecorder r)
        {
            if (r.Count == 0) return 0;
            double total = 0;
            for (int i = 0; i < r.Count; i++) total += r.GetSample(i).Value;
            return total / r.Count;
        }
        return $"{place,-9} frame={perFrame:F1}ms ({1000f / perFrame:F0} fps)  main={Average(main) / 1e6:F1}ms render={Average(render) / 1e6:F1}ms gpuTimer={(timed > 0 ? gpuSum / timed : 0):F1}ms cpuTimer={(timed > 0 ? cpuSum / timed : 0):F1}ms res={Screen.width}x{Screen.height} scale={((UnityEngine.Rendering.Universal.UniversalRenderPipelineAsset)UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline).renderScale:F2}  " +
               $"drawCalls={UnityEditor.UnityStats.drawCalls} setPass={UnityEditor.UnityStats.setPassCalls} " +
               $"tris={UnityEditor.UnityStats.triangles / 1000}k  shadowCasters={UnityEditor.UnityStats.shadowCasters}  gcPerFrame={Average(garbage) / 1024.0:F1}KB";
    }

    public static async Task<string> Run()
    {
        var log = new StringBuilder();
        var m = Object.FindAnyObjectByType<RiderMotor>();
        var r = m.GetComponent<KeyboardInputReader>();
        r.Override = new RiderInput();
        FixedScale();     // the governor would change the scale while measuring
        QualitySettings.vSyncCount = 0;
        Application.targetFrameRate = -1;

        log.AppendLine($"renderers={Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Exclude).Length} " +
                       $"behaviours={Object.FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Exclude).Length} " +
                       $"lights={Object.FindObjectsByType<Light>(FindObjectsInactive.Exclude).Length} " +
                       $"colliders={Object.FindObjectsByType<Collider>(FindObjectsInactive.Exclude).Length}");

        m.TravelTo(Stations.VillageIndex);
        log.AppendLine(await Measure("village"));

        m.TravelTo(Stations.PlaceNamed(ZirveMap.OldTownName));
        log.AppendLine(await Measure("old town"));

        m.TravelTo(0);
        log.AppendLine(await Measure("summit"));

        m.TravelTo(Stations.SummitIndex(MountainShape.Map.Summits.Length - 1));
        log.AppendLine(await Measure("new summit"));

        m.TravelTo(1);
        await Wait(0.8f);
        r.Override = new RiderInput { ToggleSkiPressed = true };
        await Wait(0.2f);
        m.Heading = MountainShape.PisteHeading(0, 250f);
        r.Override = new RiderInput { Throttle = 1f };
        log.AppendLine(await Measure("skiing"));
        r.Override = new RiderInput();

        var casino = Object.FindAnyObjectByType<CasinoFloor>();
        m.Respawn();
        if (casino)
        {
            m.TravelTo(Stations.VillageIndex);
            await Wait(0.8f);
            m.PlaceAt(casino.room.transform.TransformPoint(new Vector3(0f, 0.05f, 6f)), casino.room.transform.eulerAngles.y + 180f);
            log.AppendLine(await Measure("casino"));
        }
        r.Override = null;
        QualitySettings.vSyncCount = 1;
        return log.ToString();
    }

    /// <summary>Which renderers push the triangles: sum of mesh triangles of visible renderers, grouped by root/parent name.</summary>
    static void FixedScale()
    {
        foreach (var a in Object.FindObjectsByType<AdaptiveResolution>(FindObjectsInactive.Include)) a.enabled = false;
        AdaptiveResolution.Paused = true;
        GameSettings.Adaptive = 1f;
    }

    public static Task<string> TrisSummit() => Tris(1);
    public static Task<string> TrisCasino() => Tris(2);
    public static Task<string> TrisVillage() => Tris(0);

    public static async Task<string> Tris(int place)
    {
        var m = Object.FindAnyObjectByType<RiderMotor>();
        FixedScale();
        m.TravelTo(place == 0 ? Stations.VillageIndex : 0);
        await Wait(3f);
        if (place == 2)
        {
            var casino = Object.FindAnyObjectByType<CasinoFloor>();
            m.Respawn(); m.TravelTo(Stations.VillageIndex); await Wait(0.8f);
            m.PlaceAt(casino.room.transform.TransformPoint(new Vector3(0f, 0.05f, 6f)), casino.room.transform.eulerAngles.y + 180f);
            await Wait(3f);
        }
        var groups = new System.Collections.Generic.Dictionary<string, (long tris, int n, long shadowTris)>();
        long total = 0;
        var planes = GeometryUtility.CalculateFrustumPlanes(Camera.main);
        foreach (var r in Object.FindObjectsByType<Renderer>(FindObjectsInactive.Exclude))
        {
            Mesh mesh = null;
            if (r is MeshRenderer) { var f = r.GetComponent<MeshFilter>(); if (f) mesh = f.sharedMesh; }
            else if (r is SkinnedMeshRenderer sk) mesh = sk.sharedMesh;
            if (!mesh) continue;
            long t = 0;
            for (int i = 0; i < mesh.subMeshCount; i++) t += mesh.GetIndexCount(i) / 3;
            if (!r.enabled || !GeometryUtility.TestPlanesAABB(planes, r.bounds)) continue;
            var tr = r.transform;
            string key = tr.parent ? tr.parent.name : tr.name;
            if (tr.parent && tr.parent.parent) key = tr.parent.parent.name + "/" + key;
            key = System.Text.RegularExpressions.Regex.Replace(key, "[0-9]+", "#");
            groups.TryGetValue(key, out var g);
            groups[key] = (g.tris + t, g.n + 1, g.shadowTris + (r.shadowCastingMode != UnityEngine.Rendering.ShadowCastingMode.Off ? t : 0));
            total += t;
        }
        var list = new System.Collections.Generic.List<System.Collections.Generic.KeyValuePair<string, (long tris, int n, long shadowTris)>>(groups);
        list.Sort((a, b) => b.Value.tris.CompareTo(a.Value.tris));
        var sb = new StringBuilder($"visible mesh tris total={total / 1000}k\n");
        for (int k = 0; k < Mathf.Min(30, list.Count); k++) sb.AppendLine($"{list[k].Value.tris / 1000}k (shadow {list[k].Value.shadowTris / 1000}k) x{list[k].Value.n}  {list[k].Key}");
        return sb.ToString();
    }

    static async Task<string> Gpu(string label)
    {
        await Wait(1.2f);
        double sum = 0; int n = 0; var t = new FrameTiming[1];
        float until = Time.realtimeSinceStartup + 2.5f;
        while (Time.realtimeSinceStartup < until || n < 5)
        {
            FrameTimingManager.CaptureFrameTimings();
            if (FrameTimingManager.GetLatestTimings(1, t) > 0 && t[0].gpuFrameTime > 0) { sum += t[0].gpuFrameTime; n++; }
            await Task.Delay(8);
        }
        return $"{label,-28} gpu={(n > 0 ? sum / n : -1):F1}ms n={n} tris={UnityEditor.UnityStats.triangles / 1000}k";
    }

    static void Toggle(string objName, bool on) { foreach (var go in UnityEngine.SceneManagement.SceneManager.GetActiveScene().GetRootGameObjects()) if (go.name == objName) go.SetActive(on); }

    /// <summary>Where the GPU time goes: turns things off one at a time at the summit and the village.</summary>
    public static async Task<string> Probe()
    {
        var m = Object.FindAnyObjectByType<RiderMotor>();
        FixedScale();
        QualitySettings.vSyncCount = 0; Application.targetFrameRate = -1;
        var sb = new StringBuilder();
        var rp = (UnityEngine.Rendering.Universal.UniversalRenderPipelineAsset)UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline;
        foreach (int place in new[] { Stations.VillageIndex, 0 })
        {
            m.TravelTo(place);
            await Wait(2.5f);
            sb.AppendLine(place == 0 ? "-- summit" : "-- village");
            sb.AppendLine(await Gpu("baseline"));
            float sd = rp.shadowDistance; rp.shadowDistance = 0.1f;
            sb.AppendLine(await Gpu("no shadows")); rp.shadowDistance = sd;
            rp.shadowDistance = 100f; sb.AppendLine(await Gpu("shadow 100m")); rp.shadowDistance = sd;
            int cc = rp.shadowCascadeCount; rp.shadowCascadeCount = 2; sb.AppendLine(await Gpu("2 cascades")); rp.shadowCascadeCount = cc;
            float rs = rp.renderScale; rp.renderScale = 0.5f;
            sb.AppendLine(await Gpu("renderScale 0.5")); rp.renderScale = rs;
            var cam = Camera.main; var data = cam.GetUniversalAdditionalCameraData(); var aa = data.antialiasing;
            data.antialiasing = AntialiasingMode.None; sb.AppendLine(await Gpu("no AA")); data.antialiasing = aa;
            foreach (var n in new[] { "Rocks (merged)", "Village (merged)", "Trees (merged)", "Trees (instanced)", "FarWoods (merged)", "Mountain", "Beyond", "Lifts (merged)" })
            { Toggle(n, false); sb.AppendLine(await Gpu("without " + n)); Toggle(n, true); await Wait(0.5f); }
            sb.AppendLine(await Gpu("baseline again"));
        }
        QualitySettings.vSyncCount = 1;
        return sb.ToString();
    }

    static async Task<long> StatTris() { await Wait(0.7f); return UnityEditor.UnityStats.triangles; }

    /// <summary>How many triangles each group of scenery costs in the shadow passes (its casters switched off one group at a time).</summary>
    public static async Task<string> ShadowProbe()
    {
        var m = Object.FindAnyObjectByType<RiderMotor>();
        FixedScale();
        var sb = new StringBuilder();
        var roots = UnityEngine.SceneManagement.SceneManager.GetActiveScene().GetRootGameObjects();
        foreach (int place in new[] { Stations.VillageIndex, 0 })
        {
            m.TravelTo(place);
            await Wait(3f);
            long baseline = await StatTris();
            sb.AppendLine($"-- {(place == 0 ? "summit" : "village")} baseline {baseline / 1000}k");
            foreach (var root in roots)
            {
                var rs = root.GetComponentsInChildren<Renderer>(true);
                if (rs.Length == 0) continue;
                var modes = new UnityEngine.Rendering.ShadowCastingMode[rs.Length];
                for (int i = 0; i < rs.Length; i++) { modes[i] = rs[i].shadowCastingMode; rs[i].shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; }
                long without = await StatTris();
                for (int i = 0; i < rs.Length; i++) rs[i].shadowCastingMode = modes[i];
                if (baseline - without > 60000) sb.AppendLine($"{(baseline - without) / 1000}k  {root.name}");
            }
        }
        return sb.ToString();
    }

    /// <summary>The adaptive governor at work: unthrottled, at the village for 20 s; frame time and render scale every 2 s.</summary>
    public static async Task<string> Governor()
    {
        var m = Object.FindAnyObjectByType<RiderMotor>();
        AdaptiveResolution.Paused = false;
        QualitySettings.vSyncCount = 0; Application.targetFrameRate = -1;
        m.TravelTo(Stations.VillageIndex);
        var sb = new StringBuilder($"res={Screen.width}x{Screen.height}\n");
        var timings = new FrameTiming[1];
        for (int k = 0; k < 10; k++)
        {
            int f0 = Time.frameCount; float t0 = Time.realtimeSinceStartup; double gpu = 0; int n = 0;
            while (Time.realtimeSinceStartup < t0 + 2f)
            {
                FrameTimingManager.CaptureFrameTimings();
                if (FrameTimingManager.GetLatestTimings(1, timings) > 0 && timings[0].gpuFrameTime > 0) { gpu += timings[0].gpuFrameTime; n++; }
                await Task.Delay(10);
            }
            float ms = (Time.realtimeSinceStartup - t0) * 1000f / Mathf.Max(1, Time.frameCount - f0);
            sb.AppendLine($"t={(k + 1) * 2:D2}s frame={ms:F1}ms gpu={(n > 0 ? gpu / n : 0):F1}ms adaptive={GameSettings.Adaptive:F2}");
        }
        QualitySettings.vSyncCount = 1;
        return sb.ToString();
    }

    public static Task<string> TopVillage() => Top(0);
    public static Task<string> TopSummit() => Top(1);

    /// <summary>The heaviest pieces of main-thread work (self time, averaged over frames) at the village.</summary>
    public static async Task<string> Top(int places)
    {
        var m = Object.FindAnyObjectByType<RiderMotor>();
        QualitySettings.vSyncCount = 0;
        m.TravelTo(places == 0 ? Stations.VillageIndex : 0);
        await Wait(3f);
        UnityEditorInternal.ProfilerDriver.ClearAllFrames();
        UnityEngine.Profiling.Profiler.enabled = true;
        UnityEditorInternal.ProfilerDriver.enabled = true;
        await Wait(2f);
        UnityEditorInternal.ProfilerDriver.enabled = false;
        int last = UnityEditorInternal.ProfilerDriver.lastFrameIndex, first = Mathf.Max(UnityEditorInternal.ProfilerDriver.firstFrameIndex, last - 60);
        var self = new System.Collections.Generic.Dictionary<string, double>();
        int frames = 0;
        for (int f = first; f <= last; f++)
        {
            using var view = UnityEditorInternal.ProfilerDriver.GetHierarchyFrameDataView(f, 0,
                UnityEditor.Profiling.HierarchyFrameDataView.ViewModes.MergeSamplesWithTheSameName,
                UnityEditor.Profiling.HierarchyFrameDataView.columnSelfTime, false);
            if (view == null || !view.valid) continue;
            frames++;
            var stack = new System.Collections.Generic.List<int> { view.GetRootItemID() };
            var kids = new System.Collections.Generic.List<int>();
            while (stack.Count > 0)
            {
                int id = stack[stack.Count - 1]; stack.RemoveAt(stack.Count - 1);
                string name = view.GetItemName(id);
                double t = view.GetItemColumnDataAsDouble(id, UnityEditor.Profiling.HierarchyFrameDataView.columnSelfTime);
                self[name] = (self.TryGetValue(name, out var v) ? v : 0) + t;
                view.GetItemChildren(id, kids);
                stack.AddRange(kids);
            }
        }
        UnityEngine.Profiling.Profiler.enabled = false;
        var sb = new StringBuilder($"frames {frames}\n");
        var list = new System.Collections.Generic.List<System.Collections.Generic.KeyValuePair<string, double>>(self);
        list.Sort((a, b) => b.Value.CompareTo(a.Value));
        for (int k = 0; k < Mathf.Min(30, list.Count); k++) sb.AppendLine($"{list[k].Value / Mathf.Max(1, frames):F2}ms {list[k].Key}");
        QualitySettings.vSyncCount = 1;
        return sb.ToString();
    }
}
