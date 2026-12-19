using System.Linq;
// Freezes the game on a chosen view so it can be captured:
//   unity command script run --file Tools/PlayTests/Whole/Shots.cs --entry Shots.Take --args '["village"]'
//   unity command capture game_view --output-path Screenshots/village.png
using System.Threading.Tasks;
using Mountain;
using UnityEngine;

public static class Shots
{
    static RiderMotor m;
    static KeyboardInputReader r;

    static async Task Wait(float s) { float end = Time.time + s; while (Time.time < end) await Task.Delay(5); }
    static async Task Press(RiderInput input) { r.Override = input; await Wait(0.15f); r.Override = new RiderInput(); await Wait(0.15f); }

    /// <summary>How far (m) the deepest point under a boot's sole is below the top of the deck it stands on.</summary>
    static float Sunk(Transform boot, SkiShape deck)
    {
        var mesh = deck.GetComponent<MeshFilter>().sharedMesh;
        var v = mesh.vertices;
        const int rows = 15, per = 8;
        float worst = 0f;
        foreach (float x in new[] { -0.06f, 0f, 0.06f })
        foreach (float z in new[] { -0.12f, -0.04f, 0.04f, 0.12f, 0.19f })
        {
            var point = deck.transform.InverseTransformPoint(boot.TransformPoint(new Vector3(x, -0.074f, z)));
            for (int row = 0; row < rows - 1; row++)
            {
                Vector3 l0 = v[row * per], r0 = v[row * per + 1], l1 = v[(row + 1) * per], r1 = v[(row + 1) * per + 1];
                Vector3 c0 = (l0 + r0) * 0.5f, c1 = (l1 + r1) * 0.5f, along = c1 - c0, wide = r0 - l0;
                float t = Vector3.Dot(point - c0, along) / along.sqrMagnitude;
                if (t < 0f || t > 1f) continue;
                var centre = c0 + along * t;
                var right = Vector3.ProjectOnPlane(wide, along).normalized;
                float side = Vector3.Dot(point - centre, right);
                if (Mathf.Abs(side) > wide.magnitude * 0.5f) continue;      // beside the deck, nothing to sink into
                var normal = Vector3.Cross(along, right).normalized;
                if (Vector3.Dot(normal, deck.transform.InverseTransformDirection(deck.transform.parent.up)) < 0f) normal = -normal;
                worst = Mathf.Max(worst, -Vector3.Dot(point - centre, normal));
            }
        }
        return worst;
    }

    public static async Task<string> Take(string kind)
    {
        UnityEditor.EditorApplication.isPaused = false;
        Time.timeScale = 1f;
        // Play may still be waking up (scene load, network start): wait for the rider, up to 20 s.
        for (int wait = 0; wait < 200 && (!Application.isPlaying || !(m = Object.FindAnyObjectByType<RiderMotor>())); wait++)
            await Task.Delay(100);
        // The player's own language comes back once a picture in another one has been taken ("done" does only that).
        int own = UnityEditor.SessionState.GetInt("shots.lang", -1);
        if (own >= 0) { GameSettings.Lang = (GameSettings.Language)own; UnityEditor.SessionState.EraseInt("shots.lang"); await Task.Delay(50); }
        int eyes = UnityEditor.SessionState.GetInt("shots.fp", -1);
        if (eyes >= 0) { FollowCamera.SetFirstPerson(eyes == 1); UnityEditor.SessionState.EraseInt("shots.fp"); }
        if (kind == "done") return "done";
        if (!m) return "no rider (Play not running?)";
        r = m.GetComponent<KeyboardInputReader>();
        var cam = Object.FindAnyObjectByType<FollowCamera>();
        var env = Object.FindAnyObjectByType<EnvironmentController>();
        var lifts = Object.FindAnyObjectByType<LiftSystem>();
        var system = m.GetComponent<InteractionSystem>();
        m.GetComponent<MapView>().Show(false);
        system.Show(InteractionSystem.Screen_.None);
        GameMenu.CloseIfOpen(); PrototypeHud.CloseHelp(); MetaHubUi.CloseIfOpen();
        if (lifts.Riding) m.Respawn();
        m.StandUp();
        m.StopEmote();
        r.Override = new RiderInput();
        env.time = kind.EndsWith("night") ? TimeOfDay.Night : TimeOfDay.Day;
        env.weather = Weather.Clear;
        cam.enabled = true;
        Time.timeScale = 1f;
        cam.distance = 7f; cam.height = 3f; cam.recentreDelay = 999f; cam.LookAhead();
        m.TravelTo(0);
        await Wait(0.8f);

        if (kind.StartsWith("over-"))
        {
            // over-<x>,<z>,<height>,<towards x>,<towards z>[,<how far above the ground there>]: the land from the air.
            var at = System.Array.ConvertAll(kind.Substring(5).Replace("_night", "").Split(','), v => float.Parse(v, System.Globalization.CultureInfo.InvariantCulture));
            cam.enabled = false;
            var eye = new Vector3(at[0], MountainShape.Height(at[0], at[1]) + at[2], at[1]);
            m.PlaceOnSnow(MountainShape.OnSnow(new Vector2(at[0], at[1])), 0f);
            cam.transform.position = eye;
            cam.transform.LookAt(new Vector3(at[3], MountainShape.Height(at[3], at[4]) + (at.Length > 5 ? at[5] : 0f), at[4]));
            await Wait(2f);
        }
        else if (kind.StartsWith("old") || kind.StartsWith("village"))
        {
            m.TravelTo(kind.StartsWith("old") ? Stations.PlaceNamed(ZirveMap.OldTownName) : Stations.VillageIndex);
            await Wait(0.8f);
            cam.distance = 11f; cam.height = 5f;
            await Wait(2.5f);
        }
        else if (kind.StartsWith("casino") || kind == "cafe")
        {
            var places = Object.FindObjectsByType<Interactable>(FindObjectsInactive.Exclude);
            Interactable place = null;
            foreach (var p in places)
                if (p.kind == (kind == "cafe" ? PlaceKind.CafeSeat : PlaceKind.Cashier)) place = p;
            m.PlaceAt(place.transform.position + Vector3.up * 0.1f, place.transform.eulerAngles.y + (kind == "cafe" ? 0f : 180f));
            await Wait(0.5f);
            if (kind == "cafe")
            {
                system.Use(place);
                system.Buy("Salep", 0, Emote.HotDrink);
                cam.distance = 3.6f; cam.height = 1.3f; cam.Orbit(125f, 0f);
                await Wait(2.0f);
            }
            else
            {
                cam.distance = 8f; cam.height = 2.5f;
                await Wait(1.5f);
                if (kind == "casinomenu") { system.Use(place); await Wait(0.4f); }
            }
        }
        else if (kind == "fall" || kind == "wing" || kind == "horse" || kind == "sled")
        {
            m.TravelTo(1);
            await Wait(0.7f);
            await Press(kind == "horse" ? new RiderInput { ToggleHorsePressed = true } : kind == "sled" ? new RiderInput { ToggleSledPressed = true } : new RiderInput { ToggleSkiPressed = true });
            if (kind == "wing") await Press(new RiderInput { ToggleWingPressed = true });
            m.Heading = MountainShape.PisteHeading(0, 250f);
            r.Override = new RiderInput { Throttle = 1 };
            await Wait(kind == "horse" || kind == "sled" ? 4f : 7f);
            cam.distance = kind == "wing" ? 10f : 5f; cam.height = kind == "wing" ? 3f : 1.8f;
            if (kind == "fall")
            {
                cam.Orbit(60f, 5f);
                m.Crash();
                r.Override = new RiderInput();
                await Wait(1.45f);
            }
            else if (kind == "wing")
            {
                r.Override = new RiderInput { JumpPressed = true };
                await Wait(0.05f);
                r.Override = new RiderInput();
                cam.Orbit(38f, -4f);
                await Wait(2.2f);
            }
            else { cam.Orbit(72f, 0f); await Wait(0.6f); }
        }
        else if (kind == "powder" || kind == "powderside")
        {
            // Off the side of the first run, where the snow lies deep.
            m.TravelTo(1);
            await Wait(0.7f);
            await Press(new RiderInput { ToggleSkiPressed = true });
            // A steep enough deep patch beside some run, so that gravity keeps them moving.
            var at = Vector2.zero;
            float best = float.MaxValue;
            foreach (var run in MountainShape.Pistes)
                for (float along = 60f; along < run.Length - 80f; along += 40f)
                    foreach (float hand in new[] { -1f, 1f })
                    {
                        var d = run.DirectionAt(along);
                        var here = run.PointAt(along) + new Vector2(d.y, -d.x) * hand * (run.HalfWidthAt(along) + 26f);
                        if (MountainShape.Powder(here.x, here.y) < 0.8f) continue;
                        float off = Mathf.Abs(Vector3.Angle(Vector3.up, MountainShape.Normal(here.x, here.y)) - 24f);
                        if (off < best) { best = off; at = here; }
                    }
            Debug.Log($"powder spot {at} off 24 degrees by {best:0.0}");
            m.PlaceOnSnow(SnowSurface.OnSnow(at), Mathf.Atan2(MountainShape.Normal(at.x, at.y).x, MountainShape.Normal(at.x, at.y).z) * Mathf.Rad2Deg);   // straight down the fall line
            r.Override = new RiderInput { Throttle = 1 };
            cam.distance = 5.5f; cam.height = 1.8f;
            if (kind == "powderside") cam.Orbit(70f, 4f);
            // Turn from side to side to keep the speed down, until the crystals have flown for a moment.
            UnityEngine.VFX.VisualEffect vfx = null;
            float most = 0f, fast = 0f;
            for (int i = 0; i < 60; i++)
            {
                r.Override = new RiderInput { Throttle = m.Body.linearVelocity.magnitude < 9f ? 1 : 0, Steer = (i / 8) % 2 == 0 ? 0.8f : -0.8f };
                await Wait(0.1f);
                most = Mathf.Max(most, m.SinkDepth); fast = Mathf.Max(fast, m.Body.linearVelocity.magnitude);
                var fx = GameObject.Find("Powder Crystals");
                vfx = fx ? fx.GetComponent<UnityEngine.VFX.VisualEffect>() : null;
                if (vfx && vfx.aliveParticleCount > 150 && m.SinkDepth > 0.1f) break;
            }
            Debug.Log($"powder run: deepest {most:0.00} fastest {fast:0.0} m/s");
            Debug.Log($"powder shot: sink {m.SinkDepth:0.00} crystals {(vfx ? vfx.aliveParticleCount : -1)}");
        }
        else if (kind == "snowcat")
        {
            // The first patrol cat of the map, seen from its front quarter.
            Transform cat = null;
            foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Exclude))
                if (t.name.StartsWith("Snowcat_")) { cat = t; break; }
            if (!cat) return "no snowcat";
            m.PlaceOnSnow(cat.position + cat.right * 9f + cat.forward * 7f, 0f);
            await Wait(1f);
            cam.enabled = false;
            cam.transform.position = cat.position + cat.right * 6f + cat.forward * 6.5f + Vector3.up * 3f;
            cam.transform.LookAt(cat.position + Vector3.up * 1.3f);
            await Wait(0.8f);
            Debug.Log("snowcat parts: " + cat.childCount);
        }
        else if (kind == "sledclose")
        {
            m.TravelTo(1);
            await Wait(0.7f);
            await Press(new RiderInput { ToggleSledPressed = true });
            await Wait(2f);
            // Time stands still while the camera is set, or the sled is out of the picture by then.
            Time.timeScale = 0f;
            cam.enabled = false;
            var b = m.visual;
            cam.transform.position = b.position + b.right * 1.9f - b.forward * 0.5f + Vector3.up * 0.75f;
            cam.transform.LookAt(b.position + b.up * 0.5f - b.forward * 0.1f);
        }
        else if (kind.StartsWith("bare"))
        {
            // bareskate-<tenths> / bareclimb-<tenths>: pushing and climbing on skis with the poles let go of.
            m.TravelTo(1);
            await Wait(0.7f);
            await Press(new RiderInput { ToggleSkiPressed = true });
            m.PolesStowed = true;
            float wantedSlope = kind.StartsWith("bareclimb") ? 17f : 0.5f, best = 999f;
            var at = Vector2.zero;
            foreach (var run in MountainShape.Pistes)
                for (float along = 20f; along < run.Length - 20f; along += 10f)
                {
                    var here = run.PointAt(along);
                    float off = Mathf.Abs(Vector3.Angle(Vector3.up, MountainShape.Normal(here.x, here.y)) - wantedSlope);
                    if (off < best) { best = off; at = here; }
                }
            var n = MountainShape.Normal(at.x, at.y);
            m.PlaceOnSnow(SnowSurface.OnSnow(at), Mathf.Atan2(-n.x, -n.z) * Mathf.Rad2Deg + (kind.StartsWith("bareskate") ? 90f : 0f));     // up it to climb, across it to skate
            r.Override = new RiderInput { Throttle = 1 };
            await Wait(2f + int.Parse(kind.Split('-')[1]) * 0.1f);
            Time.timeScale = 0f;
            Debug.Log($"{kind}: {m.Body.linearVelocity.magnitude:0.00} m/s phase {m.Stroker.Phase:0.00} side {m.SideStepping}");
            cam.enabled = false;
            var b = m.visual;
            cam.transform.position = b.position + b.forward * 3.0f + b.right * 1.4f + Vector3.up * 1.3f;
            cam.transform.LookAt(b.position + Vector3.up * 0.8f);
        }
        else if (kind.StartsWith("dress-"))
        {
            // dress-<Jacket|Hoodie|TallTee>-<Tight|Regular|Baggy|Oversized>[-back|-side][-ski|-walk]
            var parts = kind.Split('-');
            var look = m.GetComponentInChildren<RiderLook>();
            var mine = look.Style;
            var style = mine;
            style.Top = (TopStyle)System.Enum.Parse(typeof(TopStyle), parts[1]);
            style.JacketFit = style.PantsFit = (ClothingFit)System.Enum.Parse(typeof(ClothingFit), parts[2]);
            look.SetStyle(style, save: false);
            bool riding = kind.Contains("-ski"), walking = kind.Contains("-walk");
            m.TravelTo(riding ? 1 : Stations.VillageIndex);
            await Wait(riding ? 0.7f : 2.5f);
            if (riding)
            {
                await Press(new RiderInput { ToggleSkiPressed = true });
                m.Heading = MountainShape.PisteHeading(0, 250f);
                r.Override = new RiderInput { Throttle = 1 };
                await Wait(3f);
                r.Override = new RiderInput { Steer = 0.35f, Throttle = 0.2f };
                await Wait(0.8f);
            }
            if (walking) { r.Override = new RiderInput { Throttle = 1 }; await Wait(1.4f); }
            Time.timeScale = 0.01f;
            cam.enabled = false;
            var b = m.visual;
            float angle = kind.Contains("-back") ? 205f : kind.Contains("-side") ? 90f : 28f;
            cam.transform.position = b.position + Quaternion.AngleAxis(angle, Vector3.up) * b.forward * 2.3f + Vector3.up * 1.15f;
            cam.transform.LookAt(b.position + Vector3.up * 0.95f);
            cam.GetComponent<Camera>().fieldOfView = 50f;
        }
        else if (kind == "padfeet")
        {
            var pk = MountainShape.Map.Heli.Pickups[0];
            m.PlaceOnSnow(MountainShape.OnSnow(pk.At + new Vector2(0.5f, -3.2f)) + Vector3.up * 0.08f, 35f);
            await Wait(1.5f);
            Time.timeScale = 0f;
            cam.enabled = false;
            var b = m.visual;
            Debug.Log($"pad: floor {pk.FloorY:0.000} snow {SnowSurface.HeightAt(b.position.x, b.position.z):0.000} rider {b.position.y:0.000} sink {m.SinkDepth:0.000} powder {MountainShape.Powder(b.position.x, b.position.z):0.00}");
            cam.transform.position = b.position + b.right * 1.1f + b.forward * 0.9f + Vector3.up * 0.45f;
            cam.transform.LookAt(b.position + Vector3.up * 0.12f);
        }
        else if (kind.StartsWith("trial"))
        {
            // trial-<tenths>[-night]: down a race course behind a ghost made of a smooth run through its gates.
            var course = MountainShape.Map.Courses[0];
            var races = Object.FindAnyObjectByType<RaceCourses>();
            var all = (Gate[][])typeof(RaceCourses).GetField("gates", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).GetValue(races);
            var gates = all[0];
            var samples = new System.Collections.Generic.List<GhostSample>();
            float t = 0f;
            var from = gates[0].Centre - gates[0].Forward * 6f;
            for (int g = 0; g < gates.Length; g++)
            {
                float far = Vector2.Distance(from, gates[g].Centre);
                var leave = (g == 0 ? gates[0].Forward : gates[g - 1].Forward).normalized * far;
                for (float u = 0f; u < 1f; u += 1.2f / Mathf.Max(far, 2f))
                {
                    var at = RouteArrows.Curve(from, leave, gates[g].Centre, gates[g].Forward.normalized * far, u);
                    var on = SnowSurface.OnSnow(at);
                    var last = samples.Count > 0 ? samples[^1] : default;
                    float head = samples.Count > 0 ? Mathf.Atan2(on.x - last.x, on.z - last.z) * Mathf.Rad2Deg : 0f;
                    float edge = samples.Count > 1 ? Mathf.Clamp(Mathf.DeltaAngle(last.heading, head) / 9f, -1f, 1f) : 0f;
                    samples.Add(new GhostSample { t = t, x = on.x, y = on.y, z = on.z, heading = head, edge = edge, tuck = 0.15f });
                    t += 0.1f;
                }
                from = gates[g].Centre;
            }
            var run = new GhostRunData { mapId = MountainShape.Map.Id.ToString(), courseName = course.Name, totalSeconds = t, samples = samples.ToArray() };
            var back = gates[0].Centre - gates[0].Forward.normalized * 9f;
            m.PlaceOnSnow(SnowSurface.OnSnow(back), Mathf.Atan2(gates[0].Forward.x, gates[0].Forward.y) * Mathf.Rad2Deg);
            await Press(new RiderInput { ToggleSkiPressed = true });
            m.PlaceOnSnow(SnowSurface.OnSnow(back), Mathf.Atan2(gates[0].Forward.x, gates[0].Forward.y) * Mathf.Rad2Deg);
            r.Override = new RiderInput { Throttle = 1 };
            float stop = Time.time + 12f;
            while (!RaceCourses.Live && Time.time < stop) await Task.Delay(5);
            var ghosts = Object.FindAnyObjectByType<GhostRunSystem>();
            typeof(GhostRunSystem).GetMethod("StartPlayback", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).Invoke(ghosts, new object[] { run, true, course.Name });
            await Wait(int.Parse(kind.Split('-')[1]) * 0.1f);
            // The ghost a little ahead of the rider, to be seen.
            var clock = typeof(GhostRunSystem).GetField("playTime", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            float nearest = run.EstimateTimeAtPosition(m.transform.position, -1, out _);
            clock.SetValue(ghosts, nearest + 1.5f);
            await Wait(0.5f);
            var figure = GameObject.Find("Ghost Skier");
            string ghostSaid = "no figure";
            if (figure)
            {
                var v = Camera.main.WorldToViewportPoint(figure.transform.position + Vector3.up);
                int drawn = 0, lit = 0;
                foreach (var rend in figure.GetComponentsInChildren<Renderer>()) { drawn++; if (rend.isVisible && !rend.forceRenderingOff) lit++; }
                ghostSaid = $"figure at {figure.transform.position} view {v}, parts {drawn}, seen {lit}, rider {m.transform.position}";
            }
            string told = $"{kind}: live {RaceCourses.Live}, next gate {RaceCourses.ActiveNextIndex}, ghost {GhostRunSystem.Playing} ({ghostSaid}), {m.SpeedKmh:F0} km/h";
            Time.timeScale = 0f;
            UnityEditor.EditorApplication.isPaused = true;
            return told;
        }
        else if (kind.StartsWith("carry-"))
        {
            // carry-<style>-<front|side|back>[-walk]
            var parts = kind.Split('-');
            m.TravelTo(1);
            await Wait(0.7f);
            m.Carrying = (CarryStyle)System.Enum.Parse(typeof(CarryStyle), parts[1]);
            r.Override = parts.Length > 3 ? new RiderInput { Throttle = 1 } : new RiderInput();
            await Wait(1.6f);
            Time.timeScale = 0f;
            cam.enabled = false;
            float turn = parts[2] == "front" ? 20f : parts[2] == "side" ? 90f : 160f;
            var to = Quaternion.Euler(0f, m.Heading + turn, 0f) * Vector3.forward;
            cam.transform.position = m.visual.position + to * 2.9f + Vector3.up * 1.6f;
            cam.transform.LookAt(m.visual.position + Vector3.up * 1.15f);
        }
        else if (kind.StartsWith("fprun"))
        {
            // fprun-<station>[-board][-turn]: skiing straight down in first person; says how far down the view points and how evenly it moves.
            if (UnityEditor.SessionState.GetInt("shots.fp", -1) < 0) UnityEditor.SessionState.SetInt("shots.fp", FollowCamera.ShowsFirstPerson ? 1 : 0);
            m.TravelTo(int.Parse(kind.Split('-')[1]));
            await Wait(0.7f);
            await Press(kind.Contains("-board") ? new RiderInput { ToggleSnowboardPressed = true } : new RiderInput { ToggleSkiPressed = true });
            FollowCamera.SetFirstPerson(true);
            r.Override = new RiderInput { Throttle = 1 };
            if (kind.Contains("-turn")) { await Wait(2.5f); r.Override = new RiderInput { Steer = 0.8f, Throttle = 0.3f }; }
            float low = 90f, high = -90f, shake = 0f, before = 0f, end = Time.time + 6f;
            int seen = -1, n = 0;
            while (Time.time < end)
            {
                await Task.Delay(4);
                if (Time.frameCount == seen || Time.time < end - 4f) continue;
                seen = Time.frameCount;
                if (kind.Contains("-turn")) r.Override = new RiderInput { Steer = Mathf.Sin((end - Time.time) * 2.2f), Throttle = 0.3f };
                float pitch = Mathf.DeltaAngle(0f, cam.transform.eulerAngles.x);
                if (n++ > 0) shake = Mathf.Max(shake, Mathf.Abs(pitch - before) / Mathf.Max(Time.deltaTime, 1e-3f));
                before = pitch; low = Mathf.Min(low, pitch); high = Mathf.Max(high, pitch);
            }
            var drawnHands = m.GetComponentsInChildren<Transform>().Where(t => t.name.ToLower().Contains("hand") || t.name.ToLower().Contains("wrist")).Take(6)
                .Select(t => $"{t.name} {(Vector2)Camera.main.WorldToViewportPoint(t.position)}");
            Debug.Log(kind + " hands: " + string.Join("; ", drawnHands));
            string told = $"{kind}: {m.SpeedKmh:F0} km/h, looks {low:F0}..{high:F0} deg down, fastest nod {shake:F0} deg/s";
            Time.timeScale = 0f;
            UnityEditor.EditorApplication.isPaused = true;
            return told;
        }
        else if (kind.StartsWith("fpfall"))
        {
            // fpfall-<tenths of a second after the fall begins>
            if (UnityEditor.SessionState.GetInt("shots.fp", -1) < 0) UnityEditor.SessionState.SetInt("shots.fp", FollowCamera.ShowsFirstPerson ? 1 : 0);
            m.TravelTo(1);
            await Wait(0.7f);
            await Press(new RiderInput { ToggleSkiPressed = true });
            FollowCamera.SetFirstPerson(true);
            r.Override = new RiderInput { Throttle = 1 };
            await Wait(5f);
            m.Crash();
            r.Override = new RiderInput();
            int inside = 0, frames = 0;
            float end = Time.time + int.Parse(kind.Split('-')[1]) * 0.1f;
            while (Time.time < end) { await Task.Delay(8); frames++; if (FollowCamera.InFirstPerson) inside++; }
            Debug.Log($"fall: first person in {inside} of {frames} looks, crashed {m.Crashed}");
            Time.timeScale = 0f;
        }
        else if (kind == "heli")
        {
            var heli = Object.FindAnyObjectByType<HeliSki>();
            var (pad, drop) = HeliSki.Ends();
            m.PlaceAt(pad + new Vector3(2.4f, 0.1f, 0f), 0f);
            await Wait(0.6f);
            heli.Board();
            await Wait(7f);
            cam.distance = 9f;
            await Wait(0.8f);
        }
        else if (kind == "helipad")
        {
            var (pad, _) = HeliSki.Ends();
            m.PlaceAt(pad + new Vector3(8.5f, 0.1f, 1.5f), 262f);
            await Wait(0.5f);
            cam.distance = 5f; cam.height = 1.6f; cam.Orbit(18f, 0f);
            await Wait(2.5f);
        }
        else if (kind == "wingground")
        {
            m.TravelTo(1);
            await Wait(0.7f);
            await Press(new RiderInput { ToggleSkiPressed = true });
            await Press(new RiderInput { ToggleWingPressed = true });
            await Wait(1.2f);
            cam.distance = 7f; cam.height = 2.6f; cam.Orbit(70f, 0f);
            await Wait(0.8f);
        }
        else if (kind == "heliseat")
        {
            var heli = Object.FindAnyObjectByType<HeliSki>();
            var (pad, _) = HeliSki.Ends();
            m.PlaceAt(pad + new Vector3(2.4f, 0.1f, 0f), 0f);
            await Wait(0.6f);
            heli.Board();
            await Wait(2f);
            cam.distance = 3.2f; cam.height = 0.4f; cam.Orbit(90f, 0f);
            await Wait(1f);
        }
        else if (kind is "helipickup" or "helipickup-call")
        {
            var heli = Object.FindAnyObjectByType<HeliSki>();
            var pk = MountainShape.Map.Heli.Pickups[0];
            var stand = MountainShape.OnSnow(pk.At + new Vector2(0.5f, -3.2f)) + Vector3.up * 0.08f;
            m.PlaceOnSnow(stand, kind == "helipickup" ? 310f : 35f);
            m.PutOnSkis();
            await Wait(0.6f);
            if (kind == "helipickup")
            {
                heli.CallPickup(0);
                heli.LandPickupNow();
                await Wait(1.2f);
                cam.distance = 11f; cam.height = 3.4f; cam.Orbit(18f, 4f);
                await Wait(0.8f);
            }
            else
            {
                cam.distance = 7.5f; cam.height = 2.4f; cam.Orbit(-16f, 2f);
                await Wait(0.8f);
            }
        }
        else if (kind == "rope" || kind.StartsWith("board-"))
        {
            // board-<chair|cabin>-<seconds after the walk-in or arrival begins, in tenths>
            var parts = kind.Split('-');
            var wanted = kind == "rope" ? LiftKind.RopeTow : parts[1] == "chair" ? LiftKind.Chair : LiftKind.Gondola;
            LiftLine line = null;
            foreach (var l in lifts.lines)
                if (l.Kind == wanted) { line = l; break; }
            m.PlaceAt(LiftSystem.Gate(line, false) + Vector3.up * 0.1f, 0f);
            await Wait(0.6f);
            if (kind != "rope")
            {
                await Press(new RiderInput { ToggleSkiPressed = true });
                await Press(new RiderInput { ToggleSkiPressed = true });      // walking, skis kept
                m.PlaceAt(LiftSystem.Gate(line, false) + Vector3.up * 0.1f, 0f);
            }
            lifts.Board(line, false);
            float limit = Time.time + 25f;
            Time.timeScale = 1f;
            while (!(wanted == LiftKind.Chair ? m.Boarding : lifts.Riding) && Time.time < limit) await Task.Delay(4);
            if (Time.time >= limit)
                return $"{kind}: never boarded: waiting={lifts.Waiting} riding={lifts.Riding} boarding={m.Boarding} kind={m.Kind} fromGate={Vector3.Distance(m.transform.position, LiftSystem.Gate(line, false)):F1}m seconds={line.SecondsUntil(line.Loop.BoardUp):F1} prompt={lifts.Prompt}";
            await Wait(kind == "rope" ? 5f : int.Parse(parts[2]) * 0.1f);
            // Held nearly still and looked at from a fixed spot: ahead of and outside the rider.
            Time.timeScale = 0.01f;
            cam.enabled = false;
            var body = m.transform.position;
            var forward = Quaternion.Euler(0f, m.Heading, 0f) * Vector3.forward;
            var side = Vector3.Cross(Vector3.up, forward);
            var gate = LiftSystem.Gate(line, false) - body;
            float outward = Vector3.Dot(gate, side) >= 0f || kind == "rope" ? 1f : -1f;
            var eye = body + forward * 3.6f + side * outward * (kind == "rope" ? 2.2f : 4.2f) + Vector3.up * 1.9f;
            eye.y = Mathf.Max(eye.y, MountainShape.Height(eye.x, eye.z) + 1.2f);
            cam.transform.position = eye;
            cam.transform.LookAt(body + Vector3.up * 1f);
        }
        else if (kind.StartsWith("play-"))
        {
            // play-<slot|roulette|blackjack|poker|cashier|room|front>
            var what = kind.Substring(5);
            var floor = Object.FindAnyObjectByType<CasinoFloor>();
            var room = floor.room.transform;
            var menu = m.GetComponent<CasinoMenu>();
            if (what == "room" || what == "front")
            {
                var local = what == "room" ? new Vector3(0f, 0.05f, 6.5f) : new Vector3(3f, 0.05f, 18f);
                m.PlaceAt(room.TransformPoint(local), room.eulerAngles.y + 180f);
                await Wait(0.5f);
                cam.distance = what == "room" ? 9f : 14f; cam.height = 3.5f;
                await Wait(2.5f);
            }
            else if (what == "cashier")
            {
                Interactable counter = null;
                foreach (var p in Object.FindObjectsByType<Interactable>(FindObjectsInactive.Exclude))
                    if (p.kind == PlaceKind.Cashier) counter = p;
                m.PlaceAt(counter.transform.position + Vector3.up * 0.05f, room.eulerAngles.y + 180f);
                await Wait(0.5f);
                system.Use(counter);
                if (Wallet.Coins < 600) Wallet.Earn(600);
                await Wait(1.5f);
                Wallet.CashIn(500);
                system.Counter.Exchange(500, true);
                await Wait(1.15f);
            }
            else
            {
                Interactable seat = null;
                foreach (var p in Object.FindObjectsByType<Interactable>(FindObjectsInactive.Exclude))
                    if (p.kind == PlaceKind.CasinoSeat && p.station.game.ToString().ToLowerInvariant() == what && (!seat || p.title == "Ayı Altını")) seat = p;
                if (Wallet.Chips < 500) { if (Wallet.Coins < 500) Wallet.Earn(500); Wallet.CashIn(500); }
                system.Use(seat);
                await Wait(1.6f);
                menu.Stake = 20;
                if (what == "slot") { menu.SpinSlot(); await Wait(3f); }
                else if (what == "roulette") { menu.SpinRoulette(new RouletteBet(RouletteKind.Red)); await Wait(5.4f); }
                else if (what == "blackjack") { menu.DealBlackjack(); await Wait(2.2f); }
                else
                {
                    menu.DealPoker();
                    await Wait(2.2f);
                    for (int i = 0; i < 2 && !menu.Poker.Over; i++)
                    {
                        menu.PokerMove(menu.Poker.ToCall > 0 ? CasinoMenu.PokerAction.Call : CasinoMenu.PokerAction.Check);
                        await Wait(1.4f);
                    }
                }
            }
        }
        else if (kind == "smoke")
        {
            m.TravelTo(Stations.VillageIndex);
            await Wait(0.8f);
            // carried gear is set by the player
            m.StartEmote(Emote.Cigarette);
            cam.distance = 2.6f; cam.height = 0.7f; cam.Orbit(140f, 0f);
            await Wait(3.5f);
        }
        else if (kind == "chair" || kind == "gondola")
        {
            LiftLine line = null;
            foreach (var l in lifts.lines)
                if (l.Kind == (kind == "chair" ? LiftKind.Chair : LiftKind.Gondola)) { line = l; break; }
            m.PlaceAt(LiftSystem.Gate(line, false) + Vector3.up * 0.1f, 0f);
            await Wait(0.6f);
            lifts.Board(line, false);
            float limit = Time.time + 60f;
            Time.timeScale = 3f;
            while (!lifts.Riding && Time.time < limit) await Task.Delay(8);
            Time.timeScale = 4f; await Wait(26f); Time.timeScale = 1f;
            cam.FirstPerson = false; cam.LookAhead(); cam.Orbit(52f, 2f); cam.distance = 5.5f;
            await Wait(1.2f);
        }
        else if (kind.StartsWith("park-"))        // park-<which>-<metres down it>
        {
            var bits = kind.Split('-');
            int index = MountainShape.Map.Parks[int.Parse(bits[1])];
            var run = MountainShape.Pistes[index];
            float down = float.Parse(bits[2]);
            var at = run.PointAt(down); var way = run.DirectionAt(down);
            m.PlaceAt(MountainShape.OnSnow(at), Mathf.Atan2(way.x, way.y) * Mathf.Rad2Deg);
            cam.distance = 11f; cam.height = 5f;
            await Wait(2.5f);
        }
        else if (kind == "station")
        {
            m.TravelTo(Stations.FirstLift);
            await Wait(0.8f);
            cam.distance = 12f; cam.height = 6f;
            await Wait(3f);
        }
        else if (kind == "standing")
        {
            m.TravelTo(Stations.FirstLift);
            await Wait(2f);
            cam.distance = 3.4f; cam.height = 0.5f; cam.Orbit(95f, 0f);
            await Wait(2.5f);
        }
        else if (kind.StartsWith("front-"))
        {
            // front-<casino|fire|ice|cliffice|iceclimb-N>[-night]: standing before one thing of the village or the mountain.
            m.TravelTo(Stations.VillageIndex);
            await Wait(0.8f);
            Transform what; Vector3 side; float far, up, aim;
            if (kind.Contains("casino")) { what = Object.FindFirstObjectByType<CasinoFloor>().transform; side = (what.forward + what.right * 0.35f).normalized; far = 27f; up = 4.2f; aim = 3.6f; }
            else if (kind.Contains("fire")) { what = Object.FindFirstObjectByType<FireFlicker>().transform.parent; side = new Vector3(0.6f, 0f, -0.8f); far = 3.4f; up = 1.5f; aim = 0.55f; }
            else
            {
                IceWall wall = null;
                foreach (var w in Object.FindObjectsByType<IceWall>(FindObjectsInactive.Exclude)) if (!wall || w.width > wall.width) wall = w;
                what = wall.transform; side = wall.outward; far = 19f; up = 4f; aim = 6f;
                m.PlaceAt(MountainShape.OnSnow(new Vector2(what.position.x, what.position.z) + new Vector2(side.x, side.z) * 3f) + Vector3.up * 0.1f, 0f);
                await Wait(1f);
                if (kind.Contains("cliff")) { far = 34f; up = 8f; side = Quaternion.Euler(0f, 35f, 0f) * side; }
                if (kind.Contains("climb"))
                {
                    var across = Vector3.Cross(Vector3.up, side);
                    bool on = m.StartIce(wall, 0.5f, false);
                    r.Override = new RiderInput { Throttle = 1f };
                    await Wait(float.Parse(kind.Split('-')[2]) * 0.1f);
                    r.Override = new RiderInput();
                    cam.enabled = false;
                    var body = m.transform.position + Vector3.up * 1.1f;
                    cam.transform.position = body + side * 1.7f + across * 2.7f + Vector3.up * 0.4f;
                    cam.transform.LookAt(body);
                    await Wait(0.2f);
                    return "ok " + on + " h=" + (m.Ice != null ? m.Ice.Height : -1f);
                }
            }
            cam.enabled = false;
            cam.transform.position = what.position + side * far + Vector3.up * up;
            cam.transform.LookAt(what.position + Vector3.up * aim);
            await Wait(1.5f);
        }
        else if (kind == "outskirts" || kind == "aerial")
        {
            // From behind the village looking back over it, or from high above it.
            var map = MountainShape.Map;
            var outward = new Vector3(map.Village.x, 0f, map.Village.y).normalized;
            m.TravelTo(Stations.VillageIndex);
            await Wait(0.8f);
            cam.enabled = false;
            var middle = MountainShape.OnSnow(map.Village);
            var eye = kind == "aerial" ? middle - outward * 190f + Vector3.up * 190f : middle - outward * 120f + Vector3.up * 38f;
            cam.transform.position = eye;
            cam.transform.LookAt(middle + outward * 160f);
            await Wait(0.8f);
        }
        else if (kind.StartsWith("skis-"))
        {
            // skis-<0..5>: the player standing on one kind of ski. The player's own choice is not saved over.
            var look = m.GetComponent<RiderLook>();
            var style = look.Style;
            style.Skis = (SkiKind)int.Parse(kind.Substring(5));
            m.TravelTo(1);
            await Wait(0.8f);
            await Press(new RiderInput { ToggleSkiPressed = true });
            look.SetStyle(style, false);
            await Wait(1f);
            Time.timeScale = 0.01f;
            cam.enabled = false;
            var figure = m.GetComponentInChildren<RiderAnimator>() ?? m.transform.root.GetComponentInChildren<RiderAnimator>();
            var mid = (figure.skiL.transform.position + figure.skiR.transform.position) * 0.5f;
            var turn = Quaternion.Euler(0f, m.Heading, 0f);
            cam.transform.position = mid + turn * new Vector3(1.2f, 1.5f, 1.7f);
            cam.transform.LookAt(mid + turn * new Vector3(0f, 0.2f, 0.1f));
            cam.GetComponent<Camera>().fieldOfView = 55f;
            await Task.Delay(300);
        }
        else if (kind.StartsWith("shaken-"))
        {
            // shaken-<seconds>: that long after a hard fall, close up; says how much snow is still on the clothes.
            m.TravelTo(1);
            await Wait(0.7f);
            await Press(new RiderInput { ToggleSkiPressed = true });
            m.Heading = MountainShape.PisteHeading(0, 250f);
            r.Override = new RiderInput { Throttle = 1 };
            await Wait(6f);
            m.Crash();
            r.Override = new RiderInput();
            await Wait(float.Parse(kind.Substring(7), System.Globalization.CultureInfo.InvariantCulture));
            cam.distance = 2.6f; cam.height = 1.3f; cam.Orbit(150f, 0f);
            await Wait(0.3f);
            return kind + ": snow on clothes " + m.GetComponentInChildren<RiderAnimator>().SnowOnClothes.ToString("F2");
        }
        else if (kind.StartsWith("char-"))
        {
            // char-<m|f>-<front|side|back|ski|face>: a close look at the player's figure.
            var parts = kind.Split('-');
            var look = m.GetComponent<RiderLook>();
            look.Wear(parts[1] == "f" ? 1 : 0);
            m.TravelTo(1);
            await Wait(0.8f);
            if (parts[2] == "ski") await Press(new RiderInput { ToggleSkiPressed = true });
            await Wait(1.2f);
            cam.enabled = false;
            var turn = Quaternion.Euler(0f, m.Heading, 0f);
            var at = m.transform.position;
            float angle = parts[2] == "side" ? 90f : parts[2] == "back" ? 180f : parts[2] == "ski" ? 40f : 15f;
            bool face = parts[2] == "face";
            var offset = turn * (Quaternion.Euler(0f, angle, 0f) * new Vector3(0f, 0f, face ? 0.9f : 2.7f));
            cam.transform.position = at + offset + Vector3.up * (face ? 1.65f : 1.25f);
            cam.transform.LookAt(at + Vector3.up * (face ? 1.55f : 0.95f));
            if (face)
            {
                var head = m.GetComponentInChildren<SkinBody>().bones[(int)SkinBody.Bone.Head];
                var mid = head.position + Vector3.up * 0.08f;
                cam.transform.position = mid + offset.normalized * 0.75f + Vector3.up * 0.02f;
                cam.transform.LookAt(mid);
            }
            cam.GetComponent<Camera>().fieldOfView = 45f;
            await Wait(0.3f);
ScreenCapture.CaptureScreenshot("devir/goruntuler/ekran.png"); await Task.Delay(500);      // the screen as the player sees it, edge smoothing and all
        }
        else if (kind.StartsWith("air-") || kind.StartsWith("plant-"))
        {
            // air-<7..12>: a shape in the air (12 on a board, 9b too); plant-<0..99>[f]: that far through a pole plant, from the side or the front.
            var what = kind.Split('-')[1];
            bool air = kind.StartsWith("air-"), onBoard = air && (what == "12" || what.EndsWith("b"));
            m.TravelTo(1);
            await Wait(0.7f);
            await Press(onBoard ? new RiderInput { ToggleSnowboardPressed = true } : new RiderInput { ToggleSkiPressed = true });
            m.Heading = MountainShape.PisteHeading(0, 250f);
            r.Override = new RiderInput { Throttle = 1 };
            await Wait(air ? 2f : 3.2f);
            cam.enabled = false;
            float angle;
            if (air)
            {
                m.Body.position += Vector3.up * 16f;
                m.Body.linearVelocity = m.transform.forward * 7f + Vector3.up * 3f;
                r.Override = new RiderInput { Grab = true, GrabStyle = (GrabKind)int.Parse(what.TrimEnd('b')) };
                await Wait(0.85f);
                angle = 60f;
            }
            else
            {
                r.Override = new RiderInput { Steer = -1f };
                await Wait(0.9f);
                r.Override = new RiderInput { Steer = 1f };
                var body = m.GetComponentInChildren<RiderAnimator>();
                var field = typeof(RiderAnimator).GetField("planter", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                float want = float.Parse(what.TrimEnd('f')) * 0.01f;
                for (int k = 0; k < 400; k++)
                {
                    var now = (PolePlanter)field.GetValue(body);
                    if (now.Side > 0f && now.Plant >= want) break;
                    await Wait(0.001f);
                }
                angle = what.EndsWith("f") ? 25f : 82f;
            }
            Time.timeScale = 0.0001f;
            var mid = m.transform.position + Vector3.up * 0.9f;
            var away = Quaternion.Euler(0f, m.transform.eulerAngles.y + angle, 0f) * Vector3.forward;
            cam.transform.position = mid + away * 4f + Vector3.up * 0.3f;
            cam.transform.LookAt(mid);
            cam.GetComponent<Camera>().fieldOfView = 45f;
            for (int k = 0; k < 4; k++) await Task.Delay(60);
        }
        else if (kind.StartsWith("shop-"))
        {
            // shop-<number>[-night]: straight at the street front of one shop, near enough to see in.
            var rooms = new System.Collections.Generic.List<MeshRenderer>();
            foreach (var mr in Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Exclude))
                if (mr.name.StartsWith("Room ") && mr.name.EndsWith(" 0") && mr.transform.parent && mr.transform.parent.name == "Shop Insides") rooms.Add(mr);
            rooms.Sort((a, b) => string.CompareOrdinal(a.name, b.name));
            var room = rooms[int.Parse(kind.Split('-')[1]) % rooms.Count];
            var pane = room.transform.parent.GetChild(room.transform.GetSiblingIndex() + 1).GetComponent<MeshFilter>().sharedMesh;
            var v = pane.vertices; var n = pane.normals;
            var sides = new System.Collections.Generic.Dictionary<Vector3, (float area, Vector3 at)>();
            for (int k = 0; k < v.Length; k += 4)
            {
                var way = new Vector3(Mathf.Round(n[k].x * 20f) / 20f, 0f, Mathf.Round(n[k].z * 20f) / 20f);
                float area = Vector3.Cross(v[k + 1] - v[k], v[k + 2] - v[k]).magnitude;
                sides.TryGetValue(way, out var sum);
                sides[way] = (sum.area + area, sum.at + (v[k] + v[k + 3]) * 0.5f * area);
            }
            var best = Vector3.zero; float most = 0f;
            foreach (var (way, sum) in sides) if (sum.area > most) { most = sum.area; best = way; }
            var look = sides[best].at / most;
            var front = look + best.normalized * 8.5f;
            m.PlaceOnSnow(MountainShape.OnSnow(new Vector2(front.x, front.z) + new Vector2(best.x, best.z) * 4f), 0f);
            await Wait(1.2f);
            cam.enabled = false;
            cam.transform.position = look + best.normalized * 8.5f + Vector3.up * 0.2f;
            cam.transform.LookAt(look);
            cam.GetComponent<Camera>().fieldOfView = 52f;
            Debug.Log(kind + " = " + room.name);
            await Wait(0.6f);
        }
        else if (kind.StartsWith("window-"))
        {
            // window-<0..99>[-night]: outside some window of the village, looking at it from the street.
            m.TravelTo(Stations.VillageIndex);
            await Wait(1f);
            var found = new System.Collections.Generic.List<(Vector3, Vector3)>();
            foreach (var mr in Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Exclude))
            {
                if (!mr.sharedMaterial || mr.sharedMaterial.name != "WindowGlow" || !mr.enabled) continue;
                var mesh = mr.GetComponent<MeshFilter>().sharedMesh;
                var v = mesh.vertices; var n = mesh.normals; var t = mesh.triangles;
                for (int k = 0; k < t.Length; k += 3)
                {
                    var normal = mr.transform.TransformDirection(n[t[k]]);
                    float area = Vector3.Cross(v[t[k + 1]] - v[t[k]], v[t[k + 2]] - v[t[k]]).magnitude;
                    if (Mathf.Abs(normal.y) < 0.1f && area > 0.5f) found.Add((mr.transform.TransformPoint((v[t[k]] + v[t[k + 1]] + v[t[k + 2]]) / 3f), normal));
                }
            }
            var (at, outside) = found[int.Parse(kind.Split('-')[1]) * found.Count / 100];
            cam.enabled = false;
            cam.transform.position = at + outside * 9f + Vector3.Cross(Vector3.up, outside) * 3f + Vector3.up * 0.4f;
            cam.transform.LookAt(at);
            cam.GetComponent<Camera>().fieldOfView = 50f;
            await Wait(0.6f);
        }
        else if (kind == "forest")
        {
            m.TravelTo(2);
            await Wait(0.8f);
            cam.distance = 16f; cam.height = 11f; cam.Orbit(35f, 0f);
            await Wait(2f);
        }
        else if (kind.StartsWith("boardbody-"))
        {
            // boardbody-<heel|toe|toheel|totoe|flat>-<front|side|back>: the whole rider on a board in a turn.
            var parts = kind.Split('-');
            m.TravelTo(1);
            await Wait(0.7f);
            await Press(new RiderInput { ToggleSnowboardPressed = true });
            m.Heading = MountainShape.PisteHeading(0, 250f);
            r.Override = new RiderInput { Throttle = 1 };
            await Wait(3f);
            float to = parts[1].EndsWith("heel") ? -1f : parts[1].EndsWith("toe") ? 1f : 0f;
            if (parts[1].StartsWith("to") && parts[1].Length > 3) { r.Override = new RiderInput { Steer = -to, Throttle = 0.3f }; await Wait(0.8f); r.Override = new RiderInput { Steer = to, Throttle = 0.3f }; await Wait(0.22f); }
            else { r.Override = new RiderInput { Steer = to * 0.8f, Throttle = 0.3f }; await Wait(1f); }
            Time.timeScale = 0.01f;
            cam.enabled = false;
            var going = Vector3.ProjectOnPlane(m.Body.linearVelocity, Vector3.up).normalized;
            var from = Quaternion.Euler(0f, parts[2] == "front" ? 20f : parts[2] == "side" ? 90f : 165f, 0f) * going;
            var body = m.transform.position + Vector3.up * 0.85f;
            cam.transform.position = body + from * 3.1f + Vector3.up * 0.35f;
            cam.transform.LookAt(body);
            cam.GetComponent<Camera>().fieldOfView = 42f;
            await Task.Delay(250);
            var an = m.GetComponentInChildren<RiderAnimator>() ?? m.transform.root.GetComponentInChildren<RiderAnimator>();
            return kind + " edge=" + m.Edge.ToString("F2") + " speed=" + m.Body.linearVelocity.magnitude.ToString("F1");
        }
        else if (kind.StartsWith("gear-"))
        {
            // gear-<board|ski>-<left|right|flat>: riding, seen close up, with how far each sole is inside the deck.
            var parts = kind.Split('-');
            m.TravelTo(1);
            await Wait(0.7f);
            if (parts[1] == "board") await Press(new RiderInput { ToggleSnowboardPressed = true });
            else await Press(new RiderInput { ToggleSkiPressed = true });
            m.Heading = MountainShape.PisteHeading(0, 250f);
            r.Override = new RiderInput { Throttle = 1 };
            await Wait(2.5f);
            float steer = parts[2] == "left" ? -1f : parts[2] == "right" ? 1f : 0f;
            r.Override = new RiderInput { Steer = steer, Throttle = steer == 0f ? 0.3f : 0f };
            var animator = m.GetComponentInChildren<RiderAnimator>() ?? m.transform.root.GetComponentInChildren<RiderAnimator>();
            float deepest = 0f;
            for (int i = 0; i < 90; i++)
            {
                await Task.Delay(16);
                deepest = Mathf.Max(deepest, Sunk(animator.bootL, parts[1] == "board" ? animator.board : animator.skiL),
                                             Sunk(animator.bootR, parts[1] == "board" ? animator.board : animator.skiR));
            }
            Time.timeScale = 0.01f;
            cam.enabled = false;
            var feet = (animator.bootL.position + animator.bootR.position) * 0.5f;
            var ahead = Quaternion.Euler(0f, m.Heading, 0f) * Vector3.forward;
            var beside = Vector3.Cross(Vector3.up, ahead);
            cam.transform.position = feet + beside * 1.5f + ahead * 0.9f + Vector3.up * 0.75f;
            cam.transform.LookAt(feet + Vector3.up * 0.15f);
            await Task.Delay(250);
            UnityEditor.EditorApplication.isPaused = true;
            return $"{kind}: {m.Kind} {m.SpeedKmh:F0} km/h deepest sole inside deck {deepest * 100f:F1} cm";
        }
        else if (kind == "woods")
        {
            // Standing at the edge of the nearest stand of trees, looking into it.
            m.TravelTo(1);
            await Wait(0.8f);
            var trees = GameObject.Find("Trees");
            var best = Vector3.zero; int most = -1;
            var all = Object.FindObjectsByType<Obstacle>();
            var from = m.transform.position;
            foreach (var one in all)
            {
                if (one.name != "Tree" || Vector3.Distance(one.transform.position, from) > 420f) continue;
                int near = 0;
                foreach (var other in all)
                    if (other.name == "Tree" && (other.transform.position - one.transform.position).sqrMagnitude < 225f) near++;
                if (near > most) { most = near; best = one.transform.position; }
            }
            Time.timeScale = 0.01f;
            cam.enabled = false;
            var eye = best + new Vector3(17f, 0f, 17f);
            eye.y = MountainShape.Height(eye.x, eye.z) + 4.5f;
            cam.transform.position = eye;
            cam.transform.LookAt(best + Vector3.up * 4f);
        }
        else if (kind == "summit" || kind == "hints")
        {
            // The start area from above and behind the rider; "hints" also opens the help card.
            m.Respawn();
            await Wait(1.2f);
            if (kind == "hints")
            {
                // The help card has no input of its own to press from here: its switch is set.
                var hud = Object.FindAnyObjectByType<PrototypeHud>();
                typeof(PrototypeHud).GetField("help", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).SetValue(hud, true);
                await Wait(0.5f);
            }
            else
            {
                Time.timeScale = 0.01f;
                cam.enabled = false;
                var at = m.transform.position;
                cam.transform.position = at + new Vector3(34f, 19f, -34f);
                cam.transform.LookAt(at + Vector3.up * 1.5f);
            }
        }
        else if (kind.StartsWith("run"))
        {
            int run = kind.Contains("-") ? int.Parse(kind.Split('-')[1]) : 0;
            m.TravelTo(run == 0 ? 1 : Stations.PisteTop(run));
            await Wait(0.7f);
            await Press(new RiderInput { ToggleSkiPressed = true });
            if (run == 0) m.Heading = MountainShape.PisteHeading(0, 250f);
            r.Override = new RiderInput { Throttle = 1 };
            await Wait(5f);
        }
        else if (kind.StartsWith("ui-"))
        {
            // ui-esc, ui-help, ui-map, ui-goals, ui-daily, ui-pass, ui-wheelv, ui-wheelf, ui-gain; "-en" at the end: in English.
            bool english = kind.EndsWith("-en");
            string what = kind.Split('-')[1];
            if (UnityEditor.SessionState.GetInt("shots.lang", -1) < 0) UnityEditor.SessionState.SetInt("shots.lang", (int)GameSettings.Lang);
            GameSettings.Lang = english ? GameSettings.Language.English : GameSettings.Language.Turkish;
            m.TravelTo(1);
            await Wait(0.8f);
            const System.Reflection.BindingFlags Any = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance;
            if (what == "esc") GameMenu.OpenPause();
            else if (what == "start" || what == "credits" || what == "stats" || what == "settings")
            {
                GameMenu.OpenPause();
                var menu = UnityEngine.Object.FindAnyObjectByType<GameMenu>();
                var page = what == "start" ? GameMenu.Page.Start : what == "credits" ? GameMenu.Page.Credits : what == "stats" ? GameMenu.Page.Stats : GameMenu.Page.Settings;
                foreach (var show in typeof(GameMenu).GetMethods(Any))
                    if (show.Name == "Show" && show.GetParameters().Length == 1 && show.GetParameters()[0].ParameterType == typeof(GameMenu.Page)) show.Invoke(menu, new object[] { page });
            }
            else if (what == "help") PrototypeHud.OpenHelp();
            else if (what == "map" || what == "mapold" || what == "mapall")
            {
                // "mapold" opened from the old town, "mapall" with all of it in the frame.
                if (what == "mapold") { m.TravelTo(Stations.PlaceNamed(ZirveMap.OldTownName)); await Wait(0.8f); }
                MapView.OpenIfClosed();
                if (what == "mapall")
                {
                    await Task.Delay(300);
                    typeof(MapView).GetField("viewport", Any).SetValue(Object.FindAnyObjectByType<MapView>(), MapViewport.CreateDefault());
                }
            }
            else if (what == "goals") MetaHubUi.Open(MetaHubUi.Tab.Challenges);
            else if (what == "daily") MetaHubUi.Open(MetaHubUi.Tab.DailyAndGhost);
            else if (what == "pass") MetaHubUi.Open(MetaHubUi.Tab.LiftPass);
            else if (what.StartsWith("wheel"))
            {
                var wheel = m.GetComponent<RadialWheel>();
                typeof(RadialWheel).GetMethod("Open", Any).Invoke(wheel, new object[] { what == "wheelv" ? WheelKind.Vehicle : WheelKind.Flight, false, Time.unscaledTime });
            }
            else if (what == "gain")
            {
                await Press(new RiderInput { ToggleSkiPressed = true });
                typeof(RiderMotor).GetProperty("LastTrick").SetValue(m, new TrickResult("Backflip + 360", 450));
                typeof(RiderMotor).GetProperty("LastTrickAt").SetValue(m, Time.time);
                Wallet.Earn(45);
                UiToast.Show(GameSettings.T("Pist keşfedildi: Plato 1", "Piste discovered: Plato 1"));
                UiToast.Show(GameSettings.T("Yeni Dağ Kartı: Kaşif", "Lift Pass Upgraded: Explorer"), ToastKind.Success);
                UiToast.Show(GameSettings.T("Günün hedefi tamamlandı", "Daily goal complete"), ToastKind.Success);
            }
            await Task.Delay(what == "gain" ? 350 : 600);
            UnityEditor.EditorApplication.isPaused = true;
            await Task.Delay(100);
            return $"{kind}: shown in {GameSettings.Lang}";
        }
        else if (kind == "map")
        {
            m.TravelTo(1);
            await Wait(0.8f);
            m.GetComponent<MapView>().Show(true);
            await Wait(0.5f);
        }
        if (Time.timeScale > 0.5f) await Wait(0.15f);
        else await Task.Delay(250);
        UnityEditor.EditorApplication.isPaused = true;
        return $"{kind}: {m.Kind} {m.SpeedKmh:F0} km/h";
    }
}
