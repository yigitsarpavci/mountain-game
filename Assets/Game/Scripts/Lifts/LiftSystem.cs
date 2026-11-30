using UnityEngine;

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
            gate.y = MountainShape.Height(gate.x, gate.z);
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

        // The words on screen are only put together again when they would read differently.
        const string RideDrag = "P: içeriden / dışarıdan gör  •  fare: etrafa bak  •  Shift: hızlandır  •  F: bırak  •  Z: hemen var";
        const string RideHanging = "P: içeriden / dışarıdan gör  •  fare: etrafa bak  •  Shift: hızlandır  •  Z veya F: hemen var";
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

        /// <summary>The station the rider is standing at. Only the gondola carries people down.</summary>
        public bool FindStation(out LiftLine found, out bool fromTop)
        {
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
            rider.HoldingForLift = (waiting && !LiftLayout.OnSnowAllTheWay(waiting.Kind)) || (riding && !LiftLayout.OnSnowAllTheWay(riding.Kind));
            rider.BarAmount = riding && !boardingCabin ? riding.BarLowered(carrier) : 0f;
            if (riding) { UpdateRide(); return; }
            if (waiting) { UpdateWait(); return; }

            Prompt = "";
            if (rider.Crashed || rider.Busy) return;
            if (!FindStation(out var line, out bool fromTop)) return;
            if (rider.IsDriving || rider.Kind == MoveKind.Sled)
            {
                bool sled = rider.Kind == MoveKind.Sled;
                if (NewWords(line, sled ? -1 : -2))
                    promptText = $"{line.Title}: binmek için önce {(sled ? "kızaktan" : "araçtan")} in";
                Prompt = promptText;
                return;
            }
            if (NewWords(line, fromTop ? -3 : -4))
                promptText = $"F: {line.Title} ile {(fromTop ? "aşağı in" : "yukarı çık")}  •  Z: {(fromTop ? "vadiye" : "tepeye")} ışınlan";
            Prompt = promptText;
            if (LiftInput.BoardPressed()) Board(line, fromTop);
            else if (LiftInput.TeleportPressed()) Teleport(line, fromTop);
        }

        void UpdateWait()
        {
            float seconds = waiting.SecondsUntil(downward ? waiting.Loop.BoardDown : waiting.Loop.BoardUp);
            if (walkingToChair)
            {
                if (NewWords(waiting, -5)) promptText = $"{waiting.Title}: biniş yerine geçiliyor  •  Z: beklemeden ışınlan";
                Prompt = promptText;
                if (LiftInput.TeleportPressed())
                {
                    var from = waiting;
                    CancelBoarding();
                    Teleport(from, downward);
                }
                return;
            }
            int whole = Mathf.CeilToInt(seconds);
            if (NewWords(waiting, whole))
                promptText = $"{waiting.Title}: sıradaki {whole} saniye sonra geliyor  •  F: vazgeç  •  Z: beklemeden ışınlan";
            Prompt = promptText;
            if (rider.Crashed || rider.IsDriving || !Near(rider.transform.position, GateAt(waiting, downward), WaitReach)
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
            waiting = null;
            if (!walkingToChair) return;
            walkingToChair = false;
            rider.EndCarry();
        }

        float BoardPoint => downward ? waiting.Loop.BoardDown : waiting.Loop.BoardUp;

        /// <summary>Leaves the gate for the loading line, in good time for the next chair.</summary>
        void StartWalkToChair(float seconds)
        {
            walkingToChair = true;
            walkTimer = 0f;
            walkLength = Mathf.Max(0.6f, seconds);
            walkFrom = rider.Body.position;
            walkFromHeading = rider.Heading;
            rider.BeginCarry(waiting.Kind);
            rider.SetBoarding(true, false);
            view.LookAhead();
        }

        void WalkToChair(float dt)
        {
            if (!rider.Carried)         // left with R or a station key
            {
                walkingToChair = false;
                waiting = null;
                return;
            }
            walkTimer += dt;
            var spot = waiting.SeatAt(BoardPoint);
            var forward = waiting.Loop.HeadingAt(BoardPoint);
            // Most of the time to walk there; the rest to stand ready, looking ahead.
            float there = Mathf.SmoothStep(0f, 1f, walkTimer / (walkLength * 0.72f));
            var position = Vector3.Lerp(walkFrom, spot, there);
            // Feet stay on the snow all the way; only sitting down takes them up to the seat's height.
            float onSnow = MountainShape.Height(position.x, position.z);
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
            Prompt = snow ? RideDrag : RideHanging;
            riding.Rate = !boardingCabin && LiftInput.Hurry() ? HurryFactor : 1f;
            if (LiftInput.ViewPressed())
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
            if (riding || walkingToChair || rider.IsDriving || rider.Crashed || rider.Kind == MoveKind.Sled) return;
            waiting = line;
            downward = fromTop;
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
            p.y = MountainShape.Height(p.x, p.z) + 0.1f;
            var face = downward ? -direction : direction;
            return (p, Mathf.Atan2(face.x, face.z) * Mathf.Rad2Deg);
        }

        void Arrive()
        {
            boardingCabin = false;
            var (position, heading) = Exit(riding.lift, downward);
            Finish();
            rider.EndCarry();
            rider.PlaceAt(position, heading);
        }

        /// <summary>Lets go of a drag lift part way up: carry on from right there.</summary>
        public void LetGo()
        {
            Finish();
            rider.EndCarry(keepVelocity: true);
        }

        void Finish()
        {
            boardingCabin = false;
            riding.Rate = 1f;
            riding.SetPassenger(-1, null);
            riding = null;
            view.FirstPerson = false;
            view.LookAhead();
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
                if (arrived >= 0)
                {
                    // Checked again here: the rider may have travelled away since the last frame.
                    // Chairlifts require walking out first so a skipped chair doesn't pull through the fence.
                    if (walkingToChair || (waiting.Kind != LiftKind.Chair && !rider.Crashed && !rider.IsDriving && Near(rider.transform.position, GateAt(waiting, downward), WaitReach)))
                        StepAboard(arrived);
                    else if (waiting.Kind != LiftKind.Chair) waiting = null;
                }
                else if (!walkingToChair && waiting.Kind == LiftKind.Chair && !rider.Crashed && !rider.IsDriving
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
            carrier = index;
            Progress = 0f;
            var onCarrier = RiderPoint(riding.DistanceOf(carrier, riding.Clock));
            stepOn = rider.Body.position - onCarrier;
            bool walked = walkingToChair;
            walkingToChair = false;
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
                view.LookAhead();
                return;
            }
            riding.SetPassenger(carrier, rider.transform);
            view.FirstPerson = !LiftLayout.OnSnowAllTheWay(riding.Kind);
            view.LookAhead();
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
            view.FirstPerson = true;
            view.LookAhead();
        }

        Vector3 RiderPoint(float distance)
        {
            var p = riding.Loop.Path.PointAt(distance) + Vector3.down * LiftLayout.DropFor(riding.Kind)
                    + LiftLayout.BesideRope(riding.Kind, riding.Loop.HeadingAt(distance));
            if (LiftLayout.OnSnowAllTheWay(riding.Kind)) p.y = MountainShape.Height(p.x, p.z);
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
            if (LiftLayout.OnSnowAllTheWay(riding.Kind)) position.y = MountainShape.Height(position.x, position.z);
            rider.CarryTo(position, Mathf.Atan2(flat.x, flat.z) * Mathf.Rad2Deg,
                          tangent * (loop.SpeedAt(distance) * riding.Rate));
        }
    }
}
