// Do the other skiers move smoothly? Follows everyone moving near the rider for some seconds and counts steps that do not fit their speed.
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using UnityEngine;

public static class Glide
{
    class Track { public Transform t; public Vector3 at; public Vector3 v; public bool known; public int steps, jumps, turns; public float worst, worstTurn, yaw; }

    public static async Task<string> Run(string where)
    {
        var m = Object.FindAnyObjectByType<Mountain.RiderMotor>();
        if (!m) return "no rider";
        m.TravelTo(int.Parse(where));
        float t0 = Time.realtimeSinceStartup; while (Time.realtimeSinceStartup - t0 < 4f) await Task.Delay(10);
        var crowd = GameObject.Find("Crowd").transform;
        var tracks = crowd.Cast<Transform>().Where(t => t.gameObject.activeInHierarchy && (t.position - m.transform.position).sqrMagnitude < 250f * 250f).Select(t => new Track { t = t }).ToList();
        var said = new List<string>(); int last = Time.frameCount; t0 = Time.realtimeSinceStartup; float long_ = 0f; int frames = 0;
        while (Time.realtimeSinceStartup - t0 < 14f)
        {
            await Task.Delay(1);
            if (Time.frameCount == last) continue;
            bool whole = Time.frameCount == last + 1; last = Time.frameCount; frames++;
            float dt = Time.deltaTime; long_ = Mathf.Max(long_, dt);
            foreach (var k in tracks)
            {
                if (!k.t) continue;
                var now = k.t.position; var v = (now - k.at) / dt; float yaw = k.t.eulerAngles.y;
                if (k.known && whole)
                {
                    k.steps++;
                    float off = (v - k.v).magnitude * dt;               // m the body is away from where its own motion would have put it
                    if (off > 0.12f && off > k.v.magnitude * dt * 0.6f) { k.jumps++; if (said.Count < 14) said.Add($"{Time.realtimeSinceStartup - t0:0.00}s {k.t.name} {k.at:0} -> {now:0} rider {m.transform.position:0} cam {Camera.main.transform.position:0}"); }
                    k.worst = Mathf.Max(k.worst, off);
                    float spin = Mathf.Abs(Mathf.DeltaAngle(yaw, k.yaw)) / dt;
                    if (spin > 400f) k.turns++;
                    k.worstTurn = Mathf.Max(k.worstTurn, spin);
                }
                k.known = whole; k.at = now; k.v = v; k.yaw = yaw;
            }
        }
        var moving = tracks.Where(k => k.steps > 0).ToList();
        var sb = new StringBuilder($"place {where}: {moving.Count} followed, {frames} frames, longest {long_ * 1000f:0} ms; jumps {moving.Sum(k => k.jumps)} in {moving.Sum(k => k.steps)} steps, sudden turns {moving.Sum(k => k.turns)}\n");
        foreach (var k in moving.OrderByDescending(k => k.jumps * 10 + k.turns).Take(8)) sb.Append($"{k.t.name}: jumps {k.jumps}, worst {k.worst:0.00} m, turns {k.turns}, {k.worstTurn:0} deg/s, dist {(k.t.position - m.transform.position).magnitude:0} m\n");
        sb.Append(string.Join("\n", said));
        return sb.ToString();
    }
}
