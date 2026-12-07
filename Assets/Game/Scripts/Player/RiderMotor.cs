using System.Collections.Generic;
using UnityEngine;

namespace Mountain
{
    /// <summary>Where skis or a board travel while their owner walks.</summary>
    public enum CarryStyle { Hand, Back, Hidden }

    /// <summary>
    /// The character's body: finds the ground, runs the active movement mode,
    /// handles jumping, landing, crashing and respawning.
    /// </summary>
    [DefaultExecutionOrder(-20)]    // turns the visual before the animator places feet through it
    [RequireComponent(typeof(Rigidbody), typeof(CapsuleCollider), typeof(KeyboardInputReader))]
    public class RiderMotor : MonoBehaviour
    {
        const float MaxRideChangeSpeed = 3f;
        public const float TrickRunUp = 4f;     // m/s needed at take-off for a trick to score

        public SkiSettings ski = new SkiSettings();
        public SkiSettings board = SkiSettings.Snowboard();
        public SkiSettings sledge = SkiSettings.Sled();
        public LayerMask groundMask = ~0;
        public Transform visual;

        public Rigidbody Body { get; private set; }
        public float Heading { get; set; }          // yaw in degrees, 0 = downhill (+z)
        public bool Grounded { get; private set; }
        public Vector3 GroundNormal { get; private set; } = Vector3.up;
        public bool Crashed => Fall.Active;
        /// <summary>The fall going on, if there is one: the tumble, what came off and the getting up.</summary>
        public RiderFall Fall { get; } = new RiderFall();
        public float CrashSpeed { get; private set; }
        /// <summary>Raised when part of a falling body strikes something: where, and how hard (m/s).</summary>
        public event System.Action<Vector3, float> BodyHit;
        VehicleJolt jolt;
        /// <summary>How a knock to a vehicle throws its driver's trunk about, in the rider's space.</summary>
        public Vector3 JoltLag => new(-jolt.Roll * 0.005f, 0f, jolt.Pitch * 0.006f);
        public Collider GroundCollider { get; private set; }
        public MoveKind Kind => mode?.Kind ?? MoveKind.Walk;
        public bool IsSkiing => Kind == MoveKind.Ski;
        /// <summary>Standing on skis or a snowboard.</summary>
        public bool IsSliding => Kind is MoveKind.Ski or MoveKind.Snowboard or MoveKind.Sled;
        public SkiSettings ActiveSettings => Kind == MoveKind.Snowboard ? board : Kind == MoveKind.Sled ? sledge : ski;
        public float Throttle { get; set; }
        public bool Climbing { get; set; }
        public bool IsDriving => Kind is MoveKind.Atv or MoveKind.Car or MoveKind.Snowmobile or MoveKind.Horse;
        /// <summary>The speed-riding wing: only with skis on.</summary>
        public bool WingOpen { get; private set; }
        /// <summary>Flying the wingsuit: off a summit or a jump, faster and lower than the wing.</summary>
        public bool Wingsuit { get; private set; }
        /// <summary>The time the wingsuit was last opened (for the HUD).</summary>
        public float WingsuitSince { get; private set; }
        /// <summary>Seconds of rocket left in the wingsuit's motor (Shift); refilled on the ground.</summary>
        public float RocketFuel = WingsuitPhysics.RocketSeconds;
        public bool Rocketing;
        public const float TakeOffSpeed = 9f;
        /// <summary>Flying: how far wing and rider are banked into the turn, degrees (positive = right).</summary>
        public float FlightBank { get; set; }
        /// <summary>Flying: the rider's swing under the wing, degrees (positive = feet forward, as when the wing slows).</summary>
        public float FlightPitch { get; set; }
        /// <summary>Rates of change of the two swings, for their pendulum motion.</summary>
        public float FlightBankRate { get; set; }
        public float FlightPitchRate { get; set; }
        /// <summary>Skis or board that have been taken off and are carried (Walk = nothing).</summary>
        public MoveKind StoredGear { get; private set; } = MoveKind.Ski;
        public CarryStyle Carrying
        {
            get => carrying ??= (CarryStyle)Mathf.Clamp(PlayerPrefs.GetInt(CarryKey, (int)CarryStyle.Back), 0, 2);
            set => carrying = value;
        }
        CarryStyle? carrying;
        const string CarryKey = "mountain.carry";
        public bool CarryOnBack => Carrying == CarryStyle.Back;

        /// <summary>Hand, back, out of sight, and round again; remembered between games.</summary>
        public void NextCarryStyle()
        {
            Carrying = (CarryStyle)(((int)Carrying + 1) % 3);
            PlayerPrefs.SetInt(CarryKey, (int)Carrying);
            var village = GetComponent<InteractionSystem>();
            if (!village) return;
            string gear = StoredGear == MoveKind.Snowboard ? "Snowboard" : "Kayaklar";
            village.Say(Carrying == CarryStyle.Hand ? gear + ": elde taşınıyor" : Carrying == CarryStyle.Back ? gear + ": sırtta taşınıyor" : gear + ": gizli");
        }
        /// <summary>Riding a lift: the lift moves the rider.</summary>
        public bool Carried { get; private set; }
        public LiftKind CarriedBy { get; private set; }
        public bool InCabin => Carried && CarriedBy == LiftKind.Gondola;
        /// <summary>On a seat: a lift cabin or chair, or a seat somewhere in the village.</summary>
        public bool Seated => Sitting || (Carried && !LiftLayout.OnSnowAllTheWay(CarriedBy) && (!Boarding || sittingDown));
        /// <summary>On the way from a lift gate into a chair or cabin.</summary>
        public bool Boarding { get; private set; }
        bool sittingDown;
        /// <summary>Waiting for or riding a chair or cabin: skis that are off are held in the hand.</summary>
        public bool HoldingForLift { get; set; }
        /// <summary>0..1, how far down the safety bar of the chair being ridden is.</summary>
        public float BarAmount { get; set; }
        /// <summary>Sharing a lift: how far from the carrier's middle this rider is, and which side of a T-bar (-1, 1; 0 alone).</summary>
        public Vector3 LiftSeat { get; set; }
        public float DragSide { get; set; }

        public void SetBoarding(bool walking, bool sitting)
        {
            Boarding = walking && Carried;
            sittingDown = sitting;
        }
        public bool Sitting { get; private set; }
        /// <summary>Doing something that stops the ordinary keys, like sitting at a table.</summary>
        public bool Busy => Sitting;
        public string ModeName => mode.DisplayName;
        public float SpeedKmh => Body.linearVelocity.magnitude * 3.6f;
        public float LastAirTime { get; private set; }
        internal float LastLandingImpact { get; set; }
        public float LaunchSpeed => takeOffSpeed;
        /// <summary>Raised when the rider comes down from the air, with the speed into the snow.</summary>
        public event System.Action<float> Landed;

        // State of the current movement; written by the modes, read by animation, camera and HUD.
        public float Edge { get; set; }             // -1..1, how far the skis are tipped
        public float YawRate { get; set; }          // deg/s
        public float Tuck { get; set; }             // 0 upright .. 1 aerodynamic crouch
        public float SlipSpeed { get; set; }        // sideways sliding, m/s
        public float LegCompression { get; set; }   // m the legs are currently compressed (written by RiderAnimator)
        public bool Braking { get; set; }
        public bool Pushing { get; set; }
        PushStroker stroker;
        /// <summary>The push stroke under way on snow: its phase drives both the thrust and the drawing.</summary>
        public ref PushStroker Stroker => ref stroker;
        public bool Herringbone { get; set; }
        public float FlipRate { get; set; }         // deg/s in the air (+ forward, - back)
        public float BrakeAmount { get; set; }      // 0..1, how far into a stop
        public float BrakeSide { get; set; } = 1f;  // which way the skis swing when stopping
        public bool Grabbing { get; set; }

        /// <summary>Sliding along a park rail.</summary>
        public bool Grinding => grind != null;
        /// <summary>+1 or -1 while sliding with the skis turned across a rail, otherwise 0.</summary>
        public float RailAcross => grind != null && IsSkiing ? grind.Across : 0f;
        /// <summary>The line being ground, so that skis and board can rest on top of it.</summary>
        public LiftPath RailPath => grind?.Path;
        public float RailHalfWidth => grind != null ? RailLayout.HalfWidth(grind.Kind) : 0f;

        // Set by the weather.
        public Vector3 Wind { get; set; }
        public float SnowFrictionScale { get; set; } = 1f;
        public float SnowHardness { get; set; } = 0.5f;
        /// <summary>The snow under the skis as last felt: ice, softness, grip.</summary>
        public SnowConditions.Feel Snow { get; set; } = new() { Grip = 1f, Friction = 1f };

        /// <summary>What is being eaten, drunk or smoked right now.</summary>
        public Emote Emote { get; private set; }
        public float EmoteTime { get; private set; }

        /// <summary>Only possible with free hands: on foot, or sitting down.</summary>
        public bool StartEmote(Emote emote)
        {
            if (Kind != MoveKind.Walk || Crashed || Carried) return false;
            Emote = emote;
            EmoteTime = 0f;
            return true;
        }

        public void StopEmote() => Emote = Emote.None;

        void TickEmote(float dt)
        {
            if (Emote == Emote.None) return;
            EmoteTime += dt;
            if (EmoteTime > EmoteInfo.Duration(Emote) || Kind != MoveKind.Walk || Crashed || Carried) Emote = Emote.None;
        }

        static int sessionScore;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ClearSessionScore() => sessionScore = PaidScore = 0;

        public TrickTracker Tricks { get; } = new TrickTracker();
        public TrickResult LastTrick { get; private set; }
        public float LastTrickAt { get; private set; } = -100f;
        /// <summary>How many tricks have earned points: a score put back from a save is not one.</summary>
        public int Awards { get; private set; }
        public int Score { get => sessionScore; private set => sessionScore = value; }

        readonly RaycastHit[] groundHits = new RaycastHit[16];
        GrindState grind;
        LiftPath[] rails;
        float grindCooldown;
        Vector3 railOffset;     // how far off the rail the catch was; eased away
        float swivel;           // how far A/D have turned the skis or board on the rail
        readonly Collider[] overlaps = new Collider[16];
        KeyboardInputReader reader;
        CapsuleCollider capsule;
        ILocomotionMode walkMode, skiMode, boardMode, atvMode, carMode, sledMode, sledgeMode, horseMode, mode, modeBeforeLift;
        float bodyRadius;
        Vector3 spawnPoint, lastVelocity, fallFrom, fallTarget;
        Vector3 standUpOffset = new(0f, 0f, 0.45f);
        float spawnHeading, airTime, jumpLock, lastSpeed = -1f, driveAccel, bodyDip, takeOffSpeed, sinceTouch, settleLeft, lastFlipRate;
        readonly SnowGround snow = new();
        RiderAnimator drawnBy;
        bool putDown;           // placed by code and not yet back on the ground

        void Awake()
        {
            Body = GetComponent<Rigidbody>();
            capsule = GetComponent<CapsuleCollider>();
            reader = GetComponent<KeyboardInputReader>();

            // Rotation is controlled by code; all friction is computed by the movement modes.
            Body.freezeRotation = true;
            Body.interpolation = RigidbodyInterpolation.Interpolate;
            Body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            capsule.material = new PhysicsMaterial("RiderSlip")
            {
                dynamicFriction = 0f, staticFriction = 0f, bounciness = 0f,
                frictionCombine = PhysicsMaterialCombine.Minimum,
                bounceCombine = PhysicsMaterialCombine.Minimum
            };

            rails = new LiftPath[RailLayout.Count];
            for (int i = 0; i < rails.Length; i++) rails[i] = RailLayout.Path(i);

            walkMode = new WalkMode();
            skiMode = new SkiMode(ski, MoveKind.Ski, "Kayak");
            boardMode = new SkiMode(board, MoveKind.Snowboard, "Snowboard");
            atvMode = new VehicleMode(VehicleTuning.Atv, MoveKind.Atv, "ATV");
            carMode = new VehicleMode(VehicleTuning.Car, MoveKind.Car, "Araba");
            sledMode = new VehicleMode(VehicleTuning.Snowmobile, MoveKind.Snowmobile, "Kar motoru");
            sledgeMode = new SkiMode(sledge, MoveKind.Sled, "Kızak");
            horseMode = new HorseMode();
            bodyRadius = capsule.radius;
            SetMode(walkMode);

            spawnPoint = Body.position;
            spawnHeading = Heading = transform.eulerAngles.y;
        }

        void FixedUpdate()
        {
            float dt = Time.fixedDeltaTime;
            // How hard a vehicle is speeding up or braking, once per physics step (where speed changes).
            float nowSpeed = Body.linearVelocity.magnitude;
            driveAccel = IsDriving && lastSpeed >= 0f ? (nowSpeed - lastSpeed) / dt : 0f;
            lastSpeed = IsDriving ? nowSpeed : -1f;
            var input = reader.Consume();
            TickEmote(dt);
            if (Sitting)
            {
                Body.linearVelocity = Vector3.zero;
                if (input.JumpPressed) { StandUp(); return; }      // the same press must not also jump
                if (input.ResetPressed || input.StationPressed > 0) StandUp();
                else return;
            }
            if (input.ToggleCarryPressed && Kind == MoveKind.Walk && StoredGear != MoveKind.Walk) NextCarryStyle();
            if (input.StationPressed > 0 && input.StationPressed <= Stations.Count)
            {
                TravelTo(input.StationPressed - 1);
                return;
            }
            if (input.ResetPressed) { Respawn(); return; }
            if (Carried)
            {
                airTime = 0f;
                Grounded = true;
                lastVelocity = Body.linearVelocity;
                return;
            }

            Braking = Pushing = Herringbone = Grabbing = false;
            lastFlipRate = FlipRate;
            FlipRate = 0f;
            grindCooldown -= dt;
            Heading += jolt.Step(dt);
            if (grind != null) { TickGrind(input, dt); lastVelocity = Body.linearVelocity; return; }
            if (TryStartGrind()) { lastVelocity = Body.linearVelocity; return; }
            if (!Crashed) UpdateGround(dt);        // a falling body finds the snow for itself

            if (Crashed)
            {
                TickCrash(dt);
            }
            else
            {
                if (!IndoorArea.At(Body.position))       // nothing is put on or got on indoors
                {
                    if (input.ToggleSkiPressed) Toggle(skiMode);
                    if (input.ToggleSnowboardPressed) Toggle(boardMode);
                    if (input.ToggleAtvPressed) Toggle(atvMode);
                    if (input.ToggleCarPressed) Toggle(carMode);
                    if (input.ToggleSnowmobilePressed) Toggle(sledMode);
                    if (input.ToggleSledPressed) Toggle(sledgeMode);
                    if (input.ToggleHorsePressed) Toggle(horseMode);
                    if (input.ToggleWingPressed && IsSkiing && !Wingsuit && (WingOpen || Grounded || new Vector2(Body.linearVelocity.x, Body.linearVelocity.z).magnitude >= 8f))
                        WingOpen = !WingOpen;
                    if (input.ToggleWingsuitPressed && IsSkiing) ToggleWingsuit();
                    // Space in the suit pulls the canopy: the wing opens and lands you on your skis.
                    else if (Wingsuit && !Grounded && input.JumpPressed) { Wingsuit = false; WingOpen = true; input.JumpPressed = false; }
                }
                mode.Tick(this, input, dt);
                if (!Wingsuit) Rocketing = false;
                if (Grounded) RocketFuel = WingsuitPhysics.RocketSeconds;
                if (Wingsuit && (Grounded || Crashed || !IsSkiing))
                {
                    // Down on the snow in the suit: slow enough is a landing, faster a fall.
                    Wingsuit = false;
                    if (Grounded && !Crashed && !WingsuitPhysics.Survivable(lastVelocity, GroundNormal))
                        Crash(FallCause.HardLanding, lastVelocity.magnitude, GroundNormal, transform.position);
                }
                if (Kind == MoveKind.Sled && !Grounded)
                {
                    // Sleds do not flip, grab or score air tricks.
                    Grabbing = false;
                    Tricks.Reset();
                }
            }

            StayInBounds();
            KeepOutOfStations();
            KeepOutOfRooms();
            lastVelocity = Body.linearVelocity;
        }

        /// <summary>When the safety net was last run into.</summary>
        public float BoundaryHitAt { get; private set; } = -100f;

        /// <summary>The edge of the ski area stops whatever reaches it.</summary>
        void StayInBounds()
        {
            var at = new Vector2(Body.position.x, Body.position.z);
            var inside = MountainShape.Map.Inside(at);
            var over = at - inside;
            if (over.sqrMagnitude < 1e-4f) return;
            var outward = new Vector3(over.x, 0f, over.y).normalized;
            Body.position = new Vector3(inside.x, Body.position.y, inside.y);
            var velocity = Body.linearVelocity;
            float leaving = Vector3.Dot(velocity, outward);
            if (leaving > 0f) Body.linearVelocity = velocity - outward * (leaving * 1.3f);      // the net gives a little back
            BoundaryHitAt = Time.time;
        }

        /// <summary>You walk into a building; skis, boards, wheels and horses stop at the door.</summary>
        void KeepOutOfRooms()
        {
            if (Kind == MoveKind.Walk) return;
            var next = Body.position + Body.linearVelocity * 0.12f;
            var room = IndoorArea.At(next, 0.7f);
            if (!room) return;
            var local = room.transform.InverseTransformPoint(Body.position);
            float halfX = room.size.x * 0.5f + 0.75f, halfZ = room.size.z * 0.5f + 0.75f;
            var outward = Mathf.Abs(local.x) / halfX > Mathf.Abs(local.z) / halfZ
                ? new Vector3(Mathf.Sign(local.x), 0f, 0f) : new Vector3(0f, 0f, Mathf.Sign(local.z));
            if (room.Contains(Body.position, 0.7f))
            {
                if (outward.x != 0f) local.x = outward.x * halfX;
                else local.z = outward.z * halfZ;
                Body.position = room.transform.TransformPoint(local);
            }
            var away = room.transform.TransformDirection(outward);
            float into = Vector3.Dot(Body.linearVelocity, -away);
            if (into > 0f) Body.linearVelocity += away * into;
        }

        List<Vector2[]> fenced;

        /// <summary>
        /// The fences are only so tall: whoever comes over one, flying or off a jump, is
        /// carried back to the nearest edge before the cabins can reach them.
        /// </summary>
        void KeepOutOfStations()
        {
            fenced ??= LiftFence.All();
            var at = new Vector2(Body.position.x, Body.position.z);
            foreach (var area in fenced)
            {
                if (!LiftFence.Contains(area, at, -0.1f)) continue;
                if (Body.position.y - MountainShape.Height(at.x, at.y) > 12f) return;     // well above the cabins' roofs
                var outside = LiftFence.NearestOutside(area, at, 0.5f);
                var push = new Vector3(outside.x - at.x, 0f, outside.y - at.y);
                var next = Body.position + push;
                next.y = Mathf.Max(next.y, MountainShape.Height(next.x, next.z) + 0.05f);
                Body.position = next;
                var inward = -push.normalized;
                float into = Vector3.Dot(Body.linearVelocity, inward);
                if (into > 0f) Body.linearVelocity -= inward * (into * 1.2f);
                return;
            }
        }

        bool TryStartGrind()
        {
            if (!IsSliding || Kind == MoveKind.Sled || WingOpen || Crashed || grindCooldown > 0f) return false;
            for (int i = 0; i < rails.Length; i++)
            {
                var found = GrindState.TryCatch(rails[i], RailLayout.Kind(i), Body.position, Body.linearVelocity);
                if (found == null) continue;
                // Landing on a rail mid-trick: it must be upright, and the jump's tricks count.
                if (Tricks.FlipError > ActiveSettings.flipTolerance) { Crash(FallCause.FlipLanding); return false; }
                if (!Grounded && airTime > 0.35f && takeOffSpeed >= TrickRunUp) Award(Tricks.Evaluate());
                Tricks.Reset();
                Rumble.Shake(0.1f, 0.45f, 0.12f);
                grind = found;
                railOffset = Body.position - found.Position;
                swivel = 0f;
                if (IsSkiing && RailLayout.SkisMustTurnAcross(found.Kind))
                {
                    // Turn whichever way is already closer.
                    float turned = Mathf.DeltaAngle(found.HeadingFor(0f, 0f), Heading);
                    found.Across = turned < 0f ? -1f : 1f;
                }
                else
                {
                    // Straight on, forwards or backwards: whichever they arrived as.
                    swivel = Mathf.DeltaAngle(found.HeadingFor(0f, 0f), Heading);
                    if (IsSkiing) swivel = Mathf.Abs(swivel) > 90f ? 180f : 0f;
                }
                airTime = 0f;
                Body.useGravity = false;
                capsule.enabled = false;
                ResetSlideState();
                MoveOnRail();
                return true;
            }
            return false;
        }

        /// <summary>On a rail: A and D swivel the skis or board, Space pops off.</summary>
        void TickGrind(RiderInput input, float dt)
        {
            if (grind.Across != 0f)
            {
                // Skis across a rail: A and D twist a little either side of square.
                swivel = Mathf.MoveTowards(swivel, input.Steer * 28f, 140f * dt);
                Heading = Mathf.MoveTowardsAngle(Heading, grind.HeadingFor(grind.Across, swivel), 420f * dt);
            }
            else Heading += input.Steer * 190f * dt;
            grind.Step(Quaternion.Euler(0f, Heading, 0f) * Vector3.forward, dt);
            if (input.JumpPressed) { LeaveRail(ActiveSettings.jumpSpeed * 0.8f); return; }
            if (grind.Finished || Mathf.Abs(grind.Speed) < 0.6f) { LeaveRail(0f); return; }
            MoveOnRail();
        }

        void MoveOnRail()
        {
            Grounded = true;
            putDown = false;
            // "Up" leans with the rail, so skis and board lie along its slope instead of
            // staying level and cutting into it.
            GroundNormal = Vector3.ProjectOnPlane(Vector3.up, grind.Path.DirectionAt(grind.Along)).normalized;
            GroundCollider = null;      // the skis rest on the rail, not on the snow below
            // Slide onto the rail over a few frames. Jumping straight onto it in one physics
            // step would register as a huge burst of speed.
            railOffset = Vector3.MoveTowards(railOffset, Vector3.zero, 4.5f * Time.fixedDeltaTime);
            var target = grind.Position + railOffset;
            Body.linearVelocity = (target - Body.position) / Time.fixedDeltaTime;
        }

        void LeaveRail(float pop)
        {
            var velocity = grind.Velocity;
            bool onSkis = IsSkiing;
            // Come off pointing the way you are going (forwards or backwards, whichever is
            // closer), so a slide taken sideways doesn't end in a crash.
            if (velocity.x * velocity.x + velocity.z * velocity.z > 1f)
            {
                float travel = Mathf.Atan2(velocity.x, velocity.z) * Mathf.Rad2Deg;
                // Square across counts as forwards.
                if (Mathf.Abs(Mathf.DeltaAngle(Heading, travel)) > 100f) travel += 180f;
                Heading = travel;
            }
            Award(GrindState.Score(grind.Kind, grind.Distance, grind.MostSideways, onSkis));
            EndGrind();
            Body.linearVelocity = velocity;
            if (pop > 0f) Jump(pop);
            else
            {
                Grounded = false;
                Jumped = true;          // a rail left is a take-off: the air is for tricks
                Tricks.Reset();
                takeOffSpeed = new Vector2(velocity.x, velocity.z).magnitude;
            }
            airTime = 0f;
        }

        void EndGrind()
        {
            if (grind == null) return;
            grind = null;
            grindCooldown = 0.45f;
            Body.useGravity = true;
            capsule.enabled = true;
        }

        void Award(TrickResult trick)
        {
            if (trick.Points <= 0) return;
            LastTrick = trick;
            LastTrickAt = Time.time;
            Awards++;
            Score += trick.Points;
        }

        void ResetSlideState() => Edge = YawRate = Tuck = SlipSpeed = BrakeAmount = 0f;

        /// <summary>Puts skis on straight away, e.g. stepping out of the helicopter.</summary>
        public void PutOnSkis()
        {
            if (!IsSkiing) SetMode(skiMode);
        }

        public bool CanChangeRide() => Grounded && Body.linearVelocity.magnitude < MaxRideChangeSpeed;

        /// <summary>The same key gets on and off; pressing another one swaps rides directly.</summary>
        void Toggle(ILocomotionMode ride)
        {
            if (!CanChangeRide()) return;
            var next = mode == ride ? walkMode : ride;
            float needed = RadiusFor(next.Kind);
            if (needed > bodyRadius + 0.05f && !RoomForRide(needed + 0.05f))
            {
                // Say why, or the key just feels broken.
                FindAnyObjectByType<InteractionSystem>()?.Say("Yeterli alan yok. Ağaç veya duvardan uzaklaşın.");
                return;
            }
            SetMode(next);
        }

        // Never more than half the capsule's height (0.9): a rounder one would reach below
        // the feet and hold the wheels off the snow.
        float RadiusFor(MoveKind kind) => kind switch
        {
            MoveKind.Car => 0.9f,
            MoveKind.Atv or MoveKind.Snowmobile or MoveKind.Horse => 0.65f,
            _ => bodyRadius
        };

        /// <summary>True if the collider belongs to a solid obstacle or barrier that blocks spawning a wider ride.</summary>
        public static bool BlocksRideSpawn(Collider collider) =>
            collider && (collider.GetComponentInParent<Obstacle>() || collider.GetComponentInParent<Barrier>());

        /// <summary>A wider vehicle or horse must not appear inside a tree, rock, wall, fence or fire pit.</summary>
        bool RoomForRide(float radius)
        {
            int count = Physics.OverlapSphereNonAlloc(Body.position + capsule.center, radius, overlaps, groundMask,
                                                      QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
                if (BlocksRideSpawn(overlaps[i])) return false;
            return true;
        }

        public Vector3 ForwardOn(Vector3 normal) =>
            Vector3.ProjectOnPlane(Quaternion.Euler(0f, Heading, 0f) * Vector3.forward, normal).normalized;

        /// <summary>Forgets what the ground was doing, after being moved or carried.</summary>
        void ResetGroundState(bool grounded)
        {
            Grounded = grounded;
            GroundNormal = Vector3.up;
            airTime = jumpLock = takeOffSpeed = 0f;     // the ground is looked for straight away
            putDown = !grounded;
            settleLeft = grounded ? 0f : GroundContact.SettleTime;
            sinceTouch = grounded ? 0f : 1f;
            Jumped = false;         // being put somewhere is not a take-off
        }

        /// <summary>Just left the snow: a jump pressed a moment late still counts.</summary>
        public bool JustLeftSnow => GroundContact.LateJump(Grounded, airTime, jumpLock, putDown) && !Carried && !Grinding;

        /// <summary>
        /// Into the suit: from the snow it is a run and a dive off (the slope must fall away below),
        /// in the air the arms simply go out. Again in the air, the canopy opens instead.
        /// </summary>
        void ToggleWingsuit()
        {
            if (Wingsuit) { Wingsuit = false; if (!Grounded) WingOpen = true; return; }
            if (Crashed || Carried) return;
            WingOpen = false;
            if (Grounded)
            {
                var flat = new Vector3(Body.linearVelocity.x, 0f, Body.linearVelocity.z);
                var ahead = flat.sqrMagnitude > 1f ? flat.normalized : Quaternion.Euler(0f, Heading, 0f) * Vector3.forward;
                // A dive off: well forward and a little up, as from an exit point.
                Body.linearVelocity = ahead * Mathf.Max(flat.magnitude + 8f, 30f) + Vector3.up * 3f;
                Jump(0f);
            }
            Wingsuit = true;
            WingsuitSince = Time.time;
            FlightBank = FlightBankRate = 0f;
        }

        public void Jump(float speed)
        {
            // The legs push away from the slope as much as straight up, and any speed into the
            // snow is spent first, so a hop on a steep pitch doesn't brake you.
            var surface = Grounded ? GroundNormal : Vector3.up;
            var push = Vector3.Slerp(Vector3.up, surface, 0.5f).normalized;
            if (Grounded)
            {
                float into = Vector3.Dot(Body.linearVelocity, surface);
                if (into < 0f) Body.linearVelocity -= surface * into;
            }
            else if (Body.linearVelocity.y < 0f)
                Body.linearVelocity += Vector3.up * -Body.linearVelocity.y * 0.5f;      // a late hop still lifts a little
            // A jump is a take-off: its tricks start here, and count only from a real run-up.
            if (Grounded || JustLeftSnow)
            {
                Tricks.Reset();
                takeOffSpeed = new Vector2(Body.linearVelocity.x, Body.linearVelocity.z).magnitude;
            }
            Body.linearVelocity += push * speed;
            Jumped = true;
            jumpLock = 0.2f;        // don't snap back to "grounded" on the take-off frame
            settleLeft = 0f;
            Grounded = false;
        }

        public void Respawn()
        {
            if (Sitting) StandUp();
            if (Carried) EndCarry();
            CancelFall();
            EndGrind();
            Body.position = spawnPoint;
            Body.linearVelocity = Vector3.zero;
            transform.position = spawnPoint;
            Heading = spawnHeading;
            lastVelocity = Vector3.zero;
            Jumped = false;
            LastTrickAt = -100f;
            ResetGroundState(false);
            ResetMotionState();
            SetMode(walkMode);
        }

        /// <summary>The points you had when you left.</summary>
        public void RestoreScore(int points)
        {
            Score = Mathf.Max(0, points);
            PaidScore = Score;          // those points were paid for when they were won
        }

        /// <summary>How much of the score has already been paid out as snow coins.</summary>
        public static int PaidScore;

        /// <summary>Resets the accumulated score (e.g. when starting a new game).</summary>
        public void ResetScore()
        {
            Score = 0;
            PaidScore = 0;
            LastTrick = default;
            LastTrickAt = -100f;
        }

        /// <summary>Jumps to a station, which also becomes the place R returns to.</summary>
        public void TravelTo(int station)
        {
            (spawnPoint, spawnHeading) = Stations.Get(station);
            // Playing together, each arrives a step along from the others.
            if (Party.Beside() != 0f)
            {
                spawnPoint += Quaternion.Euler(0f, spawnHeading, 0f) * Vector3.right * Party.Beside();
                spawnPoint.y = Mathf.Max(spawnPoint.y, MountainShape.Height(spawnPoint.x, spawnPoint.z) + 0.1f);
            }
            Respawn();
        }

        /// <summary>Local offset to step clear of a seat when standing up.</summary>
        public static Vector3 StandUpOffsetFor(PlaceKind kind) => kind switch
        {
            PlaceKind.CasinoSeat => new Vector3(0f, 0f, -0.55f),
            PlaceKind.CafeSeat => new Vector3(0.55f, 0f, 0f),
            _ => new Vector3(0f, 0f, 0.45f)
        };

        /// <summary>Sits down on a seat at a place, facing a direction.</summary>
        public void SitDown(Vector3 seatFeet, float heading, Vector3? standUpLocalOffset = null)
        {
            if (Carried || Crashed || IsDriving) return;
            if (IsSliding) SetMode(walkMode);
            PlaceAt(seatFeet, heading);
            standUpOffset = standUpLocalOffset ?? StandUpOffsetFor(PlaceKind.Seat);
            Sitting = true;
            Grounded = true;
            GroundNormal = Vector3.up;
            Body.useGravity = false;
            capsule.enabled = false;
        }

        public void StandUp()
        {
            if (!Sitting) return;
            Sitting = false;
            Body.useGravity = true;
            capsule.enabled = true;
            // Step clear of the seat without passing through its backrest or table.
            PlaceAt(Body.position + Quaternion.Euler(0f, Heading, 0f) * standUpOffset + Vector3.up * 0.05f, Heading);
        }

        public void BeginCarry(LiftKind kind)
        {
            EndGrind();
            Carried = true;
            CarriedBy = kind;
            modeBeforeLift = mode;
            CancelFall();
            // In a cabin the skis come off. On a chair they stay as they are: on the feet if you
            // skied up, in the hand if you walked. A drag lift needs them on.
            if (kind == LiftKind.Gondola) SetMode(walkMode);
            else if (Kind == MoveKind.Sled || (!IsSliding && LiftLayout.OnSnowAllTheWay(kind))) SetMode(StoredGear == MoveKind.Snowboard ? boardMode : skiMode);
            ResetMotionState();     // nothing from the moment of boarding may carry over
            Body.useGravity = false;
            capsule.enabled = false;
        }

        public void CarryTo(Vector3 position, float heading, Vector3 velocity)
        {
            if (!Carried) return;
            Heading = heading;
            if ((position - Body.position).sqrMagnitude > 9f)
            {
                Body.position = position;
                transform.position = position;
                Body.linearVelocity = Vector3.zero;
            }
            else
            {
                Body.linearVelocity = (position - Body.position) / Time.fixedDeltaTime;
            }

            if (!LiftLayout.OnSnowAllTheWay(CarriedBy))
            {
                GroundNormal = Vector3.up;
                GroundCollider = null;
            }
            else
            {
                GroundNormal = MountainShape.Normal(position.x, position.z);
                if (SnowSurface.Raycast(position + Vector3.up * 2f, Vector3.down, out var hit, 6f))
                    GroundCollider = hit.collider;
            }
        }

        public void EndCarry(bool keepVelocity = false)
        {
            if (!Carried) return;
            var by = CarriedBy;
            var preserved = keepVelocity ? Vector3.ClampMagnitude(Body.linearVelocity, LiftLayout.Speed(by)) : Vector3.zero;
            Carried = false;
            Boarding = sittingDown = false;
            ResetGroundState(keepVelocity && LiftLayout.OnSnowAllTheWay(by));
            Body.useGravity = true;
            capsule.enabled = true;
            Body.linearVelocity = lastVelocity = preserved;
            if (by == LiftKind.Gondola) SetMode(modeBeforeLift);     // skis go back on
        }

        /// <summary>Moves the rider somewhere, keeping skis or board as they are.</summary>
        public void PlaceAt(Vector3 position, float heading)
        {
            if (Carried) EndCarry();
            if (CancelFall()) SetMode(walkMode);
            EndGrind();
            Body.position = position;
            transform.position = position;
            Body.linearVelocity = lastVelocity = Vector3.zero;
            Heading = heading;
            ResetGroundState(false);
            Tricks.Reset();
        }

        /// <summary>Knocks the rider down. What kind of fall it is follows from how they were moving.</summary>
        public void Crash() => Crash(FallCause.Auto);

        public void Crash(FallCause cause, float impact = 0f, Vector3 hitNormal = default, Vector3 hitPoint = default)
        {
            if (Crashed) return;
            EndGrind();
            Rumble.Shake(0.8f, 0.5f, 0.45f);
            var velocity = lastVelocity;        // from before whatever stopped them
            CrashSpeed = new Vector2(velocity.x, velocity.z).magnitude;
            var start = new FallStart
            {
                Kind = Kind,
                Cause = cause,
                Position = Body.position,
                Frame = Quaternion.Euler(0f, Heading, 0f),
                Velocity = velocity,
                YawRate = YawRate,
                FlipRate = FlipRate != 0f ? FlipRate : lastFlipRate,
                FlipError = Mathf.DeltaAngle(0f, Tricks.Flip),
                Impact = impact,
                HitNormal = hitNormal,
                HitPoint = hitPoint,
                Seed = Random.Range(int.MinValue, int.MaxValue)
            };
            var pose = StandingPose();
            if (Kind is MoveKind.Horse or MoveKind.Sled) capsule.radius = bodyRadius;
            snow.Use(Body.position, Grounded, groundMask, capsule);
            Fall.Begin(pose, start, snow);
            fallFrom = fallTarget = Body.position;
            Body.useGravity = false;        // the fall says where the body goes
            ResetMotionState();
        }

        /// <summary>How the rider is drawn right now, in the world: where a fall starts from.</summary>
        RiderPose StandingPose()
        {
            if (!drawnBy) drawnBy = GetComponent<RiderAnimator>();
            if (drawnBy && drawnBy.TryWorldPose(Body.position, out var drawn)) return drawn;
            var p = RiderPoser.Compute(new PoseInput { Skiing = IsSkiing, Board = Kind == MoveKind.Snowboard });
            var turn = Quaternion.Euler(0f, Heading, 0f);
            Vector3 W(Vector3 v) => Body.position + turn * v;
            p.Hip = W(p.Hip); p.Chest = W(p.Chest); p.Head = W(p.Head);
            p.HipL = W(p.HipL); p.HipR = W(p.HipR); p.KneeL = W(p.KneeL); p.KneeR = W(p.KneeR);
            p.FootL = W(p.FootL); p.FootR = W(p.FootR); p.ShoulderL = W(p.ShoulderL); p.ShoulderR = W(p.ShoulderR);
            p.ElbowL = W(p.ElbowL); p.ElbowR = W(p.ElbowR); p.HandL = W(p.HandL); p.HandR = W(p.HandR);
            return p;
        }

        /// <summary>Stops a fall at once, because the rider is being put somewhere else.</summary>
        bool CancelFall()
        {
            if (!Crashed) return false;
            Fall.Cancel();
            Body.useGravity = true;
            capsule.radius = RadiusFor(Kind);
            return true;
        }

                void SetMode(ILocomotionMode next)
        {
            // Whatever was under the feet comes along; putting gear on empties the hands.
            if (next.Kind is MoveKind.Ski or MoveKind.Snowboard) StoredGear = MoveKind.Walk;
            else if (mode != null && mode.Kind is MoveKind.Ski or MoveKind.Snowboard) StoredGear = mode.Kind;
            mode = next;
            // Vehicles and horses are wider than a person. The capsule's base stays where it is.
            capsule.radius = RadiusFor(next.Kind);
            ResetMotionState();
        }

        void ResetMotionState()
        {
            Edge = YawRate = Tuck = SlipSpeed = LegCompression = Throttle = BrakeAmount = LastLandingImpact = 0f;
            Climbing = false;
            WingOpen = false;
            Wingsuit = false;
            Rocketing = false;      // a fall or a mode change must not leave the motor lit
            FlightBank = FlightPitch = FlightBankRate = FlightPitchRate = 0f;
            stroker.Reset();
            Braking = Pushing = Herringbone = Grabbing = false;
            FlipRate = lastFlipRate = 0f;
            jolt = default;
            Tricks.Reset();
        }

        void UpdateGround(float dt)
        {
            jumpLock -= dt;
            bool wasGrounded = Grounded;

            float radius = capsule.radius * 0.9f;
            Vector3 origin = Body.position + capsule.center;
            float reach = capsule.height * 0.5f - radius + 0.55f;
            Grounded = false;
            sinceTouch += dt;
            bool settling = settleLeft > 0f;
            settleLeft -= dt;

            if (jumpLock <= 0f)
            {
                var found = Vector3.up;
                Collider under = null;
                float gap = float.MaxValue;
                int count = Physics.SphereCastNonAlloc(origin, radius, Vector3.down, groundHits, reach, groundMask,
                                                       QueryTriggerInteraction.Ignore);
                float nearest = float.MaxValue;
                for (int i = 0; i < count; i++)
                {
                    var hit = groundHits[i];
                    if (hit.collider == capsule || hit.distance <= 0f || hit.distance >= nearest) continue;
                    if (hit.collider.GetComponentInParent<Obstacle>() || hit.collider.GetComponentInParent<Barrier>()) continue;
                    if (hit.normal.y < 0.4f) continue;     // too steep to stand on
                    nearest = hit.distance;
                    found = hit.normal;
                    under = hit.collider;
                    // How far the feet are above resting on it. On a slope a round-ended body
                    // naturally sits a little above the point straight below it.
                    float resting = capsule.height * 0.5f - capsule.radius + (capsule.radius - radius) / Mathf.Max(0.4f, hit.normal.y);
                    gap = (hit.distance - resting) * hit.normal.y;       // straight out from the slope
                }
                if (under)
                {
                    float leaving = Vector3.Dot(Body.linearVelocity, found);
                    if (GroundContact.Counts(Kind, gap, leaving, sinceTouch, wasGrounded, settling))
                    {
                        putDown = false;
                        GroundNormal = found;
                        GroundCollider = under;
                        Grounded = true;
                        if (gap <= GroundContact.Touch(Kind))
                        {
                            sinceTouch = 0f;
                            settleLeft = 0f;
                        }
                    }
                }
            }

            if (!Grounded)
            {
                if (wasGrounded)
                {
                    Tricks.Reset();     // take-off: a new jump starts
                    // A trick only counts from a real run-up, not from a hop on the spot.
                    takeOffSpeed = new Vector2(lastVelocity.x, lastVelocity.z).magnitude;
                }
                airTime += dt;
                GroundNormal = Vector3.up;
                return;
            }

            if (!wasGrounded)
            {
                LastAirTime = airTime;
                float impact = Mathf.Max(0f, -Vector3.Dot(lastVelocity, GroundNormal));
                if (airTime > 0.2f) Landed?.Invoke(impact);
                if (airTime > 0.4f && impact > 6f) Rumble.Shake(Mathf.InverseLerp(6f, 14f, impact) * 0.6f, 0.2f, 0.15f);
                if (!Crashed)
                {
                    if (IsSliding) Land();
                    else if (airTime > 0.35f)
                    {
                        float limit = Kind == MoveKind.Walk ? 6.5f : Kind == MoveKind.Horse ? 9.5f : 12.5f;
                        if (IsDriving && Kind != MoveKind.Horse)
                        {
                            if (impact > 4f)
                                jolt.Land(impact, Vector3.Dot(GroundNormal, Quaternion.Euler(0f, Heading, 0f) * Vector3.right), Random.value);
                            if (impact > limit) Body.linearVelocity *= 0.25f;
                        }
                        else if (impact > limit) Crash(FallCause.HardLanding, impact);
                    }
                }
            }
            airTime = 0f;
            Jumped = false;
        }

        void Land()
        {
            bool realJump = LastAirTime > 0.35f;
            bool upsideDown = Tricks.FlipError > ActiveSettings.flipTolerance;

            // lastVelocity is from before the physics engine absorbed the impact.
            float impact = Mathf.Max(0f, -Vector3.Dot(lastVelocity, GroundNormal));
            var skiForward = Quaternion.Euler(0f, Heading, 0f) * Vector3.forward;
            float misalignment = SkiPhysics.Misalignment(skiForward, lastVelocity);

            if (upsideDown || (realJump && SkiPhysics.IsCrashLanding(ActiveSettings, misalignment, lastVelocity.magnitude, impact, Jumped, LastAirTime)))
            {
                // Short or long on a flip, flattened by the drop, or an edge caught sideways.
                Crash(upsideDown ? FallCause.FlipLanding
                      : impact > ActiveSettings.crashImpact ? FallCause.HardLanding : FallCause.CaughtEdge, impact);
                return;
            }

            if (realJump)
            {
                if (takeOffSpeed >= TrickRunUp) Award(Tricks.Evaluate());
            }
            Tricks.Reset();
            AbsorbLanding(impact, misalignment);
        }

        /// <summary>
        /// Legs and snow soak up the drop, and that costs a little speed: landing aligned on the
        /// steep part of a landing hill keeps it all, coming down hard or crooked scrubs momentum.
        /// </summary>
        void AbsorbLanding(float impact, float misalignment)
        {
            LastLandingImpact = impact;
            var velocity = Body.linearVelocity;
            // Legs and snow absorb residual contact rebound so landings stick instead of skipping.
            float rebound = Vector3.Dot(velocity, GroundNormal);
            if (rebound > 0f && impact > 1.2f)
            {
                float damp = Mathf.InverseLerp(1.2f, 5f, impact) * 0.85f;
                velocity -= GroundNormal * (rebound * damp);
                Body.linearVelocity = velocity;
            }

            var along = Vector3.ProjectOnPlane(velocity, GroundNormal);
            float speed = along.magnitude;
            if (speed < 1e-3f) return;
            float soft = Mathf.Max(MountainShape.Powder(Body.position.x, Body.position.z), Snow.Soft);
            float loss = SkiPhysics.LandingSpeedLoss(ActiveSettings, impact, misalignment, speed, soft);
            if (loss <= 0f) return;
            Body.linearVelocity = velocity - along * (Mathf.Min(loss, speed) / speed);
        }

        /// <summary>Whether this time in the air began with a jump (the key, a lip popped, a rail left).</summary>
        public bool Jumped { get; private set; }

        /// <summary>
        /// A fall moves the rider: its rigidbody is sent after the tumbling body, so trees,
        /// walls, fences and the net at the edge still hold it, and the fall is told when they do.
        /// </summary>
        void TickCrash(float dt)
        {
            var held = Body.position - fallTarget;
            var asked = fallTarget - fallFrom;
            held.y = asked.y = 0f;
            if (held.sqrMagnitude > Mathf.Max(0.0025f, asked.sqrMagnitude * 0.09f) && Vector3.Dot(held, asked) <= 1e-5f)
                Fall.Block(held);

            Fall.Step(dt);
            if (!Fall.GettingUp)
                for (int i = 0; i < Fall.Ragdoll.ImpactCount; i++)
                {
                    var hit = Fall.Ragdoll.Impact(i);
                    BodyHit?.Invoke(hit.Point, hit.Speed);
                }
            else Heading = Fall.Heading;
            GroundNormal = Fall.GroundNormal;
            GroundCollider = snow.Under;
            if (!Fall.Active)
            {
                EndFall();
                return;
            }
            Grounded = Fall.Touching;
            airTime = 0f;
            var target = Fall.Root;
            // Just clear of the snow: a round-ended body rests a little high on a slope.
            target.y += capsule.radius * (1f / Mathf.Max(0.5f, Fall.GroundNormal.y) - 1f) + 0.03f;
            fallFrom = Body.position;
            fallTarget = target;
            Body.linearVelocity = Vector3.ClampMagnitude((target - Body.position) / dt, 60f);
        }

        void EndFall()
        {
            var normal = GroundNormal;
            Heading = Fall.Heading;
            if (!Fall.KeptGear) SetMode(walkMode);
            else
            {
                capsule.radius = RadiusFor(Kind);
                ResetMotionState();
            }
            Body.useGravity = true;
            Body.linearVelocity = Vector3.zero;
            ResetGroundState(true);
            GroundNormal = normal;
        }

        /// <summary>
        /// The snow under a falling body. Rays find the surface that is really drawn; away
        /// from it the mountain's own height will do, and on a floor or deck, a level plane.
        /// </summary>
        class SnowGround : IFallGround
        {
            bool level;
            float height;
            LayerMask mask;
            Collider riderCapsule;
            readonly RaycastHit[] hits = new RaycastHit[8];
            public Collider Under { get; private set; }

            public void Use(Vector3 feet, bool standing, LayerMask groundMask, Collider self)
            {
                Under = null;
                height = feet.y;
                mask = groundMask;
                riderCapsule = self;
                level = standing && feet.y - MountainShape.Height(feet.x, feet.z) > 0.6f;
            }

            public void Sample(Vector3 at, out float y, out Vector3 normal)
            {
                if (level)
                {
                    // Hold the deck/floor height only while solid ground remains underneath.
                    int count = Physics.RaycastNonAlloc(new Vector3(at.x, height + 1.5f, at.z), Vector3.down, hits, 2.5f, mask,
                                                        QueryTriggerInteraction.Ignore);
                    float best = float.MaxValue;
                    Collider found = null;
                    for (int i = 0; i < count; i++)
                    {
                        var h = hits[i];
                        if (h.collider == riderCapsule || h.distance >= best) continue;
                        if (h.collider.GetComponentInParent<Obstacle>() || h.collider.GetComponentInParent<Barrier>()) continue;
                        if (h.normal.y < 0.4f) continue;
                        if (Mathf.Abs(h.point.y - height) <= 0.6f)
                        {
                            best = h.distance;
                            found = h.collider;
                        }
                    }
                    if (found)
                    {
                        Under = found;
                        y = height;
                        normal = Vector3.up;
                        return;
                    }
                }
                if (SnowSurface.Raycast(new Vector3(at.x, at.y + 2.5f, at.z), Vector3.down, out var hit, 14f))
                {
                    Under = hit.collider;
                    y = hit.point.y;
                    normal = hit.normal;
                    return;
                }
                y = MountainShape.Height(at.x, at.z);
                normal = MountainShape.Normal(at.x, at.z);
            }
        }

        void OnCollisionEnter(Collision collision)
        {
            if (Crashed || Kind == MoveKind.Walk || !collision.collider.GetComponentInParent<Obstacle>()) return;
            float hitSpeed = collision.relativeVelocity.magnitude;
            var contact = collision.GetContact(0);
            if (IsDriving && Kind != MoveKind.Horse)
            {
                VehicleHit(contact.normal, contact.point, hitSpeed);
                return;
            }
            float limit = Kind == MoveKind.Horse ? 9.5f : ActiveSettings.crashObstacleSpeed;
            if (hitSpeed > limit) Crash(FallCause.HitObstacle, 0f, contact.normal, contact.point);
        }

        /// <summary>A vehicle takes a tree or a rock on the body: it stays under you, but each knock is its own.</summary>
        void VehicleHit(Vector3 normal, Vector3 point, float speed)
        {
            if (speed < 1.5f) return;
            var away = new Vector3(normal.x, 0f, normal.z).normalized;
            var travel = new Vector3(lastVelocity.x, 0f, lastVelocity.z).normalized;
            var turn = Quaternion.Euler(0f, Heading, 0f);
            jolt.Hit(Quaternion.Inverse(turn) * away, speed, Vector3.Dot(point - Body.position, turn * Vector3.right), Random.value);
            if (speed <= 4f) return;
            // Square on, it nearly stops and rebounds; a glancing blow keeps much of its speed.
            float square = Mathf.Clamp01(-Vector3.Dot(travel, away));
            Body.linearVelocity = Body.linearVelocity * Mathf.Lerp(0.55f, 0.12f, square)
                                  + away * Mathf.Min(3.5f, speed * 0.18f * square);
        }

        /// <summary>
        /// Which way "up" the body is drawn. Skis, wheels and hooves lie along the slope, but
        /// someone on foot stands upright on a hillside (leaning in only a little, more when
        /// climbing): their feet find the snow by themselves.
        /// </summary>
        public static Vector3 BodyUp(MoveKind kind, Vector3 ground, bool climbing, bool crashed) =>
            kind == MoveKind.Walk && !crashed ? Vector3.Slerp(Vector3.up, ground, climbing ? 0.4f : 0.12f) : ground;

        void LateUpdate()
        {
            if (!visual) return;
            var up = Grounded ? GroundNormal : Vector3.up;
            up = BodyUp(Kind, up, Climbing, Crashed);
            var target = Quaternion.LookRotation(ForwardOn(up), up);
            if (!Grounded && IsSliding && !Crashed && !Carried && Body)
            {
                // In the air the body keeps some of the line of its flight instead of
                // snapping level the instant the skis leave the lip.
                var flight = Wingsuit ? Body.linearVelocity - Wind : Body.linearVelocity;
                float pitch = Mathf.Atan2(flight.y, Mathf.Max(3f, new Vector2(flight.x, flight.z).magnitude)) * Mathf.Rad2Deg;
                target = Quaternion.Euler(Mathf.Clamp(-pitch * 0.55f, -25f, 30f), Heading, 0f);
                // In the suit the body lies out along its flight, belly to the air, banked into the turn.
                if (Wingsuit)
                {
                    float prone = Mathf.Clamp(78f - pitch * 0.6f, 60f, 105f);
                    target = Quaternion.Euler(prone, Heading, -FlightBank);
                }
            }
            bool vehicleAir = !Grounded && IsDriving && Kind != MoveKind.Horse && !Crashed && !Carried && Body;
            if (vehicleAir) target = VehicleAirAttitude();
            if (Grinding)
            {
                // Follow the rail's slope without lag: any delay lets an end dip into it.
                visual.rotation = target;
                return;
            }
            if (Crashed)
            {
                // The fallen body is drawn where it really is; this only turns what goes with it.
                if (Fall.GettingUp && Fall.GetUpProgress > 0.6f)
                {
                    var endUp = BodyUp(Fall.KeptGear ? Kind : MoveKind.Walk, GroundNormal, false, false);
                    target = Quaternion.LookRotation(ForwardOn(endUp), endUp);
                }
                visual.rotation = Quaternion.Slerp(visual.rotation, target, 1f - Mathf.Exp(-9f * Time.deltaTime));
            }
            else
            {
                if (IsDriving && Kind != MoveKind.Horse)
                {
                    // The body rolls out of a turn and dips under braking.
                    float speed = Body.linearVelocity.magnitude;
                    float roll = Mathf.Clamp(speed * YawRate * 0.0075f, -7f, 7f);
                    if (Kind == MoveKind.Snowmobile) roll = -roll * 1.6f;      // ridden by leaning in
                    float dip = Mathf.Clamp(driveAccel * -0.35f, -4f, 5f);
                    bodyDip = Mathf.Lerp(bodyDip, dip, 1f - Mathf.Exp(-5f * Time.deltaTime));
                    target *= Quaternion.Euler(bodyDip + jolt.Pitch, 0f, roll + jolt.Roll);
                }
                // A machine in the air turns slowly: it keeps the attitude it left the lip with
                // and only gradually comes round, rather than snapping level.
                float rate = vehicleAir ? 3.5f : 14f;
                visual.rotation = Quaternion.Slerp(visual.rotation, target, 1f - Mathf.Exp(-rate * Time.deltaTime));
            }
        }

        /// <summary>
        /// How a vehicle flies off a jump: its nose follows the line of flight (up off the lip,
        /// dropping as it falls), and close to the snow the rider's weight and the springs bring it
        /// round to meet the slope below, so it comes down on its wheels or track.
        /// </summary>
        Quaternion VehicleAirAttitude()
        {
            var flight = Body.linearVelocity;
            float level = Mathf.Max(3f, new Vector2(flight.x, flight.z).magnitude);
            float nose = Mathf.Clamp(-Mathf.Atan2(flight.y, level) * Mathf.Rad2Deg * 0.7f, -25f, 30f);
            var alongFlight = Quaternion.Euler(nose, Heading, 0f);
            var at = Body.position;
            float height = at.y - MountainShape.Height(at.x, at.z);
            var below = MountainShape.Normal(at.x, at.z);
            var onSlope = Quaternion.LookRotation(ForwardOn(below), below);
            return Quaternion.Slerp(alongFlight, onSlope, Mathf.InverseLerp(3f, 0.6f, height));
        }
    }
}
