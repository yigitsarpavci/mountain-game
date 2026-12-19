// Are the turns of the other skiers ones a body could make? Follows those sliding near the rider for 15 s: radius, pull to the side, turn length.
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using UnityEngine;

public static class Arcs
{
    class Track { public Transform t; public List<Vector3> at = new(); public List<float> time = new(), yaw = new(); }

    public static async Task<string> Run(string place)
    {
        var m = Object.FindAnyObjectByType<Mountain.RiderMotor>();
        if (!m) return "no rider";
        m.TravelTo(int.Parse(place));
        await Task.Delay(2500);
        var tracks = GameObject.Find("Crowd").transform.Cast<Transform>().Where(t => t.gameObject.activeInHierarchy && (t.position - m.transform.position).sqrMagnitude < 350f * 350f).Select(t => new Track { t = t }).ToList();
        float t0 = Time.time, real = Time.realtimeSinceStartup; int last = -1;
        while (Time.time - t0 < 15f && Time.realtimeSinceStartup - real < 40f)
        {
            await Task.Delay(1);
            if (Time.frameCount == last) continue;
            last = Time.frameCount;
            foreach (var k in tracks) if (k.t && (k.time.Count == 0 || Time.time - k.time[^1] > 0.1f)) { k.at.Add(k.t.position); k.time.Add(Time.time); k.yaw.Add(k.t.eulerAngles.y); }
        }
        var pulls = new List<float>(); var radii = new List<float>(); var slips = new List<float>(); var spins = new List<float>(); var gaps = new List<float>(); int people = 0;
        foreach (var k in tracks)
        {
            float lastFlip = -1f, sign = 0f; bool counted = false;
            for (int i = 3; i + 3 < k.at.Count; i++)
            {
                Vector3 a = k.at[i] - k.at[i - 3], b = k.at[i + 3] - k.at[i]; a.y = b.y = 0f;
                float dt = k.time[i + 3] - k.time[i - 3], v = (a.magnitude + b.magnitude) / dt;
                if (v < 3f) continue;
                if (!counted) { counted = true; people++; }
                float bend = Vector3.SignedAngle(a, b, Vector3.up) * Mathf.Deg2Rad, rate = bend / (dt * 0.5f);
                pulls.Add(Mathf.Abs(rate) * v); radii.Add(v / Mathf.Max(Mathf.Abs(rate), 1e-3f));
                slips.Add(Mathf.Abs(Mathf.DeltaAngle(k.yaw[i], Mathf.Atan2(a.x + b.x, a.z + b.z) * Mathf.Rad2Deg)));
                spins.Add(Mathf.Abs(Mathf.DeltaAngle(k.yaw[i - 1], k.yaw[i + 1])) / (k.time[i + 1] - k.time[i - 1]));
                if (Mathf.Abs(rate) > 0.06f && Mathf.Sign(rate) != sign) { if (lastFlip > 0f) gaps.Add(k.time[i] - lastFlip); lastFlip = k.time[i]; sign = Mathf.Sign(rate); }
            }
        }
        string Of(List<float> l) { l.Sort(); return l.Count == 0 ? "-" : $"{l[l.Count / 2]:0.0} / {l[(int)(l.Count * 0.95f)]:0.0} / {l[^1]:0.0}"; }
        return $"{people} skiers, {pulls.Count} samples (middle / 95% / most): side pull m/s2 {Of(pulls)}; skis off the way they go, deg {Of(slips)}; turning deg/s {Of(spins)}; seconds a turn {Of(gaps)}; tighter than 5 m: {radii.Count(r => r < 5f) * 100f / Mathf.Max(1, radii.Count):0.0}%";
    }
}
