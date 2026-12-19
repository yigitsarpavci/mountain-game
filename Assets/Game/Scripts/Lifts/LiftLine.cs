using UnityEngine;
using UnityEngine.Rendering;

namespace Mountain
{
    /// <summary>One lift in the scene: runs its rope and moves every carrier round the loop.</summary>
    [DefaultExecutionOrder(-8)]
    public class LiftLine : MonoBehaviour
    {
        public int lift;                    // index into the map's lifts
        public Transform[] carriers;        // cabins, chairs, bars or rope grips, evenly spaced in time

        // How far off passengers are drawn, and how near they must be to cast shadows, m.
        const float ShowPeopleWithin = 300f;
        // Riders' shadows on the snow below: out to where they are plain to see, let go a little
        // further on, so they neither pop in close by nor flicker at the edge.
        const float PassengerShadowsWithin = 70f, PassengerShadowsLetGo = 78f;
        // Beyond these a cabin, or a chair or drag, is a speck: not drawn, and only now and then moved, m.
        const float CabinsSeen = 850f, ChairsSeen = 520f;
        const int FarMovedEvery = 8;            // frames

        Renderer[][] carrierDrawn;
        Transform[] details;            // small parts put on each carrier once it runs
        const float DetailsSeen = 130f;

        /// <summary>A small part of a carrier (padding, footrests) that only shows from near by.</summary>
        public void AddDetail(int carrier, Transform part)
        {
            details ??= new Transform[carriers.Length];
            details[carrier] = part;
        }
        bool[] hidden;

        float clock;
        GameObject[] people;        // other passengers, by carrier (null = empty)
        Renderer[][] peopleDrawn;
        bool[] peopleShadows, seatHidden;
        int ridden = -1;
        Transform passenger;

        public const float BarRaised = -74f;    // degrees: the safety bar swung up over the head
        const float DoorTravel = 0.82f, DoorOut = 0.07f;

        Transform[] bars;
        Transform[][] doors;        // per cabin: left front, left back, right front, right back
        Vector3[][] doorHomes;
        float[] doorOpen, barAngle;
        int gateSide;               // which side of a cabin faces the waiting passengers, -1 or 1
        float[] swaying;            // how freely each carrier swings: 0 held still, 1 hanging free

        LiftLoop loop;
        /// <summary>Built on first use, so a line is usable even before Awake (edit-mode tests, early callers).</summary>
        public LiftLoop Loop => loop ??= new LiftLoop(lift);
        public LiftKind Kind { get; private set; }
        public string Title => MountainShape.Lifts[lift].Name;
        /// <summary>How much faster than normal the lift is running.</summary>
        public float Rate { get; set; } = 1f;

        /// <summary>Smooth 0..1 run multiplier (drops to 0 during brief safety stops when someone falls at the top).</summary>
        public float StopFactor { get; private set; } = 1f;
        /// <summary>True while the lift is braking, halted, or restarting after a top-unload stumble.</summary>
        public bool EmergencyStopped => stopTimer > 0f || StopFactor < 0.95f;
        /// <summary>Effective clock rate combining user speed-up and safety stop factor.</summary>
        public float EffectiveRate => Rate * StopFactor;

        float stopTimer, stopCooldown;
        float stopBrakeImpulse;
        bool playerBarOverride, playerBarWanted;

        /// <summary>Raised when a lift enters (true) or clears (false) a brief top-station safety stop.</summary>
        public static event System.Action<LiftLine, bool> OnStopStateChanged;
        /// <summary>Raised when the player manually toggles the chairlift safety bar.</summary>
        public static event System.Action<LiftLine, bool> OnPlayerBarToggled;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetLiftEvents()
        {
            OnStopStateChanged = null;
            OnPlayerBarToggled = null;
        }

        /// <summary>Steps the smooth 0..1 emergency-stop speed multiplier (pure math for EditMode tests).</summary>
        public static float StepStopFactor(float current, bool stopped, float dt)
        {
            float rate = stopped ? 0.78f : 0.56f;
            return Mathf.MoveTowards(current, stopped ? 0f : 1f, rate * Mathf.Max(0f, dt));
        }

        /// <summary>Briefly slows the lift to a halt (e.g. when a skier falls at the top unloading ramp).</summary>
        public bool TriggerTopStop(float durationSeconds = 5.2f)
        {
            if (NetSession.Online || Rate > 1.05f || stopCooldown > 0f || stopTimer > 0f) return false;
            if (Kind != LiftKind.Chair && Kind != LiftKind.Gondola) return false;
            stopTimer = Mathf.Clamp(durationSeconds, 2.5f, 9f);
            stopCooldown = stopTimer + 22f;
            OnStopStateChanged?.Invoke(this, true);
            return true;
        }

        /// <summary>Toggles the safety bar up or down on the chair the player is currently riding.</summary>
        public bool TogglePlayerBar()
        {
            if (Kind != LiftKind.Chair || ridden < 0) return false;
            bool currentlyDown = BarLowered(ridden) > 0.5f;
            playerBarOverride = true;
            playerBarWanted = !currentlyDown;
            OnPlayerBarToggled?.Invoke(this, playerBarWanted);
            return playerBarWanted;
        }

        /// <summary>Clears any manual player safety-bar override when leaving the chair.</summary>
        public void ClearPlayerBarOverride()
        {
            playerBarOverride = false;
            playerBarWanted = false;
        }

        void Awake()
        {
            Kind = MountainShape.Lifts[lift].Kind;
            loop = new LiftLoop(lift);
        }

        void Start()
        {
            bars = new Transform[carriers.Length];
            doors = new Transform[carriers.Length][];
            doorHomes = new Vector3[carriers.Length][];
            doorOpen = new float[carriers.Length];
            barAngle = new float[carriers.Length];
            swaying = new float[carriers.Length];
            carrierDrawn = new Renderer[carriers.Length][];
            hidden = new bool[carriers.Length];
            for (int i = 0; i < carriers.Length; i++)
            {
                carrierDrawn[i] = carriers[i].GetComponentsInChildren<Renderer>(true);
                bars[i] = carriers[i].Find("Bar");
                barAngle[i] = BarRaised;
                if (Kind != LiftKind.Gondola) continue;
                doors[i] = new Transform[4];
                doorHomes[i] = new Vector3[4];
                for (int k = 0; k < 4; k++)
                {
                    doors[i][k] = carriers[i].Find("Door" + k);
                    if (doors[i][k]) doorHomes[i][k] = doors[i][k].localPosition;
                }
            }
            var on = Loop.Path.PointAt(Loop.BoardUp);
            var right = Vector3.Cross(Vector3.up, Loop.HeadingAt(Loop.BoardUp));
            gateSide = Vector3.Dot(LiftSystem.Gate(Loop, false) - on, right) >= 0f ? 1 : -1;
        }

        /// <summary>0 with a chair's bar up, 1 with it down.</summary>
        public float BarLowered(int carrier) =>
            barAngle == null || carrier < 0 || carrier >= barAngle.Length ? 0f : 1f - barAngle[carrier] / BarRaised;

        static bool NearPlace(float distance, float place, float length, float before, float after)
        {
            float past = Mathf.Repeat(distance - place + length * 0.5f, length) - length * 0.5f;
            return past > -before && past < after;
        }

        /// <summary>Whether a carrier is somewhere people get on or off (give or take some metres).</summary>
        public static bool AtPlatform(LiftLoop loop, float distance, float before, float after)
        {
            float len = loop.Path.Length;
            return NearPlace(distance, loop.BoardUp, len, before, after)
                || NearPlace(distance, loop.LeaveUp, len, before, after)
                || NearPlace(distance, loop.BoardDown, len, before, after)
                || NearPlace(distance, loop.LeaveDown, len, before, after);
        }

        /// <summary>The bar comes down only on an occupied chair that is well clear of the stations.</summary>
        public static bool BarDown(LiftLoop loop, float distance, bool occupied) =>
            occupied && loop.FromStation(distance) > LiftLoop.BoardingAt + 4f;

        /// <summary>
        /// Safety bar target with optional manual player override: always stays up near stations
        /// so riders can safely load/unload, and respects the player's Spacebar toggle in mid-span.
        /// </summary>
        public static bool BarDown(LiftLoop loop, float distance, bool occupied, bool playerOverride, bool playerWanted)
        {
            if (!occupied || loop.FromStation(distance) <= LiftLoop.BoardingAt + 4f) return false;
            return playerOverride ? playerWanted : true;
        }

        Camera cachedCam;

        void MoveParts(int i, float distance, bool aboard)
        {
            if (bars[i])
            {
                bool wantedDown = i == ridden
                    ? BarDown(Loop, distance, true, playerBarOverride, playerBarWanted)
                    : BarDown(Loop, distance, aboard);
                float wanted = wantedDown ? 0f : BarRaised;
                float next = Mathf.MoveTowards(barAngle[i], wanted, 110f * Time.deltaTime * Mathf.Max(1f, Rate));
                if (!Mathf.Approximately(next, barAngle[i]))
                {
                    barAngle[i] = next;
                    bars[i].localRotation = Quaternion.Euler(next, 0f, 0f);
                }
            }
            if (doors[i] == null) return;
            float open = AtPlatform(Loop, distance, 3f, 5f) ? 1f : 0f;
            float nextOpen = Mathf.MoveTowards(doorOpen[i], open, 2.2f * Time.deltaTime * Mathf.Max(1f, Rate));
            if (Mathf.Approximately(nextOpen, doorOpen[i])) return;
            doorOpen[i] = nextOpen;
            float slide = Mathf.SmoothStep(0f, 1f, nextOpen);
            for (int k = 0; k < 4; k++)
            {
                if (!doors[i][k]) continue;
                int side = k < 2 ? -1 : 1;
                if (side != gateSide) continue;
                float along = k % 2 == 0 ? 1f : -1f;      // the two halves part in the middle
                doors[i][k].localPosition = doorHomes[i][k] + new Vector3(side * DoorOut, 0f, along * DoorTravel) * slide;
            }
        }

        /// <summary>
        /// Chairs and cabins swing on their grips in the wind, each in its own time. At the
        /// platforms rails hold them still, and the one you ride in does not swing.
        /// </summary>
        Quaternion Hang(int i, float distance, Vector3 at, Quaternion rotation, float now, Vector3 eye)
        {
            if ((at - eye).sqrMagnitude > ShowPeopleWithin * ShowPeopleWithin) return rotation;
            float free = i == ridden ? 0f : Mathf.InverseLerp(LiftLoop.BoardingAt + 2f, LiftLoop.BoardingAt + 14f,
                                                               Loop.FromStation(distance));
            swaying[i] = Mathf.MoveTowards(swaying[i], free, 1.2f * Time.deltaTime);
            if (swaying[i] <= 0f) return rotation;
            var wind = Breeze.Wind;
            var swing = Breeze.Swing(now, i + lift * 211, Vector3.Dot(wind, rotation * Vector3.right), wind.magnitude,
                                     Kind == LiftKind.Gondola ? 1.5f : Taken(i) ? 1.25f : 1f) * swaying[i];
            float brakePitch = stopBrakeImpulse * Mathf.Sin(Time.time * 3.1f + i * 0.4f) * swaying[i];
            return rotation * Quaternion.Euler(swing.x + brakePitch, 0f, swing.y);
        }

        /// <summary>How far round the loop a carrier is.</summary>
        public float DistanceOf(int carrier, float atClock) =>
            Loop.DistanceAtTime(atClock + carrier * Loop.Period / carriers.Length);

        public float Clock => clock;

        /// <summary>Whether someone else already sits on a carrier.</summary>
        public bool Taken(int carrier) => people != null && people[carrier];

        bool[] reserved;

        /// <summary>Whether someone of the crowd is stepping out to take a carrier as it comes.</summary>
        public bool Reserved(int carrier) => reserved != null && reserved[carrier];

        /// <summary>Keeps a carrier for someone walking out to it (or gives it back), so nobody else takes it.</summary>
        public void Reserve(int carrier, bool on)
        {
            reserved ??= new bool[carriers.Length];
            reserved[carrier] = on;
        }

        bool Free(int carrier) => !Taken(carrier) && !Reserved(carrier);

        /// <summary>The player is on their way onto a carrier, and which one is not yet settled.</summary>
        public bool PlayerStepping => Held && ridden < 0;

        /// <summary>The next carrier nobody has, nor the player rides, to reach a point; -1 if none.</summary>
        public int NextFree(float distance, out float seconds)
        {
            float due = Loop.TimeAtDistance(distance);
            int best = -1;
            seconds = float.MaxValue;
            for (int i = 0; i < carriers.Length; i++)
            {
                if (!Free(i) || i == ridden) continue;
                float s = Mathf.Repeat(due - clock - i * Loop.Period / carriers.Length, Loop.Period) / Mathf.Max(0.01f, Rate);
                if (s < seconds) { seconds = s; best = i; }
            }
            return best;
        }

        /// <summary>Puts other people on a carrier. They are scenery on it, nothing more.</summary>
        public void Occupy(int carrier, GameObject passengers)
        {
            people ??= new GameObject[carriers.Length];
            people[carrier] = passengers;
            peopleDrawn ??= new Renderer[carriers.Length][];
            peopleShadows ??= new bool[carriers.Length];
            seatHidden ??= new bool[carriers.Length];
            peopleDrawn[carrier] = passengers ? passengers.GetComponentsInChildren<Renderer>(true) : null;
            peopleShadows[carrier] = false;
            seatHidden[carrier] = false;
            if (passengers) CastShadows(carrier, false);
        }

        void CastShadows(int carrier, bool on)
        {
            if (peopleDrawn == null || peopleDrawn[carrier] == null) return;
            foreach (var drawn in peopleDrawn[carrier])
                if (drawn) drawn.shadowCastingMode = on ? ShadowCastingMode.On : ShadowCastingMode.Off;
        }

        /// <summary>Playing together: the time everyone's lifts run by, so a friend on a chair is seen
        /// on a chair. Below zero when playing alone.</summary>
        public static double SharedTime = -1d;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => SharedTime = -1d;

        /// <summary>Someone is stepping on: the carriers must not jump about under them yet.</summary>
        public bool Held { get; set; }

        void FixedUpdate()
        {
            if (stopCooldown > 0f) stopCooldown = Mathf.Max(0f, stopCooldown - Time.fixedDeltaTime);
            // Online lifts share one network clock and Shift-hurried rides bypass temporary stops.
            if (NetSession.Online || Rate > 1.05f)
            {
                if (stopTimer > 0f)
                {
                    stopTimer = 0f;
                    OnStopStateChanged?.Invoke(this, false);
                }
                StopFactor = 1f;
                stopBrakeImpulse = 0f;
            }
            else
            {
                bool wasStopped = stopTimer > 0f;
                if (stopTimer > 0f)
                {
                    stopTimer = Mathf.Max(0f, stopTimer - Time.fixedDeltaTime);
                    if (stopTimer <= 0f && wasStopped) OnStopStateChanged?.Invoke(this, false);
                }
                float prevFactor = StopFactor;
                StopFactor = StepStopFactor(StopFactor, stopTimer > 0f, Time.fixedDeltaTime);
                float decel = Mathf.Abs(StopFactor - prevFactor) / Mathf.Max(1e-4f, Time.fixedDeltaTime);
                stopBrakeImpulse = Mathf.MoveTowards(stopBrakeImpulse, decel * 9f, 5f * Time.fixedDeltaTime);
            }

            // Kept within one round of the loop: a clock left to grow for hours would lose so
            // much precision that every step, and so every carrier, would judder.
            float period = Loop.Period;
            float runRate = EffectiveRate;
            clock = Mathf.Repeat(clock + Time.fixedDeltaTime * runRate, period);
            if (SharedTime < 0d || !Mathf.Approximately(runRate, 1f)) return;
            float error = Mathf.Repeat((float)(SharedTime % period) - clock + period * 0.5f, period) - period * 0.5f;
            // Far out (just joined, or after hurrying a ride): jump, but never under the player.
            if (Mathf.Abs(error) > 2f) { if (ridden < 0 && !Held) clock = Mathf.Repeat(clock + error, period); }
            else if (Mathf.Abs(error) > 0.05f) clock = Mathf.Repeat(clock + Mathf.Sign(error) * Time.fixedDeltaTime * 0.1f, period);
        }

        /// <summary>Which carrier just crossed a point during the physics step now completing, or -1.</summary>
        public int Arriving(float distance, float dt)
        {
            float runRate = EffectiveRate;
            if (runRate <= 1e-4f) return -1;
            float due = Loop.TimeAtDistance(distance);
            for (int i = 0; i < carriers.Length; i++)
            {
                if (!Free(i)) continue;
                float offset = i * Loop.Period / carriers.Length;
                // LiftLine.FixedUpdate advances clock before LiftSystem checks Arriving, so measure how far past due it is.
                float past = Mathf.Repeat(clock + offset - due, Loop.Period);
                if (past <= dt * runRate + 1e-4f) return i;
            }
            return -1;
        }

        /// <summary>The world place of a passenger's feet on a carrier at a distance round the loop.</summary>
        /// <summary>The line you are riding, or none.</summary>
        public static LiftLine Riding { get; private set; }

        /// <summary>
        /// How far to lower a view at a spot (m) so that neither of the line's ropes crosses it close up:
        /// a hand's breadth away, a thin cable covers half the screen.
        /// </summary>
        public float ClearOfRopes(Vector3 at, float room)
        {
            if (ridden < 0) return 0f;
            float own = DistanceOf(ridden, clock), length = Loop.Path.Length, drop = 0f;
            for (int side = 0; side < 2; side++)
            {
                float middle = side == 0 ? own : length - own;
                var a = Loop.Path.PointAt(Mathf.Repeat(middle - 20f, length));
                for (int k = 1; k <= 10; k++)
                {
                    var b = Loop.Path.PointAt(Mathf.Repeat(middle - 20f + k * 4f, length));
                    var along = new Vector3(b.x - a.x, 0f, b.z - a.z);
                    var to = new Vector3(at.x - a.x, 0f, at.z - a.z);
                    float t = Mathf.Clamp01(Vector3.Dot(to, along) / Mathf.Max(along.sqrMagnitude, 1e-4f));
                    var rope = Vector3.Lerp(a, b, t);
                    float beside = new Vector2(at.x - rope.x, at.z - rope.z).magnitude, above = at.y - rope.y;
                    // Well above it nothing is in the way; below it or level, down to a clear distance.
                    if (beside < room && above < room)
                        drop = Mathf.Max(drop, above + Mathf.Sqrt(room * room - beside * beside));
                    a = b;
                }
            }
            return drop;
        }

        public Vector3 SeatAt(float distance) => Loop.Path.PointAt(distance) + Vector3.down * LiftLayout.DropFor(Kind);

        /// <summary>Seconds until the next carrier reaches a point (infinity when all carriers are taken).</summary>
        public float SecondsUntil(float distance)
        {
            float due = Loop.TimeAtDistance(distance), best = float.MaxValue;
            for (int i = 0; i < carriers.Length; i++)
                if (Free(i)) best = Mathf.Min(best, Mathf.Repeat(due - clock - i * Loop.Period / carriers.Length, Loop.Period));
            return best < float.MaxValue ? best / Mathf.Max(0.01f, Rate) + stopTimer : float.PositiveInfinity;
        }

        /// <summary>Whether an NPC passenger is currently seated or towed on a carrier at the given loop distance.</summary>
        public static bool IsPassengerAboard(LiftLoop loop, LiftKind kind, bool taken, float distance, bool drag)
        {
            if (!taken) return false;
            if (kind == LiftKind.Gondola) return true;
            if (drag) return distance >= 0.5f && distance < loop.LeaveUp + 1f;
            // On from half-way round the bottom wheel, so a taken chair is seen to arrive taken.
            return distance < loop.LeaveUp + 1f || distance > loop.Path.Length - loop.ArcLength * 0.5f;
        }

        bool PassengerAboard(int carrier, float distance, bool drag) =>
            IsPassengerAboard(Loop, Kind, Taken(carrier), distance, drag);

        void ShowPassengers(int carrier, float distance, Vector3 at, Quaternion rotation, bool drag, bool aboard, Vector3 eye)
        {
            if (!Taken(carrier)) return;
            var passengers = people[carrier];
            float range = (at - eye).sqrMagnitude;
            bool show = aboard && range < ShowPeopleWithin * ShowPeopleWithin;
            if (passengers.activeSelf != show) passengers.SetActive(show);
            if (show && !drag && (NetSession.Online || (seatHidden != null && seatHidden[carrier])))
            {
                // Keep NPC passengers off any chair or cabin seat where a friend is sitting.
                bool any = false;
                var root = passengers.transform;
                for (int c = 0; c < root.childCount; c++)
                {
                    var seat = root.GetChild(c);
                    bool occupied = NetSession.Online && NetSession.SomeoneAt(seat.position, 0.75f);
                    if (occupied) any = true;
                    if (seat.gameObject.activeSelf == occupied) seat.gameObject.SetActive(!occupied);
                }
                if (seatHidden != null) seatHidden[carrier] = any;
            }
            float shadowReach = peopleShadows[carrier] ? PassengerShadowsLetGo : PassengerShadowsWithin;
            bool shadows = range < shadowReach * shadowReach;
            if (shadows != peopleShadows[carrier]) CastShadows(carrier, peopleShadows[carrier] = shadows);
            if (!show || !drag) return;
            // Towed riders stay on the snow and tilt with the slope however the rope sags.
            var heading = Loop.HeadingAt(distance);
            var spot = at + LiftLayout.BesideRope(Kind, heading) - heading * LiftLayout.DragTrail(Kind);
            var ground = new Vector3(spot.x, SnowSurface.HeightAt(spot.x, spot.z), spot.z);
            var normal = MountainShape.Normal(ground.x, ground.z, 1f);
            var forward = Vector3.ProjectOnPlane(heading, normal);
            var slopeRot = forward.sqrMagnitude > 1e-4f ? Quaternion.LookRotation(forward, normal) : rotation;
            passengers.transform.SetPositionAndRotation(ground, slopeRot);
        }

        /// <summary>How far the passenger sits from their carrier's middle.</summary>
        public Vector3 PassengerSeat { get; set; }

        /// <summary>While someone rides, their carrier is drawn round them so the two can't shake apart.</summary>
        public void SetPassenger(int carrier, Transform rider)
        {
            if (carrier < 0) ClearPlayerBarOverride();
            ridden = carrier;
            if (carrier >= 0) Riding = this;
            else if (Riding == this) Riding = null;
            passenger = rider;
        }

        void LateUpdate()
        {
            // Between physics steps, carry on smoothly from the last one.
            float now = clock + (Time.time - Time.fixedTime - Time.fixedDeltaTime) * EffectiveRate;
            bool drag = LiftLayout.OnSnowAllTheWay(Kind);
            if (!cachedCam) cachedCam = Camera.main;
            var eye = cachedCam ? cachedCam.transform.position : Vector3.zero;
            float seen = Kind == LiftKind.Gondola ? CabinsSeen : ChairsSeen;
            int frame = Time.frameCount;
            for (int i = 0; i < carriers.Length; i++)
            {
                if (hidden != null && hidden[i] && i != ridden && (frame + i) % FarMovedEvery != 0) continue;
                float d = DistanceOf(i, now);
                var at = Loop.Path.PointAt(d);
                if (hidden != null && cachedCam)
                {
                    bool hide = i != ridden && !DistanceCuller.IsNear((at - eye).sqrMagnitude, seen, !hidden[i]);
                    if (hide != hidden[i])
                    {
                        hidden[i] = hide;
                        foreach (var drawn in carrierDrawn[i])
                            if (drawn) drawn.forceRenderingOff = hide;
                    }
                }
                if (details != null && details[i] && cachedCam)
                {
                    bool near = i == ridden || DistanceCuller.IsNear((at - eye).sqrMagnitude, DetailsSeen, details[i].gameObject.activeSelf);
                    if (near != details[i].gameObject.activeSelf) details[i].gameObject.SetActive(near);
                }
                var heading = Loop.HeadingAt(d);
                var rotation = Quaternion.LookRotation(heading);
                if (i == ridden && passenger && Kind != LiftKind.RopeTow)      // a rope stays where it is
                {
                    if (drag)
                    {
                        var grip = passenger.position - PassengerSeat + heading * LiftLayout.DragTrail(Kind);
                        at = new Vector3(grip.x, at.y, grip.z);
                    }
                    else
                    {
                        float drop = LiftLayout.DropFor(Kind);
                        at = passenger.position - PassengerSeat + Vector3.up * drop;
                    }
                }
                carriers[i].SetPositionAndRotation(at, drag ? rotation : Hang(i, d, at, rotation, now, eye));
                bool aboard = PassengerAboard(i, d, drag);
                bool friendAboard = NetSession.Online && !drag && NetSession.SomeoneAt(at + Vector3.down * LiftLayout.DropFor(Kind), 1.4f);
                MoveParts(i, d, aboard || friendAboard);
                ShowPassengers(i, d, at, rotation, drag, aboard, eye);

                // An empty drag bar is wound up out of the way; a ridden one extends down to the rider's hips.
                if (drag && Kind != LiftKind.RopeTow && carriers[i].childCount > 0)
                {
                    var hanger = carriers[i].GetChild(0);
                    float wanted = 0.45f;
                    float barHeight = LiftLayout.DragBarHeight;
                    float baseLength = LiftLayout.CableHeight(Kind) - barHeight;
                    if (i == ridden && passenger)
                    {
                        wanted = Mathf.Clamp((at.y - (passenger.position.y + barHeight)) / baseLength, 0.35f, 1.35f);
                    }
                    else if (aboard)
                    {
                        var riderAt = at - heading * LiftLayout.DragTrail(Kind);
                        float snowY = SnowSurface.HeightAt(riderAt.x, riderAt.z);
                        wanted = Mathf.Clamp((at.y - (snowY + barHeight)) / baseLength, 0.35f, 1.35f);
                    }
                    var scale = hanger.localScale;
                    float rate = i == ridden ? 12f : aboard ? 5f : 1.5f;
                    float nextY = Mathf.MoveTowards(scale.y, wanted, Time.deltaTime * rate);
                    if (!Mathf.Approximately(nextY, scale.y))
                    {
                        scale.y = nextY;
                        hanger.localScale = scale;
                    }
                }
            }
        }
    }
}
