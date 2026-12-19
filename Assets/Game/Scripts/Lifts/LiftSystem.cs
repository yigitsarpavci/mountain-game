using UnityEngine;
using UnityEngine.InputSystem;

namespace Mountain
{
    /// <summary>
    /// Boarding, riding and leaving the lifts. At a station the player asks to board, waits
    /// at the gate for the next carrier, and rides it to the other end, or travels there
    /// instantly.
    /// </summary>
    [DefaultExecutionOrder(-5)]
    public class LiftSystem : MonoBehaviour
    {
        const float StationReach = 6f, WaitReach = 4.5f, HurryFactor = 4f, StepOnSpeed = 6f;

        public RiderMotor rider;
        public FollowCamera view;
        public LiftLine[] lines;

        LiftLine waiting, riding;
        bool downward;
        int carrier;
        int rideSlot = -1;
        Vector3 stepOn;     // from where the rider stood to the carrier, eased away

        /// <summary>How long before a chair arrives you set off from the gate to your place.</summary>
        public const float ChairWalkIn = 2.3f, CabinWalkIn = 1.7f, SitDownBefore = 0.4f;

        bool walkingToChair;        // on the way from the gate to the loading line
        float walkTimer, walkLength;
        Vector3 walkFrom;
        float walkFromHeading;
        bool boardingCabin;         // stepping through the cabin's doors
        Vector3 doorStep;           // where that step starts, in the cabin's own space

        public bool Riding => riding;
        public bool Waiting => waiting;
        public LiftLine Current => riding;
        public float Progress { get; private set; }
        /// <summary>What the HUD should offer right now (empty if nothing).</summary>
        public string Prompt { get; private set; } = "";

        /// <summary>Where passengers wait: just outside the fence, level with the boarding point.</summary>
        public static Vector3 Gate(LiftLine line, bool fromTop) => Gate(line.Loop, fromTop);

        public static Vector3 Gate(LiftLoop loop, bool fromTop)
        {
            float d = fromTop ? loop.BoardDown : loop.BoardUp;
            var on = loop.Path.PointAt(d);
            var forward = Vector3.ProjectOnPlane(loop.Path.DirectionAt(d), Vector3.up).normalized;
            // Away from the middle of the lift, on the far side of this cable.
            var middle = loop.Path.PointAt(loop.Path.Length - d);
            var outward = Vector3.ProjectOnPlane(on - middle, Vector3.up);
            outward -= forward * Vector3.Dot(outward, forward);
            var gate = on + outward.normalized * GateDistance(loop.Kind);
            gate.y = SnowSurface.HeightAt(gate.x, gate.z);
            return gate;
        }

        public static float GateDistance(LiftKind kind) => LiftLayout.OnSnowAllTheWay(kind) ? 2f : 2.9f;

        // Gates never move, and they are asked for every frame: each is worked out once.
        readonly System.Collections.Generic.Dictionary<LiftLine, (Vector3 up, Vector3 down)> gates = new();

        Vector3 GateAt(LiftLine line, bool fromTop)
        {
            if (!gates.TryGetValue(line, out var both)) gates[line] = both = (Gate(line, false), Gate(line, true));
            return fromTop ? both.down : both.up;
        }

        static string ChairRidePrompt => GameSettings.T("Boşluk: güvenlik barı  •  Z veya F: hemen var", "Space: safety bar  •  Z or F: arrive now");
        static string LiftStoppedPrompt => GameSettings.T("Lift tepede bekliyor  •  Z: hemen var", "Lift holding at the top  •  Z: arrive now");

        /// <summary>Raised when a rider scans through a lift's ticket gate to board.</summary>
        public static event System.Action<LiftLine, bool> OnGateScanned;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetLiftSystemEvents() => OnGateScanned = null;

        bool wasCrashed;
        // What they say lives in ControlHints, where the keys they name are checked by the tests.
        LiftLine promptLine;
        int promptKey;
        string promptText;

        bool NewWords(LiftLine line, int key)
        {
            if (promptText != null && line == promptLine && key == promptKey) return false;
            promptLine = line;
            promptKey = key;
            return true;
        }

        /// <summary>Whole seconds shown while waiting at a lift gate, clamped against overflow when all carriers are taken.</summary>
        public static int WaitDisplaySeconds(float seconds) =>
            float.IsFinite(seconds) ? Mathf.CeilToInt(Mathf.Clamp(seconds, 0f, 999f)) : 999;

        /// <summary>The station the rider is standing at. Only the gondola carries people down.</summary>
        public bool FindStation(out LiftLine found, out bool fromTop)
        {
            if (lines == null || !rider) { found = null; fromTop = false; return false; }
            var at = rider.transform.position;
            foreach (var line in lines)
            {
                if (Near(at, GateAt(line, false), StationReach)) { found = line; fromTop = false; return true; }
                if (line.Kind == LiftKind.Gondola && Near(at, GateAt(line, true), StationReach))
                {
                    found = line;
                    fromTop = true;
                    return true;
                }
            }
            found = null;
            fromTop = false;
            return false;
        }

        static bool Near(Vector3 a, Vector3 b, float reach) =>
            new Vector2(a.x - b.x, a.z - b.z).sqrMagnitude < reach * reach && Mathf.Abs(a.y - b.y) < 4f;

        void Update()
        {
            if (!rider) return;
            // If the player tumbles right beside a lift's top unloading ramp, briefly stop that lift!
            if (rider.Crashed && !wasCrashed && lines != null)
            {
                var atPos = rider.transform.position;
                for (int i = 0; i < lines.Length; i++)
                {
                    var l = lines[i];
                    if (!l || (l.Kind != LiftKind.Chair && l.Kind != LiftKind.Gondola)) continue;
                    var top = LiftLayout.TopStation(l.lift);
                    if ((new Vector2(atPos.x - top.x, atPos.z - top.z)).sqrMagnitude < 16f * 16f)
                    {
                        l.TriggerTopStop(5.0f);
                        break;
                    }
                }
            }
            wasCrashed = rider.Crashed;

            // The helicopter carries like a cabin (no lift line of its own): the gear is held too.
            rider.HoldingForLift = (waiting && !LiftLayout.OnSnowAllTheWay(waiting.Kind)) || (riding && !LiftLayout.OnSnowAllTheWay(riding.Kind))
                                   || (!riding && !waiting && rider.Carried && rider.CarriedBy == LiftKind.Gondola);
            rider.BarAmount = riding && !boardingCabin ? riding.BarLowered(carrier) : 0f;
            if (GameMenu.IsOpen || GameMenu.ClosedFrame == Time.frameCount || MapView.IsOpen || PrototypeHud.HelpOpen || InteractionSystem.MenuOpen)
            {
                if (riding) riding.Rate = 1f;
                return;
            }
            if (riding) { UpdateRide(); return; }
            if (waiting) { UpdateWait(); return; }

            Prompt = "";
            if (rider.Crashed || rider.Busy || rider.Carried) return;
            if (!FindStation(out var line, out bool fromTop)) return;
            if (rider.IsDriving || rider.Kind == MoveKind.Sled)
            {
                // Which key gets off depends on what is being ridden.
                if (NewWords(line, -100 - (int)rider.Kind))
                    promptText = ControlHints.GetOffForLift(rider.Kind, SignTranslations.Localize(line.Title));
                Prompt = promptText;
                return;
            }
            if (NewWords(line, fromTop ? -3 : -4))
                promptText = ControlHints.Station(SignTranslations.Localize(line.Title), fromTop);
            Prompt = promptText;
            if (LiftInput.BoardPressed()) Board(line, fromTop);
            else if (LiftInput.TeleportPressed()) Teleport(line, fromTop);
        }

        void UpdateWait()
        {
            float seconds = waiting.SecondsUntil(downward ? waiting.Loop.BoardDown : waiting.Loop.BoardUp);
            if (walkingToChair)
            {
                if (NewWords(waiting, -5)) promptText = ControlHints.WalkingToChair(waiting.Title);
                Prompt = promptText;
                if (LiftInput.TeleportPressed())
                {
                    var from = waiting;
                    CancelBoarding();
                    Teleport(from, downward);
                }
                else if (LiftInput.BoardPressed()) CancelBoarding();
                return;
            }
            int whole = WaitDisplaySeconds(seconds);
            if (NewWords(waiting, whole))
                promptText = ControlHints.Waiting(waiting.Title, whole);
            Prompt = promptText;
            if (rider.Crashed || rider.IsDriving || rider.Kind == MoveKind.Sled
                || !Near(rider.transform.position, GateAt(waiting, downward), WaitReach)
                || LiftInput.BoardPressed())
                waiting = null;
            else if (LiftInput.TeleportPressed())
            {
                var line = waiting;
                waiting = null;
                Teleport(line, downward);
            }
        }

        void CancelBoarding()
        {
            if (waiting) waiting.Held = false;
            waiting = null;
            rideSlot = -1;
            if (!walkingToChair) return;
            walkingToChair = false;
            rider.SetBoarding(false, false);
            rider.EndCarry();
        }

        float BoardPoint => downward ? waiting.Loop.BoardDown : waiting.Loop.BoardUp;

        /// <summary>Leaves the gate for the loading line, in good time for the next chair.</summary>
        void StartWalkToChair(float seconds)
        {
            walkingToChair = true;
            waiting.Held = true;
            rideSlot = Party.Slot;
            walkTimer = 0f;
            walkLength = Mathf.Max(0.6f, seconds);
            walkFrom = rider.Body.position;
            walkFromHeading = rider.Heading;
            rider.BeginCarry(waiting.Kind);
            rider.SetBoarding(true, false);
            if (view) view.LookAhead();
        }

        void WalkToChair(float dt)
        {
            if (!rider.Carried)         // left with R or a station key
            {
                walkingToChair = false;
                rideSlot = -1;
                if (waiting) waiting.Held = false;
                waiting = null;
                return;
            }
            walkTimer += dt;
            var spot = waiting.SeatAt(BoardPoint) + Party.LiftSeat(waiting.Kind, waiting.Loop.HeadingAt(BoardPoint), rideSlot);
            var forward = waiting.Loop.HeadingAt(BoardPoint);
            // Most of the time to walk there; the rest to stand ready, looking ahead.
            float there = Mathf.SmoothStep(0f, 1f, walkTimer / (walkLength * 0.72f));
            var position = Vector3.Lerp(walkFrom, spot, there);
            // Feet stay on the snow all the way; only sitting down takes them up to the seat's height.
            float onSnow = SnowSurface.HeightAt(position.x, position.z);
            float up = Mathf.InverseLerp(SitDownBefore, 0f, walkLength - walkTimer);
            position.y = Mathf.Lerp(onSnow + 0.02f, spot.y, up);
            var way = spot - walkFrom;
            float walkHeading = way.sqrMagnitude > 0.04f ? Mathf.Atan2(way.x, way.z) * Mathf.Rad2Deg : walkFromHeading;
            float ahead = Mathf.Atan2(forward.x, forward.z) * Mathf.Rad2Deg;
            float heading = Mathf.LerpAngle(walkHeading, ahead, Mathf.InverseLerp(0.5f, 0.85f, walkTimer / walkLength));
            // Sits as the front of the seat reaches the backs of the legs.
            rider.SetBoarding(true, walkLength - walkTimer < SitDownBefore);
            rider.CarryTo(position, heading, (position - rider.Body.position) / dt);
        }

        void UpdateRide()
        {
            bool snow = LiftLayout.OnSnowAllTheWay(riding.Kind);
            if (riding.EmergencyStopped)
                Prompt = LiftStoppedPrompt;
            else
                Prompt = snow ? ControlHints.RideDrag
                    : riding.Kind == LiftKind.Gondola ? ControlHints.RideCabin : ChairRidePrompt;
            // Online, everyone shares one lift clock; speeding the line locally would desync friends.
            riding.Rate = !boardingCabin && !NetSession.Online && LiftInput.Hurry() ? HurryFactor : 1f;
            if (riding.Kind == LiftKind.Chair && !boardingCabin)
            {
                if (LiftInput.BarPressed()) riding.TogglePlayerBar();     // not under a menu, help or photo mode
            }
            if (LiftInput.ViewPressed() && view)
            {
                view.FirstPerson = !view.FirstPerson;
                // Outside, start from a three-quarter view so rider and carrier are both clear.
                view.LookAhead();
                if (!view.FirstPerson) view.Orbit(38f, 4f);
            }
            if (LiftInput.TeleportPressed()) Arrive();
            else if (LiftInput.BoardPressed())
            {
                if (snow) LetGo();
                else Arrive();
            }
        }

        /// <summary>Asks to board: the rider waits at the gate until a carrier comes round.</summary>
        public void Board(LiftLine line, bool fromTop)
        {
            if (riding || walkingToChair || rider.IsDriving || rider.Crashed || rider.Kind == MoveKind.Sled || rider.Carried || rider.Sitting) return;
            waiting = line;
            downward = fromTop;
            OnGateScanned?.Invoke(line, fromTop);
        }

        /// <summary>Skips the ride: straight to the other end.</summary>
        public void Teleport(LiftLine line, bool fromTop)
        {
            var (position, heading) = Exit(line.lift, fromTop);
            rider.PlaceAt(position, heading);
        }

        /// <summary>Where a passenger steps off: well clear of the fenced area, beside the station.</summary>
        public static (Vector3, float) Exit(int lift, bool downward)
        {
            var direction = LiftLayout.Direction(lift);                // top toward bottom
            var station = downward ? LiftLayout.BottomStation(lift) : LiftLayout.TopStation(lift);
            var side = Vector3.Cross(Vector3.up, direction);
            var p = station + side * 8.5f + direction * (downward ? 6f : -1f);
            p += direction * Party.Beside(1.2f);
            p.y = SnowSurface.HeightAt(p.x, p.z) + 0.1f;
            var face = downward ? -direction : direction;
            return (p, Mathf.Atan2(face.x, face.z) * Mathf.Rad2Deg);
        }

        void Arrive()
        {
            boardingCabin = false;
            var (position, heading) = Exit(riding.lift, downward);
            Finish();
            rider.SetBoarding(false, false);
            rider.EndCarry();
            rider.PlaceAt(position, heading);
        }

        /// <summary>Lets go of a drag lift part way up: carry on from right there.</summary>
        public void LetGo()
        {
            if (!riding) return;        // nothing to let go of
            Finish();
            rider.EndCarry(keepVelocity: true);
        }

        void Finish()
        {
            rider.LiftSeat = Vector3.zero;
            rider.DragSide = 0f;
            rideSlot = -1;
            boardingCabin = false;
            if (riding)
            {
                riding.PassengerSeat = Vector3.zero;
                riding.Rate = 1f;
                riding.Held = false;
                riding.SetPassenger(-1, null);
            }
            riding = null;
            if (view)
            {
                view.FirstPerson = false;
                view.LookAhead();
            }
        }

        void FixedUpdate()
        {
            if (waiting)
            {
                if (walkingToChair)
                {
                    WalkToChair(Time.fixedDeltaTime);
                    if (!waiting) return;
                }
                int arrived = waiting.Arriving(BoardPoint, Time.fixedDeltaTime);
                // Platters carry one: friends take different ones.
                if (arrived >= 0 && waiting.Kind == LiftKind.Platter && Party.Slot >= 0 && arrived % Mathf.Max(1, Party.Count) != Party.Slot % Mathf.Max(1, Party.Count))
                    arrived = -1;
                if (arrived >= 0)
                {
                    // Checked again here: the rider may have travelled away since the last frame.
                    // Chairlifts require walking out first so a skipped chair doesn't pull through the fence.
                    if (walkingToChair || (waiting.Kind != LiftKind.Chair && !rider.Crashed && !rider.IsDriving && rider.Kind != MoveKind.Sled && Near(rider.transform.position, GateAt(waiting, downward), WaitReach)))
                        StepAboard(arrived);
                    else if (waiting.Kind != LiftKind.Chair) waiting = null;
                }
                else if (!walkingToChair && waiting.Kind == LiftKind.Chair && !rider.Crashed && !rider.IsDriving && rider.Kind != MoveKind.Sled
                         && Near(rider.transform.position, GateAt(waiting, downward), WaitReach))
                {
                    float seconds = waiting.SecondsUntil(BoardPoint);
                    // Only with time to get there; otherwise let this one pass and take the next.
                    if (seconds <= ChairWalkIn && seconds >= ChairWalkIn * 0.7f) StartWalkToChair(seconds);
                }
                return;
            }
            if (!riding) return;
            if (!rider.Carried)             // the rider left by pressing R or a station key
            {
                Finish();
                return;
            }

            var loop = riding.Loop;
            // The carriers' own clock decides where the rider is.
            float distance = riding.DistanceOf(carrier, riding.Clock);
            float from = downward ? loop.BoardDown : loop.BoardUp, to = downward ? loop.LeaveDown : loop.LeaveUp;
            Progress = Mathf.Clamp01((distance - from) / (to - from));
            if (distance >= to || distance < from - 3f) { Arrive(); return; }
            if (boardingCabin) StepIntoCabin(distance, Time.fixedDeltaTime);
            else Move(distance);
        }

        void StepAboard(int index)
        {
            riding = waiting;
            waiting = null;
            riding.Held = true;
            carrier = index;
            Progress = 0f;
            bool walked = walkingToChair;
            walkingToChair = false;
            if (!walked) rideSlot = Party.Slot;
            var onCarrier = RiderPoint(riding.DistanceOf(carrier, riding.Clock));
            stepOn = rider.Body.position - onCarrier;
            if (!walked) rider.BeginCarry(riding.Kind);
            rider.SetBoarding(false, false);
            if (riding.Kind == LiftKind.Gondola)
            {
                // In through the open doors, in the cabin's own space so that it may keep creeping on.
                var turn = Quaternion.LookRotation(riding.Loop.HeadingAt(riding.DistanceOf(carrier, riding.Clock)));
                doorStep = Quaternion.Inverse(turn) * stepOn;
                stepOn = Vector3.zero;
                boardingCabin = true;
                walkTimer = 0f;
                rider.SetBoarding(true, false);
                if (view) view.LookAhead();
                return;
            }
            riding.SetPassenger(carrier, rider.transform);
            if (view)
            {
                view.FirstPerson = !LiftLayout.OnSnowAllTheWay(riding.Kind);
                view.LookAhead();
            }
        }

        void StepIntoCabin(float distance, float dt)
        {
            walkTimer += dt;
            var forward = riding.Loop.HeadingAt(distance);
            var turn = Quaternion.LookRotation(forward);
            float inside = Mathf.SmoothStep(0f, 1f, walkTimer / (CabinWalkIn * 0.72f));
            var local = Vector3.Lerp(doorStep, Vector3.zero, inside);
            var position = RiderPoint(distance) + turn * local;
            var inward = turn * -new Vector3(doorStep.x, 0f, doorStep.z);
            float ahead = Mathf.Atan2(forward.x, forward.z) * Mathf.Rad2Deg;
            float walkHeading = inward.sqrMagnitude > 0.04f ? Mathf.Atan2(inward.x, inward.z) * Mathf.Rad2Deg : ahead;
            // Turns round to face the way it is going, then sits.
            float heading = Mathf.LerpAngle(walkHeading, ahead, Mathf.InverseLerp(0.55f, 0.85f, walkTimer / CabinWalkIn));
            rider.SetBoarding(true, walkTimer > CabinWalkIn - SitDownBefore);
            rider.CarryTo(position, heading, (position - rider.Body.position) / dt);
            if (walkTimer < CabinWalkIn) return;
            boardingCabin = false;
            rider.SetBoarding(false, false);
            riding.SetPassenger(carrier, rider.transform);
            if (view)
            {
                view.FirstPerson = true;
                view.LookAhead();
            }
        }

        Vector3 RiderPoint(float distance)
        {
            var heading = riding.Loop.HeadingAt(distance);
            var p = riding.Loop.Path.PointAt(distance) + Vector3.down * LiftLayout.DropFor(riding.Kind)
                    + LiftLayout.BesideRope(riding.Kind, heading)
                    - heading * LiftLayout.DragTrail(riding.Kind);
            // A place of one's own on a carrier shared with friends.
            var seat = Party.LiftSeat(riding.Kind, heading, rideSlot);
            p += seat;
            rider.LiftSeat = seat;
            rider.DragSide = riding.Kind == LiftKind.TBar ? Party.Side(rideSlot) : 0f;
            riding.PassengerSeat = seat;
            if (LiftLayout.OnSnowAllTheWay(riding.Kind)) p.y = SnowSurface.HeightAt(p.x, p.z);
            return p;
        }

        void Move(float distance)
        {
            var loop = riding.Loop;
            var tangent = loop.Path.DirectionAt(distance);
            var flat = loop.HeadingAt(distance);
            stepOn = Vector3.MoveTowards(stepOn, Vector3.zero, StepOnSpeed * Time.fixedDeltaTime);
            var position = RiderPoint(distance) + stepOn;
            // A drag lift only pulls: whatever else happens, the skis stay on the snow.
            if (LiftLayout.OnSnowAllTheWay(riding.Kind)) position.y = SnowSurface.HeightAt(position.x, position.z);
            rider.CarryTo(position, Mathf.Atan2(flat.x, flat.z) * Mathf.Rad2Deg,
                          tangent * (loop.SpeedAt(distance) * riding.EffectiveRate));
        }
    }
}
