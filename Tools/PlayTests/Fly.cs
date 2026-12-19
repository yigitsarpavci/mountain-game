// The wingsuit under the hands: how fast it turns and points, and what both cameras show. Fly.Run "out;fpv|chase"
using System.Linq; using System.Reflection; using System.Threading.Tasks; using Mountain; using UnityEngine;
public static class Fly
{
    public static async Task<string> Run(string what)
    {
        var part = what.Split(';'); var m = Object.FindAnyObjectByType<RiderMotor>(); var keys = m.GetComponent<KeyboardInputReader>(); Time.timeScale = 1f;
        async Task Wait(float s) { float e = Time.time + s; while (Time.time < e) await Task.Delay(3); }
        bool was = FollowCamera.ShowsFirstPerson;
        void Eyes(bool on) => FollowCamera.SetFirstPerson(on);
        m.TravelTo(1); await Wait(0.8f); Object.FindAnyObjectByType<EnvironmentController>().SetHours(11f); Eyes(part[1] == "fpv");
        keys.Override = new RiderInput { ToggleSkiPressed = true }; await Wait(0.1f); keys.Override = new RiderInput(); await Wait(0.3f);
        m.Body.position += Vector3.up * 260f; m.transform.position = m.Body.position; m.Body.linearVelocity = Quaternion.Euler(0f, m.Heading, 0f) * Vector3.forward * 38f; await Wait(0.1f);
        keys.Override = new RiderInput { ToggleWingsuitPressed = true }; await Wait(0.03f); keys.Override = new RiderInput(); await Wait(1.2f);
        string said = ""; int n = 0;
        async Task Move(string name, RiderInput input, float seconds)
        {
            float h = m.Heading, v = m.Body.linearVelocity.magnitude, y = m.transform.position.y, t0 = Time.time, over = -1f, turned = 0f, last = h; keys.Override = input;
            while (Time.time - t0 < seconds) { await Task.Delay(3); turned += Mathf.DeltaAngle(last, m.Heading); last = m.Heading; if (over < 0f && Mathf.Abs(m.FlightBank) > 60f) over = Time.time - t0; }
            var vel = m.Body.linearVelocity; said += $"{name}: turned {turned:0} deg in {seconds}s, banked in {over:0.00}s, speed {v:0}->{vel.magnitude:0}, path {Mathf.Asin(vel.normalized.y) * Mathf.Rad2Deg:0}, height {m.transform.position.y - y:0}, fps {1f / Time.smoothDeltaTime:0}\n";
            ScreenCapture.CaptureScreenshot($"{part[0]}{n++}.png"); await Wait(0.05f);
        }
        await Move("glide", new RiderInput(), 0.6f); await Move("right", new RiderInput { Steer = 1f }, 1f); await Move("left", new RiderInput { Steer = -1f }, 1.6f);
        await Move("dive", new RiderInput { Throttle = 1f }, 1.4f); await Move("zoom", new RiderInput { Throttle = -1f }, 1.6f); await Move("jet pull turn", new RiderInput { Steer = 1f, Throttle = -0.5f, Sprint = true }, 1.5f);
        await Wait(0.3f); keys.Override = null; Eyes(was); return said;
    }
}
