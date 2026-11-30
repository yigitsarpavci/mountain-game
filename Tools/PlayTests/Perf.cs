// Measures how heavy the game is at a few typical places:
//   unity command script run --file Tools/PlayTests/Perf.cs --entry Perf.Run --timeout 200
using System.Text;
using System.Threading.Tasks;
using Mountain;
using Unity.Profiling;
using UnityEngine;

public static class Perf
{
    static async Task Wait(float s) { float end = Time.realtimeSinceStartup + s; while (Time.realtimeSinceStartup < end) await Task.Delay(5); }

    static async Task<string> Measure(string place)
    {
        await Wait(2.5f);
        using var garbage = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocated In Frame", 600);
        using var main = ProfilerRecorder.StartNew(ProfilerCategory.Internal, "Main Thread", 600);
        int firstFrame = Time.frameCount;
        float began = Time.realtimeSinceStartup;
        await Wait(4f);
        float perFrame = (Time.realtimeSinceStartup - began) * 1000f / Mathf.Max(1, Time.frameCount - firstFrame);
        double Average(ProfilerRecorder r)
        {
            if (r.Count == 0) return 0;
            double total = 0;
            for (int i = 0; i < r.Count; i++) total += r.GetSample(i).Value;
            return total / r.Count;
        }
        return $"{place,-9} frame={perFrame:F1}ms ({1000f / perFrame:F0} fps)  mainThread={Average(main) / 1e6:F1}ms  " +
               $"drawCalls={UnityEditor.UnityStats.drawCalls} setPass={UnityEditor.UnityStats.setPassCalls} " +
               $"tris={UnityEditor.UnityStats.triangles / 1000}k  shadowCasters={UnityEditor.UnityStats.shadowCasters}  gcPerFrame={Average(garbage) / 1024.0:F1}KB";
    }

    public static async Task<string> Run()
    {
        var log = new StringBuilder();
        var m = Object.FindAnyObjectByType<RiderMotor>();
        var r = m.GetComponent<KeyboardInputReader>();
        r.Override = new RiderInput();
        QualitySettings.vSyncCount = 0;
        Application.targetFrameRate = -1;

        log.AppendLine($"renderers={Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Exclude).Length} " +
                       $"behaviours={Object.FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Exclude).Length} " +
                       $"lights={Object.FindObjectsByType<Light>(FindObjectsInactive.Exclude).Length} " +
                       $"colliders={Object.FindObjectsByType<Collider>(FindObjectsInactive.Exclude).Length}");

        m.TravelTo(Stations.VillageIndex);
        log.AppendLine(await Measure("village"));

        m.TravelTo(0);
        log.AppendLine(await Measure("summit"));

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
}
