// Every case a friend can be seen in, without a network: the rider's state goes through the same
// bytes that are sent online into a second figure beside them, and the two are compared.
//   unity command script run --file Tools/PlayTests/Online/OnlineCases.cs --entry OnlineCases.Run --args '["", "/tmp/shots"]' --timeout 600
using System;
using System.Collections.Generic;
using System.Text;
using System.Threading.Tasks;
using Mountain;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;
using Object = UnityEngine.Object;

public static class OnlineCases
{
    static RiderMotor m;
    static KeyboardInputReader r;
    static RiderAnimator own;
    static RemoteRider remote;
    static StringBuilder log;
    static string only, shots, current;
    static int bytes, lastFrame;
    static Vector3 offset;
    const string Map = "test";

    public static async Task<string> Run(string filter, string shotFolder)
    {
        only = filter ?? "";
        shots = shotFolder;
        log = new StringBuilder();
        UnityEditor.EditorApplication.isPaused = false;
        GameMenu.CloseIfOpen();
        m = Object.FindAnyObjectByType<RiderMotor>();
        r = m.GetComponent<KeyboardInputReader>();
        own = m.GetComponent<RiderAnimator>();
        var look = m.GetComponent<RiderLook>();
        int worn = look.Current;
        remote?.Destroy();
        remote = new RemoteRider(1);
        offset = Vector3.zero;

        await Case("walk", async () => { await Village(); await Hold(1.2f, new RiderInput { Throttle = 0.6f }); });
        await Case("run", async () => { await Village(); await Hold(1.2f, new RiderInput { Throttle = 1f, Sprint = true }); });
        await Case("carry-hand", async () => { await Skis(); await Press(new RiderInput { ToggleSkiPressed = true }); await Hold(1.2f, default); if (m.CarryOnBack) await Press(new RiderInput { ToggleCarryPressed = true }); await Hold(1f, new RiderInput { Throttle = 0.5f }); });
        await Case("carry-back", async () => { await Skis(); await Press(new RiderInput { ToggleSkiPressed = true }); await Hold(1.2f, default); if (!m.CarryOnBack) await Press(new RiderInput { ToggleCarryPressed = true }); await Hold(1f, new RiderInput { Throttle = 0.5f }); });
        await Case("ski", async () => { await Slope(); await Hold(3f, new RiderInput { Throttle = 1f }); });
        await Case("ski-turn", async () => { await Slope(); await Hold(2f, new RiderInput { Throttle = 1f }); await Hold(0.7f, new RiderInput { Steer = 0.8f }); });
        await Case("ski-brake", async () => { await Slope(); await Hold(3f, new RiderInput { Throttle = 1f }); await Hold(0.5f, new RiderInput { Throttle = -1f }); });
        await Case("ski-flip", async () => { await Slope(); await Hold(3f, new RiderInput { Throttle = 1f }); m.Jump(7f); await Hold(0.45f, new RiderInput { Sprint = true, Throttle = 1f }); });
        await Case("ski-fall", async () => { await Slope(); await Hold(3f, new RiderInput { Throttle = 1f }); m.Crash(); await Hold(1.3f, default); });
        await Case("board", async () => { await Slope(); await Press(new RiderInput { ToggleSnowboardPressed = true }); m.Heading = MountainShape.PisteHeading(0, 250f); await Hold(2.5f, new RiderInput { Throttle = 1f }); });
        await Case("board-fall", async () => { await Slope(); await Press(new RiderInput { ToggleSnowboardPressed = true }); await Hold(2.5f, new RiderInput { Throttle = 1f }); m.Crash(); await Hold(1.3f, default); });
        await Ride("atv", MoveKind.Atv, new RiderInput { ToggleAtvPressed = true });
        await Ride("car", MoveKind.Car, new RiderInput { ToggleCarPressed = true });
        await Ride("snowmobile", MoveKind.Snowmobile, new RiderInput { ToggleSnowmobilePressed = true });
        await Ride("sled", MoveKind.Sled, new RiderInput { ToggleSledPressed = true });
        await Ride("horse", MoveKind.Horse, new RiderInput { ToggleHorsePressed = true });
        await Case("horse-fall", async () => { await Mount(MoveKind.Horse, new RiderInput { ToggleHorsePressed = true }); await Hold(2f, new RiderInput { Throttle = 1f }); m.Crash(); await Hold(1.3f, default); });
        await Case("sled-fall", async () => { await Mount(MoveKind.Sled, new RiderInput { ToggleSledPressed = true }); await Hold(2f, new RiderInput { Throttle = 1f }); m.Crash(); await Hold(1.3f, default); });
        await Case("wing", async () =>
        {
            await Slope(1);
            await Press(new RiderInput { ToggleWingPressed = true });
            m.Heading = MountainShape.PisteHeading(0, 250f);
            await Hold(7f, new RiderInput { Throttle = 1f });
            await Press(new RiderInput { JumpPressed = true });
            await Hold(2.5f, new RiderInput { Steer = 0.5f });
        });
        await Case("bench-sit", async () => { await Village(); m.SitDown(m.transform.position, m.Heading); await Hold(1.2f, default); });
        foreach (Emote emote in Enum.GetValues(typeof(Emote)))
        {
            if (emote == Emote.None) continue;
            await Case("emote-" + emote, async () => { await Village(); bool ok = m.StartEmote(emote); if (!ok) log.AppendLine("  could not start"); await Hold(1.1f, default); });
        }
        await Case("casino-seat", async () =>
        {
            await Village();
            Interactable seat = null;
            var floor = Object.FindAnyObjectByType<CasinoFloor>();
            float best = float.MaxValue;
            foreach (var place in Object.FindObjectsByType<Interactable>(FindObjectsInactive.Include))
            {
                if (!floor || !IndoorArea.At(place.transform.position)) continue;
                float d = (place.transform.position - floor.room.transform.position).sqrMagnitude;
                if (d < best) { best = d; seat = place; }
            }
            if (!seat) { log.AppendLine("  no indoor place found"); return; }
            log.AppendLine($"  at {seat.kind}");
            m.PlaceAt(seat.transform.position, seat.transform.eulerAngles.y);
            await Hold(0.5f, default);
            m.SitDown(seat.transform.position, seat.transform.eulerAngles.y, RiderMotor.StandUpOffsetFor(seat.kind));
            await Hold(1.5f, default);
        });
        var lifts = Object.FindAnyObjectByType<LiftSystem>();
        var tried = new HashSet<LiftKind>();
        foreach (var line in lifts.lines)
        {
            if (!tried.Add(line.Kind)) continue;
            await Case("lift-" + line.Kind, async () =>
            {
                await Village();        // on foot: standing on skis at a gate slides away from it
                m.PlaceAt(LiftSystem.Gate(line, false) + Vector3.up * 0.1f, 0f);
                await Hold(0.6f, default);
                bool at = lifts.FindStation(out var station, out _);
                lifts.Board(line, false);
                await Hold(0.1f, default);
                log.AppendLine($"  at gate={at && station == line} waiting={(bool)lifts.Waiting} kind={m.Kind} sitting={m.Sitting} carried={m.Carried}");
                Time.timeScale = 3f;
                float asked = Time.time;
                while (!(lifts.Riding && !m.Boarding) && Time.time - asked < 60f) await Step();
                Time.timeScale = 1f;
                if (!lifts.Riding) log.AppendLine("  never got aboard");
                await Hold(4f, default);
            });
            await Press(new RiderInput { ResetPressed = true });
        }
        await Case("heli", async () =>
        {
            await Slope();
            var heli = HeliSki.Current;
            if (!heli) { log.AppendLine("  no helicopter on this map"); return; }
            var (pad, _) = HeliSki.Ends();
            m.PlaceAt(pad + new Vector3(2.4f, 0.1f, 0f), 0f);
            await Hold(0.6f, default);
            heli.Board();
            await Hold(8f, default);
            log.AppendLine($"  flying={heli.Flying} theirCraft={(bool)remote.Craft} craftGap={(remote.Craft ? Vector3.Distance(remote.Craft.position - offset, heli.craft.position) : -1f):F2}m");
        });
        await Case("other-outfit", async () => { await Village(); look.Choose(worn + 1); await Hold(0.8f, default); var theirs = remote.Figure.look; log.AppendLine($"  outfit own={look.Current} theirs={theirs.Current}"); });

        await Case("first-person", async () =>
        {
            await Village();
            var view = Object.FindAnyObjectByType<FollowCamera>();
            view.FirstPerson = true;
            await Hold(1f, new RiderInput { Throttle = 0.4f });
            var theirs = remote.Figure.animator;
            var bad = new List<string>();
            foreach (var renderer in theirs.GetComponentsInChildren<Renderer>(true))
                if (renderer.gameObject.activeInHierarchy && !renderer.enabled) bad.Add("off:" + renderer.name);
            foreach (var bone in theirs.GetComponentsInChildren<Transform>(true))
                if (bone.gameObject.activeInHierarchy && (bone.name == "Head" || bone.name == "neck_01") && bone.lossyScale.x < 0.5f) bad.Add("small:" + bone.name);
            log.AppendLine($"  fpv={FollowCamera.InFirstPerson} theirHead={theirs.head.gameObject.activeInHierarchy} hidden=[{string.Join(", ", bad)}]");
            if (!string.IsNullOrEmpty(shots))
            {
                offset = m.visual.forward * 2.4f;
                await Hold(0.3f, default);
                ScreenCapture.CaptureScreenshot($"{shots}/first-person-eyes.png");
                await Hold(0.4f, default);
                offset = Vector3.zero;
            }
            view.FirstPerson = false;
        });
        foreach (var kind in new[] { LiftKind.Chair, LiftKind.Gondola, LiftKind.TBar })
            await Case("seats-" + kind, async () =>
            {
                var line = System.Linq.Enumerable.First(lifts.lines, l => l.Kind == kind);
                var gaps = new List<float>();
                foreach (int slot in new[] { 0, 1 })
                {
                    await Press(new RiderInput { ResetPressed = true });
                    Party.TestSlot = -1;
                    await Village();
                    m.PlaceAt(LiftSystem.Gate(line, false) + Vector3.up * 0.1f, 0f);
                    await Hold(0.6f, default);
                    Party.TestSlot = slot;
                    Party.TestCount = 2;
                    lifts.Board(line, false);
                    Time.timeScale = 3f;
                    float asked = Time.time;
                    while (!(lifts.Riding && !m.Boarding) && Time.time - asked < 70f) await Step();
                    Time.timeScale = 1f;
                    await Hold(3f, default);
                    Transform nearest = null;
                    foreach (var c in line.carriers)
                        if (!nearest || Flat(c.position - m.transform.position) < Flat(nearest.position - m.transform.position)) nearest = c;
                    float side = Vector3.Dot(m.transform.position - nearest.position, nearest.right);
                    gaps.Add(side);
                    log.AppendLine($"  slot {slot}: riding={(bool)lifts.Riding} sideways from carrier {side:F2} m, dragSide={m.DragSide}");
                    if (!string.IsNullOrEmpty(shots) && slot == 0)
                    {
                        // The second figure takes the other seat.
                        offset = -2f * m.LiftSeat;
                        await Shot(current + "-two", true);
                    }
                }
                log.AppendLine($"  {(Mathf.Abs(gaps[0] - gaps[1]) > 0.45f ? "ok" : "CHECK")} apart {Mathf.Abs(gaps[0] - gaps[1]):F2} m");
                Party.TestSlot = -1;
                Party.TestCount = 1;
                await Press(new RiderInput { ResetPressed = true });
            });

        look.Choose(worn);
        await Slope();
        r.Override = null;
        remote.Destroy();
        remote = null;
        log.AppendLine($"largest message: {bytes} bytes");
        return log.ToString();
    }

    static async Task Case(string name, Func<Task> body)
    {
        if (only.Length > 0 && !System.Linq.Enumerable.Any(only.Split(','), name.StartsWith)) return;
        current = name;
        offset = Vector3.zero;
        try
        {
            log.AppendLine(name + ":");
            await body();
            if (!name.StartsWith("seats") && name != "first-person")
            {
                Compare();
                if (!string.IsNullOrEmpty(shots)) await Shot(name);
            }
        }
        catch (Exception e) { log.AppendLine("  FAILED " + e.GetType().Name + " " + e.Message + " " + e.StackTrace); }
        Time.timeScale = 1f;
    }

    static async Task Ride(string name, MoveKind kind, RiderInput toggle) =>
        await Case(name, async () => { await Mount(kind, toggle); await Hold(1.8f, new RiderInput { Throttle = 1f }); await Hold(0.4f, new RiderInput { Throttle = 0.6f, Steer = 0.6f }); });

    static async Task Mount(MoveKind kind, RiderInput toggle)
    {
        await Village();
        await Press(toggle);
        if (m.Kind != kind) { await Slope(); await Press(new RiderInput { ToggleSkiPressed = true }); await Hold(0.5f, default); await Press(toggle); }
        if (m.Kind != kind) log.AppendLine($"  could not mount (still {m.Kind})");
    }

    static float Flat(Vector3 v) => new Vector2(v.x, v.z).magnitude;

    static async Task Fresh()
    {
        Time.timeScale = 1f;
        r.Override = new RiderInput();
        if (m.Sitting) m.StandUp();
        if (m.Crashed) await Press(new RiderInput { ResetPressed = true });
        m.StopEmote();
    }

    static async Task Village()
    {
        await Fresh();
        m.TravelTo(Stations.VillageIndex);
        await Hold(0.8f, default);
        if (m.Kind != MoveKind.Walk)
        {
            var key = m.Kind switch
            {
                MoveKind.Ski => new RiderInput { ToggleSkiPressed = true },
                MoveKind.Snowboard => new RiderInput { ToggleSnowboardPressed = true },
                MoveKind.Atv => new RiderInput { ToggleAtvPressed = true },
                MoveKind.Car => new RiderInput { ToggleCarPressed = true },
                MoveKind.Snowmobile => new RiderInput { ToggleSnowmobilePressed = true },
                MoveKind.Sled => new RiderInput { ToggleSledPressed = true },
                _ => new RiderInput { ToggleHorsePressed = true }
            };
            await Press(key);
            await Hold(0.8f, default);
        }
    }

    static async Task Slope(int station = 0)
    {
        await Fresh();
        m.TravelTo(station);
        await Hold(0.7f, default);
        if (m.Kind != MoveKind.Ski) { await Press(new RiderInput { ToggleSkiPressed = true }); await Hold(0.5f, default); }
    }

    static async Task Skis() { await Slope(); }

    static async Task Press(RiderInput input)
    {
        r.Override = input;
        await Wait(0.2f);
        r.Override = new RiderInput();
        await Wait(0.2f);
    }

    static async Task Hold(float seconds, RiderInput input)
    {
        r.Override = input;
        await Wait(seconds);
    }

    static async Task Wait(float seconds)
    {
        float end = Time.realtimeSinceStartup + seconds;
        while (Time.realtimeSinceStartup < end) await Step();
    }

    /// <summary>Once a frame: send the rider's state through the wire format into the second figure.</summary>
    static async Task Step()
    {
        await Task.Delay(2);
        if (Time.frameCount == lastFrame || remote == null) return;
        lastFrame = Time.frameCount;
        var s = RiderState.From(m, Map);
        s.Position += offset;
        s.HeliAt += offset;
        if (s.Crashed)
        {
            var p = s.Fall.World;
            p.Hip += offset; p.Chest += offset; p.Head += offset; p.HipL += offset; p.HipR += offset; p.KneeL += offset; p.KneeR += offset;
            p.FootL += offset; p.FootR += offset; p.ShoulderL += offset; p.ShoulderR += offset; p.ElbowL += offset; p.ElbowR += offset;
            p.HandL += offset; p.HandR += offset; p.PoleTipL += offset; p.PoleTipR += offset;
            s.Fall.World = p;
            for (int i = 0; i < s.Fall.At.Length; i++) s.Fall.At[i] += offset;
        }
        using var writer = new FastBufferWriter(RiderState.MaxBytes, Allocator.Temp);
        s.Write(writer);
        bytes = Mathf.Max(bytes, writer.Length);
        using var reader = new FastBufferReader(writer, Allocator.Temp);
        remote.Take(RiderState.Read(reader));
        remote.Tick(Mathf.Min(Time.unscaledDeltaTime, 0.1f), Map);
    }

    static void Compare()
    {
        var figure = remote.Figure;
        if (!figure) { log.AppendLine("  FAIL no figure drawn"); return; }
        var their = figure.animator;
        var from = m.visual;
        var to = figure.transform;
        var wrong = new List<string>();
        float worst = 0f;
        string where = "";
        void Part(string name, Component a, Component b)
        {
            if (!a || !b) { if ((bool)a != (bool)b) wrong.Add(name + " missing"); return; }
            bool on = a.gameObject.activeInHierarchy, theirs = b.gameObject.activeInHierarchy;
            if (on != theirs) { wrong.Add($"{name} own={on} theirs={theirs}"); return; }
            if (!on) return;
            var ra = a.GetComponentInChildren<Renderer>();
            var rb = b.GetComponentInChildren<Renderer>();
            bool shaped = a is SkiShape;
            var pa = shaped && ra ? ra.bounds.center : a.transform.position;
            var pb = shaped && rb ? rb.bounds.center : b.transform.position;
            float gap = Vector3.Distance(from.InverseTransformPoint(pa), to.InverseTransformPoint(pb));
            if (gap > worst) { worst = gap; where = name; }
        }
        Transform T(GameObject g) => g ? g.transform : null;
        Part("atv", T(own.atv), T(their.atv));
        Part("car", T(own.car), T(their.car));
        Part("snowmobile", T(own.snowmobile), T(their.snowmobile));
        Part("sledge", T(own.sledge), T(their.sledge));
        Part("horse", T(own.horse), T(their.horse));
        if (own.horse && own.horse.activeInHierarchy && their.horse)
            Part("saddle", own.horse.GetComponent<HorseVisual>().saddle, their.horse.GetComponent<HorseVisual>().saddle);
        Part("skiL", own.skiL, their.skiL);
        Part("skiR", own.skiR, their.skiR);
        Part("board", own.board, their.board);
        Part("poleL", own.poleL, their.poleL);
        Part("poleR", own.poleR, their.poleR);
        if (!FollowCamera.InFirstPerson) Part("head", own.head, their.head);
        Part("gloveL", own.gloveL, their.gloveL);
        Part("gloveR", own.gloveR, their.gloveR);
        Part("bootL", own.bootL, their.bootL);
        Part("bootR", own.bootR, their.bootR);
        for (int i = 0; i < own.props.Length; i++) Part("prop" + i, own.props[i], their.props[i]);
        var canopy = m.transform.Find("Canopy");
        var other = figure.transform.Find("Canopy");
        if (canopy && canopy.gameObject.activeInHierarchy) Part("canopy", canopy, other);
        else if (other && other.gameObject.activeInHierarchy) wrong.Add("canopy only theirs");
        float apart = Vector3.Distance(figure.transform.position - offset, from.position);
        bool ok = wrong.Count == 0 && worst < 0.3f && apart < 1f;
        log.AppendLine($"  {(ok ? "ok" : "CHECK")} kind={m.Kind} crashed={m.Crashed} carried={m.Carried} seated={m.Seated} speed={m.SpeedKmh:F0} figureGap={apart:F2}m worstPart={worst:F2}m({where}) {string.Join("; ", wrong)}");
    }

    /// <summary>The player and the second figure side by side, from in front.</summary>
    static async Task Shot(string name, bool keep = false)
    {
        var cam = Object.FindAnyObjectByType<FollowCamera>();
        var view = Camera.main.transform;
        bool indoors = IndoorArea.At(m.transform.position);
        if (!keep) offset = m.visual.right * (m.Kind is MoveKind.Car ? 3.2f : m.WingOpen ? 12f : m.Carried ? 3f : 2.2f);
        if (!keep) offset.y = 0f;
        cam.enabled = false;
        float far = m.WingOpen ? 17f : indoors ? 2.6f : 5.5f;
        Time.timeScale = 0.02f;
        float end = Time.realtimeSinceStartup + 1.2f;
        bool taken = false;
        while (Time.realtimeSinceStartup < end)
        {
            await Step();
            var middle = m.visual.position + offset * 0.5f + Vector3.up * (m.WingOpen ? 3.5f : 0.9f);
            view.position = middle + m.visual.forward * far + Vector3.up * (far * 0.22f);
            view.rotation = Quaternion.LookRotation(middle - view.position);
            if (!taken && Time.realtimeSinceStartup > end - 0.6f)
            {
                taken = true;
                ScreenCapture.CaptureScreenshot($"{shots}/{name}.png");
            }
        }
        Time.timeScale = 1f;
        cam.enabled = true;
        offset = Vector3.zero;
    }
}
