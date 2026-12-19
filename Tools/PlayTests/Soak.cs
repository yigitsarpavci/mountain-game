using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Mountain;
using UnityEngine;

/// Goes over a whole map before it is let out: broken pictures and places, every station, every ride, and whatever the console says meanwhile.
public static class Soak
{
    static async Task Wait(float s) { float end = Time.time + s; while (Time.time < end) await Task.Delay(8); }

    public static async Task<string> Run(string what)
    {
        var o = new StringBuilder();
        var said = new Dictionary<string, int>();
        void Heard(string text, string stack, LogType type)
        {
            if (type == LogType.Log) return;
            string line = type + ": " + text.Split('\n')[0] + " | " + (stack ?? "").Split('\n').FirstOrDefault(l => l.Contains("Mountain")) ;
            said[line] = said.GetValueOrDefault(line) + 1;
        }
        Application.logMessageReceived += Heard;
        try
        {
            var m = Object.FindAnyObjectByType<RiderMotor>();
            var r = m.GetComponent<KeyboardInputReader>();
            r.Override = new RiderInput();
            if (what.Contains("s")) Still(o);
            if (what.Contains("t"))
                for (int i = 0; i < Stations.Count; i++)
                {
                    m.TravelTo(i);
                    await Wait(0.45f);
                    var p = m.transform.position;
                    float ground = MountainShape.Height(p.x, p.z);
                    var (want, _) = Stations.Get(i);
                    if (!m.Grounded || m.Crashed || p.y < ground - 0.15f || Vector3.Distance(p, want) > 4f)
                        o.AppendLine($"station {i} {Stations.Name(i)}: grounded {m.Grounded} crashed {m.Crashed} over terrain {p.y - ground:F2} moved {Vector3.Distance(p, want):F1}");
                }
            if (what.Contains("r"))
            {
                var rides = new (string, RiderInput)[]
                {
                    ("ski", new RiderInput { ToggleSkiPressed = true }), ("board", new RiderInput { ToggleSnowboardPressed = true }), ("atv", new RiderInput { ToggleAtvPressed = true }),
                    ("car", new RiderInput { ToggleCarPressed = true }), ("snowmobile", new RiderInput { ToggleSnowmobilePressed = true }), ("sled", new RiderInput { ToggleSledPressed = true }),
                    ("horse", new RiderInput { ToggleHorsePressed = true })
                };
                foreach (var (name, key) in rides)
                {
                    m.TravelTo(1); await Wait(0.6f);
                    r.Override = key; await Wait(0.2f);
                    m.Heading = MountainShape.PisteHeading(0, 250f);
                    r.Override = new RiderInput { Throttle = 1f }; await Wait(3f);
                    r.Override = new RiderInput { Throttle = 0.6f, Steer = 1f }; await Wait(1f);
                    r.Override = new RiderInput { Throttle = 0.6f, Steer = -1f }; await Wait(1f);
                    r.Override = new RiderInput { JumpPressed = true, Throttle = 1f }; await Wait(0.2f);
                    r.Override = new RiderInput { Grab = true, GrabStyle = GrabKind.Eagle }; await Wait(1f);
                    var v = m.Body.linearVelocity; var p = m.transform.position;
                    o.AppendLine($"{name}: kind {m.Kind} speed {v.magnitude:F1} crashed {m.Crashed} over terrain {p.y - MountainShape.Height(p.x, p.z):F2}");
                    if (float.IsNaN(p.x + p.y + p.z)) o.AppendLine("   NOT A NUMBER");
                    r.Override = new RiderInput { Throttle = -1f }; await Wait(2.5f);
                    m.Respawn(); await Wait(0.3f);
                }
                m.TravelTo(1); await Wait(0.5f);
                r.Override = new RiderInput { ToggleSkiPressed = true }; await Wait(0.3f);
                m.Heading = MountainShape.PisteHeading(0, 250f);
                r.Override = new RiderInput { Throttle = 1f }; await Wait(3f);
                r.Override = new RiderInput { ToggleWingPressed = true }; await Wait(0.3f);
                r.Override = new RiderInput { JumpPressed = true }; await Wait(0.2f);
                r.Override = new RiderInput { Steer = 0.4f }; await Wait(4f);
                o.AppendLine($"wing: open {m.WingOpen} high {m.transform.position.y - MountainShape.Height(m.transform.position.x, m.transform.position.z):F1}");
                r.Override = new RiderInput { ToggleWingsuitPressed = true }; await Wait(0.3f);
                r.Override = new RiderInput { Sprint = true }; await Wait(4f);
                o.AppendLine($"wingsuit: kind {m.Kind} speed {m.Body.linearVelocity.magnitude:F0}");
                m.Crash(); await Wait(4f);
                r.Override = new RiderInput(); m.Respawn(); await Wait(0.5f);
            }
            r.Override = null;
        }
        catch (System.Exception e) { o.AppendLine("STOPPED: " + e); }
        Application.logMessageReceived -= Heard;
        foreach (var pair in said.OrderByDescending(p => p.Value).Take(15)) o.AppendLine($"{pair.Value} x {pair.Key}");
        o.AppendLine("console lines: " + said.Values.Sum());
        return o.ToString();
    }

    static string Path(Transform t) { string s = t.name; for (int i = 0; i < 3 && t.parent; i++) { t = t.parent; s = t.name + "/" + s; } return s; }

    static void Still(StringBuilder o)
    {
        int shown = 0;
        void Bad(string why, Component c) { if (shown++ < 60) o.AppendLine($"{why}: {Path(c.transform)} at {c.transform.position:F0}"); }
        foreach (var renderer in Object.FindObjectsByType<Renderer>(FindObjectsInactive.Include))
        {
            if (renderer is ParticleSystemRenderer || renderer.GetComponent<TextMesh>() || !renderer.enabled || !renderer.gameObject.activeInHierarchy || renderer.GetComponentInParent<Puppet>() || renderer.GetComponentInParent<RiderMotor>()) continue;
            foreach (var material in renderer.sharedMaterials)
                if (!material) { Bad("no material", renderer); break; }
                else if (!material.shader || !material.shader.isSupported || material.shader.name.Contains("Error")) { Bad("broken shader " + material.name, renderer); break; }
            if (renderer is MeshRenderer && (!renderer.TryGetComponent<MeshFilter>(out var f) || !f.sharedMesh)) Bad("no mesh", renderer);
            var b = renderer.bounds;
            if (float.IsNaN(b.center.x) || b.extents.magnitude > 60000f) Bad("odd bounds", renderer);
        }
        foreach (var go in Object.FindObjectsByType<Transform>(FindObjectsInactive.Include))
            if (UnityEditor.GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(go.gameObject) > 0) Bad("missing script", go);
        foreach (var place in Object.FindObjectsByType<Interactable>(FindObjectsInactive.Exclude))
        {
            var p = place.transform.position;
            float ground = MountainShape.Height(p.x, p.z);
            bool floor = Physics.Raycast(p + Vector3.up * 1.0f, Vector3.down, out var hit, 3f, ~0, QueryTriggerInteraction.Ignore);
            if (!floor || Mathf.Abs(hit.point.y - p.y) > 0.75f || hit.point.y < ground - 0.3f) Bad($"place off the floor ({place.kind}, floor {(floor ? (hit.point.y - p.y).ToString("F2") : "none")})", place);
        }
        foreach (var text in Object.FindObjectsByType<TextMesh>(FindObjectsInactive.Exclude))
            if (string.IsNullOrWhiteSpace(text.text)) Bad("empty sign", text);
        o.AppendLine($"still checks: {shown} found");
    }
}
