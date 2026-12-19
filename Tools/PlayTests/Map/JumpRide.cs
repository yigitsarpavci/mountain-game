using System.Linq; using System.Text; using System.Threading.Tasks; using UnityEngine; using Mountain;
// Rides over three natural jumps of every kind: time in the air, height and speed. JumpRide.Ride "race" | "all" (needs Play)
public static class JumpRide
{
    static async Task Wait(float s) { float e = Time.time + s; while (Time.time < e) await Task.Delay(4); }
    public static async Task<string> Ride(string skis)
    {
        var m = Object.FindAnyObjectByType<RiderMotor>(); var r = Object.FindAnyObjectByType<KeyboardInputReader>(); var sb = new StringBuilder();
        var look = m.GetComponent<RiderLook>(); var mine = look.Style; var st = mine; st.Skis = skis == "race" ? SkiKind.Race : SkiKind.AllMountain; look.SetStyle(st, false);
        try
        {
            
            foreach (NaturalHitKind kind in System.Enum.GetValues(typeof(NaturalHitKind)))
            {
                var some = NaturalJumps.All.Where(h => h.Kind == kind).ToArray(); 
                for (int k = 0; k < 3; k++)
                {
                    var h = some[(some.Length / 3) * k + 2]; var from = h.At - h.Down * 26f;
                    m.PlaceOnSnow(SnowSurface.OnSnow(from), Mathf.Atan2(h.Down.x, h.Down.y) * Mathf.Rad2Deg); await Wait(0.3f);
                    for (int go = 0; go < 4 && m.Kind != MoveKind.Ski; go++) { r.Override = new RiderInput { ToggleSkiPressed = true }; await Task.Yield(); await Wait(0.06f); r.Override = new RiderInput(); await Wait(0.5f); }
                    m.PlaceOnSnow(SnowSurface.OnSnow(from), Mathf.Atan2(h.Down.x, h.Down.y) * Mathf.Rad2Deg); await Wait(0.1f);
                    { var dir = new Vector3(h.Down.x, 0, h.Down.y); m.Body.linearVelocity = Vector3.ProjectOnPlane(dir, MountainShape.Normal(from.x, from.y)).normalized * 10f; } float air = 0, best = 0, t0 = Time.time, v = 0, high = 0;
                    while (Time.time - t0 < 4f) { var at = new Vector2(m.transform.position.x, m.transform.position.z) - h.At; float s = Vector2.Dot(at, h.Down); var side = new Vector2(h.Down.y, -h.Down.x); float u = Vector2.Dot(at, side);
                        r.Override = new RiderInput { Throttle = 1, Steer = Mathf.Clamp(-u * 0.15f, -0.4f, 0.4f) }; await Task.Delay(4);
                        float gap = m.transform.position.y - SnowSurface.HeightAt(m.transform.position.x, m.transform.position.z);
                        if (!m.Grounded) { air += Time.deltaTime; best = Mathf.Max(best, air); high = Mathf.Max(high, gap); } else air = 0; v = Mathf.Max(v, m.Body.linearVelocity.magnitude); if (s > 40) break; }
                    sb.Append($"{kind} {m.Kind} {h.Size:0.0} m at {h.At:0}: air {best:0.00} s, {high:0.0} m up, {v * 3.6f:0} km/h\n");
                }
            }
        }
        finally { r.Override = null; look.SetStyle(mine, false); }
        return sb.ToString();
    }
}
