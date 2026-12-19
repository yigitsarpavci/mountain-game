// Checks for the pause menu, solid casino rope line, the wing on the ground and walk frames:
//   unity command script run --file Tools/PlayTests/Whole/Checks.cs --entry Checks.Menu
using System.Text;
using System.Threading.Tasks;
using Mountain;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

public static class Checks
{
    static RiderMotor m;
    static KeyboardInputReader r;

    static async Task Wait(float s) { float end = Time.realtimeSinceStartup + s; while (Time.realtimeSinceStartup < end) await Task.Delay(5); }

    static async Task Begin()
    {
        UnityEditor.EditorApplication.isPaused = false;
        GameMenu.CloseIfOpen();
        m = Object.FindAnyObjectByType<RiderMotor>();
        r = m.GetComponent<KeyboardInputReader>();
        r.Override = new RiderInput();
        Time.timeScale = 1f;
        m.TravelTo(0);
        await Wait(0.7f);
    }

    static Keyboard Keys()
    {
        var kb = Keyboard.current;
        if (kb == null) kb = InputSystem.AddDevice<Keyboard>();
        return kb;
    }

    static async Task Tap(Key key)
    {
        var kb = Keys();
        InputSystem.QueueStateEvent(kb, new KeyboardState(key));
        await Wait(0.12f);
        InputSystem.QueueStateEvent(kb, new KeyboardState());
        await Wait(0.12f);
    }

    public static async Task<string> Menu()
    {
        var log = new StringBuilder();
        await Begin();
        var map = m.GetComponent<MapView>();
        map.Show(true);
        await Wait(0.3f);
        await Tap(Key.Escape);
        log.AppendLine($"esc on map: mapOpen={MapView.IsOpen} paused={GameMenu.IsOpen} (want False False)");
        await Tap(Key.Escape);
        log.AppendLine($"esc in game: paused={GameMenu.IsOpen} timeScale={Time.timeScale} (want True 0)");
        await Tap(Key.M);
        log.AppendLine($"M while paused: mapOpen={MapView.IsOpen} (want False)");
        await Tap(Key.Escape);
        log.AppendLine($"esc again: paused={GameMenu.IsOpen} timeScale={Time.timeScale} (want False 1)");
        await Tap(Key.H);
        await Tap(Key.Escape);
        log.AppendLine($"esc on help: help={PrototypeHud.HelpOpen} paused={GameMenu.IsOpen} (want False False)");
        return log.ToString();
    }

    /// <summary>Opens the settings page and leaves it open for a capture; then the pause flow over map and help.</summary>
    public static async Task<string> SettingsPage()
    {
        var log = new StringBuilder();
        await Begin();
        m.GetComponent<MapView>().Show(true);
        await Wait(0.3f);
        log.AppendLine($"map open: timeScale={Time.timeScale} (want 0)");
        await Tap(Key.Escape);
        await Wait(0.1f);
        log.AppendLine($"map closed: open={MapView.IsOpen} paused={GameMenu.IsOpen} timeScale={Time.timeScale} (want False False 1)");
        GameMenu.OpenSettings();
        await Wait(0.4f);
        log.AppendLine($"settings: page={GameMenu.Current}");
        return log.ToString();
    }

    public static async Task<string> RopeLine()
    {
        var log = new StringBuilder();
        await Begin();
        var floor = Object.FindAnyObjectByType<CasinoFloor>();
        var room = floor.room.transform;
        // Beside the red carpet, walking at the rope line from outside it, both sides.
        foreach (float side in new[] { -1f, 1f })
        {
            var start = room.TransformPoint(new Vector3(side * 2.6f, 0.05f, 6.2f));
            m.PlaceAt(start, room.eulerAngles.y + (side > 0f ? -90f : 90f));
            await Wait(0.4f);
            r.Override = new RiderInput { Throttle = 1f };
            await Wait(2.5f);
            r.Override = new RiderInput();
            float x = room.InverseTransformPoint(m.transform.position).x;
            log.AppendLine($"side {side}: ended at x={x:F2} (rope at {side * 1.35f:F2}; through={(side > 0f ? x < 1.35f : x > -1.35f)})");
        }
        return log.ToString();
    }

    public static async Task<string> WingStanding()
    {
        await Begin();
        m.TravelTo(0);
        await Wait(0.5f);
        if (m.Kind != MoveKind.Ski) { r.Override = new RiderInput { ToggleSkiPressed = true }; await Wait(0.2f); r.Override = new RiderInput(); await Wait(1.2f); }
        r.Override = new RiderInput { ToggleWingPressed = true }; await Wait(0.2f); r.Override = new RiderInput();
        await Wait(4f);
        var canopy = m.transform.Find("Canopy");
        float above = canopy ? canopy.position.y - m.transform.position.y : float.NaN;
        string result = $"wingOpen={m.WingOpen} grounded={m.Grounded} speed={m.Body.linearVelocity.magnitude:F2} canopy above feet={above:F2} m (want < 0.6)";
        UnityEditor.EditorApplication.isPaused = true;      // hold the view for a capture
        return result;
    }

    /// <summary>Walks on the flat and holds a side view at a point of the stride, for a capture.</summary>
    public static async Task<string> WalkSide(float seconds)
    {
        await Begin();
        m.TravelTo(Stations.VillageIndex);
        await Wait(1f);
        if (m.Kind != MoveKind.Walk) { r.Override = new RiderInput { ToggleSkiPressed = true }; await Wait(0.2f); r.Override = new RiderInput(); await Wait(1f); }
        var cam = Object.FindAnyObjectByType<FollowCamera>();
        cam.enabled = false;
        var view = Camera.main.transform;
        r.Override = new RiderInput { Throttle = 1f };
        float end = Time.realtimeSinceStartup + seconds;
        while (Time.realtimeSinceStartup < end)
        {
            var t = m.transform;
            view.position = t.position + t.right * 3.2f + Vector3.up * 1.1f;
            view.rotation = Quaternion.LookRotation(t.position + Vector3.up * 0.9f - view.position);
            await Task.Delay(5);
        }
        UnityEditor.EditorApplication.isPaused = true;
        r.Override = new RiderInput();
        return $"walking speed={m.Body.linearVelocity.magnitude:F2}";
    }

    /// <summary>Walks off the piste on the mountain, then looks down at the trail left behind.</summary>
    public static async Task<string> WalkTrail(float seconds)
    {
        await Begin();
        m.TravelTo(1);
        await Wait(1f);
        if (m.Kind != MoveKind.Walk) { r.Override = new RiderInput { ToggleSkiPressed = true }; await Wait(0.2f); r.Override = new RiderInput(); await Wait(1f); }
        m.Heading += 90f;
        r.Override = new RiderInput { Throttle = 1f };
        await Wait(seconds);
        r.Override = new RiderInput();
        await Wait(0.6f);
        var cam = Object.FindAnyObjectByType<FollowCamera>();
        cam.enabled = false;
        var t = m.transform;
        var view = Camera.main.transform;
        view.position = t.position + t.forward * 2.5f + t.right * 1.5f + Vector3.up * 3.2f;
        view.rotation = Quaternion.LookRotation(t.position - t.forward * 3f - view.position);
        await Wait(0.3f);
        UnityEditor.EditorApplication.isPaused = true;
        return $"kind={m.Kind} walked to {t.position}";
    }

    /// <summary>Takes off with the wing, then turns (steer) or dives/flares (throttle), and holds the view.</summary>
    public static async Task<string> WingFlight(float steer, float throttle, float seconds)
    {
        await Begin();
        m.TravelTo(1);
        await Wait(0.7f);
        r.Override = new RiderInput { ToggleSkiPressed = true }; await Wait(0.2f); r.Override = new RiderInput(); await Wait(0.3f);
        r.Override = new RiderInput { ToggleWingPressed = true }; await Wait(0.2f); r.Override = new RiderInput(); await Wait(0.3f);
        m.Heading = MountainShape.PisteHeading(0, 250f);
        r.Override = new RiderInput { Throttle = 1f };
        await Wait(7f);
        r.Override = new RiderInput { JumpPressed = true };
        await Wait(0.05f);
        r.Override = new RiderInput();
        await Wait(1.2f);
        r.Override = new RiderInput { Steer = steer, Throttle = throttle };
        float start = Time.realtimeSinceStartup, end = start + seconds, mostBank = 0f, mostPitch = 0f, bank25 = -1f;
        while (Time.realtimeSinceStartup < end && !m.Grounded)
        {
            mostBank = Mathf.Max(mostBank, Mathf.Abs(m.FlightBank));
            if (bank25 < 0f && Mathf.Abs(m.FlightBank) >= 25f) bank25 = Time.realtimeSinceStartup - start;
            mostPitch = Mathf.Max(mostPitch, Mathf.Abs(m.FlightPitch));
            await Task.Delay(5);
        }
        UnityEditor.EditorApplication.isPaused = true;
        return $"flying={!m.Grounded} bank={m.FlightBank:F0} (most {mostBank:F0}) pitch={m.FlightPitch:F0} (most {mostPitch:F0}) yawRate={m.YawRate:F0} speed={m.SpeedKmh:F0}km/h sink={-m.Body.linearVelocity.y:F1}m/s to25°={bank25:F2}s";
    }

    /// <summary>Looks toward the sun from the rider, over the snow, and holds the view.</summary>
    public static async Task<string> FaceSun()
    {
        await Begin();
        var env = Object.FindAnyObjectByType<EnvironmentController>();
        env.time = TimeOfDay.Sunset; env.weather = Weather.Clear;
        await Wait(4f);
        var cam = Object.FindAnyObjectByType<FollowCamera>();
        cam.enabled = false;
        var sun = RenderSettings.sun ? RenderSettings.sun : Object.FindAnyObjectByType<Light>();
        var toSun = -sun.transform.forward;
        var view = Camera.main.transform;
        view.position = m.transform.position + Vector3.up * 2f - new Vector3(toSun.x, 0f, toSun.z).normalized * 4f;
        view.rotation = Quaternion.LookRotation(toSun + Vector3.down * 0.05f);
        await Wait(0.5f);
        UnityEditor.EditorApplication.isPaused = true;
        return $"sun elevation {Mathf.Asin(toSun.y) * Mathf.Rad2Deg:F0}, shafts strength {SunShaftsFeature.Strength:F2}";
    }

    /// <summary>A still view from a given offset (right, up, back) of the rider at the village, holding it.</summary>
    public static async Task<string> Look(float right, float up, float back, float lookUp)
    {
        await Begin();
        m.TravelTo(Stations.VillageIndex);
        await Wait(1.5f);
        var cam = Object.FindAnyObjectByType<FollowCamera>();
        cam.enabled = false;
        var t = m.transform;
        var view = Camera.main.transform;
        view.position = t.position + t.right * right + Vector3.up * up - t.forward * back;
        view.rotation = Quaternion.LookRotation(t.position + Vector3.up * lookUp - view.position);
        Camera.main.fieldOfView = 45f;
        await Wait(0.4f);
        UnityEditor.EditorApplication.isPaused = true;
        return "ok";
    }

    /// <summary>Holds a view of the player's face (or body, from further off), from the side the face looks to.</summary>
    public static async Task<string> Face(float distance, float side, float drop)
    {
        await Begin();
        m.TravelTo(Stations.VillageIndex);
        await Wait(1.5f);
        var cam = Object.FindAnyObjectByType<FollowCamera>();
        cam.enabled = false;
        var head = m.GetComponentInChildren<RiderAnimator>().head;
        var ahead = Vector3.ProjectOnPlane(head.forward, Vector3.up).normalized;
        var right = Vector3.Cross(Vector3.up, ahead);
        var view = Camera.main.transform;
        var target = head.position - Vector3.up * drop;
        view.position = target + ahead * distance + right * side;
        view.rotation = Quaternion.LookRotation(target - view.position);
        Camera.main.fieldOfView = 40f;
        await Wait(0.4f);
        UnityEditor.EditorApplication.isPaused = true;
        return "ok";
    }

    /// <summary>
    /// Films a walk from the side: frames every 'gap' seconds, cut around the walker and laid
    /// out in a strip, saved as one picture. who: "me" (the player) or "crowd" (nearest walker).
    /// </summary>
    public static async Task<string> WalkStrip(string who, float gap, string file)
    {
        await Begin();
        bool pole = who == "pole";      // on skis on the flat, pushing with the poles
        bool board = who == "board" || who == "boardpush";       // slalom, or pushing on the flat
        bool ski = who == "ski" || who == "board";
        m.TravelTo(ski ? 1 : Stations.VillageIndex);
        await Wait(1.5f);
        if (board || who == "boardpush")
        {
            if (m.Kind != MoveKind.Snowboard) { r.Override = new RiderInput { ToggleSnowboardPressed = true }; await Wait(0.2f); r.Override = new RiderInput(); await Wait(1f); }
        }
        else if ((m.Kind != MoveKind.Walk) != (ski || pole)) { r.Override = new RiderInput { ToggleSkiPressed = true }; await Wait(0.2f); r.Override = new RiderInput(); await Wait(1f); }
        if (ski) m.Heading = MountainShape.PisteHeading(0, 250f);
        var cam = Object.FindAnyObjectByType<FollowCamera>();
        cam.enabled = false;
        var view = Camera.main.transform;
        Transform target = m.transform;
        if (who == "crowd")
        {
            // The nearest figure posed live that is walking (moved over half a second).
            var all = Object.FindObjectsByType<Puppet>(FindObjectsInactive.Exclude);
            var was = new Vector3[all.Length];
            for (int n = 0; n < all.Length; n++) was[n] = all[n].transform.position;
            await Wait(0.5f);
            float best = float.MaxValue;
            for (int n = 0; n < all.Length; n++)
            {
                if (!all[n]) continue;
                var at = all[n].transform.position;
                if ((at - was[n]).magnitude < 0.35f) continue;
                float d = (at - m.transform.position).sqrMagnitude;
                if (d < best) { best = d; target = all[n].transform; }
            }
            if (target == m.transform) return "no walker nearby";
        }
        else r.Override = new RiderInput { Throttle = ski ? 0f : 1f, Sprint = who == "run" };
        await Wait(ski ? 4f : who == "boardpush" ? 0.05f : 1.5f);
        float started = Time.realtimeSinceStartup;
        const int count = 12, w = 240, h = 400;
        var sheet = new Texture2D(w * 6, h * 2, TextureFormat.RGB24, false);
        var px = new Color[w * h];
        string size = "";
        void Aim()
        {
            var side = Vector3.Cross(Vector3.up, target.forward).normalized;
            if (ski) side = (side + target.forward * 1.4f).normalized;
            view.position = target.position + side * 5f + Vector3.up * 0.95f;
            view.rotation = Quaternion.LookRotation(target.position + Vector3.up * 0.95f - view.position);
        }
        Camera.main.fieldOfView = 26f;
        for (int k = 0; k < count; k++)
        {
            Aim();
            await Task.Yield();
            var shot = ScreenCapture.CaptureScreenshotAsTexture();
            size = $"{shot.width}x{shot.height}";
            // The middle column of the screen, full height, scaled into one cell.
            float cw = shot.height * (float)w / h, left = (shot.width - cw) * 0.5f;
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                    px[y * w + x] = shot.GetPixelBilinear((left + (x + 0.5f) * cw / w) / shot.width, (y + 0.5f) / h);
            sheet.SetPixels((k % 6) * w, (1 - k / 6) * h, w, h, px);
            Object.Destroy(shot);
            float until = Time.realtimeSinceStartup + gap;
            while (Time.realtimeSinceStartup < until)
            {
                if (ski) r.Override = new RiderInput { Steer = Mathf.Sin((Time.realtimeSinceStartup - started) * 2.6f) };
                Aim(); await Task.Yield();
            }
        }
        sheet.Apply();
        System.IO.File.WriteAllBytes(file, sheet.EncodeToPNG());
        r.Override = new RiderInput();
        cam.enabled = true;
        Camera.main.fieldOfView = 60f;
        return $"saved {file}, screen {size}, speed {m.Body.linearVelocity.magnitude:F2}";
    }

    /// <summary>Skis down from a station (tuck optional) and holds a view from a side and angle.</summary>
    public static async Task<string> SkiSide(float seconds, float tuck, float angle)
    {
        await Begin();
        m.TravelTo(1);
        await Wait(0.7f);
        if (m.Kind != MoveKind.Ski) { r.Override = new RiderInput { ToggleSkiPressed = true }; await Wait(0.2f); r.Override = new RiderInput(); await Wait(0.5f); }
        m.Heading = MountainShape.PisteHeading(0, 250f) + (tuck < -0.5f && tuck > -1.5f ? 70f : 0f);
        var cam = Object.FindAnyObjectByType<FollowCamera>();
        cam.enabled = false;
        var view = Camera.main.transform;
        Camera.main.fieldOfView = 30f;
        r.Override = new RiderInput { Throttle = tuck < -0.5f ? (tuck < -1.5f ? 0.3f : 0f) : tuck };
        float end = Time.realtimeSinceStartup + seconds;
        bool flipped = false;
        while (Time.realtimeSinceStartup < end)
        {
            // tuck -2: skiing backwards (switch) for the last second and a half.
            if (tuck < -1.5f && !flipped && end - Time.realtimeSinceStartup < 1.5f) { m.Heading += 180f; flipped = true; r.Override = new RiderInput(); }
            var t = m.transform;
            var dir = Quaternion.AngleAxis(angle, Vector3.up) * t.right;
            view.position = t.position + dir * 4.5f + Vector3.up * 0.9f;
            view.rotation = Quaternion.LookRotation(t.position + Vector3.up * 0.75f - view.position);
            await Task.Delay(5);
        }
        UnityEditor.EditorApplication.isPaused = true;
        r.Override = new RiderInput();
        return $"speed {m.SpeedKmh:F0} km/h";
    }

    /// <summary>Through your own eyes: walking at the village (ski=false) or skiing down, then holds.</summary>
    public static async Task<string> Fpv(bool ski, float seconds)
    {
        await Begin();
        FollowCamera.Fpv = true;
        m.TravelTo(ski ? 1 : Stations.VillageIndex);
        await Wait(0.8f);
        bool onSkis = m.Kind == MoveKind.Ski;
        if (onSkis != ski) { r.Override = new RiderInput { ToggleSkiPressed = true }; await Wait(0.2f); r.Override = new RiderInput(); await Wait(0.6f); }
        if (ski) m.Heading = MountainShape.PisteHeading(0, 250f);
        r.Override = new RiderInput { Throttle = ski ? 0.2f : 1f, Steer = ski ? 0.5f : 0f };
        await Wait(seconds);
        UnityEditor.EditorApplication.isPaused = true;
        r.Override = new RiderInput();
        return $"inFirstPerson={FollowCamera.InFirstPerson} speed {m.SpeedKmh:F0}";
    }

    /// <summary>Through your own eyes while skiing, then looking down at chest, skis and poles.</summary>
    public static async Task<string> FpvDown(float seconds, float down)
    {
        await Begin();
        FollowCamera.Fpv = true;
        m.TravelTo(1);
        await Wait(0.8f);
        if (m.Kind != MoveKind.Ski) { r.Override = new RiderInput { ToggleSkiPressed = true }; await Wait(0.2f); r.Override = new RiderInput(); await Wait(0.6f); }
        m.Heading = MountainShape.PisteHeading(0, 250f);
        r.Override = new RiderInput { Throttle = 0f, Steer = 0.35f };
        var cam = Object.FindAnyObjectByType<FollowCamera>();
        float end = Time.realtimeSinceStartup + seconds;
        while (Time.realtimeSinceStartup < end) { cam.Orbit(0f, down - cam.OrbitPitch); await Task.Delay(10); }
        UnityEditor.EditorApplication.isPaused = true;
        r.Override = new RiderInput();
        return $"inFirstPerson={FollowCamera.InFirstPerson} pitch {cam.OrbitPitch:F0} speed {m.SpeedKmh:F0}";
    }

    /// <summary>A landing burst right in front of a still camera, to look at the kicked-up snow pieces.</summary>
    public static async Task<string> SnowBurst(float after)
    {
        await Begin();
        m.TravelTo(1);
        await Wait(0.8f);
        var cam = Object.FindAnyObjectByType<FollowCamera>();
        cam.enabled = false;
        var t = m.transform;
        var view = Camera.main.transform;
        view.position = t.position + t.right * 2.6f + t.forward * 0.6f + Vector3.up * 0.55f;
        view.rotation = Quaternion.LookRotation(t.position + Vector3.up * 0.35f - view.position);
        Camera.main.fieldOfView = 45f;
        var fx = m.GetComponent<SkiEffects>();
        var burst = typeof(SkiEffects).GetMethod("Burst", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
        burst.Invoke(fx, new object[] { t.position + t.forward * 0.4f, 6f, 0.4f, 30, 8, 20 });
        await Wait(after);
        UnityEditor.EditorApplication.isPaused = true;
        return "burst";
    }

    /// <summary>Standing on skis, a still close-up of the skis and bindings from the side and front.</summary>
    public static async Task<string> SkiClose(float right, float forward, float up)
    {
        await Begin();
        FollowCamera.Fpv = false;
        m.TravelTo(1);
        await Wait(0.8f);
        if (m.Kind != MoveKind.Ski) { r.Override = new RiderInput { ToggleSkiPressed = true }; await Wait(0.2f); r.Override = new RiderInput(); await Wait(0.8f); }
        await Wait(0.6f);
        var cam = Object.FindAnyObjectByType<FollowCamera>();
        cam.enabled = false;
        var t = m.transform;
        var view = Camera.main.transform;
        view.position = t.position + t.right * right + t.forward * forward + Vector3.up * up;
        view.rotation = Quaternion.LookRotation(t.position + t.forward * 0.25f + Vector3.up * 0.05f - view.position);
        Camera.main.fieldOfView = 40f;
        await Wait(0.2f);
        UnityEditor.EditorApplication.isPaused = true;
        return $"kind {m.Kind}";
    }

    public static string Release()
    {
        FollowCamera.Fpv = false;
        UnityEditor.EditorApplication.isPaused = false;
        var cam = Object.FindAnyObjectByType<FollowCamera>();
        if (cam) cam.enabled = true;
        Camera.main.fieldOfView = 60f;
        return "ok";
    }
}
