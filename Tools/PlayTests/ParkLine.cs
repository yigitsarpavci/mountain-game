using System.Threading.Tasks; using Mountain; using UnityEngine;
/// Skis (or boards) down the middle line of a park and reports what each feature did: speed at the lip, time and length in the air.
/// ParkLine.Run "park index;from metres;seconds;ski|board"
public static class ParkLine
{
    public static async Task<string> Run(string args)
    {
        var a = args.Split(';'); Time.timeScale = 1f;
        var m = Object.FindAnyObjectByType<RiderMotor>(); var keys = m.GetComponent<KeyboardInputReader>();
        int index = MountainShape.Map.Parks[int.Parse(a[0])]; var run = MountainShape.Pistes[index]; float from = float.Parse(a[1]);
        async Task Wait(float s) { float e = Time.time + s; while (Time.time < e) await Task.Delay(2); }
        var way = run.DirectionAt(from);
        m.PlaceAt(MountainShape.OnSnow(run.PointAt(from)), Mathf.Atan2(way.x, way.y) * Mathf.Rad2Deg); await Wait(0.8f);
        keys.Override = a[3] == "board" ? new RiderInput { ToggleSnowboardPressed = true } : new RiderInput { ToggleSkiPressed = true }; await Wait(0.15f);
        string report = ""; float end = Time.time + float.Parse(a[2]), up = 0f; Vector3 left = default; float speed = 0f, high = 0f, most = 0f; bool air = false; int jumps = 0;
        while (Time.time < end)
        {
            var p = m.transform.position; run.Project(new Vector2(p.x, p.z), out float along, out float side);
            if (along > run.Length - 30f) break;
            var ahead = run.PointAt(along + 14f); float want = Mathf.Atan2(ahead.x - p.x, ahead.y - p.z) * Mathf.Rad2Deg;
            keys.Override = new RiderInput { Throttle = 1f, Steer = Mathf.Clamp(Mathf.DeltaAngle(m.Heading, want) / 25f, -1f, 1f) };
            float over = p.y - MountainShape.Height(p.x, p.z); most = Mathf.Max(most, m.Body.linearVelocity.magnitude);
            if (!m.Grounded && !air) { air = true; up = Time.time; left = p; speed = m.Body.linearVelocity.magnitude; high = 0f; }
            if (air) high = Mathf.Max(high, over);
            if (m.Grounded && air)
            {
                air = false; float t = Time.time - up;
                if (t > 0.35f)
                {
                    jumps++; string what = "-"; run.Project(new Vector2(left.x, left.z), out float lip, out _);
                    foreach (var f in MountainShape.Map.Snow) if (f.Piste == index && f.Side == 0f && lip > f.Start - 2f && lip < f.Start + f.Length + 4f) what = f.Kind.ToString();
                    report += $"{what}@{lip:0} v{speed:0.0} t{t:0.00} len{Vector3.Distance(left, p):0} h{high:0.0} side{side:0.0}\n";
                }
            }
            await Task.Delay(2);
        }
        keys.Override = null; return $"jumps {jumps}, fastest {most:0.0} m/s\n" + report;
    }
}
