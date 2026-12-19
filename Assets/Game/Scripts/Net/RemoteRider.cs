using System.Collections.Generic;
using UnityEngine;

namespace Mountain
{
    /// <summary>
    /// Another player drawn here: a figure with every mount, posed as they are, with their name
    /// floating above. Their states arrive about twenty times a second, unevenly; they are kept
    /// in a short buffer and drawn a moment in the past, between the two states either side of
    /// that moment, so the motion is smooth whatever the timing of the packets.
    /// </summary>
    public class RemoteRider
    {
        // Drawn this far behind the newest state (in the sender's own time), so that nearly
        // always there is a state on either side of the moment drawn.
        public const float Delay = 0.08f;
        // When the states stop coming, carried on along their velocity this long, then held still.
        public const float Ahead = 0.25f;
        // After guessing ahead, the figure glides back onto the real path over about this long.
        const float EaseBack = 0.3f;
        // A gap bigger than this (plus half a second's travel at their speed) is a teleport, not
        // lag: they are put there at once rather than seen sliding across the mountain.
        const float SnapDistance = 6f;
        const float SkiLiftThreshold = 0.02f;
        const int Kept = 16;

        public readonly ulong Id;
        public float HeardAt { get; private set; }

        readonly List<RiderState> snapshots = new(Kept);
        RiderState newest;              // the latest state heard
        RiderState last;                // the state being drawn: in between two heard ones
        readonly SnapshotClock clock = new();
        bool extrapolating;
        float gearWait;
        float easing;
        bool known, fallShown, worn, skates;
        Puppet puppet;
        NameTag tag;
        Transform holder, craft, mainRotor, tailRotor;
        Renderer rotorBlur;
        FallFrame fall;
        float rotor;
        RemoteSounds sounds;
        Voice3D rotorNoise;
        readonly AtvVisual[] wheeled = new AtvVisual[3];
        HorseVisual horse;
        WingVisual wing;
        WingsuitVisual suit;
        SkiTrack trackL, trackR;
        FootprintTrail prints;
        Vector3 lastPrint;
        bool printLeft;
        MoveKind trackKind;
        byte outfit, palette, skis, board;
        uint styleBits;
        byte bodyShape, styleExtras;

        public RemoteRider(ulong id) { Id = id; }

        /// <summary>Counts as just heard from (after a long freeze on our side).</summary>
        public void Touch(float now) => HeardAt = now;

        /// <summary>Their figure here, if drawn (for tests).</summary>
        public Puppet Figure => holder && holder.gameObject.activeSelf ? puppet : null;
        public Transform Craft => craft && craft.gameObject.activeInHierarchy ? craft : null;
        /// <summary>The state being drawn now.</summary>
        public RiderState Last => last;
        /// <summary>The latest state received from this friend (without interpolation delay).</summary>
        public RiderState Newest => newest;
        /// <summary>How many states are waiting in the buffer (for tests).</summary>
        public int Buffered => snapshots.Count;

        string lastMap;

        public void Take(in RiderState state) => Take(state, Time.unscaledTime);

        /// <param name="now">Our own clock when it arrived (tests pass their own).</param>
        public void Take(in RiderState state, float now)
        {
            bool newMap = lastMap == null || newest.Map != state.Map;
            // Their game started again: its clock went back to zero.
            bool restarted = known && state.SentAt < newest.SentAt - 5f;
            if (newMap || restarted)
            {
                if (newMap) lastMap = state.Map.ToString();
                snapshots.Clear();
                clock.Reset();
                easing = 0f;
                extrapolating = false;
                BreakTracks();
            }
            // A repeated or overtaken packet adds nothing.
            else if (snapshots.Count > 0 && state.SentAt <= snapshots[snapshots.Count - 1].SentAt) return;

            clock.Hear(state.SentAt, now);
            snapshots.Add(state);
            if (snapshots.Count > Kept) snapshots.RemoveAt(0);
            newest = state;
            if (!known) last = state;
            HeardAt = now;
            known = true;
        }

        static float SnapOf(in RiderState state) => SnapDistance + state.Velocity.magnitude * 0.5f;

        /// <summary>
        /// What to draw at a moment of our clock: between the two states either side of it,
        /// or, past the newest, carried on along its velocity for a moment and then held.
        /// </summary>
        public RiderState Sample(float now, out bool guessed)
        {
            guessed = false;
            if (snapshots.Count == 0) return newest;
            float at = clock.DrawAt(now, Delay);
            // Only one state at or before the moment drawn is needed.
            while (snapshots.Count > 2 && snapshots[1].SentAt <= at) snapshots.RemoveAt(0);
            int n = snapshots.Count;
            if (at <= snapshots[0].SentAt) return snapshots[0];
            for (int i = 0; i + 1 < n; i++)
            {
                var a = snapshots[i];
                var b = snapshots[i + 1];
                if (at > b.SentAt) continue;
                float span = b.SentAt - a.SentAt;
                float f = span > 1e-4f ? (at - a.SentAt) / span : 1f;
                // Too far apart to have travelled between: a teleport, not to be slid across.
                float snap = SnapOf(b);
                if ((b.Position - a.Position).sqrMagnitude > snap * snap) return f < 1f ? a : b;
                return RiderState.Blend(a, b, f);
            }
            var end = snapshots[n - 1];
            guessed = true;
            float over = Mathf.Min(at - end.SentAt, Ahead);
            end.Position += end.Velocity * over;
            if (end.Heli && end.HeliStage == 3) end.HeliAt += end.Velocity * over;
            return end;
        }

        public void Tick(float dt, string map)
        {
            if (!known) return;
            bool here = lastMap == map;
            if (!here)
            {
                if (holder) holder.gameObject.SetActive(false);
                else DestroyTracks();
                BreakTracks();
                return;
            }
            var shown = Sample(Time.unscaledTime, out bool guessed);
            // New states after a guess: glide back onto the real path rather than jump to it.
            if (extrapolating && !guessed) easing = EaseBack;
            extrapolating = guessed;
            if (shown.Pose.Sit > 0.5f && PokerChairs.Place(Id, shown.Position, out var chair, out var turned)) { shown.Position = chair; shown.Rotation = turned; }
            last = shown;
            if (!holder && !Build()) return;
            if (!holder.gameObject.activeSelf) { holder.gameObject.SetActive(true); easing = 0f; extrapolating = false; puppet.Snap(); worn = false; BreakTracks(); }

            if (!worn || outfit != last.Outfit || palette != last.Palette || skis != last.SkiDesign || board != last.BoardDesign
                || styleBits != last.StyleBits || bodyShape != last.BodyShape || styleExtras != last.StyleExtras)
            {
                worn = true;
                outfit = last.Outfit;
                palette = last.Palette;
                skis = last.SkiDesign;
                board = last.BoardDesign;
                styleBits = last.StyleBits;
                bodyShape = last.BodyShape;
                styleExtras = last.StyleExtras;
                puppet.look.Mirror(outfit, palette, skis, board, RiderStyle.Unpack(styleBits, bodyShape, styleExtras));
            }

            // Drawn exactly where the buffer says, except just after a guess ahead, when the
            // figure eases back onto the path (moving on with the rider as it does).
            var t = puppet.transform;
            float snap = SnapOf(last);
            bool jumped = (t.position - last.Position).sqrMagnitude > snap * snap;
            if (jumped) easing = 0f;
            if (easing > 0f)
            {
                easing -= dt;
                float ease = 1f - Mathf.Exp(-14f * dt);
                t.SetPositionAndRotation(Vector3.Lerp(t.position + last.Velocity * dt, last.Position, ease),
                                         Quaternion.Slerp(t.rotation, last.Rotation, ease));
            }
            else t.SetPositionAndRotation(last.Position, last.Rotation);
            if (jumped) puppet.Snap();
            // The body inside the figure follows quickly; it only needs smoothing where the mount changes.
            float k = jumped ? 1f : 1f - Mathf.Exp(-30f * dt);

            var animator = puppet.animator;
            animator.ShowMount(last.Kind);
            bool onSkates = last.Kind == MoveKind.Walk && last.Pose.Skiing && !last.Crashed;
            if (onSkates != skates) Skates.Show(animator, skates = onSkates);
            animator.puppetWingsuit = last.Wingsuit;
            sounds ??= new RemoteSounds(puppet.transform, horse);
            sounds.Tick(last);
            // Gear that was put aside (indoors, sitting) is not on their back the instant they
            // step out of the door: it shows after a short moment, as they take it up.
            if (last.Carry == MoveKind.Walk) gearWait = 0.6f;
            else if (gearWait > 0f) gearWait -= dt;
            puppet.Hold(gearWait > 0f ? MoveKind.Walk : last.Carry, last.CarryOnBack, last.Prop);
            Feed(t);

            if (last.Crashed)
            {
                EaseFall(jumped || !fallShown ? 1f : 1f - Mathf.Exp(-18f * dt));
                fallShown = true;
                animator.StrikeFallen(last.Kind, fall);
                BreakTracks();
            }
            else
            {
                if (fallShown) { fallShown = false; animator.StandUp(); puppet.Snap(); }
                var body = animator.body;
                body.localPosition = Vector3.Lerp(body.localPosition, last.BodyAt, k);
                body.localRotation = Quaternion.Slerp(body.localRotation, last.BodyTurn, k);
                var under = Snow(t.position, out var groundHit);
                puppet.Pose(last.Pose, last.Kind, dt, 14f, under);
                UpdateTracks(t, animator, under, groundHit, jumped);
            }

            Helicopter(dt);

            var head = last.Crashed ? fall.World.Head : t.position + Vector3.up * 1.7f;
            tag.At = head + Vector3.up * (last.WingOpen ? 6.5f : 0.35f);
            // Upright, the card follows the figure itself as it is drawn, so it cannot trail behind.
            tag.Follow = last.Crashed ? null : t;
            tag.Raise = 1.7f + (last.WingOpen ? 6.5f : 0.35f);
        }

        /// <summary>Tells the horse, vehicle wheels and wing how their rider is moving.</summary>
        void Feed(Transform t)
        {
            var feed = new RideFeed
            {
                Position = t.position, Velocity = last.Velocity, Forward = t.forward, Grounded = last.Grounded,
                Crashed = last.Crashed, WingOpen = last.WingOpen, Throttle = last.Throttle, Edge = last.Edge,
                YawRate = last.YawRate, Heading = last.Heading, FlightBank = last.FlightBank, FlightPitch = last.FlightPitch,
                Wind = Breeze.Wind.magnitude, WindVector = Breeze.Wind
            };
            foreach (var vehicle in wheeled) if (vehicle) vehicle.feed = feed;
            if (horse) horse.feed = feed;
            if (wing) wing.feed = feed;
            if (suit) { suit.remoteOpen = last.Wingsuit && !last.Grounded; suit.remoteRocket = last.Rocketing; }
        }

        void EaseFall(float k)
        {
            if (k >= 1f) fall.World = last.Fall.World;
            else
            {
                var a = fall.World;
                var b = last.Fall.World;
                Vector3 L(Vector3 x, Vector3 y) => Vector3.Lerp(x, y, k);
                b.Hip = L(a.Hip, b.Hip); b.Chest = L(a.Chest, b.Chest); b.Head = L(a.Head, b.Head);
                b.HipL = L(a.HipL, b.HipL); b.HipR = L(a.HipR, b.HipR); b.KneeL = L(a.KneeL, b.KneeL); b.KneeR = L(a.KneeR, b.KneeR);
                b.FootL = L(a.FootL, b.FootL); b.FootR = L(a.FootR, b.FootR);
                b.ShoulderL = L(a.ShoulderL, b.ShoulderL); b.ShoulderR = L(a.ShoulderR, b.ShoulderR);
                b.ElbowL = L(a.ElbowL, b.ElbowL); b.ElbowR = L(a.ElbowR, b.ElbowR); b.HandL = L(a.HandL, b.HandL); b.HandR = L(a.HandR, b.HandR);
                b.PoleTipL = L(a.PoleTipL, b.PoleTipL); b.PoleTipR = L(a.PoleTipR, b.PoleTipR);
                b.PelvisFacing = Quaternion.Slerp(a.PelvisFacing, b.PelvisFacing, k);
                b.ChestFacing = Quaternion.Slerp(a.ChestFacing, b.ChestFacing, k);
                fall.World = b;
            }
            int prevPresent = fall.Present;
            fall.Present = last.Fall.Present;
            if (last.Fall.At != null && last.Fall.Turn != null)
                for (int i = 0; i < RiderFall.GearCount; i++)
                {
                    if ((fall.Present & (1 << i)) == 0) continue;
                    bool snap = k >= 1f || (prevPresent & (1 << i)) == 0;
                    fall.At[i] = snap ? last.Fall.At[i] : Vector3.Lerp(fall.At[i], last.Fall.At[i], k);
                    fall.Turn[i] = snap ? last.Fall.Turn[i] : Quaternion.Slerp(fall.Turn[i], last.Fall.Turn[i], k);
                }
        }

        /// <summary>The snow, floor or deck under them, so their skis and boots lie on it.</summary>
        Collider Snow(Vector3 at, out RaycastHit hit)
        {
            hit = default;
            if (!last.Grounded || last.Carried) return null;
            return Physics.Raycast(at + Vector3.up, Vector3.down, out hit, 3f, ~0, QueryTriggerInteraction.Ignore) ? hit.collider : null;
        }

        static Vector3 OnPlane(Vector3 point, Vector3 origin, Vector3 normal) =>
            point - normal * Vector3.Dot(point - origin, normal);

        /// <summary>Leaves snow grooves for skis, board, boots, sled and vehicles; no particles.</summary>
        void UpdateTracks(Transform t, RiderAnimator animator, Collider under, RaycastHit groundHit, bool jumped)
        {
            if (trackL == null || trackR == null) return;
            if (jumped || last.Kind != trackKind)
            {
                trackKind = last.Kind;
                BreakTracks();
            }

            bool onDrag = last.Carried && (last.Pose.Drag > 0.1f || last.Pose.Rope > 0.1f || last.Pose.Platter);
            if (!last.Grounded || last.Crashed || last.Heli || last.Pose.Chair || last.Pose.Sit > 0.5f
                || last.Pose.RailAcross > 0.25f || (last.Carried && !onDrag) || IndoorArea.At(t.position))
            {
                BreakTracks();
                return;
            }

            if (onDrag)
            {
                if (!SnowSurface.Raycast(t.position + Vector3.up, Vector3.down, out groundHit, 3f))
                {
                    BreakTracks();
                    return;
                }
            }
            else if (!under || ((1 << under.gameObject.layer) & SnowSurface.Mask) == 0
                     || Mathf.Abs(t.position.y - groundHit.point.y) > 0.7f)
            {
                BreakTracks();
                return;
            }

            var up = groundHit.normal;
            var snowPoint = groundHit.point;
            trackL.KnownSink = trackR.KnownSink = last.SinkDepth;
            float speed = last.Velocity.magnitude;
            float slip = Mathf.Abs(Vector3.Dot(last.Velocity, t.right));
            float skid = Mathf.Max(Mathf.InverseLerp(0.6f, 5f, slip),
                                   last.Pose.Brake * Mathf.InverseLerp(0.5f, 6f, speed));

            switch (last.Kind)
            {
                case MoveKind.Ski:
                    if (last.Pose.Herringbone > 0.5f) BreakTracks();
                    else
                    {
                        float halfW = Mathf.Lerp(0.048f, 0.20f, skid);
                        if (animator.skiL && animator.skiL.Lift < SkiLiftThreshold)
                            trackL.Add(onDrag ? OnPlane(animator.skiL.Contact, snowPoint, up) : animator.skiL.Contact, up, halfW);
                        else trackL.Break();
                        if (animator.skiR && animator.skiR.Lift < SkiLiftThreshold)
                            trackR.Add(onDrag ? OnPlane(animator.skiR.Contact, snowPoint, up) : animator.skiR.Contact, up, halfW);
                        else trackR.Break();
                    }
                    break;
                case MoveKind.Snowboard:
                    if (animator.board)
                        trackL.Add(onDrag ? OnPlane(animator.board.Contact, snowPoint, up) : animator.board.Contact, up, Mathf.Lerp(0.08f, 0.36f, skid));
                    else trackL.Break();
                    trackR.Break();
                    break;
                case MoveKind.Walk:
                    var stepSide = Vector3.Cross(up, t.forward) * 0.12f;
                    // Boot prints, one foot after the other, as the walker's own feet leave them
                    // (a line drawn from foot to foot read as two straight grooves).
                    BreakTracks();
                    if (prints != null && (t.position - lastPrint).sqrMagnitude > 0.36f * 0.36f)
                    {
                        var foot = printLeft ? (animator.bootL ? animator.bootL.position : t.position - stepSide)
                                             : (animator.bootR ? animator.bootR.position : t.position + stepSide);
                        prints.Stamp(OnPlane(foot, snowPoint, up), t.forward, up);
                        lastPrint = t.position;
                        printLeft = !printLeft;
                    }
                    break;
                case MoveKind.Sled:
                    var runner = Vector3.Cross(up, t.forward) * 0.26f;
                    trackL.Add(OnPlane(t.position - runner, snowPoint, up), up, 0.04f);
                    trackR.Add(OnPlane(t.position + runner, snowPoint, up), up, 0.04f);
                    break;
                case MoveKind.Horse:
                    BreakTracks();
                    break;
                default:
                    var wheels = last.Kind == MoveKind.Car ? wheeled[1] : last.Kind == MoveKind.Snowmobile ? wheeled[2] : wheeled[0];
                    if (!wheels || !wheels.rearLeft || !wheels.rearRight) BreakTracks();
                    else if (last.Kind == MoveKind.Snowmobile)
                    {
                        var belt = OnPlane((wheels.RearContactLeft + wheels.RearContactRight) * 0.5f, snowPoint, up);
                        trackL.Add(belt, up, TrackGeometry.SnowmobileBeltHalfWidth);
                        trackR.Break();
                    }
                    else
                    {
                        float tyre = last.Kind == MoveKind.Car ? 0.17f : 0.13f;
                        trackL.Add(OnPlane(wheels.RearContactLeft, snowPoint, up), up, tyre);
                        trackR.Add(OnPlane(wheels.RearContactRight, snowPoint, up), up, tyre);
                    }
                    break;
            }
            trackL.Flush();
            trackR.Flush();
        }

        void BreakTracks()
        {
            trackL?.Break();
            trackR?.Break();
        }

        void DestroyTracks()
        {
            trackL?.Destroy();
            trackR?.Destroy();
            prints?.Destroy();
            trackL = trackR = null;
            prints = null;
        }

        /// <summary>Their helicopter: a copy of the one on the pad, flown where theirs is.</summary>
        void Helicopter(float dt)
        {
            if (!last.Heli) { if (craft) craft.gameObject.SetActive(false); return; }
            if (!craft)
            {
                var heli = HeliSki.Current;
                if (!heli || !heli.craft) return;
                var copy = Object.Instantiate(heli.craft.gameObject, holder);
                copy.name = "Their Helicopter";
                MakeHarmless(copy);
                // My helicopter's sounds come along in the copy, each on a part of its own: theirs gets its own.
                foreach (var part in copy.GetComponentsInChildren<AudioSource>(true))
                    if (part && part.gameObject != copy) Object.Destroy(part.gameObject);
                foreach (var part in copy.GetComponentsInChildren<Light>(true)) part.enabled = false;
                craft = copy.transform;
                rotorNoise = Voice3D.Make("Their Rotor", craft, new Vector3(0f, 2f, 0f), SoundBank.Get("rotor"), 110f, true, true);
                mainRotor = Same(heli.mainRotor, heli.craft, craft);
                tailRotor = Same(heli.tailRotor, heli.craft, craft);
                var blur = heli.rotorBlur ? Same(heli.rotorBlur.transform, heli.craft, craft) : null;
                rotorBlur = blur ? blur.GetComponent<Renderer>() : null;
                craft.SetPositionAndRotation(last.HeliAt, last.HeliTurn);
            }
            // In the same cabin as me (flying together), winding up on the pad, or finishing drop hover: one helicopter is enough.
            var mine = HeliSki.Current;
            bool sameFlight = mine && mine.Stage == 3 && mine.craft && mine.Seed != 0 && mine.Seed == last.HeliSeed
                              && last.HeliStage == 3 && (mine.craft.position - last.HeliAt).sqrMagnitude < 25f * 25f;
            bool onPad = mine && mine.craft && last.HeliStage is 1 or 2
                         && (mine.craft.position - last.HeliAt).sqrMagnitude < 4f;
            bool atDrop = mine && mine.craft && mine.Seed != 0 && mine.Seed == last.HeliSeed
                          && last.HeliStage == 4 && (mine.craft.position - last.HeliAt).sqrMagnitude < 9f;
            bool shared = sameFlight || onPad || atDrop;
            craft.gameObject.SetActive(!shared);
            if (sameFlight && puppet)
            {
                // Anchor to our shared cabin in flight so interpolation delay never leaves the friend trailing behind.
                var localPos = Quaternion.Inverse(last.HeliTurn) * (last.Position - last.HeliAt);
                var localRot = Quaternion.Inverse(last.HeliTurn) * last.Rotation;
                puppet.transform.SetPositionAndRotation(mine.craft.position + mine.craft.rotation * localPos, mine.craft.rotation * localRot);
            }
            // Already smooth: it comes from the same buffer as the rider.
            craft.SetPositionAndRotation(last.HeliAt, last.HeliTurn);
            rotor = Mathf.Repeat(rotor + dt * 2100f * last.HeliPower * last.HeliPower, 360f);
            if (rotorNoise)
            {
                rotorNoise.level = shared ? 0f : 0.3f + 0.6f * last.HeliPower;
                rotorNoise.Pitch = 0.5f + 0.5f * last.HeliPower;
            }
            if (mainRotor) mainRotor.localRotation = Quaternion.Euler(0f, rotor, 0f);
            if (tailRotor) tailRotor.localRotation = Quaternion.Euler(rotor * 1.9f, 0f, 0f);
            if (rotorBlur)
            {
                rotorBlur.enabled = last.HeliPower > 0.55f;
                rotorBlur.transform.localRotation = Quaternion.Euler(0f, rotor * 0.13f, 0f);
            }
        }

        /// <summary>The part of a copy that answers to a part of the original.</summary>
        static Transform Same(Transform part, Transform original, Transform copy)
        {
            if (!part) return null;
            var path = part.name;
            for (var up = part.parent; up && up != original; up = up.parent) path = up.name + "/" + path;
            return copy.Find(path);
        }

        static OnlineFigures cachedFigures;
        static UnityEngine.SceneManagement.Scene figuresScene;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            cachedFigures = null;
            figuresScene = default;
        }

        static OnlineFigures FindFigures()
        {
            if (cachedFigures) return cachedFigures;
            var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
            if (figuresScene != scene) { figuresScene = scene; cachedFigures = Object.FindAnyObjectByType<OnlineFigures>(); }
            return cachedFigures;
        }

        /// <summary>
        /// Strips every physics, collision and camera-blocking component from a remote figure (or
        /// vehicle) immediately, so friends can never collide with or push the local player even
        /// on the frame they appear.
        /// </summary>
        public static void MakeHarmless(GameObject root)
        {
            if (!root) return;
            static void Remove(Object component)
            {
                if (!component) return;
                if (Application.isPlaying) Object.Destroy(component);
                else Object.DestroyImmediate(component);
            }
            foreach (var motor in root.GetComponentsInChildren<RiderMotor>(true)) Remove(motor);
            foreach (var reader in root.GetComponentsInChildren<KeyboardInputReader>(true)) Remove(reader);
            foreach (var obstacle in root.GetComponentsInChildren<Obstacle>(true)) Remove(obstacle);
            foreach (var barrier in root.GetComponentsInChildren<Barrier>(true)) Remove(barrier);
            foreach (var blocker in root.GetComponentsInChildren<CameraBlocker>(true)) Remove(blocker);
            foreach (var col in root.GetComponentsInChildren<Collider>(true))
            {
                col.enabled = false;
                Remove(col);
            }
            foreach (var body in root.GetComponentsInChildren<Rigidbody>(true))
            {
                body.isKinematic = true;
                body.detectCollisions = false;
                Remove(body);
            }
        }

        bool Build()
        {
            var figures = FindFigures();
            if (!figures || !figures.template) return false;
            holder = new GameObject($"Player {Id}").transform;
            puppet = Object.Instantiate(figures.template, holder);
            puppet.name = "Figure";
            MakeHarmless(puppet.gameObject);
            var animator = puppet.animator;
            animator.puppetCarryDecided = true;
            puppet.look.enabled = false;
            puppet.transform.SetPositionAndRotation(last.Position, last.Rotation);
            puppet.gameObject.SetActive(true);
            puppet.Snap();
            wheeled[0] = animator.atv ? animator.atv.GetComponent<AtvVisual>() : null;
            wheeled[1] = animator.car ? animator.car.GetComponent<AtvVisual>() : null;
            wheeled[2] = animator.snowmobile ? animator.snowmobile.GetComponent<AtvVisual>() : null;
            horse = animator.horse ? animator.horse.GetComponent<HorseVisual>() : null;
            wing = puppet.GetComponent<WingVisual>();
            suit = puppet.GetComponent<WingsuitVisual>();
            fall = FallFrame.Empty();
            fallShown = worn = false;
            craft = null;
            // The scene that held them is gone: their sounds went with it.
            sounds = null;
            rotorNoise = null;
            mainRotor = tailRotor = null;
            rotorBlur = null;

            DestroyTracks();
            var effects = Object.FindAnyObjectByType<SkiEffects>();
            if (effects && effects.trackMaterial)
            {
                trackL = new SkiTrack($"Remote Track L {Id}", effects.trackMaterial);
                trackR = new SkiTrack($"Remote Track R {Id}", effects.trackMaterial);
                prints = new FootprintTrail($"Remote Prints {Id}", effects.trackMaterial, 240);
            }
            trackKind = last.Kind;

            tag = holder.gameObject.AddComponent<NameTag>();
            tag.Player = Id;
            return true;
        }

        public string Describe() => !known ? "nothing yet"
            : $"map={last.Map} at {last.Position:F1} {last.Kind} drawn={(Figure ? Figure.transform.position.ToString("F1") : "no")}"
              + (Figure ? $" clothes={Figure.look.Current}/{Figure.look.Palette} skis={Figure.look.SkiDesign} board={Figure.look.BoardDesign}" : "");

        public void Destroy()
        {
            DestroyTracks();
            if (holder) Object.Destroy(holder.gameObject);
        }
    }

    /// <summary>
    /// How another player's clock lies against ours. The quickest any packet has come sets it;
    /// a slow drift up follows a connection that has become slower for good. Pure, for tests.
    /// </summary>
    public sealed class SnapshotClock
    {
        float offset;                   // our clock minus theirs
        bool known;

        public bool Known => known;
        public float Offset => offset;

        public void Reset() => known = false;

        public void Hear(float sentAt, float now)
        {
            float sample = now - sentAt;
            if (!known || sample < offset) offset = sample;
            else offset += (sample - offset) * 0.01f;
            known = true;
        }

        /// <summary>The moment of their clock to draw at, that long behind the quickest arrival.</summary>
        public float DrawAt(float now, float delay) => now - offset - delay;
    }
}
