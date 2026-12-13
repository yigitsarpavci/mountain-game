// Freezes the game on a chosen view so it can be captured:
//   unity command script run --file Tools/PlayTests/Shots.cs --entry Shots.Take --args '["village"]'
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
        m = Object.FindAnyObjectByType<RiderMotor>();
        r = m.GetComponent<KeyboardInputReader>();
        var cam = Object.FindAnyObjectByType<FollowCamera>();
        var env = Object.FindAnyObjectByType<EnvironmentController>();
        var lifts = Object.FindAnyObjectByType<LiftSystem>();
        var system = m.GetComponent<InteractionSystem>();
        m.GetComponent<MapView>().Show(false);
        system.Show(InteractionSystem.Screen_.None);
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

        if (kind.StartsWith("village"))
        {
            m.TravelTo(Stations.VillageIndex);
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
            cam.GetComponent<Camera>().fieldOfView = 45f;
            await Wait(0.3f);
        }
        else if (kind == "forest")
        {
            m.TravelTo(2);
            await Wait(0.8f);
            cam.distance = 16f; cam.height = 11f; cam.Orbit(35f, 0f);
            await Wait(2f);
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
            m.TravelTo(1);
            await Wait(0.7f);
            await Press(new RiderInput { ToggleSkiPressed = true });
            m.Heading = MountainShape.PisteHeading(0, 250f);
            r.Override = new RiderInput { Throttle = 1 };
            await Wait(5f);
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
