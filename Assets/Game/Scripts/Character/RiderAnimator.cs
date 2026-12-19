using UnityEngine;

namespace Mountain
{
    /// <summary>A fallen body and its scattered gear, placed in the world (slots as in RiderFall).</summary>
    public struct FallFrame
    {
        public RiderPose World;
        public int Present;             // one bit for each gear slot
        public Vector3[] At;
        public Quaternion[] Turn;
        public static FallFrame Empty() => new() { At = new Vector3[RiderFall.GearCount], Turn = new Quaternion[RiderFall.GearCount] };
    }

    /// <summary>
    /// Reads what the motor is doing, blends the pose toward it and places the body parts.
    /// The motor turns the "visual" root; this component leans, flips and bends the body inside it.
    /// </summary>
    [DefaultExecutionOrder(-10)]
    public partial class RiderAnimator : MonoBehaviour
    {
        public RiderMotor motor;
        public Transform body;
        /// <summary>The shoulders as last drawn, in world space (the wing's lines hang from them).</summary>
        public Vector3 ShoulderPointL { get; private set; }
        /// <summary>The pose last drawn on its feet, in the body's own space (see body).</summary>
        public RiderPose Drawn => lastDrawn;
        public Vector3 ShoulderPointR { get; private set; }
        public BodyTube torso, legL, legR, armL, armR;
        public Transform pelvis, head, neck, backpack, gloveL, gloveR;
        public Transform kneeL, kneeR;
        public Transform[] joints;      // shoulders L/R
        public Transform bootL, bootR, poleL, poleR;
        public Transform cuffL, cuffR;      // the boots' hinged upper halves (BootFit)
        /// <summary>The pack is worn (a wardrobe choice, set by RiderLook); off, it is hidden.</summary>
        public bool wearBackpack;
        /// <summary>How far further out (m) the pack rides on a roomier or broader coat (set by RiderLook from the fit and build).</summary>
        public float packPush;
        /// <summary>The gloves are the modelled ones: the poles are held in their grip (see GearFit).</summary>
        public bool gloveGrip;
        public SkiShape skiL, skiR, board;
        public GameObject atv, car, snowmobile, sledge, horse;
        public Transform[] axes;        // ice axes, left and right
        public Transform[] props;       // held things, in the order of the Emote list (after None)
        public SkinBody[] skins;        // the skinned bodies laid over the pose (one per figure; the worn one is active)

        // For a figure with no motor (see Puppet): what it carries and holds.
        [System.NonSerialized] public MoveKind puppetCarry = MoveKind.Walk;
        [System.NonSerialized] public bool puppetCarryOnBack;
        [System.NonSerialized] public Emote puppetProp;
        [System.NonSerialized] public Vector3? puppetPropRest;     // world: where it stands when put down
        /// <summary>The carried gear was already decided by whoever drives the figure (do not put it aside for sitting).</summary>
        [System.NonSerialized] public bool puppetCarryDecided;
        /// <summary>For a figure with no motor: whether they are wearing a wingsuit (skis and poles off).</summary>
        [System.NonSerialized] public bool puppetWingsuit;

        const float LegCentre = 0.9f;
        const float HarnessHeight = 1.25f;     // where the wing's risers hold the body, from the feet
        float hang;                                 // 0..1 hanging from the wing in flight
        float snowClock;                            // distance along the snow, for its small rolls

        /// <summary>Raised when a walking foot lands (the boot that touched down).</summary>
        public event System.Action<Transform> FootPlanted;
        /// <summary>Raised when a herringbone climbing ski steps onto the snow (the ski that planted).</summary>
        public event System.Action<SkiShape> SkiPlanted;

        PoseInput pose;
        float breath;
        LegSpring legs;
        BodyDynamics dynamics;
        PolePlanter planter;
        TipFlexSpring tipFlex;
        RailBalance railBalance;
        KeyboardInputReader reader;
        float retract;
        float idleClock;
        float airTime;
        float landingImpact;
        float popBurst;
        float grabHoldTime;
        GrabKind lastGrabStyle;
        float chatterPhase;
        float railSwitchAnim, railSwitchCooldown;
        bool wasGrinding;
        SkiFlex currentFlexL, currentFlexR, currentFlexBoard;
        // Ejected gear from a hard crash stays lying in the snow until respawn or re-equipping.
        readonly bool[] ejected = new bool[RiderFall.GearCount];
        readonly Vector3[] ejectedPos = new Vector3[RiderFall.GearCount];
        readonly Quaternion[] ejectedRot = new Quaternion[RiderFall.GearCount];
        MoveKind ejectedKind = MoveKind.Walk;
        bool hasEjected;
        float lastHandledReset = -10f;
        Vector3 lastVelocity, lastPlace;
        bool wasGrounded = true;
        float lastPhysics = -1f, support = 1f;

        /// <summary>How far the legs have given just now, m.</summary>
        public float LegCompression => legs.Compression;
        HorseVisual horseVisual;
        RiderPose lastDrawn;            // the last pose on the feet, in the body's space
        bool hasDrawn, fallen;
        RiderPose transitionFrom;
        float transitionT = 1f, transitionDuration = 0.22f;
        MoveKind lastKind = MoveKind.Walk;
        bool lastChair, hasMode;
        RiderPose fallWorld;            // the fall as last drawn, in the world
        bool hasFallWorld, risingFromFall;
        HorseReins reins;

        /// <summary>The pose as last drawn on their feet (or seat), set in the world with the feet at a place.</summary>
        public bool TryWorldPose(Vector3 feet, out RiderPose world)
        {
            world = lastDrawn;
            if (!hasDrawn || !motor || !motor.visual || !body) return false;
            var turn = motor.visual.rotation;
            Vector3 W(Vector3 v) => feet + turn * (body.localPosition + body.localRotation * v);
            world.Hip = W(world.Hip); world.Chest = W(world.Chest); world.Head = W(world.Head);
            world.HipL = W(world.HipL); world.HipR = W(world.HipR); world.KneeL = W(world.KneeL); world.KneeR = W(world.KneeR);
            world.FootL = W(world.FootL); world.FootR = W(world.FootR);
            world.ShoulderL = W(world.ShoulderL); world.ShoulderR = W(world.ShoulderR);
            world.ElbowL = W(world.ElbowL); world.ElbowR = W(world.ElbowR); world.HandL = W(world.HandL); world.HandR = W(world.HandR);
            return true;
        }
        Quaternion torsoTurn = Quaternion.identity;
        bool skatesOn;
        float lean;

        void LateUpdate()
        {
            if (!motor || !body) return;
            if (!reader) reader = motor.GetComponent<KeyboardInputReader>();
            float dt = Time.deltaTime;
            bool skiing = motor.IsSkiing, sliding = motor.IsSliding, grounded = motor.Grounded, crashed = motor.Crashed;
            var planar = motor.Body.linearVelocity;
            planar.y = 0f;
            float speed = planar.magnitude;

            if (hasEjected && (skiing || motor.Kind == MoveKind.Snowboard || motor.Carried || motor.IsDriving
                               || (reader && reader.LastResetPressedAt > lastHandledReset)))
            {
                if (reader) lastHandledReset = reader.LastResetPressedAt;
                OnGearFetched();
                ClearEjected();
            }

            bool onFoot = motor.Kind == MoveKind.Walk && !crashed && !motor.Sitting
                          && ((grounded && !motor.Carried) || (motor.Boarding && !motor.Seated));
            float walking = onFoot && !motor.Skating ? Mathf.InverseLerp(0.12f, 1.4f, speed) : 0f;

            // On skates the body works as on skis without poles: strokes to the side, arms swinging.
            bool skating = motor.Skating && !crashed;
            if (skating != skatesOn) Skates.Show(this, skatesOn = skating);
            pose.Skiing = skiing || skating;
            pose.Board = motor.Kind == MoveKind.Snowboard;
            pose.Atv = motor.IsDriving;
            pose.Mounted = motor.Kind == MoveKind.Horse;
            pose.Sledging = motor.Kind == MoveKind.Sled;
            // Hands go up to the toggles smoothly as the wing fills.
            pose.Wing = Blend(pose.Wing, motor.WingOpen && (!grounded || speed > 3.5f) ? 1f : 0f, 8f);
            pose.Fly = Blend(pose.Fly, motor.Wingsuit && !grounded ? 1f : 0f, 6f);
            float wantedTuck = motor.Tuck;
            if (fallen && !crashed) Recover();
            if (pose.Mounted && horse)
            {
                horseVisual ??= horse.GetComponent<HorseVisual>();
                // Sitting to the gait: the seat follows the horse's back, and the rider
                // leans forward as the pace rises.
                pose.Bounce = horseVisual ? horseVisual.SeatBounce : 0f;
                wantedTuck = Mathf.InverseLerp(6f, 11f, speed) * 0.8f + (grounded ? 0f : 0.6f);
            }
            // Turning on the spot takes small steps.
            if (motor.Kind == MoveKind.Walk && !skating && grounded && !crashed && !motor.Carried && !motor.Sitting)
                walking = Mathf.Max(walking, Mathf.InverseLerp(15f, 90f, Mathf.Abs(motor.YawRate)) * 0.45f);
            pose.Walk = Blend(pose.Walk, walking, 10f);
            pose.Run = Blend(pose.Run, walking > 0f ? Mathf.InverseLerp(2.2f, 4.2f, speed) : 0f, 7f);     // a full run at the 4.5 m/s sprint
            // Breathing harder after hard going, slow and easy at rest.
            breath = Mathf.Repeat(breath + dt * Mathf.Lerp(1.5f, 4.2f, Mathf.InverseLerp(1f, 12f, speed)) * fatigueState.BreathRateScale, Mathf.PI * 2f);
            pose.Breath = 0.0001f + breath;
            // Lowering onto a seat and standing back up both ease smoothly.
            pose.Sit = motor.Seated ? Mathf.MoveTowards(pose.Sit, 1f, dt / 0.34f) : Mathf.MoveTowards(pose.Sit, 0f, dt / 0.28f);
            bool holding = motor.Emote != Emote.None;
            pose.Hold = Blend(pose.Hold, holding ? 1f : 0f, 8f);
            bool stick = pose.Stick = motor.Emote == Emote.Marshmallow;
            pose.Sip = stick ? EmoteInfo.MarshmallowRaise(motor.Eating) : holding ? EmoteInfo.Raise(motor.EmoteTime, motor.Emote) : 0f;
            pose.Eating = motor.Emote == Emote.Food;
            pose.Chew = stick ? EmoteInfo.MarshmallowChew(motor.Eating) : holding ? EmoteInfo.Chew(motor.EmoteTime, motor.Emote) : 0f;
            pose.Rope = Blend(pose.Rope, motor.Carried && motor.CarriedBy == LiftKind.RopeTow ? 1f : 0f, 10f);
            pose.Chair = motor.Carried && motor.CarriedBy == LiftKind.Chair;
            pose.Bar = pose.Chair ? motor.BarAmount : 0f;
            bool racked = pose.Chair && pose.Sit > 0.5f;      // skis go into the chair's rack
            bool inHand = !racked && motor.Kind == MoveKind.Walk && motor.StoredGear != MoveKind.Walk && motor.Carrying != CarryStyle.Hidden
                          && (!motor.CarryOnBack || motor.HoldingForLift)
                          && !motor.Climbing && motor.Ice == null && !crashed;
            bool onShoulder = inHand && motor.CarryOnShoulder && !motor.HoldingForLift && !motor.Seated && pose.Hold < 0.5f;
            pose.ShoulderCarry = Blend(pose.ShoulderCarry, onShoulder ? 1f : 0f, 8f);
            pose.HandCarry = Blend(pose.HandCarry, inHand && !onShoulder ? 1f : 0f, 8f);
            float climb = motor.Kind == MoveKind.Walk && motor.Climbing && !crashed && !motor.PolesStowed ? 1f : 0f;
            pose.Ice = Mathf.MoveTowards(pose.Ice, motor.Ice != null ? 1f : 0f, dt / 0.3f);
            if (motor.Ice != null) { pose.IceCycle = Mathf.Repeat(motor.Ice.Cycle, 1f); pose.IceTilt = Blend(pose.IceTilt, motor.Ice.Tilt, 5f); }
            pose.Climb = Blend(pose.Climb, climb, 6f);
            if (pose.Climb < 0.01f && climb == 0f) pose.Climb = 0f;
            // The stroke itself says how far into the push the body is; drawn between physics steps.
            float between = Mathf.Clamp01((Time.time - Time.fixedTime) / Mathf.Max(1e-4f, Time.fixedDeltaTime));
            // Under an open wing there is no skating: the wing pulls, the skis run straight.
            bool stroking = sliding && grounded && !motor.WingOpen && (motor.Stroker.Active || motor.Stroker.Weight > 0f);
            pose.Push = stroking ? motor.Stroker.WeightAt(between) : skating ? motor.Skate.Push : Blend(pose.Push, 0f, 9f);
            pose.Herringbone = Blend(pose.Herringbone, skiing && grounded && !motor.WingOpen && motor.Herringbone && !motor.PolesStowed ? 1f : 0f, 10f);
            pose.SideStep = Blend(pose.SideStep, skiing && grounded && motor.SideStepping ? 1f : 0f, 8f);
            pose.Poleless = skating ? 1f : Blend(pose.Poleless, motor.PolesStowed ? 1f : 0f, 8f);
            // What the legs feel: the push of the ground, worked out from how the body is
            // being accelerated. Flying, there is none; in a hollow or on landing, plenty.
            var velocity = motor.Body.linearVelocity;
            if (dt > 1e-4f)
            {
                // The speed only changes in physics steps. Measured against the frame's own
                // time, a fast screen would feel nothing, then a jolt.
                if (lastPhysics < 0f) { lastPhysics = Time.fixedTime; lastVelocity = velocity; }
                // A respawn or teleport is not a fall: forget the speed it had where it was.
                if ((motor.transform.position - lastPlace).sqrMagnitude > 9f)
                {
                    lastVelocity = velocity;
                    wasGrounded = grounded;
                    ClearEjected();
                    if ((motor.transform.position - lastPlace).sqrMagnitude > 400f) ForgetWeatherOfTheLastPlace();
                }
                lastPlace = motor.transform.position;
                float stepped = Time.fixedTime - lastPhysics;
                var up = grounded ? motor.GroundNormal : Vector3.up;
                if (stepped > 1e-5f)
                {
                    float felt = Vector3.Dot((velocity - lastVelocity) / stepped - Physics.gravity, up) / 9.81f;
                    support = Mathf.Clamp(felt, 0f, 3.5f);
                }
                if (grounded && !wasGrounded && !motor.Carried)
                {
                    float impact = Mathf.Max(0f, -Vector3.Dot(lastVelocity, up));
                    float load = sliding
                        ? SkiPhysics.LandingImpactLoad(impact,
                                                       SkiPhysics.Misalignment(Quaternion.Euler(0f, motor.Heading, 0f) * Vector3.forward, lastVelocity),
                                                       lastVelocity.magnitude)
                        : impact;
                    legs.Hit(load);
                    dynamics.Land(load);
                    if (sliding)
                    {
                        landingImpact = Mathf.Max(landingImpact, Mathf.Clamp01(load / 10f));
                        tipFlex.Hit(load);
                    }
                    popBurst = 0f;
                }
                else if (!grounded && wasGrounded && motor.Jumped && sliding && !motor.Carried)
                {
                    legs.Pop();
                    popBurst = 0.16f;
                }
                landingImpact = Mathf.MoveTowards(landingImpact, 0f, dt / 0.36f);
                if (popBurst > 0f) popBurst = Mathf.Max(0f, popBurst - dt);
                tipFlex.Step(dt);
                bool onDrag = motor.Carried && LiftLayout.OnSnowAllTheWay(motor.CarriedBy);
                legs.Step(!grounded || (motor.Carried && !onDrag) ? (motor.Carried ? 1f : 0f) : support, dt);
                motor.LegCompression = legs.Compression;
                var frame = motor.visual ? motor.visual.rotation : Quaternion.Euler(0f, motor.Heading, 0f);
                dynamics.Step(velocity, frame, dt, onFoot ? 1f : 0f, default, Mathf.Max(0f, stepped));
                if (stepped > 1e-5f)
                {
                    lastPhysics = Time.fixedTime;
                    lastVelocity = velocity;
                    wasGrounded = grounded;
                }
                else if (!grounded) wasGrounded = false;
            }
            pose.Lag = dynamics.Lag + motor.JoltLag;
            pose.HandLag = dynamics.HandLag;
            // Reading the snow just ahead: knees come up to meet a rise, and reach down
            // after the ground where it falls away.
            float wantedReach = 0f, wantedPitch = 0f, terrainRelief = 0f;
            if (sliding && grounded && !motor.Grinding && speed > 2f)
            {
                var at = motor.transform.position;
                var way = planar / speed;
                var snowUp = motor.GroundNormal;
                float look = Mathf.Clamp(speed * 0.14f, 0.9f, 3f);
                var ahead = at + way * look;
                // Where the ground ahead would be if the slope underfoot simply carried on. Both heights come
                // from the formula, so a built collider that sits above or below it cannot read as a permanent rise.
                float level = MountainShape.Height(at.x, at.z) - (snowUp.x * way.x + snowUp.z * way.z) / Mathf.Max(0.3f, snowUp.y) * look;
                terrainRelief = MountainShape.Height(ahead.x, ahead.z) - level;
                wantedReach = RiderPoser.Anticipate(terrainRelief);
                wantedPitch = Mathf.Clamp01((snowUp.x * way.x + snowUp.z * way.z) / 0.5f);      // downhill steepness
            }
            // Even groomed snow is never quite smooth: small rolls and the corduroy keep the
            // knees working like a suspension, more the faster it goes; the trunk rides steady.
            if (sliding && grounded && !motor.Grinding && speed > 1.5f)
            {
                float fast = Mathf.InverseLerp(1.5f, 18f, speed);
                snowClock += dt * Mathf.Lerp(0.6f, 1.6f, fast) * speed * 0.35f;
                wantedReach += (Mathf.PerlinNoise(snowClock * 0.55f, 7.1f) - 0.5f) * 0.085f * fast
                             + (Mathf.PerlinNoise(snowClock * 2.3f, 3.7f) - 0.5f) * 0.028f * fast;
            }
            retract = Mathf.Lerp(retract, wantedReach, 1f - Mathf.Exp(-11f * dt));
            pose.Pitch = Blend(pose.Pitch, wantedPitch, 4f);
            pose.Compress = Mathf.Clamp(legs.Compression + retract, -LegSpring.MostStretch, LegSpring.MostGive)
                            * (sliding || motor.Kind == MoveKind.Walk ? 1f : 0f);
            pose.Landing = Blend(pose.Landing, grounded && !crashed ? landingImpact : 0f, 14f);
            float bumpTarget = sliding && grounded && !motor.Grinding && landingImpact < 0.2f
                ? Mathf.Clamp01(retract / 0.10f)
                : 0f;
            pose.Bump = Blend(pose.Bump, bumpTarget, 10f);

            // At speed the skis swing across the slope; at walking pace it is a snow plough.
            float brake = sliding && grounded && !motor.Grinding ? motor.BrakeAmount : 0f;
            float fastEnough = SkiPhysics.HockeyShare(speed);
            pose.BrakeTurn = Blend(pose.BrakeTurn, brake * fastEnough * motor.BrakeSide, 16f);
            // Flying, S pulls both toggles down to flare: the same hands as braking.
            float flare = motor.WingOpen && !grounded ? Mathf.Max(0f, -motor.Throttle) : 0f;
            pose.Brake = Blend(pose.Brake, Mathf.Max(brake * (1f - fastEnough), flare), 10f);
            pose.SpeedBar = Blend(pose.SpeedBar, motor.WingOpen && !grounded ? Mathf.Max(0f, motor.Throttle) : 0f, 6f);
            pose.Air = Blend(pose.Air, !grounded && !crashed ? 1f : 0f, 8f);
            pose.Grab = Blend(pose.Grab, !grounded && motor.Grabbing ? 1f : 0f, 12f);
            pose.RailAcross = Blend(pose.RailAcross, motor.RailAcross, 14f);
            pose.Tuck = Blend(pose.Tuck, wantedTuck, 14f);
            pose.Edge = Blend(pose.Edge, motor.Edge, 12f);
            // How far true vertical leans off the body's up, sideways: across a slope.
            float hill = motor.Kind == MoveKind.Ski && grounded && !crashed && body ? body.InverseTransformDirection(Vector3.up).x : 0f;
            pose.Hill = Blend(pose.Hill, hill, 6f);

            int planted = 0;        // -1 left, +1 right
            if (walking > 0f)
            {
                // A foot is in the air while its lift (cos for left, -cos for right) is positive.
                float before = Mathf.Cos(pose.WalkPhase);
                // Match foot stance speed to ground speed so boots never slide across the snow;
                // turning on the spot steps in place.
                float cycle = RiderPoser.WalkCycleDistance(pose.Walk, pose.Run);
                float walkAdvance = speed * (Mathf.PI * 2f / cycle)
                                    + (walking > 0.05f && speed < 0.6f ? Mathf.Abs(motor.YawRate) * 0.045f : 0f);
                pose.WalkPhase = Mathf.Repeat(pose.WalkPhase + walkAdvance * dt, Mathf.PI * 2f);
                float after = Mathf.Cos(pose.WalkPhase);
                if (walking > 0.3f && before > 0f && after <= 0f) planted = -1;
                else if (walking > 0.3f && before <= 0f && after > 0f) planted = 1;
            }
            float prevPushPhase = pose.PushPhase;
            if (stroking) pose.PushPhase = Mathf.Repeat(motor.Stroker.PhaseAt(between), 1f);
            else if (skating) pose.PushPhase = motor.Skate.Phase;
            else if (pose.Push < 0.05f) pose.PushPhase = 0f;
            int skiPlanted = TrackGeometry.HerringbonePlant(prevPushPhase, pose.PushPhase,
                                                            skiing && grounded && !crashed && (pose.Herringbone > 0.3f || pose.SideStep > 0.3f || motor.Herringbone));
            if (planted == 0 && pose.Board && grounded && !crashed
                && TrackGeometry.SnowboardPushPlant(prevPushPhase, pose.PushPhase, pose.Push > 0.2f))
                planted = 1;

            float wantedLean = sliding && grounded
                ? SkiPhysics.LeanAngle(motor.Body.linearVelocity.magnitude, motor.YawRate, motor.ActiveSettings.maxLean)
                : 0f;
            lean = Blend(lean, wantedLean, 7f);

            // The two skis tip onto their edges separately; the outside one goes first.
            float carveTarget = Mathf.Clamp(wantedLean / RiderPoser.FullCarveLean, -1f, 1f);
            bool rightTurn = carveTarget > pose.CarveL + 0.01f ? true
                : carveTarget < pose.CarveL - 0.01f ? false : carveTarget >= 0f;
            pose.CarveL = Blend(pose.CarveL, carveTarget, rightTurn ? 13f : 6f);
            pose.CarveR = Blend(pose.CarveR, carveTarget, rightTurn ? 6f : 13f);
            pose.Lean = lean;

            // Upper-body motion cues: turn anticipation, speed crouch, drag lift, pole plant,
            // switch riding, airborne balance/landing, and idle weight shifts/glances.
            pose.Speed = Blend(pose.Speed, sliding ? Mathf.InverseLerp(2f, 22f, speed) : 0f, 6f);
            pose.Turn = Blend(pose.Turn, Mathf.Clamp(motor.YawRate / 95f, -1f, 1f), 10f);
            bool onDragBar = motor.Carried && (motor.CarriedBy == LiftKind.TBar || motor.CarriedBy == LiftKind.Platter);
            pose.Drag = Blend(pose.Drag, onDragBar ? 1f : 0f, 10f);
            pose.Platter = motor.Carried && motor.CarriedBy == LiftKind.Platter;
            pose.DragSide = onDragBar && motor.CarriedBy == LiftKind.TBar ? motor.DragSide : 0f;
            float uphillTarget = 0f;
            if (onDragBar)
            {
                var flatFwd = Quaternion.Euler(0f, motor.Heading, 0f) * Vector3.forward;
                uphillTarget = Mathf.Asin(Mathf.Clamp(-Vector3.Dot(motor.GroundNormal, flatFwd), 0f, 0.5f)) * Mathf.Rad2Deg;
            }
            pose.Uphill = Blend(pose.Uphill, uphillTarget, 10f);
            pose.Spin = Blend(pose.Spin, !grounded && !crashed ? Mathf.Clamp(motor.YawRate / 220f, -1f, 1f) : 0f, 10f);
            pose.Flip = Blend(pose.Flip, !grounded && !crashed ? Mathf.Clamp(motor.FlipRate / 260f, -1f, 1f) : 0f, 10f);

            float switchTarget = 0f;
            // In the air too: a grab reaches for the end that leads.
            if (sliding && speed > 1.5f && (grounded || pose.Board))
            {
                var face = Quaternion.Euler(0f, motor.Heading, 0f) * Vector3.forward;
                float dot = Vector3.Dot(planar / speed, face);
                switchTarget = Mathf.InverseLerp(-0.2f, -0.7f, dot);
            }
            pose.Switch = Blend(pose.Switch, switchTarget, 8f);

            if (!grounded && !crashed && !motor.WingOpen) airTime += dt;
            else airTime = 0f;
            float windmillTarget = !grounded && !crashed && !motor.WingOpen && !motor.Grabbing
                ? Mathf.InverseLerp(0.45f, 1.15f, airTime)
                : 0f;
            pose.Windmill = Blend(pose.Windmill, windmillTarget, 6f);

            float landTarget = 0f;
            if (!grounded && !crashed && !motor.WingOpen && velocity.y < -1.5f)
            {
                var pos = motor.transform.position;
                float height = pos.y - SnowSurface.HeightAt(pos.x, pos.z);
                landTarget = Mathf.InverseLerp(3.2f, 0.4f, height);
            }
            pose.Land = Blend(pose.Land, landTarget, 10f);

            float steerInput = reader ? reader.CurrentSteer : 0f;
            bool sprintInput = reader && reader.CurrentSprint;
            float pressInput = reader ? reader.CurrentPress : 0f;
            bool jumpJustPressed = reader && (Time.time - reader.LastJumpPressedAt) < 0.09f;

            // Pre-jump compression (approaching a kicker lip or initiating jump) then takeoff pop extension.
            float popTarget = 0f;
            if (popBurst > 0f && !grounded && !crashed)
                popTarget = Mathf.Clamp01(popBurst / 0.16f);
            else if (sliding && grounded && !crashed && !motor.Carried && !motor.Grinding && !motor.Braking)
            {
                if (jumpJustPressed) popTarget = -0.85f;
                else if (terrainRelief > 0.16f && speed > 5f)
                    popTarget = -Mathf.Clamp01((terrainRelief - 0.16f) / 0.45f) * 0.7f;
            }
            pose.Pop = Blend(pose.Pop, popTarget, popTarget > 0f ? 22f : 14f);

            // Distinct grabs + tweak (held longer = more style) recorded into TrickTracker.
            bool activelyGrabbing = !grounded && !crashed && !motor.WingOpen && motor.Grabbing;
            if (activelyGrabbing)
            {
                GrabKind style = reader ? reader.CurrentGrabStyle : GrabKind.Safety;
                if (style == GrabKind.None) style = GrabKind.Safety;
                // Both feet on one board: it can only be swung round under the body, or kicked up behind.
                if (style >= GrabKind.Eagle && pose.Board && style != GrabKind.BackScratcher) style = GrabKind.Shifty;
                if (style == lastGrabStyle) grabHoldTime += dt;
                else { lastGrabStyle = style; grabHoldTime = dt; }
                pose.GrabStyle = style;
                pose.Tweak = Blend(pose.Tweak, TrickTracker.TweakOf(grabHoldTime), 9f);
                motor.Tricks.RecordGrabStyle(style, dt);
            }
            else
            {
                grabHoldTime = 0f;
                pose.Tweak = Blend(pose.Tweak, 0f, 10f);
                if (pose.Grab < 0.02f) { pose.GrabStyle = GrabKind.None; lastGrabStyle = GrabKind.None; }
            }

            // Spin wind-up (shoulders turn ahead of hips at spin start / lip) and arms out to slow rotation.
            float windTarget = 0f;
            if (sliding && !crashed && !motor.WingOpen && !motor.Grabbing)
            {
                if (!grounded && Mathf.Abs(steerInput) > 0.2f && airTime < 0.35f)
                    windTarget = steerInput * (1f - Mathf.Clamp01(Mathf.Abs(motor.YawRate) / 260f));
                else if (grounded && sprintInput && Mathf.Abs(steerInput) > 0.2f && (terrainRelief > 0.12f || jumpJustPressed))
                    windTarget = -steerInput * 0.65f;       // counter-coil before popping into spin
            }
            pose.WindUp = Blend(pose.WindUp, windTarget, 14f);

            bool checkingSpin = !grounded && !crashed && !motor.WingOpen && !motor.Grabbing
                                && Mathf.Abs(motor.YawRate) > 55f
                                && steerInput * motor.YawRate <= 10f;
            float slowSpinTarget = checkingSpin ? Mathf.InverseLerp(55f, 180f, Mathf.Abs(motor.YawRate)) : 0f;
            pose.SlowSpin = Blend(pose.SlowSpin, slowSpinTarget, 10f);

            // Spotting the landing: head turns toward the upcoming landing line in the final part of a rotation.
            float spotYawTarget = 0f, spotPitchTarget = 0f;
            if (!grounded && !crashed && !motor.WingOpen && speed > 1.5f)
            {
                float spinAbs = Mathf.Abs(motor.Tricks.Spin);
                float flipAbs = Mathf.Abs(motor.Tricks.Flip);
                if (spinAbs > 100f || flipAbs > 110f || landTarget > 0.25f)
                {
                    float travelYaw = Mathf.Atan2(planar.x, planar.z) * Mathf.Rad2Deg;
                    float diffFwd = Mathf.DeltaAngle(motor.Heading, travelYaw);
                    float diffSwitch = Mathf.DeltaAngle(motor.Heading, travelYaw + 180f);
                    float rem = Mathf.Abs(diffFwd) <= Mathf.Abs(diffSwitch) ? diffFwd : diffSwitch;
                    float lateRotation = Mathf.InverseLerp(120f, 35f, Mathf.Abs(rem));
                    float spotWeight = Mathf.Max(lateRotation * Mathf.InverseLerp(100f, 200f, spinAbs), landTarget);
                    spotYawTarget = Mathf.Clamp(rem, -72f, 72f) * spotWeight;
                    spotPitchTarget = Mathf.Lerp(16f, 34f, landTarget) * spotWeight;
                }
            }
            pose.SpotYaw = Blend(pose.SpotYaw, spotYawTarget, 12f);
            pose.SpotPitch = Blend(pose.SpotPitch, spotPitchTarget, 12f);

            // Ground / rail butter presses (Shift + W/S).
            bool canPress = sliding && grounded && !crashed && !motor.Carried && !motor.Braking
                            && !motor.Herringbone && !motor.WingOpen && motor.Kind != MoveKind.Sled;
            float pressTarget = canPress ? pressInput : 0f;
            pose.Press = Blend(pose.Press, pressTarget, 10f);

            // Rail balance, wobble, switch-ups and fall-off when unbalanced on narrow rails.
            if (motor.Grinding && !crashed)
            {
                if (!wasGrinding)
                {
                    railBalance.Reset();
                    railSwitchAnim = 0f;
                    railSwitchCooldown = 0.15f;
                }
                if (railSwitchAnim > 0f) railSwitchAnim = Mathf.Max(0f, railSwitchAnim - dt / 0.28f);
                if (railSwitchCooldown > 0f) railSwitchCooldown = Mathf.Max(0f, railSwitchCooldown - dt);
                float stability = motor.RailHalfWidth >= 0.15f ? 1f : 0.56f;
                float along = motor.RailPath != null ? RailLayout.Nearest(motor.RailPath, motor.transform.position, out _, out _) : 0f;
                float curvature = motor.RailPath != null ? RailLayout.CurvatureAt(motor.RailPath, along) : 0f;
                // Steering opposite the slide with Shift (or sharp steering flick) triggers a visual switch-up pop.
                if (railSwitchCooldown <= 0f && Mathf.Abs(steerInput) > 0.6f && sprintInput)
                {
                    railSwitchAnim = 1f;
                    railSwitchCooldown = 0.55f;
                    railBalance.Kick(steerInput * 0.26f);
                }
                railBalance.Step(steerInput, pose.Press, stability, curvature, speed, dt);
                pose.RailWobble = Blend(pose.RailWobble, railBalance.Wobble, 14f);
                pose.RailSwitch = railSwitchAnim;
                if (railBalance.FellOff)
                {
                    motor.Crash(FallCause.LostBalance);
                    crashed = motor.Crashed;
                }
            }
            else
            {
                pose.RailWobble = Blend(pose.RailWobble, 0f, 10f);
                pose.RailSwitch = 0f;
                railSwitchAnim = 0f;
            }
            wasGrinding = motor.Grinding && !crashed;

            // Balance disturbance on snow (unexpected high sideways slip or heavy landing recovery) or rail.
            float snowUnstable = sliding && grounded && !crashed && !motor.Carried && !motor.Braking && Mathf.Abs(pose.BrakeTurn) < 0.15f
                ? Mathf.Max(Mathf.InverseLerp(3.2f, 6.8f, motor.SlipSpeed), landingImpact * 0.65f)
                : 0f;
            float railUnstable = motor.Grinding ? railBalance.Instability : 0f;
            pose.Unstable = Blend(pose.Unstable, Mathf.Clamp01(Mathf.Max(snowUnstable, railUnstable)), 9f);

            // Dynamic ski / snowboard flex state driven by carve G-load, landing rebound, butter presses and chatter.
            float hardSnow = grounded && !motor.Grinding
                ? Mathf.Clamp01(motor.Snow.Ice * 0.85f + (1f - motor.Snow.Soft) * motor.SnowHardness * 0.65f)
                : 0f;
            float chatter = sliding && grounded && !motor.Grinding && !crashed
                ? Mathf.InverseLerp(14f, 30f, speed) * hardSnow
                : 0f;
            if (chatter > 0.001f)
                chatterPhase = Mathf.Repeat(chatterPhase + dt * (45f + speed * 2.2f), Mathf.PI * 200f);
            float baseLoad = grounded && !crashed ? Mathf.Clamp(support, 0.35f, 2.5f) : 0f;
            float carveLoadL = Mathf.Abs(pose.CarveL) * 0.85f * pose.Speed + landingImpact * 1.35f;
            float carveLoadR = Mathf.Abs(pose.CarveR) * 0.85f * pose.Speed + landingImpact * 1.35f;
            bool rightCarve = pose.CarveL + pose.CarveR >= 0f;
            float loadL = baseLoad + carveLoadL * (rightCarve ? 1.22f : 0.78f);
            float loadR = baseLoad + carveLoadR * (rightCarve ? 0.78f : 1.22f);
            bool onSnowDeck = grounded && !motor.Grinding && !crashed;
            currentFlexL = new SkiFlex { Camber = 1f, Load = loadL, Press = pose.Press, TipBounce = tipFlex.Value, Chatter = chatter, Phase = chatterPhase, OnSnow = onSnowDeck };
            currentFlexR = new SkiFlex { Camber = 1f, Load = loadR, Press = pose.Press, TipBounce = tipFlex.Value, Chatter = chatter, Phase = chatterPhase + 1.1f, OnSnow = onSnowDeck };
            currentFlexBoard = new SkiFlex { Camber = 1f, Load = baseLoad + Mathf.Abs(pose.Edge) * 0.8f * pose.Speed + landingImpact * 1.35f, Press = pose.Press, TipBounce = tipFlex.Value, Chatter = chatter * 0.85f, Phase = chatterPhase, OnSnow = onSnowDeck };

            bool canPlant = skiing && grounded && !crashed && !motor.Carried && !motor.Grinding
                            && !motor.Pushing && !motor.Braking && !motor.Herringbone
                            && pose.Tuck < 0.35f && Mathf.Abs(pose.BrakeTurn) < 0.05f && Mathf.Abs(pose.Press) < 0.25f && speed > 3.5f;
            planter.Step(pose.Edge, canPlant, dt, fatigueState.Level);
            pose.Plant = planter.Plant;
            pose.PlantSide = planter.Side;

            idleClock = Mathf.Repeat(idleClock + dt, RiderPoser.IdleWrap);
            pose.Idle = idleClock;
            pose.OwnEyes = Blend(pose.OwnEyes, FollowCamera.InFirstPerson && motor.IsSliding && !crashed && !motor.Carried ? 1f : 0f, 6f);
            bool still = grounded && !crashed && !motor.Carried && !motor.Sitting
                         && speed < 0.35f && Mathf.Abs(motor.YawRate) < 12f && !motor.Pushing && !motor.Braking;
            pose.Still = Blend(pose.Still, still ? 1f : 0f, 3f);
            StepRealism(dt, speed, skiing, sliding, grounded, crashed);

            // Flips pivot around the middle of the body. Leaning into turns is part of the
            // pose itself, so that the skis stay on the snow. A fallen body is placed joint by
            // joint, wherever the fall has taken it.
            var flip = Quaternion.Euler(crashed ? 0f : motor.Tricks.Flip, 0f, 0f);
            var pivot = new Vector3(0f, LegCentre, 0f);
            // Under the wing the whole body hangs from the harness and swings with the flight.
            hang = Blend(hang, motor.WingOpen && !grounded && !crashed ? 1f : 0f, 5f);
            if (hang > 0.001f)
            {
                var swing = Quaternion.Euler(motor.FlightPitch * hang, 0f, -motor.FlightBank * hang);
                flip = swing * flip;
                pivot = Vector3.Lerp(pivot, new Vector3(0f, HarnessHeight, 0f), hang);
            }
            // Deep powder: the whole body settles into the snow (shin to thigh), skis and boots hidden.
            float sinkTarget = motor && !crashed && !motor.Carried && !motor.Grinding && !motor.Sitting && hang < 0.01f
                ? motor.SinkDepth : 0f;
            visualSink = Blend(visualSink, sinkTarget, 10f);
            body.localPosition = crashed ? Vector3.zero : pivot - flip * pivot - new Vector3(0f, visualSink, 0f);
            body.localRotation = flip;

            // The drag lift's pole hangs behind a T-bar (or slants up between the legs on a platter):
            // find where it passes the hand.
            if (pose.Drag > 0.001f)
            {
                var ahead = Quaternion.Euler(0f, motor.Heading, 0f);
                var target = pose.Platter ? RiderPoser.PlatterGrip : RiderPoser.DragGrip;
                var onPole = motor.transform.position - motor.LiftSeat + ahead * target;
                pose.Grip = body.InverseTransformPoint(onPole);
            }
            else pose.Grip = Vector3.zero;

            var snow = grounded && !crashed ? motor.GroundCollider : null;
            SetActive(atv.transform, motor.Kind == MoveKind.Atv);
            SetActive(car.transform, motor.Kind == MoveKind.Car);
            SetActive(snowmobile.transform, motor.Kind == MoveKind.Snowmobile);
            if (sledge) SetActive(sledge.transform, motor.Kind == MoveKind.Sled);
            if (horse) SetActive(horse.transform, motor.Kind == MoveKind.Horse);
            // At a casino table you look through your own eyes: head and pack are out of the way.
            bool ownEyes = (motor.Sitting && CasinoStation.Active) || FollowCamera.InFirstPerson;
            SetActive(head, !ownEyes);
            // The skinned body has its own collar; the old tube collar only belongs on the old body.
            SetActive(neck, !ownEyes && (skins == null || skins.Length == 0));
            SetActive(backpack, !ownEyes && wearBackpack);
            if (crashed)
            {
                transitionT = 1f;
                lastKind = motor.Kind;
                lastChair = pose.Chair;
                hasMode = true;
                DrawFall();
            }
            else
            {
                // Cross-fade smoothly across sport switches, mount/dismount, and chairlift transitions.
                if (hasMode && hasDrawn && (motor.Kind != lastKind || pose.Chair != lastChair))
                {
                    transitionFrom = lastDrawn;
                    transitionT = 0f;
                    bool mountChange = motor.Kind is MoveKind.Horse or MoveKind.Sled or MoveKind.Atv or MoveKind.Car or MoveKind.Snowmobile
                                       || lastKind is MoveKind.Horse or MoveKind.Sled or MoveKind.Atv or MoveKind.Car or MoveKind.Snowmobile;
                    transitionDuration = mountChange ? 0.28f : 0.22f;
                }
                lastKind = motor.Kind;
                lastChair = pose.Chair;
                hasMode = true;
                // Just back on their feet: ease out of the last drawn moment of getting up, which
                // never quite matches the living stance (breath, glances, the slope underfoot).
                if (risingFromFall)
                {
                    risingFromFall = false;
                    var lying = InBody(fallWorld);
                    if (lying.Hip.sqrMagnitude < 2.5f * 2.5f)        // not after a move somewhere else
                    {
                        lying.Free = false;
                        transitionFrom = lying;
                        transitionT = 0f;
                        transitionDuration = 0.3f;
                    }
                }
                pose.BodyScale = DrawnScale;
                var computed = RiderPoser.Compute(pose);
                if (transitionT < 1f)
                {
                    transitionT = Mathf.MoveTowards(transitionT, 1f, dt / transitionDuration);
                    computed = RiderPoser.Between(transitionFrom, computed, Mathf.SmoothStep(0f, 1f, transitionT));
                }
                // A vehicle or horse carries the rider over bumps, so only feet and boards follow the snow.
                Apply(computed, motor.Kind, pose.Atv || pose.Sledging ? null : snow);
            }

            // Announced after the pose is applied, so boots and skis are where they landed.
            if (planted != 0) FootPlanted?.Invoke(planted < 0 ? bootL : bootR);
            if (skiPlanted != 0) SkiPlanted?.Invoke(skiPlanted < 0 ? skiL : skiR);
        }

        static float Blend(float current, float target, float rate) =>
            Mathf.Lerp(current, target, 1f - Mathf.Exp(-rate * Time.deltaTime));

        /// <summary>
        /// The fallen body, and what has come off it: skis, board and poles slide away on their
        /// own (or stay on, in a gentler fall), and a horse or sledge goes its own way.
        /// </summary>
        void DrawFall()
        {
            if (!fallen)
            {
                fallen = true;
                ClearEjected();
                if (motor.Kind == MoveKind.Horse && horse) ShowReins(false);
            }
            var fall = motor.Fall;
            // Between physics steps, just as the rigidbody itself is drawn.
            float alpha = Mathf.Clamp01((Time.time - Time.fixedTime) / Mathf.Max(1e-4f, Time.fixedDeltaTime));
            var world = fall.Pose(alpha);
            Apply(InBody(world), motor.Kind, null);
            fallWorld = world;
            hasFallWorld = true;

            var kind = motor.Kind;
            if (kind == MoveKind.Snowboard) LayInWorld(board, RiderFall.SkiLeft, world, alpha);
            if (kind == MoveKind.Ski)
            {
                LayInWorld(skiL, RiderFall.SkiLeft, world, alpha);
                LayInWorld(skiR, RiderFall.SkiRight, world, alpha);
                PoleInWorld(poleL, RiderFall.PoleLeft, world, alpha);
                PoleInWorld(poleR, RiderFall.PoleRight, world, alpha);
            }
            var mount = kind == MoveKind.Horse ? horse : kind == MoveKind.Sled ? sledge : null;
            if (mount && fall.Gear[RiderFall.Mount].Present)
            {
                fall.GearPlace(RiderFall.Mount, world, alpha, out var at, out var turn);
                mount.transform.SetPositionAndRotation(at, turn);
            }
        }

        void LayInWorld(SkiShape gear, int slot, in RiderPose world, float alpha)
        {
            motor.Fall.GearPlace(slot, world, alpha, out var middle, out var rotation);
            LayAt(gear, middle, rotation);
        }

        void LayAt(SkiShape gear, Vector3 middle, Quaternion rotation)
        {
            gear.Shape(body, new Vector3(0f, RiderPoser.AnkleHeight, 0f), 0f, 0f, 0f, null);
            var centre = new Vector3(0f, 0.027f, gear.mountOffset);
            gear.transform.SetPositionAndRotation(middle - rotation * centre, rotation);
        }

        void PoleInWorld(Transform pole, int slot, in RiderPose world, float alpha)
        {
            motor.Fall.GearPlace(slot, world, alpha, out var middle, out var rotation);
            PoleAt(pole, middle, rotation);
        }

        void PoleAt(Transform pole, Vector3 middle, Quaternion rotation)
        {
            var half = rotation * Vector3.forward * (RiderPoser.PoleLength * 0.5f);
            SetActive(pole, true);
            Bone(pole, body.InverseTransformPoint(middle - half), body.InverseTransformPoint(middle + half), 0.025f);
        }

        /// <summary>Back on their feet: everything the fall moved about goes back where it belongs, while ejected gear stays in the snow.</summary>
        void Recover()
        {
            fallen = false;
            hasDrawn = false;
            transitionT = 1f;
            // Remember any skis, board or poles that popped off so they stay lying in the snow until respawn or re-equipping.
            ClearEjected();
            if (motor && motor.Fall != null && !motor.Fall.KeptGear && motor.Fall.Kind is MoveKind.Ski or MoveKind.Snowboard)
            {
                ejectedKind = motor.Fall.Kind;
                for (int slot = 0; slot < RiderFall.Mount; slot++)
                {
                    var g = motor.Fall.Gear[slot];
                    if (!g.Present || !g.Loose) continue;
                    ejected[slot] = true;
                    ejectedPos[slot] = g.Position;
                    ejectedRot[slot] = g.Rotation;
                    hasEjected = true;
                }
            }
            // The next pose drawn on the feet eases out of the last one drawn on the snow.
            risingFromFall = hasFallWorld && motor;
            hasFallWorld = false;
            if (horse) { horse.transform.localPosition = Vector3.zero; horse.transform.localRotation = Quaternion.identity; }
            if (sledge) { sledge.transform.localPosition = Vector3.zero; sledge.transform.localRotation = Quaternion.identity; }
            ShowReins(true);
            // Nothing from the tumble may jolt the walk that follows.
            dynamics = default;
            legs = default;
            planter = default;
            tipFlex = default;
            landingImpact = popBurst = grabHoldTime = 0f;
            wasGrinding = false;
            raisedL = raisedR = 0f;
            lastPhysics = -1f;
            wasGrounded = true;
        }

        void ClearEjected()
        {
            if (!hasEjected) return;
            hasEjected = false;
            ejectedKind = MoveKind.Walk;
            System.Array.Clear(ejected, 0, ejected.Length);
        }

        /// <summary>With nobody holding them, the reins would stretch to wherever the rider went.</summary>
        void ShowReins(bool show)
        {
            if (!reins && horse) reins = horse.GetComponentInChildren<HorseReins>(true);
            if (!reins || reins.enabled == show) return;
            reins.enabled = show;
            foreach (Transform strap in reins.transform)
                if (strap.name == "Rein") strap.gameObject.SetActive(show);
        }

        RiderPose InBody(RiderPose p)
        {
            Vector3 L(Vector3 v) => body.InverseTransformPoint(v);
            p.Hip = L(p.Hip); p.Chest = L(p.Chest); p.Head = L(p.Head);
            p.HipL = L(p.HipL); p.HipR = L(p.HipR); p.KneeL = L(p.KneeL); p.KneeR = L(p.KneeR);
            p.FootL = L(p.FootL); p.FootR = L(p.FootR); p.ShoulderL = L(p.ShoulderL); p.ShoulderR = L(p.ShoulderR);
            p.ElbowL = L(p.ElbowL); p.ElbowR = L(p.ElbowR); p.HandL = L(p.HandL); p.HandR = L(p.HandR);
            p.PoleTipL = L(p.PoleTipL); p.PoleTipR = L(p.PoleTipR);
            var inverse = Quaternion.Inverse(body.rotation);
            p.PelvisFacing = inverse * p.PelvisFacing;
            p.ChestFacing = inverse * p.ChestFacing;
            p.Gaze = inverse * p.Gaze;
            p.KneeHint = inverse * p.KneeHint;
            return p;
        }

        /// <summary>Strikes a pose without a living rider, for other people.</summary>
        /// <summary>The pose input drawn last frame, as sent to other players online.</summary>
        public PoseInput CurrentInput => pose;

        public void Strike(in PoseInput input, MoveKind kind, Collider snow = null)
        {
            pose = input;
            pose.BodyScale = DrawnScale;
            Apply(RiderPoser.Compute(pose), kind, snow);
        }

        // ---------- sharing the figure with other players ----------

        /// <summary>The fall as it is drawn this frame, in the world, for sending to others.</summary>
        public bool TryFallFrame(ref FallFrame frame)
        {
            if (!motor || !motor.Crashed || motor.Fall == null) return false;
            float alpha = Mathf.Clamp01((Time.time - Time.fixedTime) / Mathf.Max(1e-4f, Time.fixedDeltaTime));
            frame.World = motor.Fall.Pose(alpha);
            frame.Present = 0;
            var kind = motor.Kind;
            for (int slot = 0; slot < RiderFall.GearCount; slot++)
            {
                bool has = slot == RiderFall.Mount
                    ? (kind == MoveKind.Horse || kind == MoveKind.Sled) && motor.Fall.Gear[slot].Present
                    : kind == MoveKind.Ski || (kind == MoveKind.Snowboard && slot == RiderFall.SkiLeft);
                if (!has) continue;
                motor.Fall.GearPlace(slot, frame.World, alpha, out frame.At[slot], out frame.Turn[slot]);
                frame.Present |= 1 << slot;
            }
            return true;
        }

        /// <summary>Shows the horse, sledge or vehicle that goes with a sport (a figure with no motor).</summary>
        public void ShowMount(MoveKind kind)
        {
            if (atv) SetActive(atv.transform, kind == MoveKind.Atv);
            if (car) SetActive(car.transform, kind == MoveKind.Car);
            if (snowmobile) SetActive(snowmobile.transform, kind == MoveKind.Snowmobile);
            if (sledge) SetActive(sledge.transform, kind == MoveKind.Sled);
            if (horse) SetActive(horse.transform, kind == MoveKind.Horse);
        }

        /// <summary>Draws another player's fall exactly as their own game has it.</summary>
        public void StrikeFallen(MoveKind kind, in FallFrame frame)
        {
            if (!fallen)
            {
                fallen = true;
                if (kind == MoveKind.Horse && horse) ShowReins(false);
            }
            body.localPosition = Vector3.zero;
            body.localRotation = Quaternion.identity;
            Apply(InBody(frame.World), kind, null);
            bool Has(int slot, in FallFrame f) => (f.Present & (1 << slot)) != 0;
            if (kind == MoveKind.Snowboard && Has(RiderFall.SkiLeft, frame)) LayAt(board, frame.At[RiderFall.SkiLeft], frame.Turn[RiderFall.SkiLeft]);
            if (kind == MoveKind.Ski)
            {
                if (Has(RiderFall.SkiLeft, frame)) LayAt(skiL, frame.At[RiderFall.SkiLeft], frame.Turn[RiderFall.SkiLeft]);
                if (Has(RiderFall.SkiRight, frame)) LayAt(skiR, frame.At[RiderFall.SkiRight], frame.Turn[RiderFall.SkiRight]);
                if (Has(RiderFall.PoleLeft, frame)) PoleAt(poleL, frame.At[RiderFall.PoleLeft], frame.Turn[RiderFall.PoleLeft]);
                if (Has(RiderFall.PoleRight, frame)) PoleAt(poleR, frame.At[RiderFall.PoleRight], frame.Turn[RiderFall.PoleRight]);
            }
            var mount = kind == MoveKind.Horse ? horse : kind == MoveKind.Sled ? sledge : null;
            if (mount && Has(RiderFall.Mount, frame)) mount.transform.SetPositionAndRotation(frame.At[RiderFall.Mount], frame.Turn[RiderFall.Mount]);
        }

        /// <summary>A figure with no motor gets up again.</summary>
        public void StandUp() { if (fallen) Recover(); }

        Vector3 heldIn, heldInL;    // the right and left hands as last drawn, in the body's frame

        int inView = -1;    // the prop held up before your own eyes this frame, placed once the camera has moved

        void Start()
        {
            foreach (var boot in new[] { bootL, bootR })
                if (boot) foreach (var part in boot.GetComponentsInChildren<SkinnedMeshRenderer>(true)) part.sharedMesh = BootFit.UnderTrousers(part.sharedMesh);
        }

        void OnEnable() => UnityEngine.Rendering.RenderPipelineManager.beginCameraRendering += InView;
        void OnDisable() => UnityEngine.Rendering.RenderPipelineManager.beginCameraRendering -= InView;

        /// <summary>
        /// Through your own eyes a cup brought to the mouth was right on the lens: a huge rim or
        /// the inside of it filled the picture, or it vanished past the near plane. It stays a
        /// little below and in front of the eyes and tips toward you, as a cup looks while you
        /// drink. Placed as the picture is drawn, after the camera has moved, so it does not shake.
        /// </summary>
        void InView(UnityEngine.Rendering.ScriptableRenderContext context, Camera seen)
        {
            if (inView < 0 || props == null || inView >= props.Length || !props[inView] || seen != Camera.main) return;
            if (!FollowCamera.InFirstPerson || !props[inView].gameObject.activeSelf) { inView = -1; return; }
            var eye = seen.transform;
            var flat = Vector3.ProjectOnPlane(eye.forward, Vector3.up);
            var level = Quaternion.LookRotation(flat.sqrMagnitude > 1e-4f ? flat : body.forward, Vector3.up);
            float sip = pose.Sip;
            bool drink = inView < 2;
            props[inView].position = eye.position + eye.rotation * new Vector3(0.07f - 0.05f * sip, -0.2f + 0.09f * sip, 0.36f - 0.06f * sip);
            props[inView].rotation = level * Quaternion.Euler(drink ? -sip * 38f : 0f, inView == 2 ? 90f * sip : 0f, 0f);
        }

        /// <summary>An axe in each fist, its pick to the ice: in the wall while the hand holds, swung back between.</summary>
        void HoldAxes()
        {
            if (axes == null || axes.Length != 2) return;
            bool show = pose.Ice > 0.35f;
            for (int i = 0; i < 2; i++)
            {
                if (!axes[i]) continue;
                SetActive(axes[i], show);
                if (!show) continue;
                RiderPoser.IceLimb(pose.IceCycle, i == 0 ? RiderPoser.IceHandL : RiderPoser.IceHandR, out _, out float drawn);
                var glove = i == 0 ? gloveL : gloveR;
                if (!glove || glove.parent != body) continue;
                var turn = Quaternion.Euler(Mathf.Atan(pose.IceTilt) * Mathf.Rad2Deg - drawn * 52f, 0f, 0f);
                axes[i].localPosition = TurnFist(glove, turn * Vector3.up, 1f, GearFit.GripInGlove(i == 0), true);
                axes[i].localRotation = turn;
            }
        }

        Renderer marshmallow;
        MaterialPropertyBlock toasted;
        static readonly int ToastedColour = Shader.PropertyToID("_BaseColor");

        /// <summary>
        /// The roasting stick: out over the fire from the fist, and for eating drawn back through it
        /// until the marshmallow on its end is at the mouth. The prop's origin is the marshmallow, the
        /// stick runs back along its -z.
        /// </summary>
        void HoldStick(Transform prop, in RiderPose p)
        {
            float up = Mathf.Clamp01(pose.Sip / 0.65f);
            if (!gloveR || gloveR.parent != body) return;
            var grip = TurnFist(gloveR, Vector3.forward, pose.Hold, GearFit.GripInGlove(false), false);
            var mouth = p.Head + p.Gaze * 0.15f + new Vector3(0f, -0.085f, 0f);
            float sway = Mathf.Sin(Time.time * 0.9f) * 1.6f;
            var over = Quaternion.Euler(1f + sway * 0.4f, -14f + sway, 0f) * Vector3.forward;
            var eat = mouth - grip;
            var dir = Vector3.Slerp(over, eat.sqrMagnitude > 1e-4f ? eat.normalized : over, up).normalized;
            grip = TurnFist(gloveR, dir, pose.Hold, GearFit.GripInGlove(false), true);
            prop.localPosition = grip + dir * Mathf.Lerp(0.98f, Mathf.Clamp(eat.magnitude, 0.12f, 0.3f), up);
            prop.localRotation = Quaternion.LookRotation(dir, Vector3.up);

            if (!marshmallow) marshmallow = prop.Find("Marshmallow")?.GetComponent<Renderer>();
            if (!marshmallow) return;
            float roasted = motor ? motor.Roasted : EmoteInfo.GoldenAt;
            int bites = motor ? EmoteInfo.Bitten(motor.Eating) : 0;
            float left = 1f - bites / (float)EmoteInfo.Bites;
            marshmallow.enabled = left > 0.01f;
            // Warm, it softens and sags a little; each bite takes a piece off the end.
            float soft = Mathf.Clamp01(roasted / EmoteInfo.GoldenAt);
            marshmallow.transform.localScale = new Vector3(1f + 0.1f * soft, 1f + 0.16f * soft, (1f - 0.06f * soft) * Mathf.Max(left, 0.01f));
            toasted ??= new MaterialPropertyBlock();
            toasted.SetColor(ToastedColour, EmoteInfo.MarshmallowColour(roasted));
            marshmallow.SetPropertyBlock(toasted);
        }

        /// <summary>Turns the right glove about its forearm so the fist closes round dir; returns where the fist holds.</summary>
        Vector3 TurnFist(Transform glove, Vector3 dir, float hold, Vector3 grip, bool turn)
        {
            var rot = glove.localRotation;
            var local = Quaternion.Inverse(rot) * dir;
            float flat = Mathf.Sqrt(local.x * local.x + local.z * local.z);
            if (turn && flat > 1e-3f)
            {
                float roll = Mathf.Atan2(local.x, local.z) * Mathf.Rad2Deg;
                if (roll > 90f) roll -= 180f; else if (roll < -90f) roll += 180f;
                rot *= Quaternion.Euler(0f, roll * Mathf.Clamp01(hold) * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.12f, 0.45f, flat)), 0f);
                glove.localRotation = rot;
            }
            return glove.localPosition + rot * grip;
        }

        /// <summary>
        /// A glass, mug or cigarette rides in the right glove, not at the wrist point: the glove is a
        /// half-closed fist, so the hand is first turned about the forearm until the fist's axis runs
        /// along the thing held, then the thing is put where the fingers close (a glass in the palm, a
        /// cigarette pinched at the fingertips). The poser aims this same spot at the mouth.
        /// </summary>
        void HoldInGlove(Transform prop, bool cigarette, float sip, float hold)
        {
            if (!gloveR || gloveR.parent != body || !gloveGrip) return;
            var at = gloveR.localPosition;
            var rot = gloveR.localRotation;
            var dir = cigarette
                ? Vector3.Slerp(new Vector3(0f, 0.7f, 0.7f), new Vector3(0f, 0.15f, 1f), sip).normalized
                : Quaternion.Euler(-sip * 55f, 0f, 0f) * Vector3.up;
            // Turn the glove about its forearm (local y) so the fist axis (local z) follows dir.
            var local = Quaternion.Inverse(rot) * dir;
            float flat = Mathf.Sqrt(local.x * local.x + local.z * local.z);
            if (flat > 1e-3f)
            {
                float roll = Mathf.Atan2(local.x, local.z) * Mathf.Rad2Deg;
                if (roll > 90f) roll -= 180f; else if (roll < -90f) roll += 180f;
                float w = Mathf.Clamp01(hold) * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.12f, 0.45f, flat));
                rot *= Quaternion.Euler(0f, roll * w, 0f);
                gloveR.localRotation = rot;
            }
            var grip = cigarette ? new Vector3(-0.04f, -0.095f, 0f) : GearFit.GripInGlove(false) + new Vector3(-0.004f, 0f, 0f);
            var centre = at + rot * grip;
            if (cigarette)
            {
                prop.localPosition = centre - dir * 0.015f;
                prop.localRotation = Quaternion.LookRotation(dir, Vector3.up);
            }
            else
            {
                prop.localPosition = centre + dir * 0.012f;
                prop.localRotation = Quaternion.FromToRotation(Vector3.up, dir);
            }
        }

        void ShowProp(in RiderPose p)
        {
            inView = -1;
            if (props == null) return;
            for (int i = 0; i < props.Length; i++)
            {
                if (!props[i]) continue;
                bool show = (motor ? motor.Emote : puppetProp) == (Emote)(i + 1);
                SetActive(props[i], show);
                if (!show) continue;
                if (i == (int)Emote.Marshmallow - 1) { HoldStick(props[i], p); continue; }
                // A drink tips toward the face as it is lifted.
                float tip = i < 2 ? -pose.Sip * 55f : 0f;
                // Food turns end-on as it comes up, so one end meets the lips instead of the
                // whole bun lying across the face.
                float bite = i == 2 ? pose.Sip : 0f;
                props[i].localPosition = heldIn + new Vector3(-0.01f, 0.045f - 0.025f * bite, 0.045f + 0.06f * bite);
                props[i].localRotation = Quaternion.Euler(tip, 90f * bite, 0f);
                if (i != 2) HoldInGlove(props[i], i == 3, pose.Sip, pose.Hold);
                if (motor && FollowCamera.InFirstPerson) inView = i;
                if (!motor && puppetPropRest is Vector3 rest)
                {
                    // Put down on the table while the hand is away, picked up as the hand comes
                    // to it: it goes from one to the other with the hand, never through the air alone.
                    float inHand = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.55f, 0.95f, pose.Hold));
                    var down = body.InverseTransformPoint(rest);
                    props[i].localPosition = Vector3.Lerp(down, props[i].localPosition, inHand);
                    props[i].localRotation = Quaternion.Slerp(Quaternion.Inverse(body.rotation), props[i].localRotation, inHand);
                }
            }
        }

        float visualSink;   // metres the body is drawn below the snow surface in deep powder

        void Apply(RiderPose p, MoveKind kind, Collider snow)
        {
            SkiShape.Sink = visualSink;
            try { ApplyPose(p, kind, snow); }
            finally { SkiShape.Sink = 0f; }
        }

        /// <summary>The slope under one walking boot, so the sole lies on the snow instead of cutting into it.</summary>
        Quaternion GroundSole(Vector3 foot, Collider snow)
        {
            float planted = RiderPoser.Planted(foot.y);
            if (!snow || planted <= 0f) return Quaternion.identity;
            const float toe = 0.13f, side = 0.07f;
            float front = SkiShape.GroundHeight(body, foot + Vector3.forward * toe, snow);
            float back = SkiShape.GroundHeight(body, foot - Vector3.forward * toe, snow);
            float right = SkiShape.GroundHeight(body, foot + Vector3.right * side, snow);
            float left = SkiShape.GroundHeight(body, foot - Vector3.right * side, snow);
            return RiderPoser.SoleOnSlope((front - back) / (2f * toe), (right - left) / (2f * side), planted);
        }

        void ApplyPose(RiderPose p, MoveKind kind, Collider snow)
        {
            bool skiing = kind == MoveKind.Ski, boarding = kind == MoveKind.Snowboard;
            // Feet first: following the snow can move an ankle, and the knee must follow.
            var footL = p.FootL;
            var footR = p.FootR;
            // Skis or a board that were taken off travel in the hand or on the back; they are
            // put aside while sitting down.
            // Put aside when sitting in the village; on a lift they are held upright beside you.
            // Indoors they are left by the door.
            bool putAside = kind != MoveKind.Walk || (motor ? motor.Carrying == CarryStyle.Hidden || motor.Crashed || (motor.Seated && !motor.HoldingForLift) || IndoorArea.At(motor.transform.position) : !puppetCarryDecided && pose.Sit > 0.5f);
            var carrying = putAside ? MoveKind.Walk : motor ? motor.StoredGear : puppetCarry;
            // Gear that popped off in a hard crash lies in the snow nearby instead of snapping onto the rider's back.
            bool skisEjected = hasEjected && kind == MoveKind.Walk && !p.Free && ejectedKind == MoveKind.Ski && (ejected[RiderFall.SkiLeft] || ejected[RiderFall.SkiRight]);
            bool boardEjected = hasEjected && kind == MoveKind.Walk && !p.Free && ejectedKind == MoveKind.Snowboard && ejected[RiderFall.SkiLeft];
            if (skisEjected && carrying == MoveKind.Ski) carrying = MoveKind.Walk;
            if (boardEjected && carrying == MoveKind.Snowboard) carrying = MoveKind.Walk;
            // In the wingsuit the skis are off: the feet are bare in the suit's legs.
            bool suited = motor ? motor.Wingsuit : puppetWingsuit;
            if (suited) { skiing = false; boarding = false; carrying = MoveKind.Walk; skisEjected = boardEjected = false; }
            SetActive(skiL.transform, skiing || carrying == MoveKind.Ski || (skisEjected && ejected[RiderFall.SkiLeft]));
            SetActive(skiR.transform, skiing || carrying == MoveKind.Ski || (skisEjected && ejected[RiderFall.SkiRight]));
            SetActive(board.transform, boarding || carrying == MoveKind.Snowboard || boardEjected);
            if (skiing) { AtFeet(skiL.transform); AtFeet(skiR.transform); }
            if (boarding) AtFeet(board.transform);
            // How each boot is tipped to lie flat on the deck under it.
            Quaternion soleL = Quaternion.identity, soleR = Quaternion.identity;
            if (p.Free) { }     // a fallen body is already clear of the snow; its gear is placed afterwards
            else if (boarding)
            {
                // One board under both feet: both move by however much the board does.
                var centre = (p.FootL + p.FootR) * 0.5f;
                centre.y = Mathf.Min(p.FootL.y, p.FootR.y);
                // Pushing, the back foot comes off the board: eased, so nothing pops. The board
                // stays strapped to the front foot, where it was: it does not slide under it.
                float kick = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.05f, 0.25f, pose.Push));
                var strappedFoot = p.KickLeft ? p.FootR : p.FootL;
                var toBack = Quaternion.Euler(0f, p.StanceYaw, 0f) * (p.KickLeft ? Vector3.left : Vector3.right);
                var held = strappedFoot + toBack * 0.27f;
                held.y = strappedFoot.y;
                centre = Vector3.Lerp(centre, held, kick);
                var boardFlex = motor ? currentFlexBoard : default;
                float moved = board.Shape(body, centre, p.SkiYawL, p.SkiRollL, p.SkiBendL, snow, boardFlex).y - centre.y;
                if (motor && motor.Grinding) moved += board.RestOnRail(motor.RailPath, motor.RailHalfWidth);
                float rail = moved - (board.Stand(centre, out _).y - RiderPoser.AnkleHeight);
                if (!(motor && motor.Grinding)) rail = 0f;
                // The back foot is on the snow beside it while pushing.
                if (p.KickLeft)
                {
                    footR = Strapped(board, footR, rail, out soleR);
                    var strapped = Strapped(board, footL, rail, out var strappedSole);
                    footL = Vector3.Lerp(strapped, footL + Vector3.up * moved, kick);
                    soleL = Quaternion.Slerp(strappedSole, Quaternion.identity, kick);
                }
                else
                {
                    footL = Strapped(board, footL, rail, out soleL);
                    var strapped = Strapped(board, footR, rail, out var strappedSole);
                    footR = Vector3.Lerp(strapped, footR + Vector3.up * moved, kick);
                    soleR = Quaternion.Slerp(strappedSole, Quaternion.identity, kick);
                }
            }
            else if (skiing)
            {
                // Across a slope the skis ride on their uphill edges, as real ones do: tipped
                // into the hill, not lying flat on it with the boots leaning out from the legs.
                if (snow && !(motor && (motor.Grinding || !motor.Grounded || motor.Crashed)))
                {
                    float hill = Mathf.Asin(Mathf.Clamp(body.InverseTransformDirection(Vector3.up).x, -1f, 1f)) * Mathf.Rad2Deg;
                    p.SkiRollL = OnEdge(p.SkiRollL, hill);
                    p.SkiRollR = OnEdge(p.SkiRollR, hill);
                }
                // Where a leg reaches out further than a boot gives sideways (skating, side-stepping), the ski goes over onto its edge with it.
                p.SkiRollL += BootFit.RollOver(Turn(p.SkiYawL, p.SkiRollL), p.KneeL - p.FootL, BootFit.OnSki);
                p.SkiRollR += BootFit.RollOver(Turn(p.SkiYawR, p.SkiRollR), p.KneeR - p.FootR, BootFit.OnSki);
                var flexL = motor ? currentFlexL : default;
                var flexR = motor ? currentFlexR : default;
                skiL.Pitch = p.FootPitchL; skiR.Pitch = p.FootPitchR;
                skiL.Shape(body, p.FootL, p.SkiYawL, p.SkiRollL, p.SkiBendL, snow, flexL);
                skiR.Shape(body, p.FootR, p.SkiYawR, p.SkiRollR, p.SkiBendR, snow, flexR);
                float liftL = 0f, liftR = 0f;
                if (motor && motor.Grinding)
                {
                    liftL = skiL.RestOnRail(motor.RailPath, motor.RailHalfWidth);
                    liftR = skiR.RestOnRail(motor.RailPath, motor.RailHalfWidth);
                }
                footL = Strapped(skiL, p.FootL, liftL, out soleL);
                footR = Strapped(skiR, p.FootR, liftR, out soleR);
            }
            else if (kind == MoveKind.Walk && pose.Ice < 0.5f)
            {
                footL.y += SkiShape.GroundHeight(body, footL, snow);
                footR.y += SkiShape.GroundHeight(body, footR, snow);
                soleL = GroundSole(p.FootL, snow);
                soleR = GroundSole(p.FootR, snow);
            }
            // With no ski or board under it a boot goes with the leg, and is lifted so that neither toe nor heel digs in.
            Quaternion walkL = Quaternion.identity, walkR = Quaternion.identity;
            bool loose = !p.Free && !skiing && !boarding;
            if (loose)
            {
                Quaternion Loose(ref Vector3 foot, Vector3 knee, float above, Quaternion sole, float yaw, float pitch)
                {
                    var flat = sole * Turn(yaw, 0f) * Quaternion.Euler(-pitch, 0f, 0f);
                    var turned = BootFit.Follow(flat, knee - foot, BootFit.Free);
                    foot.y += Mathf.Max(0f, BootFit.Depth(turned) - BootFit.Depth(flat) - Mathf.Max(0f, above));
                    return turned;
                }
                walkL = Loose(ref footL, p.KneeL + (footL - p.FootL), p.FootL.y - RiderPoser.AnkleHeight, soleL, p.SkiYawL, p.FootPitchL);
                walkR = Loose(ref footR, p.KneeR + (footR - p.FootR), p.FootR.y - RiderPoser.AnkleHeight, soleR, p.SkiYawR, p.FootPitchR);
            }
            if (!p.Free)
            {
                // Bones have a fixed length. If the snow takes a foot further off than the leg
                // can reach, the hips come down to it: the leg never stretches.
                RiderPoser.Reachable(ref p, footL, footR);
                // A ski boot holds the shin: with the ski on edge the knee goes the same way, so the
                // leg stays in the boot instead of the boot tipping away under it.
                var hintL = skiing ? KneeOverEdge(p.KneeHint, p.SkiYawL, p.SkiRollL) : p.KneeHint;
                var hintR = skiing ? KneeOverEdge(p.KneeHint, p.SkiYawR, p.SkiRollR) : p.KneeHint;
                p.KneeL = RiderPoser.SolveJoint(p.HipL, footL, RiderPoser.Thigh, RiderPoser.Shin, hintL);
                p.KneeR = RiderPoser.SolveJoint(p.HipR, footR, RiderPoser.Thigh, RiderPoser.Shin, hintR);
                lastDrawn = p;
                lastDrawn.FootL = footL;
                lastDrawn.FootR = footR;
                hasDrawn = true;
            }

            // The jacket bends at the waist: rounded forward when crouched or seated,
            // and twisted at the chest relative to the hips (counter-rotation, spin wind-up, switch).
            var stance = p.Free ? p.PelvisFacing : Quaternion.Euler(0f, p.StanceYaw, 0f);
            var chestStance = p.Free ? p.ChestFacing : Quaternion.Euler(0f, p.StanceYaw + p.Twist, 0f);
            var midStance = p.Free ? Quaternion.Slerp(stance, chestStance, 0.5f)
                                   : Quaternion.Euler(0f, p.StanceYaw + p.Twist * 0.5f, 0f);
            var spine = p.Chest - p.Hip;
            var backward = Vector3.ProjectOnPlane(midStance * Vector3.back, spine.normalized).normalized;
            float hunch = 0.025f + 0.07f * Mathf.Max(Mathf.Max(pose.Tuck, pose.Grab), Mathf.Max(0f, pose.Flip) * pose.Air) + 0.02f * pose.Sit;
            var hem = p.Hip - spine.normalized * 0.075f;
            var waist = Vector3.Lerp(p.Hip, p.Chest, 0.48f) + backward * hunch;
            torsoTurn = p.Free ? chestStance : Quaternion.FromToRotation(Vector3.up, spine) * chestStance;
            // The hem stays square on the hips while the chest turns above it: a turned hem would
            // cut into the thighs (riding switch, winding up a spin).
            if (torso && torso.gameObject.activeInHierarchy)
                torso.Shape(hem, waist, p.Chest + spine.normalized * 0.065f, stance * Vector3.right, chestStance * Vector3.right);
            if (pelvis && pelvis.gameObject.activeInHierarchy)
            {
                pelvis.localPosition = p.Hip - spine.normalized * 0.045f;      // under the jacket, not out through its front
                pelvis.localRotation = stance;
            }

            head.localPosition = p.Head;
            // A zero gaze (a pose never given one) would log an error every frame and face nowhere.
            if (p.Gaze.sqrMagnitude > 1e-6f) head.localRotation = Quaternion.LookRotation(p.Gaze);
            if (neck && neck.gameObject.activeInHierarchy)
            {
                neck.localPosition = Vector3.Lerp(p.Chest, p.Head, 0.5f);
                neck.localRotation = Quaternion.FromToRotation(Vector3.up, p.Head - p.Chest);
            }
            backpack.localRotation = torsoTurn;
            // On the jacket's back. Bent over, the skinned back rounds out behind the straight
            // hip-to-chest line, so the pack sits further out or it sinks into the jacket.
            float bent = Mathf.Clamp01(1f - Vector3.Dot(spine.normalized, Vector3.up));
            float packOut = skins != null && skins.Length > 0 ? 0.168f + 0.11f * bent : 0.175f;
            backpack.localPosition = Vector3.Lerp(p.Hip, p.Chest, 0.66f) + torsoTurn * new Vector3(0f, 0f, -(packOut + packPush));

            var across = stance * Vector3.right;
            var upperAcross = chestStance * Vector3.right;
            if (legL && legL.gameObject.activeInHierarchy) legL.Shape(p.HipL, p.KneeL, footL + Vector3.up * 0.02f, across);
            if (legR && legR.gameObject.activeInHierarchy) legR.Shape(p.HipR, p.KneeR, footR + Vector3.up * 0.02f, across);
            if (kneeL && kneeL.gameObject.activeInHierarchy) Joint(kneeL, p.HipL, p.KneeL, footL, p.KneeHint);
            if (kneeR && kneeR.gameObject.activeInHierarchy) Joint(kneeR, p.HipR, p.KneeR, footR, p.KneeHint);
            var shoulderL = Vector3.Lerp(p.ShoulderL, p.Chest, 0.12f);
            var shoulderR = Vector3.Lerp(p.ShoulderR, p.Chest, 0.12f);
            // Where the wing's risers clip on, in the world: the old shoulder joints are hidden
            // under the skinned body and no longer follow the pose.
            ShoulderPointL = body.TransformPoint(shoulderL);
            ShoulderPointR = body.TransformPoint(shoulderR);
            if (armL && armL.gameObject.activeInHierarchy) armL.Shape(shoulderL, p.ElbowL, p.HandL, upperAcross);
            if (armR && armR.gameObject.activeInHierarchy) armR.Shape(shoulderR, p.ElbowR, p.HandR, upperAcross);
            if (joints != null && joints.Length >= 2)
            {
                if (joints[0] && joints[0].gameObject.activeInHierarchy) joints[0].localPosition = shoulderL;
                if (joints[1] && joints[1].gameObject.activeInHierarchy) joints[1].localPosition = shoulderR;
            }
            Glove(gloveL, p.ElbowL, p.HandL);
            Glove(gloveR, p.ElbowR, p.HandR);
            HoldAxes();

            if (p.Free)
            {
                FreeBoot(bootL, footL, p.KneeL, stance);
                FreeBoot(bootR, footR, p.KneeR, stance);
            }
            else if (boarding)
            {
                Boot(bootL, footL, p.SkiYawL, p.SkiRollL, 80f, soleL);
                Boot(bootR, footR, p.SkiYawL, p.SkiRollL * (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.05f, 0.25f, pose.Push))), 95f, soleR);
            }
            else
            {
                if (loose)
                {
                    BootAt(bootL, footL, walkL);
                    BootAt(bootR, footR, walkR);
                }
                else
                {
                    Boot(bootL, footL, p.SkiYawL, p.SkiRollL, 0f, soleL);
                    Boot(bootR, footR, p.SkiYawR, p.SkiRollR, 0f, soleR);
                }
            }

            bool ownEyes = motor && ((motor.Sitting && CasinoStation.Active) || FollowCamera.InFirstPerson);
            heldIn = p.HandR;
            heldInL = p.HandL;
            Vector3 shinL = p.KneeL - footL, shinR = p.KneeR - footR;
            if (skins != null)
                foreach (var skin in skins)
                    if (skin && skin.gameObject.activeInHierarchy)
                    {
                        if (motor) skin.EnsureHeadlamp();
                        // At a casino seat the camera is at your own eyes (FollowCamera): the head is
                        // hidden on this screen only, remote copies of you keep theirs.
                        skin.Follow(p, footL, footR, stance, chestStance, head, bootL, bootR, shoulderL, shoulderR, ownEyes);
                        if (backpack && skin.PackAt(out var packAt, out var packTurn)) { backpack.localPosition = packAt; backpack.localRotation = packTurn; }
                        shinL = skin.ShinL;         // the leg that is seen bends by its own lengths
                        shinR = skin.ShinR;
                        // The gloves go on the body's own forearms, not the pose's.
                        if (skin.GlovesSolved && gloveL && gloveR && gloveL.parent == skin.body)
                        {
                            gloveL.localRotation = skin.GloveL;
                            gloveR.localRotation = skin.GloveR;
                            gloveL.localPosition = skin.GloveAtL;
                            gloveR.localPosition = skin.GloveAtR;
                        }
                        // What is held goes in the hand as the body drew it: its arm is not the
                        // pose's length, and a cup put at the pose's hand hung beside the fingers.
                        if (skin.GlovesSolved && skin.body == body) { heldIn = skin.GloveAtR; heldInL = skin.GloveAtL; }
                    }

            ShowProp(p);
            bool poles = (skiing && pose.Rope < 0.5f) || pose.Climb > 0.5f;
            bool poleLEjected = !poles && skisEjected && ejected[RiderFall.PoleLeft];
            bool poleREjected = !poles && skisEjected && ejected[RiderFall.PoleRight];
            SetActive(poleL, poles || poleLEjected);
            SetActive(poleR, poles || poleREjected);
            SetCuffs(shinL, shinR);
            if (carrying != MoveKind.Walk) Carry(carrying, p);
            if (skisEjected)
            {
                if (ejected[RiderFall.SkiLeft]) LayAt(skiL, ejectedPos[RiderFall.SkiLeft], ejectedRot[RiderFall.SkiLeft]);
                if (ejected[RiderFall.SkiRight]) LayAt(skiR, ejectedPos[RiderFall.SkiRight], ejectedRot[RiderFall.SkiRight]);
                if (poleLEjected) PoleAt(poleL, ejectedPos[RiderFall.PoleLeft], ejectedRot[RiderFall.PoleLeft]);
                if (poleREjected) PoleAt(poleR, ejectedPos[RiderFall.PoleRight], ejectedRot[RiderFall.PoleRight]);
            }
            else if (boardEjected)
            {
                LayAt(board, ejectedPos[RiderFall.SkiLeft], ejectedRot[RiderFall.SkiLeft]);
            }
            if (!poles) return;
            // The poles go in the hands as the body drew them: its arms are not the pose's
            // length, and climbing on foot above all the grips hung off beside the gloves.
            // Each pole is moved whole, so it keeps its length and the way it points.
            if (!p.Free)
            {
                var gripL = heldInL;
                var gripR = heldIn;
                if (gloveGrip && gloveL && gloveR && gloveL.parent == body && gloveR.parent == body)
                {
                    // First turn each fist about its forearm so its axis runs along the pole it holds,
                    // else the pole crosses the fingers at an angle instead of sitting inside them.
                    gloveL.localRotation *= Quaternion.Euler(0f, GearFit.GripRoll(gloveL.localRotation, p.PoleTipL - p.HandL), 0f);
                    gloveR.localRotation *= Quaternion.Euler(0f, GearFit.GripRoll(gloveR.localRotation, p.PoleTipR - p.HandR), 0f);
                    // The modelled glove curls round the grip, which is not at its wrist.
                    gripL = gloveL.localPosition + gloveL.localRotation * GearFit.GripInGlove(true);
                    gripR = gloveR.localPosition + gloveR.localRotation * GearFit.GripInGlove(false);
                }
                var shiftL = gripL - p.HandL;
                var shiftR = gripR - p.HandR;
                p.HandL += shiftL; p.PoleTipL += shiftL;
                p.HandR += shiftR; p.PoleTipR += shiftR;
            }
            if (skiing && pose.Drag > 0.5f && !p.Free)
            {
                // On a drag lift both ski poles are held together in the free hand, pointing back.
                bool rightFree = !pose.Platter && pose.DragSide > 0f;
                var hand = rightFree ? p.HandR : p.HandL;
                var tipA = rightFree ? p.PoleTipR : p.PoleTipL;
                float outSide = rightFree ? 1f : -1f;
                var handB = hand + new Vector3(outSide * 0.032f, -0.01f, 0.012f);
                var tipB = RiderPoser.KeepPole(handB, tipA + new Vector3(outSide * 0.06f, 0.03f, 0.01f));
                if (snow)
                {
                    if (rightFree)
                    {
                        tipA = OnSnow(hand, tipA, snow, ref raisedR);
                        tipB = OnSnow(handB, tipB, snow, ref raisedL);
                    }
                    else
                    {
                        tipA = OnSnow(hand, tipA, snow, ref raisedL);
                        tipB = OnSnow(handB, tipB, snow, ref raisedR);
                    }
                }
                Bone(rightFree ? poleR : poleL, hand, tipA, 0.025f);
                Bone(rightFree ? poleL : poleR, handB, tipB, 0.025f);
                return;
            }
            if ((skiing || pose.Climb > 0.5f) && snow && !p.Free)
            {
                p.PoleTipL = OnSnow(p.HandL, p.PoleTipL, snow, ref raisedL);
                p.PoleTipR = OnSnow(p.HandR, p.PoleTipR, snow, ref raisedR);
            }
            // On a chairlift both poles end up in the left hand; the right one is passed
            // across as the body sits, keeping its length (both tips hang the same way).
            float together = skiing && !p.Free ? RiderPoser.ChairPoleHand(pose.Sit, pose.Chair) : 0f;
            if (together > 0f)
            {
                var handB = Vector3.Lerp(p.HandR, p.HandL + new Vector3(-0.032f, -0.01f, 0.012f), together);
                var tipB = Vector3.Lerp(p.PoleTipR, p.PoleTipL + new Vector3(-0.06f, 0.03f, 0.01f), together);
                Bone(poleL, p.HandL, p.PoleTipL, 0.025f);
                Bone(poleR, handB, tipB, 0.025f);
                return;
            }
            if (skiing && !p.Free && pose.Sit < 0.3f)
            {
                p.PoleTipL = PastBody(p.HandL, p.PoleTipL, -1f, ref swungL);
                p.PoleTipR = PastBody(p.HandR, p.PoleTipR, 1f, ref swungR);
            }
            Bone(poleL, p.HandL, p.PoleTipL, 0.025f);
            Bone(poleR, p.HandR, p.PoleTipR, 0.025f);
        }

        Quaternion swungL = Quaternion.identity, swungR = Quaternion.identity;
        readonly PoleClear.Rod[] rods = new PoleClear.Rod[6];

        /// <summary>The pole swung clear of the body as it is drawn, clothes and all; the swing itself is eased, so it never jumps.</summary>
        Vector3 PastBody(Vector3 hand, Vector3 tip, float side, ref Quaternion swung)
        {
            SkinBody skin = null;
            if (skins != null) foreach (var s in skins) if (s && s.gameObject.activeInHierarchy && s.body == body) skin = s;
            if (!skin) return tip;
            int count = skin.PoleRods(side, rods);
            float length = Vector3.Distance(hand, tip);
            var clear = PoleClear.Swing(hand, tip, side, rods, count, Mathf.Min(tip.y, RiderPoser.SnowLine));
            var wanted = Quaternion.FromToRotation(tip - hand, clear - hand);
            swung = Quaternion.Slerp(swung, wanted, 1f - Mathf.Exp(-22f * Time.deltaTime));
            return hand + swung * (tip - hand).normalized * length;
        }

        /// <summary>
        /// A pole's tip rests on the snow where it really is: a bump beside the skis lifts it
        /// immediately so it never pokes into the snow, and eases down smoothly once clear.
        /// </summary>
        Vector3 OnSnow(Vector3 hand, Vector3 tip, Collider snow, ref float raised)
        {
            float plant = RiderPoser.PlantFloor(motor ? motor.SinkDepth : 0f);
            float floor = SkiShape.GroundHeight(body, tip, snow) + plant;
            float wanted = Mathf.Max(0f, floor - tip.y);
            raised = wanted >= raised
                ? wanted
                : Mathf.Lerp(raised, wanted, 1f - Mathf.Exp(-8f * Time.deltaTime));
            if (raised <= 0.002f) return tip;
            var lifted = RiderPoser.KeepPole(hand, tip, tip.y + raised);
            // Swinging the tip out moves it to a new spot on the slope; re-check once against uphill snow.
            float floor2 = SkiShape.GroundHeight(body, lifted, snow) + plant;
            if (lifted.y < floor2)
            {
                raised = Mathf.Max(raised, floor2 - tip.y);
                lifted = RiderPoser.KeepPole(hand, lifted, floor2);
            }
            return lifted;
        }
        float raisedL, raisedR;

        /// <summary>Sets a joint's cap at the bend, facing the way the joint points.</summary>
        static void Joint(Transform cap, Vector3 root, Vector3 joint, Vector3 end, Vector3 hint)
        {
            if (!cap) return;
            var shaft = ((joint - root).normalized + (end - joint).normalized).normalized;
            var outward = Vector3.ProjectOnPlane(joint - (root + end) * 0.5f, shaft);
            if (outward.sqrMagnitude < 1e-5f) outward = Vector3.ProjectOnPlane(hint, shaft);
            cap.localPosition = joint;
            if (outward.sqrMagnitude > 1e-6f && shaft.sqrMagnitude > 1e-6f) cap.localRotation = Quaternion.LookRotation(outward.normalized, -shaft);
        }

        /// <summary>A hand continues the line of its forearm.</summary>
        static void Glove(Transform glove, Vector3 elbow, Vector3 hand)
        {
            glove.localPosition = hand;
            glove.localRotation = Quaternion.FromToRotation(Vector3.down, (hand - elbow).normalized);
        }

        static void AtFeet(Transform gear)
        {
            gear.localPosition = Vector3.zero;
            gear.localRotation = Quaternion.identity;
        }

        /// <summary>The cuffs of the boots lie along the shins standing in them.</summary>
        void SetCuffs(Vector3 shinL, Vector3 shinR)
        {
            if (cuffL) cuffL.localRotation = BootFit.Cuff(bootL.localRotation, shinL);
            if (cuffR) cuffR.localRotation = BootFit.Cuff(bootR.localRotation, shinR);
        }

        /// <summary>Places the carried skis or board: upright behind the back, or flat against the right hand.</summary>
        /// <summary>How big the body is drawn in the world (style height, an NPC's size); seat fittings are built at 1.</summary>
        float DrawnScale => body ? Mathf.Max(0.5f, body.lossyScale.y) : 1f;

        void Carry(MoveKind gear, in RiderPose p)
        {
            float fit = RiderPoser.Fit(pose);
            bool onBack = (motor ? motor.CarryOnBack && !motor.HoldingForLift : puppetCarryOnBack)
                          || ((pose.Climb > 0.5f || pose.Hold > 0.5f || pose.Ice > 0.1f) && !(motor && motor.HoldingForLift));     // climbing and eating need the hands
            if (pose.Chair && pose.Sit > 0.5f)
            {
                // Clipped into the rack at the end of the chair, tips up.
                var clipped = Quaternion.Euler(0f, 90f, 0f) * Quaternion.Euler(-90f, 0f, 0f);
                var rack = RiderPoser.ChairRack * fit;
                if (gear == MoveKind.Ski)
                {
                    Lay(skiL, rack + new Vector3(0f, 0f, -0.07f), clipped);
                    Lay(skiR, rack + new Vector3(0f, 0f, 0.07f), clipped);
                }
                else Lay(board, rack, clipped);
                return;
            }
            if (!onBack && pose.Sit > 0.5f)
            {
                // Stood on end beside the right leg, in front of the seat and behind the bar.
                var standing = Quaternion.Euler(-90f, 0f, 0f);
                float middle = RiderPoser.SeatedGrip.y - 0.12f;
                if (gear == MoveKind.Ski)
                {
                    Lay(skiL, new Vector3(p.HandR.x + 0.02f, middle, p.HandR.z + 0.01f), standing);
                    Lay(skiR, new Vector3(p.HandR.x + 0.13f, middle, p.HandR.z + 0.01f), standing);
                }
                else Lay(board, new Vector3(p.HandR.x + 0.16f, middle - 0.08f, p.HandR.z), standing);
                return;
            }
            var spine = torsoTurn;
            var back = Vector3.Lerp(p.Hip, p.Chest, 0.55f) + spine * new Vector3(0f, 0.06f, -0.262f);      // resting against the pack
            var upright = spine * Quaternion.Euler(-90f, 0f, 0f);

            if (gear == MoveKind.Ski)
            {
                if (onBack)
                {
                    Lay(skiL, back + spine * new Vector3(-0.09f, 0f, 0f), spine * Quaternion.Euler(0f, 0f, -6f) * Quaternion.Euler(-90f, 0f, 0f));
                    Lay(skiR, back + spine * new Vector3(0.09f, 0f, -0.03f), spine * Quaternion.Euler(0f, 0f, 6f) * Quaternion.Euler(-90f, 0f, 0f));
                }
                else if (pose.ShoulderCarry > 0.5f)
                {
                    ShoulderLine(p, out var middle, out var along);
                    var edgeways = Quaternion.LookRotation(along, Vector3.up) * Quaternion.Euler(0f, 0f, 90f);
                    Lay(skiL, middle, edgeways);
                    Lay(skiR, middle + Vector3.right * 0.055f, edgeways);
                    TurnFist(gloveR, along, 1f, GearFit.GripInGlove(false), true);      // the fingers close round the edges
                }
                else
                {
                    var level = Quaternion.Euler(-7f, 0f, 0f) * Quaternion.Euler(0f, 0f, 90f);
                    Lay(skiL, p.HandR + new Vector3(0.045f, -0.03f, 0.08f), level);
                    Lay(skiR, p.HandR + new Vector3(0.1f, -0.03f, 0.08f), level);
                }
            }
            else
            {
                if (onBack) Lay(board, back, upright);
                else Lay(board, p.HandR + new Vector3(0.08f, 0.02f, 0.03f), Quaternion.Euler(-6f, 0f, 0f) * Quaternion.Euler(0f, 0f, 90f));
            }
        }

        /// <summary>
        /// Skis over the right shoulder: they rest on it on their edges, tips forward and a little down, tails up behind,
        /// and the right hand lies on them in front. Gives the middle of the inner ski and where its tip points.
        /// </summary>
        public static void ShoulderLine(in RiderPose p, out Vector3 middle, out Vector3 along)
        {
            var rest = p.ShoulderR + RiderPoser.ShoulderRest;              // half a ski's width over the jacket
            along = RiderPoser.ShoulderAlong;                              // straight ahead, so the tails pass beside the head
            middle = rest - along * 0.12f;                                 // the bindings just behind the shoulder: in balance
        }

        /// <summary>Builds a ski flat, then moves it so that its middle is at a place with a rotation.</summary>
        void Lay(SkiShape ski, Vector3 middle, Quaternion rotation)
        {
            ski.Shape(body, new Vector3(0f, RiderPoser.AnkleHeight, 0f), 0f, 0f, 0f, null);
            var centre = new Vector3(0f, 0.027f, ski.mountOffset);
            ski.transform.localRotation = rotation;
            ski.transform.localPosition = middle - rotation * centre;
        }

        /// <summary>
        /// A ski's edge angle with the slope's own pull added: standing or running across a
        /// hill the ski is tipped onto its uphill edge (its base turned most of the way back
        /// to level); a turn that already tips it further keeps its own angle.
        /// </summary>
        static float OnEdge(float roll, float hill)
        {
            float hold = Mathf.Clamp(hill * 0.85f, -42f, 42f);
            if (Mathf.Abs(hold) < 0.5f) return roll;
            if (roll * hold >= 0f) return Mathf.Sign(hold) * Mathf.Max(Mathf.Abs(roll), Mathf.Abs(hold));
            // Turning the other way (down the hill): the slope's tip fades as the turn's grows.
            return roll + hold * Mathf.Clamp01(1f - Mathf.Abs(roll) / 25f);
        }

        /// <summary>Which way a knee bends when its boot is tipped onto an edge: out over it.</summary>
        static Vector3 KneeOverEdge(Vector3 hint, float yaw, float roll)
        {
            var side = Quaternion.Euler(0f, yaw, 0f) * Vector3.right;
            var bent = hint.normalized + side * (Mathf.Sin(roll * Mathf.Deg2Rad) * 1.6f);
            return bent.sqrMagnitude > 1e-6f ? bent.normalized : hint;
        }

        /// <summary>An ankle moved onto the deck under it, with the tilt its boot needs to lie flat there.</summary>
        static Vector3 Strapped(SkiShape deck, Vector3 ankle, float lift, out Quaternion sole)
        {
            var on = deck.Stand(ankle, out var up);
            sole = Quaternion.FromToRotation(deck.LaidUp, up);
            on.y += lift;
            return on;
        }

        static Quaternion Turn(float yaw, float roll) => Quaternion.Euler(0f, yaw, 0f) * Quaternion.Euler(0f, 0f, -roll);

        static void BootAt(Transform boot, Vector3 ankle, Quaternion rotation)
        {
            boot.localPosition = ankle - rotation * BootFit.Ankle;
            boot.localRotation = rotation;
        }

        static void Boot(Transform boot, Vector3 ankle, float yaw, float roll, float stance, Quaternion tilt, float pitch = 0f)
        {
            // Tip with the ski or board first, then turn the boot to its stance angle on it;
            // walking, it rolls from heel to toe (pitch, toes up positive).
            var rotation = tilt * (Quaternion.Euler(0f, yaw, 0f) * Quaternion.Euler(0f, 0f, -roll)
                                   * Quaternion.Euler(0f, stance, 0f) * Quaternion.Euler(-pitch, 0f, 0f));
            boot.localPosition = ankle + rotation * new Vector3(0f, -0.04f, 0.04f);
            boot.localRotation = rotation;
        }

        /// <summary>A boot on a leg lying any way at all: its sole square to the shin, the toe forward.</summary>
        static void FreeBoot(Transform boot, Vector3 ankle, Vector3 knee, Quaternion hips)
        {
            var up = (knee - ankle).normalized;
            var toe = Vector3.ProjectOnPlane(hips * Vector3.forward, up);
            if (toe.sqrMagnitude < 1e-4f) toe = Vector3.ProjectOnPlane(hips * Vector3.up, up);
            var rotation = Quaternion.LookRotation(toe.normalized, up);
            boot.localPosition = ankle + rotation * new Vector3(0f, -0.04f, 0.04f);
            boot.localRotation = rotation;
        }

        /// <summary>Stretches a capsule or cylinder (2 units tall) from one joint to the next.</summary>
        static void Bone(Transform bone, Vector3 from, Vector3 to, float width, float depth = 0f)
        {
            var along = to - from;
            bone.localPosition = (from + to) * 0.5f;
            bone.localRotation = Quaternion.FromToRotation(Vector3.up, along);
            bone.localScale = new Vector3(width, along.magnitude * 0.5f + width * 0.15f, depth > 0f ? depth : width);
        }

        void SetActive(Transform part, bool active)
        {
            if (pose.Poleless > 0.5f && (part == poleL || part == poleR)) active = false;    // let go of
            if (part.gameObject.activeSelf != active) part.gameObject.SetActive(active);
        }
    }
}
