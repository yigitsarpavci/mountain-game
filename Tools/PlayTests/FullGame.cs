// End-to-end checks of the game in Play mode, driven through the Unity CLI:
//   unity command editor.playmode start
//   unity command script run --file Tools/PlayTests/FullGame.cs --entry FullGame.Pistes
// Entries: Pistes, Lifts, Tricks, Climbing, Park, Extras, Sky. Open the map's scene first.
using System.Text;
using System.Threading.Tasks;
using Mountain;
using UnityEngine;

public static class FullGame
{
    static RiderMotor m;
    static KeyboardInputReader r;

    static async Task Wait(float seconds) { float end = Time.time + seconds; while (Time.time < end) await Task.Delay(5); }

    static async Task Begin()
    {
        m = Object.FindAnyObjectByType<RiderMotor>();
        r = m.GetComponent<KeyboardInputReader>();
        r.Override = new RiderInput();
        Time.timeScale = 1f;
        m.TravelTo(0);
        await Wait(0.7f);
    }

    static async Task Press(RiderInput input) { r.Override = input; await Wait(0.15f); r.Override = new RiderInput(); await Wait(0.15f); }

    static float SteerToward(Vector3 target)
    {
        var d = target - m.transform.position;
        return Mathf.Clamp(Mathf.DeltaAngle(m.Heading, Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg) / 18f, -1f, 1f);
    }

    static Vector2 Flat(Vector3 v) => new Vector2(v.x, v.z);

    /// <summary>Every run on the map, top to bottom, with a simple autopilot (time sped up).</summary>
    public static async Task<string> Pistes()
    {
        var log = new StringBuilder();
        await Begin();
        for (int p = 0; p < MountainShape.Pistes.Length; p++)
        {
            var piste = MountainShape.Pistes[p];
            await Begin();
            var start = MountainShape.PistePoint(p, 12f);
            m.PlaceAt(start + Vector3.up * 0.1f, MountainShape.PisteHeading(p, 12f));
            await Wait(0.4f);
            await Press(new RiderInput { ToggleSkiPressed = true });
            Time.timeScale = 4f;
            float began = Time.time, top = 0f, furthest = 12f, lastGain = Time.time;
            int samples = 0, on = 0, crashes = 0, hops = 0, braking = 0;
            bool was = false, flying = false;
            float leftSnow = 0f, longest = 0f, give = 0f, weave = 0f;
            var animator = m.GetComponent<RiderAnimator>();
            while (Time.time - began < 140f && furthest < piste.Length - 14f && Time.time - lastGain < 14f)
            {
                piste.Project(Flat(m.transform.position), out float along, out float sideways);
                if (along > furthest + 1f) { furthest = along; lastGain = Time.time; }
                float kmh = m.SpeedKmh;
                // Fast, it swings wider from side to side to keep its speed in check; the brake
                // is only for when that isn't enough.
                weave += Time.deltaTime * 2.1f;
                float swing = Mathf.Sin(weave) * Mathf.InverseLerp(38f, 58f, kmh) * Mathf.Min(9f, piste.HalfWidth - 4f);
                var middle = MountainShape.PistePoint(p, along + Mathf.Lerp(12f, 24f, kmh / 60f));
                var ahead = MountainShape.PisteDirection(p, along + 14f);
                var aim = middle + Vector3.Cross(Vector3.up, ahead).normalized * swing;
                float throttle = kmh < 30f ? 1f : kmh > 68f ? -1f : 0f;
                if (throttle < 0f) braking++;
                r.Override = new RiderInput { Steer = SteerToward(aim), Throttle = throttle };
                await Task.Delay(8);
                top = Mathf.Max(top, kmh);
                if (!m.Grounded && !flying) { flying = true; leftSnow = Time.time; }
                if (m.Grounded && flying)
                {
                    flying = false;
                    float air = Time.time - leftSnow;
                    if (air > 0.18f) { hops++; longest = Mathf.Max(longest, air); }
                }
                give = Mathf.Max(give, animator.LegCompression);
                if (m.Crashed && !was) crashes++;
                was = m.Crashed;
                if (!m.Crashed && m.Kind == MoveKind.Walk) await Press(new RiderInput { ToggleSkiPressed = true });
                samples++;
                if (Mathf.Abs(sideways) < piste.HalfWidth + 3f) on++;
            }
            Time.timeScale = 1f;
            var at = m.transform.position;
            log.AppendLine($"{piste.Name} ({piste.Grade}, {piste.Length:F0}m): done={100f * furthest / piste.Length:F0}% onRun={(samples > 0 ? 100 * on / samples : 0)}% top={top:F0}km/h braking={(samples > 0 ? 100 * braking / samples : 0)}% jumps={hops} longestAir={longest:F2}s legsGave={give:F2}m crashes={crashes} aboveSnow={at.y - MountainShape.Height(at.x, at.z):F2}");
        }
        r.Override = null;
        return log.ToString();
    }

    /// <summary>On every lift: walk to the gate, ask to board, wait for a carrier, ride it up.</summary>
    public static async Task<string> Lifts()
    {
        var log = new StringBuilder();
        await Begin();
        var system = Object.FindAnyObjectByType<LiftSystem>();
        var capsule = m.GetComponent<CapsuleCollider>();
        foreach (var line in system.lines)
        {
            await Begin();
            var gate = LiftSystem.Gate(line, false);
            m.PlaceAt(gate + Vector3.up * 0.1f, 0f);
            await Wait(0.6f);
            bool found = system.FindStation(out var station, out bool fromTop);
            float drift = Vector2.Distance(Flat(m.transform.position), Flat(gate));
            system.Board(line, false);
            await Wait(0.1f);
            float asked = Time.time;
            Time.timeScale = 3f;
            while (system.Waiting && Time.time - asked < 40f) await Task.Delay(8);
            float waited = Time.time - asked;
            bool aboard = system.Riding && m.Carried;
            var worn = m.Kind;
            bool seated = m.Seated;
            float started = Time.time, worst = 0f, jerk = 0f, lastHeading = m.Heading;
            while (system.Riding && Time.time - started < 400f)
            {
                line.Rate = 3f;
                await Task.Delay(10);
                if (!system.Riding) break;
                var p = m.transform.position;
                float above = p.y - MountainShape.Height(p.x, p.z);
                if (LiftLayout.OnSnowAllTheWay(line.Kind)) worst = Mathf.Max(worst, Mathf.Abs(above));
            }
            Time.timeScale = 1f;
            await Wait(1f);
            float toTop = Vector2.Distance(Flat(m.transform.position), line == null ? default : MountainShape.Lifts[line.lift].Top);
            log.AppendLine($"{line.Title} [{line.Kind}] carriers={line.carriers.Length}: gate={(found && station == line)} drift={drift:F1}m waited={waited:F1}s aboard={aboard} ride={worn} seated={seated} arrivedNearTop={toTop:F0}m kind={m.Kind} carried={m.Carried} grounded={m.Grounded} offTrack={worst:F2} gravity={m.Body.useGravity} collider={capsule.enabled}");
        }

        // Abandoning a ride with R.
        await Begin();
        var first = system.lines[0];
        m.PlaceAt(LiftSystem.Gate(first, false) + Vector3.up * 0.1f, 0f);
        await Wait(0.5f);
        system.Board(first, false);
        Time.timeScale = 3f;
        float t0 = Time.time;
        while (!system.Riding && Time.time - t0 < 40f) await Task.Delay(8);
        await Wait(3f);
        await Press(new RiderInput { ResetPressed = true });
        Time.timeScale = 1f;
        await Wait(0.8f);
        log.AppendLine($"reset mid-ride: riding={(bool)system.Riding} carried={m.Carried} grounded={m.Grounded} gravity={m.Body.useGravity} collider={capsule.enabled}");

        // Walking at the fenced station from every side must never get into a carrier's path.
        int breaches = 0, tries = 0;
        foreach (var line in system.lines)
        {
            if (LiftLayout.OnSnowAllTheWay(line.Kind)) continue;
            var loop = line.Loop;
            var gate = LiftSystem.Gate(line, false);
            var target = loop.Path.PointAt(loop.BoardUp);
            await Begin();
            var away = Vector3.ProjectOnPlane(gate - target, Vector3.up).normalized;
            var from = gate + away * 2.5f;
            from.y = MountainShape.Height(from.x, from.z) + 0.1f;
            var dir = -away;
            m.PlaceAt(from, Mathf.Atan2(dir.x, dir.z) * Mathf.Rad2Deg);
            await Wait(0.4f);
            r.Override = new RiderInput { Throttle = 1f, Sprint = true };
            await Wait(2.2f);
            r.Override = new RiderInput { Throttle = 1f, Sprint = true, JumpPressed = true };
            await Wait(1.2f);
            r.Override = new RiderInput();
            tries++;
            // Past the fence means closer to the cable than the fence is.
            if (Vector2.Distance(Flat(m.transform.position), Flat(target)) < LiftFence.Clear - 0.1f) breaches++;
        }
        log.AppendLine($"fence test: {tries} stations charged, breaches={breaches}");
        r.Override = null;
        return log.ToString();
    }

    /// <summary>A spin from standing must score nothing; the same off a real run-up must score.</summary>
    public static async Task<string> Tricks()
    {
        var log = new StringBuilder();
        await Begin();
        await Press(new RiderInput { ToggleSkiPressed = true });
        int scoreBefore = m.Score;
        r.Override = new RiderInput { JumpPressed = true };
        await Task.Delay(30);
        float t0 = Time.time;
        while (Time.time - t0 < 1.4f) { r.Override = new RiderInput { Steer = 1f }; await Task.Delay(8); }
        r.Override = new RiderInput();
        await Wait(0.8f);
        log.AppendLine($"spin from standing: points gained={m.Score - scoreBefore} (must be 0)");

        // Pivoting on the spot leaves marks.
        await Begin();
        await Press(new RiderInput { ToggleSkiPressed = true });
        await Wait(0.5f);
        var mesh = GameObject.Find("Footprints").GetComponent<MeshFilter>().sharedMesh;
        int Count() { var v = mesh.vertices; int n = 0; for (int i = 0; i < v.Length; i += 8) if (v[i] != Vector3.zero) n++; return n; }
        int before = Count();
        r.Override = new RiderInput { Steer = 1f };
        await Wait(1.8f);
        r.Override = new RiderInput();
        await Wait(0.3f);
        log.AppendLine($"turning on the spot: ski marks added={Count() - before}, moved {m.SpeedKmh:F1} km/h");
        r.Override = null;
        return log.ToString();
    }

    public static async Task<string> Climbing()
    {
        var log = new StringBuilder();
        foreach (var kind in new[] { MoveKind.Walk, MoveKind.Atv, MoveKind.Car, MoveKind.Snowmobile })
        {
            await Begin();
            m.TravelTo(2);      // part way down the second run
            await Wait(0.8f);
            if (kind == MoveKind.Atv) await Press(new RiderInput { ToggleAtvPressed = true });
            if (kind == MoveKind.Car) await Press(new RiderInput { ToggleCarPressed = true });
            if (kind == MoveKind.Snowmobile) await Press(new RiderInput { ToggleSnowmobilePressed = true });
            var piste = MountainShape.Pistes[1];
            float startY = m.transform.position.y, end = Time.time + 12f;
            int samples = 0, climbing = 0;
            while (Time.time < end)
            {
                piste.Project(Flat(m.transform.position), out float along, out _);
                r.Override = new RiderInput { Throttle = 1f, Steer = SteerToward(MountainShape.PistePoint(1, Mathf.Max(0f, along - 18f))) };
                await Task.Delay(15);
                samples++;
                if (m.Climbing) climbing++;
            }
            log.AppendLine($"uphill {kind}: now={m.Kind} climbed={m.transform.position.y - startY:F0}m speed={m.SpeedKmh:F0}km/h polesOut={100 * climbing / Mathf.Max(1, samples)}% crashed={m.Crashed}");
        }
        r.Override = null;
        return log.ToString();
    }

    public static async Task<string> Park()
    {
        var log = new StringBuilder();
        for (int i = 0; i < RailLayout.Count; i++)
            foreach (bool board in new[] { false, true })
            {
                await Begin();
                var path = RailLayout.Path(i);
                var direction = Vector3.ProjectOnPlane(path.DirectionAt(0.5f), Vector3.up).normalized;
                var start = path.PointAt(0f) - direction * 7f;
                start.y = MountainShape.Height(start.x, start.z) + 0.05f;
                float heading = Mathf.Atan2(direction.x, direction.z) * Mathf.Rad2Deg;
                m.PlaceAt(start, heading);
                await Wait(0.4f);
                await Press(board ? new RiderInput { ToggleSnowboardPressed = true } : new RiderInput { ToggleSkiPressed = true });
                m.Heading = heading;
                m.Body.linearVelocity = direction * 9f;
                bool ground = false, hopped = false;
                float end = Time.time + 5f;
                while (Time.time < end)
                {
                    await Task.Delay(10);
                    // A rail stands clear of the snow: hop on to it just before it starts.
                    if (!hopped && Vector2.Distance(Flat(m.transform.position), Flat(path.PointAt(0f))) < 3f)
                    {
                        hopped = true;
                        r.Override = new RiderInput { JumpPressed = true };
                    }
                    if (m.Grinding) ground = true;
                    if (ground && !m.Grinding) break;
                }
                await Wait(1.2f);
                log.AppendLine($"{RailLayout.Kind(i)} {(board ? "board" : "ski")}: ground={ground} score={m.Score} crashed={m.Crashed}");
            }
        r.Override = null;
        return log.ToString();
    }

    public static async Task<string> Extras()
    {
        var log = new StringBuilder();
        await Begin();
        foreach (var (name, press) in new[] { ("ski", new RiderInput { ToggleSkiPressed = true }), ("board", new RiderInput { ToggleSnowboardPressed = true }) })
        {
            await Press(press);
            var worn = m.Kind;
            await Press(press);
            var stored = m.StoredGear;
            await Press(press);
            log.AppendLine($"{name}: put on={worn}, carried={stored}, on again={m.Kind}");
            await Press(press);
        }
        var map = m.GetComponent<MapView>();
        map.Show(true);
        await Wait(0.3f);
        bool open = MapView.IsOpen;
        map.Show(false);
        log.AppendLine($"map opens={open} closes={!MapView.IsOpen}; signs={GameObject.Find("Signs").GetComponentsInChildren<TextMesh>().Length / 2}; stations={Stations.Count}");
        r.Override = null;
        return log.ToString();
    }

    /// <summary>The village: every thing you can do, emotes, the other people.</summary>
    public static async Task<string> Village()
    {
        var log = new StringBuilder();
        await Begin();
        m.TravelTo(Stations.VillageIndex);
        await Wait(1.2f);
        var system = m.GetComponent<InteractionSystem>();
        var places = Object.FindObjectsByType<Interactable>(FindObjectsInactive.Exclude);
        int coins = Wallet.Coins;
        var reached = new System.Collections.Generic.HashSet<PlaceKind>();
        int inside = 0;
        foreach (var place in places)
        {
            var at = place.transform.position + Vector3.up * 0.1f;
            m.PlaceAt(at, place.transform.eulerAngles.y);
            await Wait(0.25f);
            if (system.FindNearby() != null) reached.Add(place.kind);
            // A usable spot must not be inside a wall.
            if (!place.IsSeat && Vector3.Distance(m.transform.position, at) > 0.6f) inside++;
        }
        log.AppendLine($"places={places.Length} kindsReachable={reached.Count}/6 pushedOutOfWalls={inside}");

        Interactable seat = null;
        foreach (var p in places) if (p.kind == PlaceKind.CafeSeat) { seat = p; break; }
        m.PlaceAt(seat.transform.position + Vector3.up * 0.1f, 0f);
        await Wait(0.3f);
        system.Use(seat);
        await Wait(0.6f);
        bool sitting = m.Sitting;
        bool bought = system.Buy("Salep", 35, Emote.HotDrink);
        await Wait(2f);
        log.AppendLine($"cafe: sitting={sitting} bought={bought} paid={coins - Wallet.Coins} holding={m.Emote}");
        m.StandUp();
        await Wait(0.8f);
        log.AppendLine($"stood up: sitting={m.Sitting} grounded={m.Grounded} gravity={m.Body.useGravity}");
        foreach (var emote in new[] { Emote.Beer, Emote.Cigarette, Emote.Food })
        {
            bool started = m.StartEmote(emote);
            await Wait(2f);
            var prop = m.GetComponent<RiderAnimator>().props[(int)emote - 1];
            log.AppendLine($"emote {emote}: started={started} propShown={prop.gameObject.activeSelf} handAboveHip={(prop.position.y - m.transform.position.y):F2}m");
        }
        m.StopEmote();
        await Press(new RiderInput { ToggleSkiPressed = true });
        log.AppendLine($"on skis, emote allowed={m.StartEmote(Emote.Beer)}");
        await Press(new RiderInput { ToggleSkiPressed = true });

        int broken = 0, shown = 0;
        foreach (var filter in m.GetComponentsInChildren<MeshFilter>(false)) { shown++; if (!filter.sharedMesh) broken++; }
        log.AppendLine($"player figure: parts shown={shown} missingShapes={broken}");
        var crowd = Object.FindAnyObjectByType<NpcCrowd>();
        int colliders = crowd.GetComponentsInChildren<Collider>().Length;
        var before = new Vector3[crowd.transform.childCount];
        for (int i = 0; i < before.Length; i++) before[i] = crowd.transform.GetChild(i).position;
        await Wait(1.5f);
        int moving = 0;
        for (int i = 0; i < before.Length; i++) if (Vector3.Distance(before[i], crowd.transform.GetChild(i).position) > 0.3f) moving++;
        int taken = 0, carriers = 0, runs = 0;
        foreach (var line in Object.FindObjectsByType<LiftLine>(FindObjectsInactive.Exclude))
            for (int i = 0; i < line.carriers.Length; i++)
            {
                carriers++;
                if (!line.Taken(i)) continue;
                taken++;
                if (line.Taken((i + 1) % line.carriers.Length)) runs++;
            }
        log.AppendLine($"live figures near the village: {crowd.Alive}");
        log.AppendLine($"people={crowd.Count} onLifts={crowd.OnLifts} theirColliders={colliders} movingNearby={moving} carriersTaken={taken}/{carriers} twoInARow={runs}");
        PlayerPrefs.SetInt("mountain.coins", coins);
        r.Override = null;
        return log.ToString();
    }

    /// <summary>A fall, the sledge, the horse, the wing and the helicopter.</summary>
    public static async Task<string> NewSports()
    {
        var log = new StringBuilder();
        await Begin();
        m.TravelTo(1);
        await Wait(0.7f);
        await Press(new RiderInput { ToggleSkiPressed = true });
        m.Heading = MountainShape.PisteHeading(0, 250f);
        r.Override = new RiderInput { Throttle = 1f };
        await Wait(6f);
        float before = m.SpeedKmh;
        m.Crash();
        r.Override = new RiderInput();
        float lowest = 99f, began = Time.time;
        var animator = m.GetComponent<RiderAnimator>();
        var fellAt = m.transform.position;
        float spread = 0f, tumbled = 0f;
        int knocks = 0;
        void Knock(Vector3 point, float speed) => knocks++;
        m.BodyHit += Knock;
        string rest = "";
        while (m.Crashed && Time.time - began < 40f)
        {
            await Task.Delay(10);
            // Against the snow as drawn, which is not quite the mountain's own height between mesh points.
            var head = animator.head.position;
            float snow = SnowSurface.Raycast(head + Vector3.up * 3f, Vector3.down, out var hit, 12f)
                ? hit.point.y : MountainShape.Height(head.x, head.z);
            lowest = Mathf.Min(lowest, head.y - snow);
            spread = Mathf.Max(spread, Vector3.Distance(animator.skiL.GetComponent<MeshRenderer>().bounds.center, animator.skiR.GetComponent<MeshRenderer>().bounds.center));
            if (m.Fall.GettingUp) rest = m.Fall.Rest.ToString();
            else tumbled = Time.time - began;
        }
        m.BodyHit -= Knock;
        float lasted = Time.time - began;
        await Wait(0.5f);
        log.AppendLine($"fall at {before:F0}km/h: lasted {lasted:F1}s (tumbling {tumbled:F1}s), slid {Vector3.Distance(fellAt, m.transform.position):F0}m, {knocks} knocks, ended {rest}, head lowest {lowest:F2}m above snow, skis flung {spread:F1}m apart, gets up={m.Kind} grounded={m.Grounded}");

        foreach (var (name, press) in new[] { ("sled", new RiderInput { ToggleSledPressed = true }), ("horse", new RiderInput { ToggleHorsePressed = true }) })
        {
            await Begin();
            m.TravelTo(1);
            await Wait(0.7f);
            await Press(press);
            m.Heading = MountainShape.PisteHeading(0, 250f);
            var from = m.transform.position;
            float top = 0f, end = Time.time + 8f;
            while (Time.time < end)
            {
                MountainShape.Pistes[0].Project(new Vector2(m.transform.position.x, m.transform.position.z), out float along, out _);
                r.Override = new RiderInput { Throttle = 1f, Steer = SteerToward(MountainShape.PistePoint(0, along + 16f)) };
                await Task.Delay(12);
                top = Mathf.Max(top, m.SpeedKmh);
            }
            log.AppendLine($"{name}: kind={m.Kind} travelled={Vector3.Distance(from, m.transform.position):F0}m top={top:F0}km/h crashed={m.Crashed}");
        }

        await Begin();
        m.TravelTo(MountainShape.Map.Id == MapId.Zirve ? Stations.VillageIndex : 1);
        await Wait(0.7f);
        await Press(new RiderInput { ToggleHorsePressed = true });
        var gaits = new StringBuilder("horse gaits on the flat:");
        foreach (var (label, input) in new[] { ("walk", new RiderInput { Throttle = 0.4f }), ("canter", new RiderInput { Throttle = 1f }), ("gallop", new RiderInput { Throttle = 1f, Sprint = true }), ("stop", new RiderInput { Throttle = -1f }) })
        {
            r.Override = input;
            await Wait(3f);
            gaits.Append($" {label}={m.SpeedKmh:F0}km/h");
        }
        log.AppendLine(gaits.ToString());

        await Begin();
        m.TravelTo(1);
        await Wait(0.7f);
        await Press(new RiderInput { ToggleSkiPressed = true });
        await Press(new RiderInput { ToggleWingPressed = true });
        m.Heading = MountainShape.PisteHeading(0, 250f);
        r.Override = new RiderInput { Throttle = 1f };
        await Wait(7f);
        var wing = m.GetComponent<WingVisual>();
        float speedAtJump = m.Body.linearVelocity.magnitude, filledAtJump = wing.Filled;
        r.Override = new RiderInput { JumpPressed = true };
        await Task.Delay(40);
        float airStart = Time.time, highest = 0f;
        var take = m.transform.position;
        while (Time.time - airStart < 5f && (Time.time - airStart < 0.5f || !m.Grounded))
        {
            r.Override = new RiderInput();
            await Task.Delay(12);
            var p = m.transform.position;
            highest = Mathf.Max(highest, p.y - MountainShape.Height(p.x, p.z));
        }
        bool wasFlying = !m.Grounded;
        float diveStart = Time.time;
        r.Override = new RiderInput { Throttle = 1f };
        while (!m.Grounded && Time.time - diveStart < 25f) await Task.Delay(12);
        float landedAfter = Time.time - diveStart;
        float landingSpeed = m.SpeedKmh;
        r.Override = new RiderInput();
        await Wait(1.2f);
        log.AppendLine($"wing: take-off at {speedAtJump * 3.6f:F0}km/h filled={filledAtJump:F2}, still flying after 5s={wasFlying}, highest {highest:F1}m, holding W landed after {landedAfter:F1}s at {landingSpeed:F0}km/h, flew {Vector3.Distance(take, m.transform.position):F0}m, crashed={m.Crashed} grounded={m.Grounded} open={m.WingOpen}");

        await Begin();
        var heli = Object.FindAnyObjectByType<HeliSki>();
        var (pad, drop) = HeliSki.Ends();
        m.PlaceAt(pad + new Vector3(2.4f, 0.1f, 0f), 0f);
        await Wait(0.6f);
        var system = m.GetComponent<InteractionSystem>();
        var near = system.FindNearby();
        heli.Board();
        await Wait(1f);
        bool carried = m.Carried;
        Time.timeScale = 5f;
        float t0 = Time.time;
        while (heli.Flying && Time.time - t0 < 200f) await Task.Delay(20);
        Time.timeScale = 1f;
        await Wait(1f);
        log.AppendLine($"heli: padFound={near && near.kind == PlaceKind.Heli} rode={carried} landedFromDrop={Vector2.Distance(new Vector2(m.transform.position.x, m.transform.position.z), MountainShape.Map.HeliDrop):F0}m climbed={m.transform.position.y - pad.y:F0}m kind={m.Kind} grounded={m.Grounded} gravity={m.Body.useGravity}");
        r.Override = null;
        return log.ToString();
    }

    public static async Task<string> Casino()
    {
        var log = new StringBuilder();
        await Begin();
        var system = m.GetComponent<InteractionSystem>();
        var menu = m.GetComponent<CasinoMenu>();
        var floor = Object.FindAnyObjectByType<CasinoFloor>();
        var room = floor.room.transform;
        int startMoney = Wallet.Coins + Wallet.Chips;
        if (Wallet.Coins < 2000) Wallet.Earn(2000 - Wallet.Coins);
        int topUp = Wallet.Coins + Wallet.Chips - startMoney;

        // Walk in from the street, through the door.
        var outside = room.TransformPoint(new Vector3(0f, 0.05f, 13f));
        float into = room.eulerAngles.y + 180f;
        m.PlaceAt(outside, into);
        await Wait(0.5f);
        r.Override = new RiderInput { Throttle = 1f };
        float end = Time.time + 8f;
        while (Time.time < end && room.InverseTransformPoint(m.transform.position).z > 3f) await Task.Delay(10);
        r.Override = new RiderInput();
        await Wait(0.8f);
        var cam = Camera.main.transform.position;
        log.AppendLine($"door: walked in={floor.room.Contains(m.transform.position)} at={room.InverseTransformPoint(m.transform.position):F1} cameraInside={floor.room.Contains(cam)}");
        await Press(new RiderInput { ToggleSkiPressed = true });
        log.AppendLine($"indoors pressing E: kind={m.Kind}");

        // A wall cannot be walked through.
        m.PlaceAt(room.TransformPoint(new Vector3(6f, 0.05f, 12f)), into);
        await Wait(0.3f);
        r.Override = new RiderInput { Throttle = 1f };
        await Wait(3f);
        r.Override = new RiderInput();
        log.AppendLine($"front wall: stopped outside={!floor.room.Contains(m.transform.position)} z={room.InverseTransformPoint(m.transform.position).z:F2}");

        // Skis stop at the door.
        m.PlaceAt(outside, into);
        await Wait(0.3f);
        await Press(new RiderInput { ToggleSkiPressed = true });
        r.Override = new RiderInput { Throttle = 1f };
        await Wait(3f);
        r.Override = new RiderInput();
        log.AppendLine($"on skis: kind={m.Kind} gotIn={floor.room.Contains(m.transform.position)} z={room.InverseTransformPoint(m.transform.position).z:F2}");
        await Press(new RiderInput { ToggleSkiPressed = true });

        var places = Object.FindObjectsByType<Interactable>(FindObjectsInactive.Exclude);
        Interactable counter = null;
        var seats = new System.Collections.Generic.List<Interactable>();
        foreach (var p in places)
        {
            if (p.kind == PlaceKind.Cashier) counter = p;
            if (p.kind == PlaceKind.CasinoSeat) seats.Add(p);
        }
        m.PlaceAt(counter.transform.position + Vector3.up * 0.05f, into);
        await Wait(0.4f);
        log.AppendLine($"cashier in reach={system.FindNearby() == counter}");
        system.Use(counter);
        int coins = Wallet.Coins;
        Wallet.CashIn(1500);
        system.Counter.Exchange(1500, true);
        await Wait(2.2f);
        log.AppendLine($"cash in: chips={Wallet.Chips} wallet down by {coins - Wallet.Coins}");
        system.Show(InteractionSystem.Screen_.None);

        foreach (var seat in seats)
        {
            var at = seat.transform.position;
            m.PlaceAt(at + seat.transform.forward * -0.7f + Vector3.up * 0.05f, seat.transform.eulerAngles.y);
            await Wait(0.3f);
            bool reach = system.FindNearby() == seat;
            system.Use(seat);
            await Wait(1.2f);
            var station = CasinoStation.Active;
            float camOff = station ? Vector3.Distance(Camera.main.transform.position, station.eye.position) : -1f;
            menu.Stake = 10;
            int chips = Wallet.Chips, played = 0;
            for (int round = 0; round < 3; round++)
            {
                end = Time.time + 12f;
                while (!menu.Ready && Time.time < end) await Task.Delay(10);
                bool started = station.game == CasinoGame.Slot ? menu.SpinSlot()
                    : station.game == CasinoGame.Roulette ? menu.SpinRoulette(new RouletteBet((RouletteKind)(round + 1)))
                    : station.game == CasinoGame.Blackjack ? menu.DealBlackjack() : menu.DealPoker();
                if (!started) break;
                played++;
                int guard = 0;
                while (station.game == CasinoGame.Blackjack && !menu.Blackjack.Over && guard++ < 12)
                {
                    await Wait(0.8f);
                    menu.BlackjackMove(CasinoGames.HandValue(menu.Blackjack.Player) < 15);
                }
                while (station.game == CasinoGame.Poker && !menu.Poker.Over && guard++ < 12)
                {
                    await Wait(0.9f);
                    menu.PokerMove(menu.Poker.ToCall > 0 ? CasinoMenu.PokerAction.Call : CasinoMenu.PokerAction.Check);
                }
                end = Time.time + 12f;
                while (!menu.Ready && Time.time < end) await Task.Delay(10);
                await Wait(0.3f);
            }
            log.AppendLine($"{seat.title}: reach={reach} sitting={m.Sitting} camToTableView={camOff:F2}m rounds={played} chips {chips}->{Wallet.Chips} ready={menu.Ready} \"{menu.Outcome}\"");
            if (seat.title.StartsWith("Poker"))
            {
                int before = Wallet.Coins + Wallet.Chips;
                bool ordered = menu.OrderDrink(0);
                float far = 0f;
                end = Time.time + 40f;
                while (m.Emote == Emote.None && Time.time < end) await Task.Delay(10);
                var emote = m.Emote;
                float took = 40f - (end - Time.time);
                end = Time.time + 30f;
                while (floor.Waiter != CasinoFloor.Errand.Waiting && Time.time < end) await Task.Delay(10);
                log.AppendLine($"waiter: ordered={ordered} paid={before - Wallet.Coins - Wallet.Chips} drinkInHand={emote} after {took:F1}s, back at the bar={floor.Waiter == CasinoFloor.Errand.Waiting}");
            }
            await Press(new RiderInput { JumpPressed = true });
            await Wait(0.4f);
            if (m.Sitting || CasinoStation.Active) log.AppendLine($"   STILL SEATED sitting={m.Sitting} active={CasinoStation.Active}");
        }

        int held = Wallet.Chips, wallet = Wallet.Coins;
        m.PlaceAt(room.TransformPoint(new Vector3(0f, 0.05f, 6f)), room.eulerAngles.y);
        await Wait(0.5f);
        r.Override = new RiderInput { Throttle = 1f };
        end = Time.time + 8f;
        while (Time.time < end && room.InverseTransformPoint(m.transform.position).z < 11f) await Task.Delay(10);
        r.Override = new RiderInput();
        await Wait(0.5f);
        log.AppendLine($"leaving: walked out={!floor.room.Contains(m.transform.position)} at={room.InverseTransformPoint(m.transform.position):F1} kind={m.Kind} sitting={m.Sitting} heading={Mathf.DeltaAngle(room.eulerAngles.y, m.Heading):F0} chips {held}->{Wallet.Chips}, wallet +{Wallet.Coins - wallet}");
        if (topUp > 0) Wallet.Spend(Mathf.Min(topUp, Wallet.Coins));     // test money is handed back
        r.Override = null;
        return log.ToString();
    }

    /// <summary>Falls of different kinds and speeds: none should look or last like another.</summary>
    public static async Task<string> Falls()
    {
        var log = new StringBuilder();
        var causes = new[] { FallCause.LostBalance, FallCause.CaughtEdge, FallCause.FlipLanding, FallCause.HardLanding, FallCause.HitObstacle, FallCause.CaughtEdge };
        var pace = new[] { 1.5f, 7f, 6f, 4f, 5f, 9f };
        for (int i = 0; i < causes.Length; i++)
        {
            await Begin();
            m.TravelTo(1);
            await Wait(0.6f);
            await Press(new RiderInput { ToggleSkiPressed = true });
            m.Heading = MountainShape.PisteHeading(0, 250f);
            r.Override = new RiderInput { Throttle = 1f };
            await Wait(pace[i]);
            float speed = m.SpeedKmh;
            var from = m.transform.position;
            var animator = m.GetComponent<RiderAnimator>();
            m.Crash(causes[i]);
            r.Override = new RiderInput();
            float began = Time.time, lowest = 99f;
            while (m.Crashed && Time.time - began < 40f)
            {
                await Task.Delay(10);
                var head = animator.head.position;
                lowest = Mathf.Min(lowest, head.y - MountainShape.Height(head.x, head.z));
            }
            await Wait(0.6f);
            var at = m.transform.position;
            log.AppendLine($"{causes[i],-12} at {speed:F0}km/h: lasted {Time.time - began - 0.6f:F1}s, slid {Vector3.Distance(from, at):F0}m, head lowest {lowest:F2}m, stuck={m.Crashed} ends={m.Kind} grounded={m.Grounded} aboveSnow={at.y - MountainShape.Height(at.x, at.z):F2}");
        }
        r.Override = null;
        return log.ToString();
    }

    public static async Task<string> Sky()
    {
        var log = new StringBuilder();
        await Begin();
        var env = Object.FindAnyObjectByType<EnvironmentController>();
        foreach (var (time, weather) in new[] { (TimeOfDay.Day, Weather.Clear), (TimeOfDay.Night, Weather.Snowing), (TimeOfDay.Day, Weather.Blizzard) })
        {
            env.time = time;
            env.weather = weather;
            await Wait(4f);
            int first = Time.frameCount;
            float t0 = Time.realtimeSinceStartup;
            while (Time.realtimeSinceStartup < t0 + 1.5f) await Task.Delay(50);
            log.AppendLine($"{time}/{weather}: fogEnd={RenderSettings.fogEndDistance:F0} lamp={env.headlamp.enabled} frame={(Time.realtimeSinceStartup - t0) / Mathf.Max(1, Time.frameCount - first) * 1000f:F1}ms");
        }
        env.time = TimeOfDay.Day;
        env.weather = Weather.Clear;
        r.Override = null;
        return log.ToString();
    }
}
