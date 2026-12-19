using UnityEngine;

namespace Mountain
{
    /// <summary>What the body is doing. Amounts run from 0 to 1 so poses can blend smoothly.</summary>
    public struct PoseInput
    {
        public bool Skiing;
        public bool Board, Atv;     // snowboard stance or sitting at the wheel of a vehicle
        public float Climb;         // 0..1, trudging up a steep slope on two poles
        public float HandCarry;     // 0..1, carrying skis or a board in the right hand
        public float BrakeTurn;     // -1..1, hockey stop: skis swung across the direction of travel
        public float RailAcross;    // -1..1, skis turned across a rail
        public float Sit;           // on a seat: lift cabin, chair or bench
        public float Rope;          // holding a rope tow
        public bool Chair;          // sitting on a chairlift, which has a bar and a footrest
        public float Bar;           // 0..1, how far down the chairlift's safety bar is
        public bool Sledging, Mounted;      // sitting on a sledge; astride a horse
        public float BodyScale;     // how big the drawn body is (RiderStyle height, an NPC's size); 0 = not told, 1. Seats, handlebars and stirrups are built at 1 m, so their anchors are divided by it
        public float Bounce;                // the horse's back rising and falling, m
        public float Wing;          // 0..1, hands up on the wing's toggles
        public float Fly;           // 0..1, in the wingsuit: arms and legs spread to fill its wings
        public float SpeedBar;      // 0..1, under the wing: both feet pushing the speed bar out ahead
        public float Hold;          // 0..1, something held in the right hand
        public float Sip;           // 0..1, how far that hand is toward the mouth
        public bool Eating;         // what is held is food: lean in to the bite, not back as to a cup
        public bool Stick;          // what is held is a stick over a fire: its far end comes to the mouth, not the fist
        public float Chew;          // 0..1, the jaw working after a bite
        public float Tuck, Walk, Push, Brake, Air, Grab;
        public float Edge;          // -1..1
        public float Lean;          // how far the legs incline into the turn, deg (positive = right)
        public float CarveL, CarveR;    // -1..1, how far each ski is on edge; they change separately
        public float WalkPhase;     // radians
        public float Hill;          // skis across a slope: sideways part of true up in the body's frame, + = uphill to the right
        public float Run;           // 0..1, from a walk into a run
        public float Style;         // -1..1, a person's own way of walking: arm swing, elbow bend, stride
        public float Compress;      // m the hips have given under a bump or landing (negative: stretched)
        public float Pitch;         // 0..1, how steeply the slope falls ahead
        public float Breath;        // radians round one breath; the chest and shoulders rise and fall
        public float PushPhase;     // 0..1, one pole plant and skate cycle
        public float Herringbone;   // 0..1, climbing a slope on skis in a V stance
        public float Poleless;      // 0..1, the poles have been let go of
        public float SideStep;      // 0..1, climbing side on without poles, uphill to the left
        public Vector3 Grip;        // where a drag lift's pole is held, in the body's space (zero: DragGrip)

        // What the moment adds on top of the pose, from how the body is really moving (see BodyDynamics).
        public Vector3 Lag;         // m the trunk is thrown from its place by inertia, in the rider's space
        public Vector3 HandLag;     // m the hands trail behind or swing past, on top of that
        public float Turn;          // -1..1, how fast the body is turning (positive = right)
        public float Look;          // deg the head turns beyond where the pose has it look (positive = right)
        public float Speed;         // 0..1, how fast it is sliding
        public float Plant;         // 0..1 through one pole plant; 0 = none
        public float PlantSide;     // which pole is planted, -1 left or 1 right
        public float Spin, Flip;    // -1..1, how fast it spins (positive = right) and flips (positive = forward) in the air
        public float Windmill;      // 0..1, arms circling to find balance in the air
        public float Land;          // 0..1, reaching for a landing that is close
        public float Switch;        // 0..1, sliding backwards
        public float Drag;          // 0..1, pulled up by a drag lift's bar
        public bool Platter;        // platter/button lift: pole between the legs, disc behind the thighs
        public float DragSide;      // -1 left of T-bar, +1 right of T-bar, 0 solo (which hand holds the pole)
        public float Uphill;        // degrees of uphill slope under the skis on a drag lift, to stand upright
        public float Still;         // 0..1, standing about rather than going anywhere
        public Gesture Gesture;     // something done with the arms in passing
        public float Act;           // 0..1, how far into the gesture
        public float Idle;          // radians, a slow clock for weight shifts and glances (wraps at RiderPoser.IdleWrap)

        // Richer skiing, air, butter and rail cues (all default to 0 / None so existing callers stay unchanged).
        public GrabKind GrabStyle;  // which grab when Grab > 0 (None defaults to Safety)
        public float Tweak;         // 0..1, grab style/tweak intensity growing as a grab is held
        public float WindUp;        // -1..1, pre-spin shoulder lead/coil (positive = winding right)
        public float SlowSpin;      // 0..1, arms opening wide in the air to check/slow rotation
        public float SpotYaw;       // deg, head turning toward the upcoming landing heading
        public float SpotPitch;     // deg, head pitching down to spot the landing snow
        public float Pop;           // -1..1, pre-jump crouch/load (< 0) then explosive takeoff extension (> 0)
        public float Landing;       // 0..1, landing impact absorption severity
        public float Bump;          // 0..1, bump absorption share (legs fold under a steadier upper body)
        public float Unstable;      // 0..1, balance wobble on snow/air (arms flare and mini-windmill)
        public float Press;         // -1..1, butter/press weight shift (-1 tail .. +1 nose)
        public float RailWobble;    // -1..1, active side-to-side balance wobble on a rail or box
        public float RailSwitch;    // 0..1, mid-switch-up hop and quick pivot on a rail

        // Section A rider realism cues (all default to 0 so existing callers and tests stay unchanged).
        public float Unweight;      // 0..1, turn-initiation up-unweighting / extension during edge change
        public float Skid;          // 0..1, skidding/pivoting vs clean rail carving
        public float Fatigue;       // 0..1, tired rider: more upright stance, heavier breathing, tired arms
        public float SkiBoots;      // 0..1, walking in stiff alpine ski boots (locked ankles, clunky waddle)
        public float Ice;           // 0..1, on an ice wall with an axe in each hand
        public float IceCycle;      // strokes there, 0..1 round
        public float IceTilt;       // how far the wall goes in for each metre up
        public float ShoulderCarry; // 0..1, carrying skis resting over the right shoulder
        public float GoggleWipe;    // 0..1, right hand wiping snow off the goggles
        public float OwnEyes;       // 0..1, seen from the rider's own eyes: the hands are held where they show
        public float BindingClick;  // 0..1, stepping left/right boot down to click into ski bindings
    }

    /// <summary>Joint positions in the rider's own space: y = 0 is the snow, z is forward.</summary>
    public struct RiderPose
    {
        public Vector3 Hip, Chest, Head;
        public Vector3 HipL, HipR, KneeL, KneeR, FootL, FootR;
        public Vector3 ShoulderL, ShoulderR, ElbowL, ElbowR, HandL, HandR;
        public Vector3 PoleTipL, PoleTipR;
        public float SkiYawL, SkiYawR;      // degrees
        public float SkiRollL, SkiRollR;    // edge angle, degrees (positive = right edge down)
        public float SkiBendL, SkiBendR;    // how far the ski's ends curve toward the right, m
        public float FootPitchL, FootPitchR; // walking: toes up (+) at heel strike, heel up (-) at push-off, degrees
        public float WristL, WristR;        // walking: the hand bent forward (+) or back from the forearm, degrees
        public Vector3 Gaze;                // where the face points
        public Vector3 KneeHint;            // which way the knees bend
        public float StanceYaw;             // how far the body is turned from the direction of travel, deg
        public bool KickLeft;               // snowboard: the left foot is the one off the board pushing (riding switch)
        public float Twist;                 // how far the chest is turned against the hips, deg (positive = right)
        // A body that has left its feet (see RiderFall) can face any way up: these say how.
        public bool Free;
        public Quaternion PelvisFacing, ChestFacing;
    }

    /// <summary>
    /// Secondary motion: the trunk and the hands ride on springs, so a change of speed or
    /// direction throws them a little out of place and they swing back, overshooting a touch.
    /// Pure maths, shared by the player and by other people.
    /// </summary>
    public struct BodyDynamics
    {
        public const float MostLag = 0.15f, MostHandLag = 0.19f;
        const float Stiffness = 90f, Damping = 10.5f, HandStiffness = 52f, HandDamping = 6f;
        static readonly Vector3 LagPerAccel = new(0.007f, 0.008f, 0.010f), HandPerAccel = new(0.009f, 0.012f, 0.013f);

        public Vector3 Lag, HandLag;        // m, in the rider's space
        Vector3 lagSpeed, handSpeed, lastVelocity, pushed, felt;
        bool started;

        /// <param name="velocity">How the body is moving in the world, m/s.</param>
        /// <param name="frame">The rider's own rotation, to turn the world into the body's space.</param>
        /// <param name="active">0 carried or sliding: the body is thrown against a change of speed.
        /// 1 walking or running: it leans into its own push instead.</param>
        /// <param name="shake">Any extra acceleration the body feels (a horse's back), m/s², in its own space.</param>
        /// <param name="sampled">For a speed that is only worked out in physics steps: the time those
        /// since the last call took, or 0 if there were none. Left out, the speed is new each call.</param>
        public void Step(Vector3 velocity, Quaternion frame, float dt, float active = 0f, Vector3 shake = default, float sampled = -1f)
        {
            if (dt <= 1e-5f) return;
            if (!started) { lastVelocity = velocity; started = true; }
            if (sampled != 0f)
            {
                pushed = (velocity - lastVelocity) / (sampled > 0f ? sampled : dt);
                lastVelocity = velocity;
                if (pushed.sqrMagnitude > 250f * 250f) pushed = Vector3.zero;     // put somewhere else at once, not pushed
            }
            var accel = pushed;
            var local = Quaternion.Inverse(frame) * accel + shake;
            // Physics changes speed in steps; what the body feels is smoother.
            felt = Vector3.Lerp(felt, local, 1f - Mathf.Exp(-16f * dt));
            var push = felt;
            push.z *= Mathf.Lerp(1f, -0.7f, Mathf.Clamp01(active));
            var target = Vector3.ClampMagnitude(-Vector3.Scale(push, LagPerAccel), MostLag);
            var handTarget = Vector3.ClampMagnitude(-Vector3.Scale(push, HandPerAccel), MostHandLag);
            // Small steps keep the springs steady even on a slow frame.
            for (float left = Mathf.Min(dt, 0.1f); left > 0f; left -= 0.008f)
            {
                float h = Mathf.Min(left, 0.008f);
                lagSpeed += ((target - Lag) * Stiffness - lagSpeed * Damping) * h;
                Lag += lagSpeed * h;
                handSpeed += ((handTarget - HandLag) * HandStiffness - handSpeed * HandDamping) * h;
                HandLag += handSpeed * h;
            }
            Lag = Vector3.ClampMagnitude(Lag, MostLag * 1.4f);
            HandLag = Vector3.ClampMagnitude(HandLag, MostHandLag * 1.4f);
        }

        /// <summary>A landing drives the trunk and the hands down, harder the faster you come down (m/s).</summary>
        public void Land(float impact)
        {
            float k = Mathf.Clamp(impact, 0f, 12f);
            lagSpeed += new Vector3(0f, -0.09f, 0.03f) * k;
            handSpeed += new Vector3(0f, -0.16f, 0.05f) * k;
        }
    }

    /// <summary>
    /// When the poles are planted: one touch as each new turn begins, with the pole on the
    /// inside of it. Pure rules, so they can be tested.
    /// </summary>
    public struct PolePlanter
    {
        public const float Duration = 0.62f;                // one whole plant, s
        public const float Touches = 0.36f;                 // how far through it the tip meets the snow
        public const float Starts = 0.2f, Ends = 0.1f;      // edge at which a turn begins, and is over
        public const float LongestWait = 0.2f;              // how late a plant may still start, s

        public float Plant;     // 0..1 through the plant; 0 = none
        public float Side;      // which pole, -1 left or 1 right
        float turn, waiting, waited;

        /// <summary>How long the tip stays in the snow, as a share of the plant: until the skier has gone by it.</summary>
        public static float Stay(float metresPerSecond) => Mathf.Clamp(0.74f / (Mathf.Max(metresPerSecond, 1f) * Duration), 0.05f, 0.3f);

        /// <param name="allowed">Whether this is skiing in which poles are planted at all.</param>
        public void Step(float edge, bool allowed, float dt) => Step(edge, allowed, dt, 0f);

        /// <param name="fatigue">0..1 rider fatigue: slows pole plant cadence smoothly when tired.</param>
        public void Step(float edge, bool allowed, float dt, float fatigue)
        {
            if (!allowed) waiting = 0f;
            else if (Mathf.Abs(edge) > Starts)
            {
                float side = Mathf.Sign(edge);
                if (side != turn) { turn = waiting = side; waited = 0f; }
            }
            else if (Mathf.Abs(edge) < Ends) turn = waiting = 0f;

            if (waiting != 0f)
            {
                // In quick turns the other arm may not have finished: this one follows as soon
                // as it has, but not so late that it would come in the middle of the turn.
                if (Plant <= 0f) { Side = waiting; Plant = 0.0001f; waiting = 0f; }
                else if ((waited += dt) > LongestWait) waiting = 0f;
            }
            if (Plant > 0f)
            {
                float dur = Duration * (1f + 0.35f * Mathf.Clamp01(fatigue));
                // A quick turn the other way: the arm hurries home, so the other pole comes in time.
                if (waiting != 0f) dur *= 0.5f;
                Plant += dt / dur;
                if (Plant >= 1f) Plant = 0f;
            }
        }
    }

    /// <summary>
    /// Procedural animation: computes every joint from a few numbers, with no animation files.
    /// It is a pure function, so it can be tested.
    /// </summary>
    public static partial class RiderPoser
    {
        public const float Thigh = 0.45f, Shin = 0.45f, UpperArm = 0.31f, ForeArm = 0.31f;
        public const float Torso = 0.52f, AnkleHeight = 0.15f;
        public const float FullCarveLean = 52f, MaxEdgeAngle = 62f, MaxSkiBend = 0.12f;
        const float Tau = Mathf.PI * 2f;

        public const float HockeyAngle = 76f;
        public const float PoleLength = 1.12f;
        /// <summary>How far above the tip the modelled basket sits, m (rider_gear: 1.04 of 1.20 m, squeezed 0.933).</summary>
        public const float BasketRise = 0.149f;
        /// <summary>The lowest a planted tip goes on hard snow, relative to the surface (negative = into the snow), m.
        /// The spike bites a few cm; powder lets it go deeper (see <see cref="PlantFloor"/>).</summary>
        public const float SnowLine = -0.05f;
        /// <summary>Where a planted tip rests relative to the surface: SnowLine on hard snow, deeper in powder by the
        /// sink depth until the basket rests on the surface (tip = -BasketRise).</summary>
        public static float PlantFloor(float sink) => -Mathf.Min(BasketRise, -SnowLine + Mathf.Max(0f, sink));
        // A pole plant: where the tip touches, as an angle from straight ahead out to its own
        // side, and the steepest the pole may stand, deg.
        const float PlantHeading = 26.5f, LeaveHeading = 138f, SteepestPlant = 77f, PlantDepth = 0f;
        public const float IdleWrap = Tau * 100f;      // the idle clock's period: every rate on it is a multiple of 0.01

        /// <summary>The ATV's handlebar: the middle it turns about, and how far out each grip is.</summary>
        public static readonly Vector3 HandlebarPivot = new(0f, 1.08f, 0.38f);
        public const float HandlebarHalf = 0.31f, HandlebarTurn = 28f;
        /// <summary>How far behind the rider a T-bar's vertical pole hangs (as it is built), m.</summary>
        public const float DragPoleBehind = 0.24f;
        /// <summary>Where the right hand steadies a solo T-bar's pole: behind the hip, under the pack.</summary>
        public static readonly Vector3 DragGrip = new(0.06f, 1.04f, -DragPoleBehind);
        /// <summary>How far ahead of the rider a platter's slanted pole passes at waist height, m.</summary>
        public const float PlatterPoleAhead = 0.16f;
        /// <summary>Where the right hand holds a platter's pole in front of the waist.</summary>
        public static readonly Vector3 PlatterGrip = new(0.04f, 1.12f, PlatterPoleAhead);

        public static RiderPose Compute(in PoseInput i)
        {
            var pose = Posed(i);
            Shift(ref pose, i);
            Inertia(ref pose, i);
            Lively(ref pose, i);
            SeenOnBoard(ref pose, i);
            Glance(ref pose, i);
            Hillside(ref pose, i);
            if (i.Hold > 0.01f) HandToMouth(ref pose, i);
            if (i.Act > 0.01f && i.Gesture != Gesture.None) Gesturing(ref pose, i);
            if (i.GoggleWipe > 0.001f) WipeGoggles(ref pose, i);
            // Standing, a pole is rigid and full length. Sitting down, taking a rope or climbing
            // it is carried some other way: that hand-over is eased, since switching at one
            // instant snapped the pole's length as the body passed halfway onto a seat.
            float rigid = PoleHeld(i);
            if (i.Skiing && !i.Board && rigid > 0f)
            {
                var keptL = KeepOnSnow(pose.HandL, pose.PoleTipL, KeepPole(pose.HandL, ClearBody(pose.HandL, pose.PoleTipL, -1f, pose)));
                var keptR = KeepOnSnow(pose.HandR, pose.PoleTipR, KeepPole(pose.HandR, ClearBody(pose.HandR, pose.PoleTipR, 1f, pose)));
                pose.PoleTipL = Vector3.Lerp(pose.PoleTipL, keptL, rigid);
                pose.PoleTipR = Vector3.Lerp(pose.PoleTipR, keptR, rigid);
            }
            return pose;
        }

        /// <summary>A tip that rested on the snow stays on it when the body push-out swings the pole aside
        /// (a hard carve pushed a planted tip 2-3 cm up into the air): slide it along the pole's reach back to the snow.</summary>
        static Vector3 KeepOnSnow(Vector3 hand, Vector3 before, Vector3 kept)
        {
            if (before.y > SnowLine + 0.01f || kept.y <= SnowLine + 1e-4f) return kept;
            float drop = hand.y - SnowLine;
            float reach = Mathf.Sqrt(Mathf.Max(0f, PoleLength * PoleLength - drop * drop));
            var flat = new Vector3(kept.x - hand.x, 0f, kept.z - hand.z);
            if (flat.sqrMagnitude < 1e-6f) return kept;
            flat = flat.normalized * reach;
            return new Vector3(hand.x + flat.x, SnowLine, hand.z + flat.z);
        }

        /// <summary>1 while the poles are held as poles, easing to 0 as the body sits, takes a rope or climbs.</summary>
        static float PoleHeld(in PoseInput i) => Unheld(i.Sit) * Unheld(i.Rope) * Unheld(i.Climb);

        static float Unheld(float amount) => 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.3f, 0.7f, amount));

        /// <summary>
        /// Across a slope a skier still stands upright, not square to the hillside: the body
        /// tips back toward true vertical about the feet, so the uphill leg folds and comes up,
        /// the downhill leg stays long, and the uphill ski leads a little.
        /// </summary>
        static void Hillside(ref RiderPose p, in PoseInput i)
        {
            float hill = Mathf.Clamp(i.Hill, -0.6f, 0.6f);
            if (!i.Skiing || i.Board || Mathf.Abs(hill) < 0.01f || i.Sit > 0.5f || i.Rope > 0.5f) return;
            float amount = (1f - i.Air) * (1f - 0.4f * i.Tuck);
            if (amount < 0.01f) return;
            // Not all the way: knees and hips angulate into the hill, the trunk only partly.
            var upright = new Vector3(hill * 0.85f * amount, 1f, 0f).normalized;
            var turn = Quaternion.FromToRotation(Vector3.up, upright);
            float up = Mathf.Sign(hill), lead = Mathf.Min(1f, Mathf.Abs(hill) / 0.25f) * 0.09f * amount;
            if (up > 0f) p.FootR.z += lead; else p.FootL.z += lead;
            var pivot = (p.FootL + p.FootR) * 0.5f;
            // Standing across a slope the skier sinks a little into both knees.
            var sink = Vector3.down * (Mathf.Min(1f, Mathf.Abs(hill) / 0.3f) * 0.05f * amount);
            Vector3 T(Vector3 v) => pivot + turn * (v - pivot) + sink;
            p.Hip = T(p.Hip); p.HipL = T(p.HipL); p.HipR = T(p.HipR);
            p.Chest = T(p.Chest); p.Head = T(p.Head);
            p.ShoulderL = T(p.ShoulderL); p.ShoulderR = T(p.ShoulderR);
            p.ElbowL = T(p.ElbowL); p.ElbowR = T(p.ElbowR);
            p.HandL = T(p.HandL); p.HandR = T(p.HandR);
            p.PoleTipL = AboveSnow(T(p.PoleTipL) - sink); p.PoleTipR = AboveSnow(T(p.PoleTipR) - sink);
            // Hips that would leave the downhill leg too short come down onto it.
            float longest = LongestLeg;
            float reach = Mathf.Max((p.HipL - p.FootL).magnitude, (p.HipR - p.FootR).magnitude);
            if (reach > longest)
            {
                var drop = Vector3.down * (reach - longest);
                p.Hip += drop; p.HipL += drop; p.HipR += drop; p.Chest += drop; p.Head += drop;
                p.ShoulderL += drop; p.ShoulderR += drop; p.ElbowL += drop; p.ElbowR += drop; p.HandL += drop; p.HandR += drop;
            }
            p.KneeL = SolveJoint(p.HipL, p.FootL, Thigh, Shin, p.KneeHint);
            p.KneeR = SolveJoint(p.HipR, p.FootR, Thigh, Shin, p.KneeHint);
        }

        /// <summary>
        /// The pose itself, before what the moment adds: weight shifts, inertia and glances.
        /// Poses built on another (a stop, the rope, the wing) start from Body, not from this,
        /// so breathing and the legs' give are laid on exactly once.
        /// </summary>
        static RiderPose Posed(in PoseInput i)
        {
            var pose = Body(i);
            Breathe(ref pose, i);
            Attack(ref pose, i);
            Absorb(ref pose, i);
            return pose;
        }

        /// <summary>The handlebar grip for one hand (-1 left, 1 right) with the bar turned by steer (-1..1).</summary>
        public static Vector3 HandlebarGrip(float side, float steer) =>
            HandlebarPivot + Quaternion.Euler(0f, steer * HandlebarTurn, 0f) * new Vector3(side * HandlebarHalf, 0f, 0f);

        /// <summary>
        /// Nobody stands quite still: the weight drifts from one leg to the other, the hip over
        /// the free leg drops and the shoulders tilt back against it.
        /// </summary>
        static void Shift(ref RiderPose p, in PoseInput i)
        {
            float s = i.Still * (1f - i.Walk) * (1f - i.Push) * (1f - i.Air);
            if (s < 0.01f || i.Sit > 0.01f || i.Mounted || i.Sledging || i.Atv || i.Wing > 0.5f
                || i.Rope > 0.5f || i.Drag > 0.5f) return;
            float w = Mathf.Sin(i.Idle * 0.31f) * 0.75f + Mathf.Sin(i.Idle * 0.13f + 2f) * 0.25f;     // + = on the right leg
            var hips = new Vector3(w * 0.058f, -Mathf.Abs(w) * 0.015f, 0f) * s;
            p.Hip += hips;
            p.HipL += hips + Vector3.down * (Mathf.Max(0f, w) * 0.022f * s);
            p.HipR += hips + Vector3.down * (Mathf.Max(0f, -w) * 0.022f * s);
            // The unweighted knee softens slightly forward as weight settles onto the standing leg.
            var kneeHintL = p.KneeHint + new Vector3(0f, 0f, Mathf.Max(0f, w) * 0.18f * s);
            var kneeHintR = p.KneeHint + new Vector3(0f, 0f, Mathf.Max(0f, -w) * 0.18f * s);
            p.KneeL = SolveJoint(p.HipL, p.FootL, Thigh, Shin, kneeHintL);
            p.KneeR = SolveJoint(p.HipR, p.FootR, Thigh, Shin, kneeHintR);
            var upper = hips * 0.55f;
            var tilt = Vector3.up * (w * 0.012f * s);
            p.Chest += upper; p.Head += upper;
            p.ShoulderL += upper + tilt; p.ShoulderR += upper - tilt;
            p.ElbowL += upper + tilt; p.ElbowR += upper - tilt;
            // Subtle natural hand relaxation / occasional weight-shift drift while standing on skis.
            var sway = i.Skiing && !i.Board ? new Vector3(w * 0.018f, -0.015f, -0.012f * Mathf.Sin(i.Idle * 0.47f)) * s : Vector3.zero;
            Rehand(ref p, i, p.HandL + upper * 0.8f + sway, p.HandR + upper * 0.8f + sway);
        }

        /// <summary>
        /// What inertia does: the trunk swings about the hips, keeping its length, and the free
        /// hands trail behind and swing past. Hands that hold something stay on it.
        /// </summary>
        static void Inertia(ref RiderPose p, in PoseInput i)
        {
            var lag = Vector3.ClampMagnitude(i.Lag, BodyDynamics.MostLag * 1.4f);
            var swing = Vector3.ClampMagnitude(i.HandLag, BodyDynamics.MostHandLag * 1.4f);
            if (lag.sqrMagnitude < 1e-8f && swing.sqrMagnitude < 1e-8f) return;
            bool baseHeld = i.Atv || i.Sledging || i.Rope > 0.5f || i.Sit > 0.5f;
            bool heldL = baseHeld || (i.Drag > 0.5f && !i.Platter && i.DragSide > 0f);
            bool heldR = baseHeld || (i.Drag > 0.5f && (i.Platter || i.DragSide <= 0f));
            if (heldL || heldR) lag *= 0.55f;
            // Pressed down (a compression, a landing) the trunk folds forward over the hips
            // rather than getting shorter; flung up, it straightens.
            var bend = new Vector3(lag.x, 0f, lag.z + Mathf.Max(0f, -lag.y) * 0.9f - Mathf.Max(0f, lag.y) * 0.25f);
            var moved = Bow(ref p, bend);
            // The head gives a little more on the neck, nodding with a landing.
            p.Head += Vector3.up * (Mathf.Min(0f, lag.y) * 0.25f);
            Rehand(ref p, i, heldL ? p.HandL : p.HandL + moved + swing, heldR ? p.HandR : p.HandR + moved + swing);
        }

        /// <summary>
        /// Where the head looks: into a turn, round ahead of a spin, spotting a landing in the
        /// last part of a rotation, and, standing about, slowly from one thing to the next.
        /// </summary>
        static void Glance(ref RiderPose p, in PoseInput i)
        {
            float yaw = i.Look + i.Turn * 22f + (i.Spin * 48f + i.WindUp * 26f) * i.Air + i.SpotYaw * i.Air;
            float pitch = i.SpotPitch * i.Air;
            if (i.Still > 0.001f)
            {
                yaw += i.Still * (Mathf.Sin(i.Idle * 0.23f) * 30f + Mathf.Sin(i.Idle * 0.61f + 1.3f) * 14f);
                pitch += i.Still * Mathf.Sin(i.Idle * 0.17f + 0.6f) * 9f;
            }
            // Counted before the glance and added to, so a look past straight behind is still
            // known to be one (read back from the gaze, it would wrap round to the other side).
            float wanted = FaceTurn(p);
            if (Mathf.Abs(yaw) >= 0.01f || Mathf.Abs(pitch) >= 0.01f)
            {
                yaw = Mathf.Clamp(yaw, -80f, 80f);
                pitch = Mathf.Clamp(pitch, -45f, 55f);
                var flat = Vector3.ProjectOnPlane(p.Gaze, Vector3.up);
                var right = flat.sqrMagnitude > 1e-4f ? Vector3.Cross(Vector3.up, flat.normalized) : Vector3.right;
                p.Gaze = Quaternion.AngleAxis(yaw, Vector3.up) * (Quaternion.AngleAxis(pitch, right) * p.Gaze);
                wanted += yaw;
            }
            Neck(ref p, wanted);
        }

        /// <summary>How far the head turns from the way the chest faces, at most, deg.</summary>
        public const float NeckTurn = 85f;

        /// <summary>How far the face is turned from the way the chest faces, deg (positive = right).</summary>
        static float FaceTurn(in RiderPose p)
        {
            var flat = new Vector3(p.Gaze.x, 0f, p.Gaze.z);
            if (flat.sqrMagnitude < 1e-4f) return 0f;
            return Mathf.DeltaAngle(p.StanceYaw + p.Twist, Mathf.Atan2(flat.x, flat.z) * Mathf.Rad2Deg);
        }

        /// <summary>
        /// A neck only turns so far: added up, a look back riding switch, a glance into the
        /// turn and an idle look round could screw the head round like an owl's.
        /// </summary>
        static void Neck(ref RiderPose p, float wanted)
        {
            var flat = new Vector3(p.Gaze.x, 0f, p.Gaze.z);
            if (p.Free || flat.sqrMagnitude < 1e-4f) return;
            float turn = Mathf.DeltaAngle(FaceTurn(p), NeckEase(wanted));
            if (Mathf.Abs(turn) > 1e-3f) p.Gaze = Quaternion.AngleAxis(turn, Vector3.up) * p.Gaze;
        }

        /// <summary>Where the neck starts to resist a turn, deg.</summary>
        public const float NeckFree = 60f;

        /// <summary>
        /// The head turns freely up to NeckFree, then ever more slowly as the neck tightens,
        /// never past NeckTurn: a smooth curve (same slope at NeckFree, no hard stop).
        /// </summary>
        public static float NeckEase(float wanted)
        {
            float size = Mathf.Abs(wanted);
            if (size <= NeckFree) return wanted;
            float room = NeckTurn - NeckFree;
            float eased = NeckFree + room * (float)System.Math.Tanh((size - NeckFree) / room);
            return Mathf.Sign(wanted) * eased;
        }

        /// <summary>Swings the chest about the hips by shift, keeping the spine its length; head, shoulders and elbows go with it.</summary>
        static Vector3 Bow(ref RiderPose p, Vector3 shift)
        {
            var spine = p.Chest - p.Hip;
            float length = spine.magnitude;
            var bent = spine + shift;
            if (length < 1e-4f || bent.sqrMagnitude < 1e-6f) return Vector3.zero;
            var moved = p.Hip + bent.normalized * length - p.Chest;
            p.Chest += moved; p.Head += moved;
            p.ShoulderL += moved; p.ShoulderR += moved;
            p.ElbowL += moved; p.ElbowR += moved;
            return moved;
        }

        /// <summary>Turns the shoulders (and the arms' bend with them) about the chest.</summary>
        static void TwistChest(ref RiderPose p, float degrees)
        {
            var turn = Quaternion.Euler(0f, degrees, 0f);
            var chest = p.Chest;
            p.ShoulderL = chest + turn * (p.ShoulderL - chest);
            p.ShoulderR = chest + turn * (p.ShoulderR - chest);
            p.ElbowL = chest + turn * (p.ElbowL - chest);
            p.ElbowR = chest + turn * (p.ElbowR - chest);
            p.Twist += degrees;
        }

        /// <summary>Puts the hands somewhere new: the arms keep their length and bend, and the poles come along.</summary>
        static void Rehand(ref RiderPose p, in PoseInput i, Vector3 handL, Vector3 handR)
        {
            Vector3 oldL = p.HandL, oldR = p.HandR;
            p.HandL = Reach(p.ShoulderL, handL);
            p.HandR = Reach(p.ShoulderR, handR);
            p.ElbowL = SolveJoint(p.ShoulderL, p.HandL, UpperArm, ForeArm, BendOf(p.ElbowL - p.ShoulderL, p.HandL - p.ShoulderL, -1f));
            p.ElbowR = SolveJoint(p.ShoulderR, p.HandR, UpperArm, ForeArm, BendOf(p.ElbowR - p.ShoulderR, p.HandR - p.ShoulderR, 1f));
            bool poles = i.Skiing && !i.Board && i.Sit < 0.5f && i.Rope < 0.5f && i.Climb < 0.5f;
            p.PoleTipL = FollowTip(p.PoleTipL, oldL, p.HandL, poles);
            p.PoleTipR = FollowTip(p.PoleTipR, oldR, p.HandR, poles);
        }

        /// <summary>Which way an elbow bends: as it did, unless the arm was straight and that says nothing.</summary>
        static Vector3 BendOf(Vector3 elbow, Vector3 hand, float side) =>
            Vector3.Cross(elbow, hand).sqrMagnitude > 1e-6f ? elbow : new Vector3(side * 0.7f, -0.4f, -0.6f);

        static Vector3 FollowTip(Vector3 tip, Vector3 oldHand, Vector3 hand, bool poles)
        {
            if ((tip - oldHand).sqrMagnitude < 1e-6f) return hand;      // no pole shown: it rides in the hand
            if (!poles) return tip + (hand - oldHand);
            // The tip follows the hand smoothly even close to the snow, so lateral inertia in
            // slalom turns never whips the pole round a stuck tip.
            tip += (hand - oldHand) * Mathf.Lerp(0.55f, 1f, Mathf.InverseLerp(SnowLine, SnowLine + 0.2f, tip.y));
            return KeepPole(hand, tip);
        }

        /// <summary>
        /// Keeps a ski pole shaft clear of the torso, hips and legs by nudging the tip outward
        /// to its own side whenever the shaft comes too close.
        /// </summary>
        public static Vector3 ClearBody(Vector3 hand, Vector3 tip, float side, in RiderPose p)
        {
            var knee = side < 0f ? p.KneeL : p.KneeR;
            var foot = side < 0f ? p.FootL : p.FootR;
            PushPoleOut(hand, ref tip, side, p.Chest, 0.23f);
            PushPoleOut(hand, ref tip, side, Vector3.Lerp(p.Hip, p.Chest, 0.5f), 0.21f);
            PushPoleOut(hand, ref tip, side, p.Hip, 0.21f);
            PushPoleOut(hand, ref tip, side, knee, 0.15f);
            PushPoleOut(hand, ref tip, side, foot, 0.13f);
            return tip;
        }

        static void PushPoleOut(Vector3 hand, ref Vector3 tip, float side, Vector3 centre, float radius)
        {
            var seg = tip - hand;
            float sqr = seg.sqrMagnitude;
            if (sqr < 1e-6f) return;
            float t = Mathf.Clamp01(Vector3.Dot(centre - hand, seg) / sqr);
            // Right by the hand the shaft cannot be swung clear. Faded in rather than cut off,
            // so the tip does not jump the moment the near point passes 8 % of the way down.
            float fade = Mathf.InverseLerp(0.04f, 0.12f, t);
            if (fade <= 0f) return;
            var delta = hand + seg * t - centre;
            float distSqr = delta.sqrMagnitude;
            if (distSqr >= radius * radius) return;
            float dist = Mathf.Sqrt(distSqr);
            var outward = delta;
            outward.x = side * Mathf.Max(Mathf.Abs(outward.x), 0.5f);
            outward.y = Mathf.Max(outward.y, 0f);
            outward = outward.sqrMagnitude > 1e-6f ? outward.normalized : new Vector3(side, 0f, 0f);
            tip += outward * ((radius - dist) / Mathf.Max(0.25f, t) * fade);
        }

        /// <summary>
        /// A pole is rigid: the tip goes a pole's length from the hand, toward where it was
        /// aimed, and if that is under the snow it swings up until it just rests on it.
        /// </summary>
        /// <param name="floor">The lowest the tip may go: the snow under it.</param>
        public static Vector3 KeepPole(Vector3 hand, Vector3 tip, float floor = SnowLine, float length = PoleLength)
        {
            var along = tip - hand;
            if (along.sqrMagnitude < 1e-6f) return tip;
            tip = hand + along.normalized * length;
            if (tip.y >= floor) return tip;
            float drop = hand.y - floor;
            float reach = Mathf.Sqrt(Mathf.Max(0f, length * length - drop * drop));
            var flat = new Vector3(along.x, 0f, along.z);
            flat = flat.sqrMagnitude > 1e-6f ? flat.normalized * reach : Vector3.back * reach;
            return new Vector3(hand.x + flat.x, floor, hand.z + flat.z);
        }

        /// <summary>How the legs answer the ground just ahead: up (positive) for a rise, down for a drop.</summary>
        public static float Anticipate(float relief) => Mathf.Clamp(relief * 0.42f, -0.06f, 0.15f);

        public const float LongestLeg = Thigh + Shin - 0.012f;      // a knee never locks quite straight

        /// <summary>Brings the hips (and everything above them) down until both feet are within a leg's reach.</summary>
        public static void Reachable(ref RiderPose p, Vector3 footL, Vector3 footR)
        {
            float Excess(Vector3 hip, Vector3 foot)
            {
                var across = new Vector2(foot.x - hip.x, foot.z - hip.z).sqrMagnitude;
                float most = Mathf.Sqrt(Mathf.Max(0f, LongestLeg * LongestLeg - across));
                return Mathf.Max(0f, hip.y - foot.y - most);
            }
            float down = Mathf.Min(0.35f, Mathf.Max(Excess(p.HipL, footL), Excess(p.HipR, footR)));
            if (down <= 0f) return;
            bool rigidL = FullLength(p.HandL, p.PoleTipL), rigidR = FullLength(p.HandR, p.PoleTipR);
            var drop = Vector3.down * down;
            p.Hip += drop; p.HipL += drop; p.HipR += drop;
            p.Chest += drop; p.Head += drop;
            p.ShoulderL += drop; p.ShoulderR += drop;
            p.ElbowL += drop; p.ElbowR += drop;
            p.HandL += drop; p.HandR += drop;
            // Poles come down with the hands, without growing shorter or going into the snow.
            if (rigidL) p.PoleTipL = KeepPole(p.HandL, p.PoleTipL + drop);
            if (rigidR) p.PoleTipR = KeepPole(p.HandR, p.PoleTipR + drop);
        }

        static bool FullLength(Vector3 hand, Vector3 tip) => Mathf.Abs((tip - hand).magnitude - PoleLength) < 0.001f;

        /// <summary>
        /// On a steep pitch a skier gets forward and lower: shins pressed into the boots,
        /// knees bent more, chest down the hill.
        /// </summary>
        static void Attack(ref RiderPose p, in PoseInput i)
        {
            if (!i.Skiing || i.Pitch < 0.01f || i.Sit > 0f || i.Board || i.Drag > 0.999f) return;
            float amount = i.Pitch * (1f - i.Tuck * 0.7f) * (1f - Mathf.Clamp01(i.Drag));
            var drop = new Vector3(0f, -0.035f, 0.04f) * amount;
            var upper = drop + new Vector3(0f, -0.012f, 0.075f) * amount;
            p.Hip += drop; p.HipL += drop; p.HipR += drop;
            p.Chest += upper; p.Head += upper;
            p.ShoulderL += upper; p.ShoulderR += upper;
            p.ElbowL += upper; p.ElbowR += upper;
            var oldL = p.HandL; var oldR = p.HandR;
            p.HandL = Reach(p.ShoulderL, p.HandL + upper);
            p.HandR = Reach(p.ShoulderR, p.HandR + upper);
            p.PoleTipL += p.HandL - oldL;
            p.PoleTipR += p.HandR - oldR;
            p.ElbowL = SolveJoint(p.ShoulderL, p.HandL, UpperArm, ForeArm, p.ElbowL - p.ShoulderL);
            p.ElbowR = SolveJoint(p.ShoulderR, p.HandR, UpperArm, ForeArm, p.ElbowR - p.ShoulderR);
            p.KneeL = SolveJoint(p.HipL, p.FootL, Thigh, Shin, p.KneeHint);
            p.KneeR = SolveJoint(p.HipR, p.FootR, Thigh, Shin, p.KneeHint);
        }

        /// <summary>
        /// The legs take up the shocks: the hips sink (or rise) while the feet stay where
        /// they are, the knees follow, and the upper body folds forward proportionally on landings
        /// while staying level and quiet over bumps.
        /// </summary>
        static void Absorb(ref RiderPose p, in PoseInput i)
        {
            float land = Mathf.Clamp01(i.Landing);
            if ((Mathf.Abs(i.Compress) < 0.002f && land < 0.005f) || i.Sit > 0f || i.Mounted || i.Sledging || i.Atv) return;
            float bump = Mathf.Clamp01(i.Bump) * (1f - land);
            float give = i.Drag > 0.5f
                ? Mathf.Clamp(i.Compress, -0.025f, 0.08f)
                : Mathf.Clamp(i.Compress + land * 0.06f, -LegSpring.MostStretch, LegSpring.MostGive + 0.04f);
            // Never so low that the knees would have to fold into the snow.
            float lowest = Mathf.Max(p.FootL.y, p.FootR.y) + 0.34f;
            give = Mathf.Min(give, Mathf.Max(0f, p.Hip.y - lowest));
            var drop = Vector3.down * give;
            // Over bumps the legs fold while the trunk stays upright and level; on a heavy
            // landing the torso folds forward proportionally to absorb the impact.
            float foldFactor = Mathf.Lerp(0.45f, 0.18f, bump) + land * 0.38f;
            var fold = new Vector3(0f, bump * Mathf.Max(0f, give) * 0.26f, Mathf.Max(0f, give) * foldFactor);
            p.Hip += drop; p.HipL += drop; p.HipR += drop;
            var upper = drop + fold;
            p.Chest += upper; p.Head += upper + Vector3.up * (bump * Mathf.Max(0f, give) * 0.08f);
            p.ShoulderL += upper; p.ShoulderR += upper;
            p.ElbowL += upper; p.ElbowR += upper;
            // Keep torso length intact when bump leveling lifts the chest slightly relative to hips.
            if (bump > 0.01f && give > 0f)
            {
                var spine = p.Chest - p.Hip;
                if (spine.sqrMagnitude > 1e-6f)
                {
                    var fix = p.Hip + spine.normalized * Torso - p.Chest;
                    p.Chest += fix; p.Head += fix;
                    p.ShoulderL += fix; p.ShoulderR += fix;
                    p.ElbowL += fix; p.ElbowR += fix;
                }
            }
            // Hands ride a little steadier than the body, and flare forward/wide on a heavy landing.
            var balance = i.Rope > 0.5f || i.Drag > 0.5f
                ? Vector3.zero
                : new Vector3(0f, 0.3f, 0.45f) * Mathf.Max(0f, give);
            var landFlare = i.Rope > 0.5f || i.Drag > 0.5f ? 0f : land * 0.14f;
            var oldL = p.HandL; var oldR = p.HandR;
            bool leftOnDrag = i.Drag > 0.5f && !i.Platter && i.DragSide > 0f;
            bool rightOnDrag = i.Drag > 0.5f && (i.Platter || i.DragSide <= 0f);
            if (!leftOnDrag) p.HandL += upper * 0.7f + balance + new Vector3(-landFlare, land * 0.04f, land * 0.08f);
            if (!rightOnDrag) p.HandR += upper * 0.7f + balance + new Vector3(landFlare, land * 0.04f, land * 0.08f);
            p.ElbowL = SolveJoint(p.ShoulderL, p.HandL = Reach(p.ShoulderL, p.HandL), UpperArm, ForeArm, p.ElbowL - p.ShoulderL);
            p.ElbowR = SolveJoint(p.ShoulderR, p.HandR = Reach(p.ShoulderR, p.HandR), UpperArm, ForeArm, p.ElbowR - p.ShoulderR);
            p.PoleTipL += p.HandL - oldL;
            p.PoleTipR += p.HandR - oldR;
            p.KneeL = SolveJoint(p.HipL, p.FootL, Thigh, Shin, p.KneeHint);
            p.KneeR = SolveJoint(p.HipR, p.FootR, Thigh, Shin, p.KneeHint);
        }

        /// <summary>Nobody holds quite still: the chest lifts with each breath, and heavier when fatigued.</summary>
        static void Breathe(ref RiderPose p, in PoseInput i)
        {
            if (i.Breath == 0f) return;
            float fatigue = Mathf.Clamp01(i.Fatigue);
            float s = Mathf.Sin(i.Breath);
            float rise = s * (0.007f * (1f + 1.45f * fatigue));
            var up = new Vector3(0f, rise, s * 0.0045f * fatigue);
            p.Chest += up;
            p.ShoulderL += up * 1.25f;
            p.ShoulderR += up * 1.25f;
            p.Head += new Vector3(0f, rise, 0f);
            p.ElbowL += up * 0.5f;
            p.ElbowR += up * 0.5f;
        }

        /// <summary>Right hand sweeps left-to-right across the goggles to clear snow buildup.</summary>
        static void WipeGoggles(ref RiderPose p, in PoseInput i)
        {
            if (i.Sit > 0.5f || i.Atv || i.Mounted || i.Sledging || i.Grab > 0.2f || i.Hold > 0.2f) return;
            float t = Mathf.Clamp01(i.GoggleWipe);
            float lift = Mathf.SmoothStep(0f, 1f, t / 0.24f) * (1f - Mathf.SmoothStep(0f, 1f, (t - 0.78f) / 0.22f));
            if (lift <= 0.001f) return;

            var flat = Vector3.ProjectOnPlane(p.Gaze, Vector3.up);
            var fwd = flat.sqrMagnitude > 1e-4f ? flat.normalized : Vector3.forward;
            var across = Vector3.Cross(Vector3.up, fwd);
            float sweep = Mathf.Lerp(-0.085f, 0.095f, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.22f, 0.78f, t)));
            var target = p.Head + across * sweep + fwd * 0.145f + Vector3.up * 0.006f;

            p.Gaze = Quaternion.AngleAxis(8f * lift, across) * p.Gaze;
            var was = p.HandR;
            var bend = Vector3.Lerp(BendOf(p.ElbowR - p.ShoulderR, was - p.ShoulderR, 1f), (across * 0.85f + Vector3.down * 0.45f + fwd * 0.25f).normalized, lift);
            p.HandR = Reach(p.ShoulderR, Vector3.Lerp(was, target, lift));
            p.ElbowR = SolveJoint(p.ShoulderR, p.HandR, UpperArm, ForeArm, bend);
            p.PoleTipR += p.HandR - was;
        }

        /// <summary>Ground covered in one full 2-step walk/run cycle, m, matching FootStride so planted feet do not slide.</summary>
        public static float WalkCycleDistance(float walk, float run) => WalkCycleDistance(walk, run, 0f);

        /// <summary>Walk cycle distance accounting for stiff ski boots (shorter clunky steps).</summary>
        public static float WalkCycleDistance(float walk, float run, float skiBoots)
        {
            float r = Mathf.Clamp01(run);
            float length = Mathf.Lerp(0.4f, 0.5f, r) * Mathf.Lerp(1f, 0.80f, Mathf.Clamp01(skiBoots));
            float duty = Mathf.Lerp(0.60f, 0.32f, r);
            float scale = Mathf.Max(0.35f, Mathf.Clamp01(walk));
            return 2f * length * scale / duty;
        }

        /// <summary>One foot's offset through a walk/run cycle (u = 0 is touchdown, u in [0, duty] is constant-speed stance).</summary>
        static Vector3 FootStride(float u, float run, float walk, float skiBoots = 0f)
        {
            float r = Mathf.Clamp01(run);
            float boots = Mathf.Clamp01(skiBoots);
            float length = Mathf.Lerp(0.4f, 0.5f, r) * Mathf.Lerp(1f, 0.80f, boots);
            float duty = Mathf.Lerp(0.60f, 0.32f, r);
            float raise = Mathf.Lerp(0.125f, 0.36f, r) * Mathf.Lerp(1f, 1.05f, boots);   // stiff boots: a shuffle, knees not hauled up into the coat
            float y, z;
            if (u <= duty)
            {
                z = Mathf.Lerp(length, -length, u / duty);
                y = 0f;
            }
            else
            {
                float s = (u - duty) / (1f - duty);
                float m = -1.1f * (1f - duty) / duty;
                // Running, the foot stays back while the heel kicks up toward the seat, then the
                // knee drives it through: it goes forward late and fast, and rises early.
                float sz = Mathf.Pow(s, Mathf.Lerp(1f, 1.45f, r));
                float s2 = sz * sz, s3 = s2 * sz;
                float zn = -(2f * s3 - 3f * s2 + 1f) + (-2f * s3 + 3f * s2) + m * (s3 - 2f * s2 + sz) + m * (s3 - s2);
                z = zn * length;
                y = Mathf.Sin(Mathf.PI * Mathf.Pow(s, Mathf.Lerp(0.6f, 0.5f, r))) * raise;
            }
            return new Vector3(0f, y, z) * walk;
        }

        /// <summary>
        /// How a foot is tipped through a walk/run cycle (same u as <see cref="FootStride"/>), in
        /// degrees, toes up positive; and how far the ankle rises as the heel comes up, m.
        /// </summary>
        public static float FootRoll(float u, float run, out float ankleLift) => FootRoll(u, run, out ankleLift, out _);

        /// <param name="ankleShift">How far the ankle moves forward (+) as the foot turns about its heel or ball, m.</param>
        public static float FootRoll(float u, float run, out float ankleLift, out float ankleShift)
        {
            float r = Mathf.Clamp01(run);
            float duty = Mathf.Lerp(0.60f, 0.32f, r);
            float strike = Mathf.Lerp(14f, 5f, r), pushOff = Mathf.Lerp(-26f, -34f, r);
            float pitch;
            if (u <= duty)
            {
                float s = u / duty;
                // Heel strike, rolling down onto the sole; flat; then the heel rises over the toes.
                if (s < 0.18f) pitch = strike * (1f - Mathf.SmoothStep(0f, 1f, s / 0.18f));
                else if (s < 0.55f) pitch = 0f;
                else pitch = pushOff * Mathf.Pow((s - 0.55f) / 0.45f, 1.6f);
            }
            else
            {
                // In the air the toes come up to clear the ground, ready for the next heel strike.
                float w = (u - duty) / (1f - duty);
                pitch = Mathf.Lerp(pushOff, 0f, Mathf.SmoothStep(0f, 1f, Mathf.Min(1f, w * 2.2f)))
                        + strike * Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((w - 0.35f) / 0.65f));
            }
            // The foot turns about whatever of it is on the snow: the ball (13 cm ahead of the
            // ankle) as the heel comes up, the heel (7 cm behind) as it strikes. The ankle above
            // goes up and over with it, which is what lets a leg of fixed length take a full step
            // without locking straight or dragging the hips down.
            float tipped = Mathf.Abs(pitch) * Mathf.Deg2Rad, sin = Mathf.Sin(tipped), cos = Mathf.Cos(tipped);
            float pivot = pitch < 0f ? 0.13f : 0.07f;
            ankleLift = pivot * sin - AnkleHeight * (1f - cos);
            ankleShift = (pitch < 0f ? 1f : -1f) * (AnkleHeight * sin + pivot * (1f - cos));
            return pitch;
        }

        /// <summary>
        /// What the upper body does in a walk or run: the shoulders turn against the hips,
        /// the weight moves over the standing leg, and the arms swing from bent elbows.
        /// </summary>
        static void Stride(ref RiderPose p, in PoseInput i, ref Vector3 handL, ref Vector3 handR, out Vector3 bendL, out Vector3 bendR)
        {
            // Gear carried in the right hand holds only that arm still: the left swings freely.
            // (Both used to be held back, and the free arm hung like a straight stick.)
            float amount = i.Walk;
            float rightCarry = Mathf.Clamp01(Mathf.Max(i.HandCarry, i.ShoulderCarry));
            float amountR = i.Walk * (1f - rightCarry * 0.65f);
            float boots = Mathf.Clamp01(i.SkiBoots);
            // swing = -1 as the left heel strikes (left foot ahead), over = -1 at the middle of the
            // right foot's stance (left foot passing in the air). These were the other way round,
            // half a step out: the left shoulder came forward with the left foot while the left
            // arm went back, and the hips swayed over the foot in the air.
            float swing = -Mathf.Sin(i.WalkPhase), over = -Mathf.Cos(i.WalkPhase);
            float run = Mathf.Clamp01(i.Run);
            // The shoulders turn with the arms, against the legs: right shoulder forward as the left
            // foot reaches out (about 7 degrees walking).
            float twist = swing * (9f + 8f * run) * i.Walk;
            p.Twist += twist;
            // The shoulder line also tips against the pelvis (the hip of the swinging leg drops,
            // its shoulder rises), and the trunk nods a little at each push-off: without these
            // the upper body rides along like a box.
            var shoulders = Quaternion.Euler(0f, twist, over * Mathf.Lerp(2.6f, 1.6f, run) * i.Walk);
            var chest = p.Chest;
            Vector3 Turn(Vector3 v) => chest + shoulders * (v - chest);
            p.ShoulderL = Turn(p.ShoulderL);
            p.ShoulderR = Turn(p.ShoulderR);
            float nod = (0.5f - 0.5f * Mathf.Cos(i.WalkPhase * 2f)) * Mathf.Lerp(0.019f, 0.036f, run) * i.Walk;
            var trunk = new Vector3(-over * Mathf.Lerp(0.011f, 0.006f, run) * i.Walk, 0f, nod);
            p.Chest += trunk;
            p.ShoulderL += trunk;
            p.ShoulderR += trunk;
            // The head stays steadier than the chest under it, as the eyes hold the horizon.
            p.Head += trunk * 0.6f;

            // Hips: toward the foot that is down, and turning the other way from the shoulders.
            // In stiff ski boots the locked ankles create a distinct side-to-side waddle.
            var sway = new Vector3(-over * (Mathf.Lerp(0.024f, 0.012f, run) + 0.018f * boots) * i.Walk, 0f, 0f);
            // The hip of the leg reaching forward goes forward with it (about 5 degrees), and the
            // hip of the leg in the air drops (pelvic list, about 4 degrees).
            var hips = Quaternion.Euler(0f, -swing * (5f + 4f * run) * i.Walk, -over * Mathf.Lerp(4f, 2f, run) * i.Walk);
            var centre = p.Hip;
            p.Hip += sway;
            p.HipL = p.Hip + hips * (p.HipL - centre);
            p.HipR = p.Hip + hips * (p.HipR - centre);
            p.KneeL = SolveJoint(p.HipL, p.FootL, Thigh, Shin, p.KneeHint);
            p.KneeR = SolveJoint(p.HipR, p.FootR, Thigh, Shin, p.KneeHint);

            // Each arm swings as a loose pendulum from the shoulder, forward with the opposite
            // leg; the elbow bends more as the arm comes forward. Running, the elbows fold to
            // about a right angle and the swing grows. Moving the whole arm from the shoulder,
            // not just the forearm, is what keeps it from looking wound up.
            // The forearm trails the upper arm by a fraction of a step (it is carried, not driven),
            // and the hand trails the forearm again: three parts moving one after another rather
            // than one stiff rod. Each person swings a little more or less, bent a little more or less.
            float style = Mathf.Clamp(i.Style, -1f, 1f);
            float reach = (1f + 0.22f * style) * (1f - 0.18f * boots);
            Vector3 Arm(Vector3 shoulder, float side, float s, float sFore, out Vector3 bend)
            {
                // The arm goes back further than it comes forward, as a runner's does.
                // Walking, the arm swings about 15 degrees forward and 25 back of a line hanging just
                // behind the hip (gait studies), so the hand never punches out ahead like a march.
                float angle = (s > 0f ? s * Mathf.Lerp(19f, 37f, run) : s * Mathf.Lerp(28f, 52f, run)) * reach - Mathf.Lerp(3f, 2f, run);
                // Running the elbow is folded to about a right angle, closing as the hand comes up
                // and opening as the arm drives back.
                // Walking the elbow never straightens: about 25 degrees behind, 55 in front, the
                // forearm swinging further than the upper arm.
                float flex = Mathf.Lerp(32f, 92f, run) + 7f * style * (1f - run) + Mathf.Max(0f, sFore) * Mathf.Lerp(24f, 20f, run) * reach
                             - Mathf.Max(0f, -sFore) * Mathf.Lerp(7f, 26f, run);
                float outward = Mathf.Lerp(8f, 4f, run);
                // The hand comes across toward the middle of the chest as it rises and goes wide behind.
                float cross = run * (16f * Mathf.Max(0f, s) - 6f * Mathf.Max(0f, -s));
                var upperDir = Quaternion.Euler(0f, 0f, side * outward) * Quaternion.Euler(-angle, 0f, 0f) * Vector3.down;
                var foreDir = Quaternion.Euler(0f, -side * cross, 0f)
                              * Quaternion.Euler(0f, 0f, side * outward * (1f - 0.9f * Mathf.Sin(flex * Mathf.Deg2Rad)))
                              * Quaternion.Euler(-(angle + flex), 0f, 0f) * Vector3.down;
                var elbow = shoulder + upperDir * UpperArm;
                bend = elbow - shoulder;
                return elbow + foreDir * ForeArm;
            }
            // Running, the swinging foot reaches forward earlier than a plain sine, so the arms lead too.
            float armPhase = i.WalkPhase - 0.18f + 0.4f * run;
            float armSwing = Mathf.Sin(armPhase);
            float foreSwing = Mathf.Sin(armPhase - Mathf.Lerp(0.5f, 0.3f, run));
            handL = Vector3.Lerp(handL, Arm(p.ShoulderL, -1f, -armSwing, -foreSwing, out bendL), amount);
            handR = Vector3.Lerp(handR, Arm(p.ShoulderR, 1f, armSwing, foreSwing, out bendR), amountR);
            // The loose hand lags behind again, bending back as the arm drives forward and
            // flicking forward as it swings back; at rest it hangs a little curled in.
            float handSwing = Mathf.Sin(armPhase - Mathf.Lerp(0.95f, 0.6f, run));
            float relaxed = Mathf.Lerp(10f, 4f, run);
            p.WristL = (relaxed + handSwing * Mathf.Lerp(12f, 8f, run)) * amount;
            p.WristR = (relaxed - handSwing * Mathf.Lerp(12f, 8f, run)) * amount * (1f - rightCarry);
        }

        /// <summary>The right hand carries something at chest height and lifts it to the mouth.</summary>
        /// <summary>Wrist to the middle of a closed glove's grip, m.</summary>
        public const float FingerReach = 0.08f;

        static void HandToMouth(ref RiderPose p, in PoseInput i)
        {
            // The head tips back to meet the cup, and the chest leans back a little with it.
            float tip = Mathf.Clamp01(i.Sip) * Mathf.Clamp01(i.Hold);
            if (i.Eating)
            {
                // A bite: the head comes forward and down to meet the food, the other forearm
                // rests on the table (or at the waist standing), and the jaw works after it.
                float lean = 0.03f + 0.05f * tip;
                var forward = new Vector3(0f, -0.015f * tip, lean);
                p.Chest += forward * 0.6f; p.Head += forward;
                p.ShoulderL += forward * 0.6f; p.ShoulderR += forward * 0.6f;
                var rest = i.Sit > 0.5f ? new Vector3(-0.18f, p.Hip.y + 0.22f, p.Hip.z + 0.38f)
                                        : new Vector3(-0.2f, p.Hip.y + 0.12f, p.Hip.z + 0.2f);
                p.HandL = Reach(p.ShoulderL, Vector3.Lerp(p.HandL, rest, Mathf.Clamp01(i.Hold)));
                p.ElbowL = SolveJoint(p.ShoulderL, p.HandL, UpperArm, ForeArm, new Vector3(-0.7f, -0.8f, 0f));
                var side = Vector3.ProjectOnPlane(p.Gaze, Vector3.up);
                var acrossFace = side.sqrMagnitude > 1e-4f ? Vector3.Cross(Vector3.up, side.normalized) : Vector3.right;
                p.Gaze = Quaternion.AngleAxis(14f * tip + 9f + 3.5f * i.Chew, acrossFace) * p.Gaze;
                var plate = i.Sit > 0.5f ? new Vector3(0.16f, p.Hip.y + 0.27f, p.Hip.z + 0.42f)
                                         : new Vector3(0.2f, p.Hip.y + 0.28f, p.Hip.z + 0.3f);
                var bite = p.Head + p.Gaze * 0.12f + new Vector3(0.02f, -0.08f, 0f);
                var at = Reach(p.ShoulderR, Vector3.Lerp(p.HandR, Vector3.Lerp(plate, bite, i.Sip), i.Hold));
                p.HandR = at;
                p.ElbowR = SolveJoint(p.ShoulderR, at, UpperArm, ForeArm, new Vector3(0.6f, -0.9f, 0f));
                return;
            }
            if (tip > 0.01f && i.Sit < 0.5f && !i.Atv && !i.Mounted)
            {
                var back = new Vector3(0f, 0f, -0.035f * tip);
                p.Chest += back; p.Head += back * 1.3f;
                p.ShoulderL += back; p.ShoulderR += back; p.ElbowL += back;
                p.HandL = Reach(p.ShoulderL, p.HandL + back);
                p.ElbowL = SolveJoint(p.ShoulderL, p.HandL, UpperArm, ForeArm, BendOf(p.ElbowL - p.ShoulderL, p.HandL - p.ShoulderL, -1f));
            }
            var flat = Vector3.ProjectOnPlane(p.Gaze, Vector3.up);
            var across = flat.sqrMagnitude > 1e-4f ? Vector3.Cross(Vector3.up, flat.normalized) : Vector3.right;
            p.Gaze = Quaternion.AngleAxis(i.Stick ? 4f * tip + 3f * i.Chew : -18f * tip, across) * p.Gaze;
            var low = new Vector3(0.27f, p.Hip.y + 0.25f, p.Hip.z + 0.34f);
            var mouth = p.Head + p.Gaze * 0.17f + new Vector3(0.035f, -0.1f, 0f);
            // Where the held thing goes (glass, mug, cigarette); the wrist stands back from it by the
            // length of the fingers, along the forearm, because the thing sits in the closed fingers
            // (RiderAnimator.HoldInGlove) and not at the wrist.
            if (i.Stick) mouth += new Vector3(0.13f, -0.09f, 0.12f);
            var held = Vector3.Lerp(low, mouth, i.Sip) + new Vector3(-0.01f, 0.045f, 0.045f);
            var off = Vector3.zero;
            var hand = p.HandR;
            for (int k = 0; k < 2; k++)
            {
                hand = Reach(p.ShoulderR, Vector3.Lerp(p.HandR, held - off, i.Hold));
                p.ElbowR = SolveJoint(p.ShoulderR, hand, UpperArm, ForeArm, new Vector3(0.7f, -0.8f, 0.1f));
                var f = hand - p.ElbowR;
                if (f.sqrMagnitude > 1e-6f) off = f.normalized * FingerReach;
            }
            p.HandR = hand;
        }

        static RiderPose Body(in PoseInput i)
        {
            if (i.Mounted) return Riding(i);
            if (i.Sledging) return OnSledge(i);
            if (i.Fly > 0.999f) return InSuit(i);
            if (i.Fly > 0.001f)
            {
                var plain = i;
                plain.Fly = 0f;
                return Between(Body(plain), InSuit(i), Mathf.SmoothStep(0f, 1f, i.Fly));
            }
            if (i.Wing > 0.999f) return UnderWing(i);
            if (i.Wing > 0.001f)
            {
                var plain = i;
                plain.Wing = 0f;
                // Off the snow, the wing's brake is in the hands only, even while it fills or folds.
                plain.Brake *= 1f - Mathf.Clamp01(i.Air * 2f);
                var full = i;
                full.Wing = 1f;
                return Between(Body(plain), UnderWing(full), Mathf.SmoothStep(0f, 1f, i.Wing));
            }
            if (i.Ice > 0.999f) return OnIce(i);
            if (i.Ice > 0.001f)
            {
                var off = i;
                off.Ice = 0f;
                return Between(Body(off), OnIce(i), Mathf.SmoothStep(0f, 1f, i.Ice));
            }
            if (i.Sit > 0.999f) return OnSeat(i);
            if (i.Sit > 0.001f)
            {
                // Part of the way down onto a seat.
                var up = i;
                up.Sit = 0f;
                var seated = i;
                seated.Sit = 1f;
                return Between(Body(up), OnSeat(seated), Mathf.SmoothStep(0f, 1f, i.Sit));
            }
            if (i.Rope > 0.999f) return HoldingRope(i);
            if (i.Rope > 0.001f)
            {
                var free = i;
                free.Rope = 0f;
                var holding = i;
                holding.Rope = 1f;
                return Between(Body(free), HoldingRope(holding), Mathf.SmoothStep(0f, 1f, i.Rope));
            }
            if (i.Drag > 0.999f) return OnDragLift(i);
            if (i.Drag > 0.001f)
            {
                // Taking hold of the pole, or letting it go.
                var free = i;
                free.Drag = 0f;
                var holding = i;
                holding.Drag = 1f;
                return Between(Body(free), OnDragLift(holding), Mathf.SmoothStep(0f, 1f, i.Drag));
            }
            if (Mathf.Abs(i.BrakeTurn) > 0.001f) return HockeyStop(i);
            if (Mathf.Abs(i.RailAcross) > 0.001f && !i.Board) return RailSlide(i);
            if (i.Atv) return Seated(i);
            if (i.Board) return Boarding(i);
            if (!i.Skiing && i.Climb > 0f) return Climbing(i);
            var p = new RiderPose();

            // Hips and torso lean.
            // Standing, the legs are all but straight: knees just unlocked.
            // Skiing uses a modest athletic knee bend (not a deep squat); carving bends mainly the inside leg.
            float hipY = 1.04f, hipZ = 0f, lean = 6f;
            if (i.Skiing) { hipY = 0.985f; lean = 16f; }

            float boots = !i.Skiing ? Mathf.Clamp01(i.SkiBoots) : 0f;
            float fatigue = Mathf.Clamp01(i.Fatigue) * (1f - i.Tuck) * (1f - i.Air);
            float unweight = i.Skiing ? Mathf.Clamp01(i.Unweight) * (1f - i.Tuck) * (1f - i.Air) : 0f;
            float skid = i.Skiing ? Mathf.Clamp01(i.Skid) * (1f - i.Tuck) * (1f - i.Air) : 0f;

            lean += i.Walk * (1f + 9f * i.Run);      // walking upright, about 7 degrees in all
            if (boots > 0.001f)
            {
                // Stiff alpine ski-boot cuffs pitch the shins forward and keep knees lightly flexed.
                hipY -= 0.022f * boots;
                lean += 4.5f * boots;
            }

            float cycle = i.PushPhase * Tau;
            float skate = Mathf.Sin(cycle);
            float drive = Mathf.Max(0f, skate);          // first half: poles push
            // Poling crunches the whole trunk down over the poles; between pushes it rises
            // tall again to reach forward for the next plant.
            hipY -= i.Push * 0.11f * drive;
            lean += i.Push * (36f * drive - 6f * Mathf.Max(0f, -skate));

            if (i.Skiing)
            {
                // Faster, the skier settles forward slightly without collapsing into a squat.
                hipY -= 0.022f * i.Speed * (1f - i.Tuck);
                lean += 6f * i.Speed * (1f - i.Tuck);
                // Turn-initiation up-unweighting extends tall briefly as edges release.
                hipY += 0.042f * unweight;
                lean -= 4.5f * unweight;
                // Fatigue brings a slightly taller, less aggressive upright stance.
                hipY += 0.024f * fatigue;
                lean -= 6.5f * fatigue;
            }

            // Pre-jump crouch (Pop < 0) coils the body; takeoff extension (Pop > 0) opens tall.
            float pop = Mathf.Clamp(i.Pop, -1f, 1f) * (1f - i.Tuck);
            if (pop < 0f)
            {
                float coil = -pop;
                hipY -= 0.14f * coil;
                hipZ -= 0.06f * coil;
                lean += 16f * coil;
            }
            else if (pop > 0f)
            {
                hipY += 0.055f * pop;
                hipZ += 0.04f * pop;
                lean -= 9f * pop;
            }

            // Ground butter / press (Shift + W/S): shift hips over nose (+) or tail (-).
            float press = i.Skiing ? Mathf.Clamp(i.Press, -1f, 1f) * (1f - i.Air) * (1f - i.Tuck) : 0f;
            if (Mathf.Abs(press) > 0.001f)
            {
                hipZ += press * 0.18f;
                hipY -= Mathf.Abs(press) * 0.08f;
                lean += press * 14f;
            }

            hipY = Mathf.Lerp(hipY, 0.64f, i.Tuck);
            hipZ = Mathf.Lerp(hipZ, -0.16f, i.Tuck);
            lean = Mathf.Lerp(lean, 72f, i.Tuck);

            hipY = Mathf.Lerp(hipY, 0.86f, i.Brake);
            hipY = Mathf.Lerp(hipY, 0.82f, i.Air * (1f - i.Tuck));

            GrabKind grabStyle = i.GrabStyle == GrabKind.None ? GrabKind.Safety : i.GrabStyle;
            float grab = Mathf.Clamp01(i.Grab);
            float tweak = Mathf.Clamp01(i.Tweak) * grab;
            // A shape made with the whole body (spread eagle, daffy...) has no hand on the ski.
            float shape = grabStyle >= GrabKind.Eagle ? Mathf.SmoothStep(0f, 1f, grab) * i.Air : 0f;
            if (grabStyle >= GrabKind.Eagle) grab = 0f;
            if (shape > 0.001f)
            {
                hipY = Mathf.Lerp(hipY, 0.88f, shape);
                lean = Mathf.Lerp(lean, grabStyle switch { GrabKind.Daffy => 9f, GrabKind.BackScratcher => -7f, GrabKind.IronCross => 3f, GrabKind.Twister => 20f, _ => 7f }, shape);
            }
            if (grab > 0.001f)
            {
                float grabHipY = grabStyle switch
                {
                    GrabKind.Nose => 0.72f,
                    GrabKind.Tail => 0.69f,
                    GrabKind.Japan => 0.75f,
                    GrabKind.Critical => 0.70f,
                    _ => 0.74f
                };
                float grabLean = grabStyle switch
                {
                    GrabKind.Nose => 62f + 6f * tweak,
                    GrabKind.Tail => 28f,
                    GrabKind.Japan => 34f - 6f * tweak,
                    GrabKind.Critical => 56f + 6f * tweak,
                    GrabKind.Mute => 52f + 4f * tweak,
                    _ => 48f + 4f * tweak
                };
                hipY = Mathf.Lerp(hipY, grabHipY, grab);
                lean = Mathf.Lerp(lean, grabLean, grab);
            }

            // Flipping, the body balls up: tight cannonball going forward, layout-tuck going back.
            float flip = Mathf.Clamp01(Mathf.Abs(i.Flip)) * i.Air;
            hipY = Mathf.Lerp(hipY, i.Flip > 0f ? 0.72f : 0.76f, flip);
            lean = Mathf.Lerp(lean, i.Flip > 0f ? 68f : 22f, flip);
            lean += 9f * i.Land * i.Air * (1f - i.Tuck);        // chest over the feet for the landing
            hipY -= 0.025f * Mathf.Abs(i.Edge) * (1f - i.Tuck);
            // Walking rises at mid-stance (inverted pendulum); running sinks at mid-stance and springs into flight.
            float run01 = Mathf.Clamp01(i.Run);
            // Walking the standing leg is almost straight at mid-stance, so the hips ride high and vault over it.
            // About 4 cm up and down: low as both feet are down and the step is longest, so the
            // knees stay soft all the way through and never snap straight.
            hipY += i.Walk * (Mathf.Lerp(0.019f, -0.02f, run01) * Mathf.Cos(i.WalkPhase * 2f) - Mathf.Lerp(0.04f, 0.075f, run01));

            // Carving: legs incline into the turn on a pendulum arc so the outside leg stays long
            // with modest knee bend while only the inside leg shortens; skidding stays more upright.
            float effLean = i.Lean * (1f - 0.32f * skid);
            float carve = Mathf.Clamp(effLean / FullCarveLean, -1f, 1f);
            float amount = Mathf.Abs(carve);
            float angulation = Mathf.Clamp01(amount * (0.55f + 0.45f * i.Speed)) * (1f - 0.45f * skid);
            float inclination = Mathf.Sin(effLean * Mathf.Deg2Rad);
            float cosLean = Mathf.Cos(effLean * Mathf.Deg2Rad);
            hipY -= (0.48f * (1f - cosLean) + 0.02f * amount) * (1f - 0.7f * i.Tuck);
            hipY += 0.022f * skid;
            hipY = Mathf.Min(hipY, AnkleHeight + LongestLeg);

            // Binding step-in weight shift (first onto right to stomp left, then onto left to stomp right).
            float click = i.Skiing ? Mathf.Clamp01(i.BindingClick) * (1f - i.Air) : 0f;
            float clickLeftLift = click > 0f ? Mathf.Sin(Mathf.Clamp01(click / 0.46f) * Mathf.PI) * 0.075f : 0f;
            float clickRightLift = click > 0.48f ? Mathf.Sin(Mathf.Clamp01((click - 0.48f) / 0.48f) * Mathf.PI) * 0.075f : 0f;
            float clickShiftX = (clickLeftLift - clickRightLift) * 0.55f;

            // Skating, the weight goes over the gliding ski.
            p.Hip = new Vector3(i.Edge * 0.03f + inclination * 0.42f + skate * (0.05f + 0.07f * Mathf.Clamp01(i.Poleless)) * i.Push * (1f - Mathf.Clamp01(i.SideStep)) + clickShiftX, hipY, hipZ);
            float rad = lean * Mathf.Deg2Rad;
            // Angulation counters inclination at speed; grabs curl the trunk toward the grabbed ski.
            float grabTilt = grab * grabStyle switch
            {
                GrabKind.Mute => 8f + 6f * tweak,
                GrabKind.Critical => 12f + 6f * tweak,
                GrabKind.Nose => 6f,
                GrabKind.Japan => -14f - 6f * tweak,
                GrabKind.Tail => -11f - 4f * tweak,
                _ => -11f - 4f * tweak
            };
            float trunkLeanShare = Mathf.Lerp(0.32f, 0.14f, angulation);
            var upperTilt = Quaternion.Euler(0f, 0f, -effLean * trunkLeanShare + grabTilt);
            var spine = upperTilt * new Vector3(0f, Mathf.Cos(rad), Mathf.Sin(rad));
            // Gear carried in the right hand or on the right shoulder: the trunk balances away slightly.
            float carryTilt = Mathf.Max(i.HandCarry, i.ShoulderCarry * 0.8f);
            p.Chest = p.Hip + spine * Torso + new Vector3(-0.035f * carryTilt, 0f, 0f);
            p.Head = p.Chest + new Vector3(0f, 0.2f, 0.05f);

            // Feet.
            float hb = i.Skiing ? Mathf.Clamp01(i.Herringbone) : 0f;
            float stance = i.Skiing ? 0.15f : Mathf.Lerp(0.11f, 0.09f, run01 * i.Walk) + 0.035f * boots;
            // A wing's flare pulls the brakes with the hands; the skis stay parallel in the air.
            float footBrake = i.Brake * (1f - Mathf.Clamp01(i.Wing * i.Air * 2f));
            stance = Mathf.Lerp(stance, 0.34f, footBrake * (1f - Mathf.Abs(i.Edge)));
            stance = Mathf.Lerp(stance, 0.28f, hb);
            var footL = new Vector3(-stance, AnkleHeight + clickLeftLift, 0f);
            var footR = new Vector3(stance, AnkleHeight + clickRightLift, 0f);

            // Walking and running: constant-speed stance prevents foot sliding; swing lifts smoothly into flight.
            if (i.Walk > 0.001f)
            {
                float uL = Mathf.Repeat((i.WalkPhase - Mathf.PI * 0.5f) / Tau, 1f);
                float uR = Mathf.Repeat((i.WalkPhase + Mathf.PI * 0.5f) / Tau, 1f);
                footL += FootStride(uL, run01, i.Walk, boots);
                footR += FootStride(uR, run01, i.Walk, boots);
                // Heel to toe: stiff alpine ski boots lock the ankle, cutting roll by ~75%.
                float ankleFlex = Mathf.Lerp(1f, 0.25f, boots);
                p.FootPitchL = FootRoll(uL, run01, out float liftL, out float shiftL) * i.Walk * ankleFlex;
                p.FootPitchR = FootRoll(uR, run01, out float liftR, out float shiftR) * i.Walk * ankleFlex;
                footL.y += liftL * i.Walk * ankleFlex;
                footR.y += liftR * i.Walk * ankleFlex;
                footL.z += shiftL * i.Walk * ankleFlex;
                footR.z += shiftR * i.Walk * ankleFlex;
            }

            // Skating: each leg in turn pushes out and back, then returns.
            float left = Mathf.Max(0f, skate), right = Mathf.Max(0f, -skate);
            float sideStep = i.Skiing && !i.Board ? Mathf.Clamp01(i.SideStep) : 0f;
            // With no poles to help, the legs do all of it: longer, wider strides.
            float bare = i.Skiing ? Mathf.Clamp01(i.Poleless) : 0f;
            float skatePush = i.Push * (1f - hb) * (1f - sideStep) * (1f + 0.5f * bare);
            if (sideStep > 0.001f)
            {
                // Up the ladder: the upper ski steps up, takes the weight, and the lower one comes up beside it.
                global::Mountain.Uphill.SideStep(i.PushPhase, out float upper, out float lower, out float upperLift, out float lowerLift);
                float stepping = sideStep * Mathf.Clamp01(i.Push);
                footL += stepping * new Vector3(-upper, 0.11f * upperLift, 0f);
                footR += stepping * new Vector3(-lower, 0.11f * lowerLift, 0f);
            }
            footL += skatePush * new Vector3(-0.2f * left, 0.06f * right, -0.18f * left);
            footR += skatePush * new Vector3(0.2f * right, 0.06f * left, -0.18f * right);

            // Herringbone: stepping uphill with skis splayed in a V and inside edges dug in.
            if (hb > 0.001f)
            {
                footL += hb * new Vector3(-0.07f, 0.11f * left, 0.12f * left - 0.06f * right);
                footR += hb * new Vector3(0.07f, 0.11f * right, 0.12f * right - 0.06f * left);
            }

            // In a turn the feet swing to the outside and the inside ski leads forward (short leg / long leg).
            footL.x -= inclination * 0.20f;
            footR.x -= inclination * 0.20f;
            footL.z += (carve < 0f ? 0.20f : -0.03f) * amount;
            footR.z += (carve > 0f ? 0.20f : -0.03f) * amount;

            // Airborne: knees come up, more so while grabbing or flipping; close to the
            // snow the legs reach down for it again, and takeoff pop extends the legs off the lip.
            float tucked = Mathf.Max(Mathf.Max(i.Air * 0.18f, grab * 0.36f), flip * (i.Flip > 0f ? 0.44f : 0.38f));
            tucked *= 1f - 0.6f * i.Land * (1f - grab);
            tucked *= 1f - Mathf.Max(0f, pop) * 0.75f * (1f - grab);
            footL.y += tucked;
            footR.y += tucked;
            if (flip > 0.01f && i.Flip > 0f)
            {
                footL.z += 0.09f * flip;
                footR.z += 0.09f * flip;
            }

            // Grab-specific leg styling (crosses, boned-out extensions and shifty tweaks).
            float grabYawL = 0f, grabYawR = 0f, grabRollL = 0f, grabRollR = 0f;
            var grabKneeOffset = Vector3.zero;
            if (grab > 0.001f)
            {
                switch (grabStyle)
                {
                    case GrabKind.Nose:
                        footL += grab * new Vector3(-0.02f, 0.10f, 0.22f);
                        footR += grab * new Vector3(0.03f, -0.05f * tweak, -0.10f - 0.10f * tweak);
                        grabYawL = (8f + 12f * tweak) * grab;
                        grabYawR = (-6f - 8f * tweak) * grab;
                        grabRollL = (10f + 10f * tweak) * grab;
                        break;
                    case GrabKind.Tail:
                        footR += grab * new Vector3(0.05f, 0.16f, -0.05f);
                        footL += grab * new Vector3(-0.03f, -0.04f - 0.05f * tweak, 0.12f + 0.10f * tweak);
                        grabYawR = (12f + 14f * tweak) * grab;
                        grabRollR = (-16f - 8f * tweak) * grab;
                        break;
                    case GrabKind.Mute:
                        footR += grab * new Vector3(-0.04f, 0.10f, 0.14f);
                        footL += grab * new Vector3(0.03f, 0.04f, -0.06f - 0.05f * tweak);
                        grabYawL = (20f + 14f * tweak) * grab;
                        grabYawR = (-24f - 14f * tweak) * grab;
                        grabRollR = (14f + 8f * tweak) * grab;
                        break;
                    case GrabKind.Japan:
                        footR += grab * new Vector3(0.14f, 0.15f + 0.05f * tweak, -0.06f);
                        footL += grab * new Vector3(-0.05f, -0.06f - 0.05f * tweak, 0.10f + 0.08f * tweak);
                        grabYawR = (26f + 14f * tweak) * grab;
                        grabRollR = (-32f - 14f * tweak) * grab;
                        grabKneeOffset = new Vector3(-0.55f - 0.25f * tweak, 0f, 0f) * grab;
                        break;
                    case GrabKind.Critical:
                        footL += grab * new Vector3(0.05f, 0.13f, 0.12f);
                        footR += grab * new Vector3(-0.03f, 0.08f, -0.08f - 0.06f * tweak);
                        grabYawL = (30f + 16f * tweak) * grab;
                        grabYawR = (-32f - 16f * tweak) * grab;
                        grabRollL = (18f + 10f * tweak) * grab;
                        grabRollR = (-18f - 10f * tweak) * grab;
                        grabKneeOffset = new Vector3(0.35f * tweak, 0f, 0f) * grab;
                        break;
                    default: // Safety
                        footR += grab * new Vector3(0.04f, 0.06f, 0.06f);
                        footL += grab * new Vector3(-0.02f, -0.03f * tweak, -0.04f * tweak);
                        grabYawL = (-4f + 22f * tweak) * grab;
                        grabYawR = (6f + 22f * tweak) * grab;
                        grabRollR = (-10f - 14f * tweak) * grab;
                        break;
                }
                footL.y = Mathf.Max(AnkleHeight, footL.y);
                footR.y = Mathf.Max(AnkleHeight, footR.y);
            }

            if (shape > 0.001f) ShapeLegs(grabStyle, shape, 1f + 0.12f * tweak, p.Hip, ref footL, ref footR, ref grabYawL, ref grabYawR, ref grabKneeOffset);

            p.FootL = footL;
            p.FootR = footR;
            // Pelvis tilts so the outside hip sits slightly higher (long outside leg) and the inside hip drops (short inside leg).
            var hipHalf = Quaternion.Euler(0f, 0f, -effLean * (0.48f + 0.12f * i.Speed)) * new Vector3(0.095f, 0f, 0f);
            p.HipL = p.Hip - hipHalf;
            p.HipR = p.Hip + hipHalf;
            var kneeBend = new Vector3(carve * (0.45f + 0.2f * i.Speed), 0f, 1f) + grabKneeOffset;       // knees drive into the turn, gently
            p.KneeL = SolveJoint(p.HipL, p.FootL, Thigh, Shin, kneeBend);
            p.KneeR = SolveJoint(p.HipR, p.FootR, Thigh, Shin, kneeBend);

            // In the swing of a stride the boot hangs from the shin (suppressed in stiff alpine ski boots).
            if (i.Walk > 0.001f)
            {
                float duty = Mathf.Lerp(0.60f, 0.32f, run01);
                float Hang(float u, Vector3 knee, Vector3 foot, float rolled)
                {
                    if (u <= duty) return rolled;
                    float w = (u - duty) / (1f - duty);
                    float weight = Mathf.SmoothStep(0f, 1f, w / 0.14f) * (1f - Mathf.SmoothStep(0f, 1f, (w - 0.72f) / 0.28f)) * Mathf.Lerp(0.45f, 0.9f, run01);
                    var shin = knee - foot;
                    float tilt = Mathf.Atan2(shin.z, Mathf.Max(0.05f, shin.y)) * Mathf.Rad2Deg;
                    float hung = Mathf.Clamp(-tilt * 0.9f, -75f, 8f);
                    return Mathf.Lerp(rolled, hung, weight);
                }
                float uL2 = Mathf.Repeat((i.WalkPhase - Mathf.PI * 0.5f) / Tau, 1f);
                float uR2 = Mathf.Repeat((i.WalkPhase + Mathf.PI * 0.5f) / Tau, 1f);
                float hangScale = i.Walk * Mathf.Lerp(1f, 0.18f, boots);
                p.FootPitchL = Mathf.Lerp(p.FootPitchL, Hang(uL2, p.KneeL, p.FootL, p.FootPitchL), hangScale);
                p.FootPitchR = Mathf.Lerp(p.FootPitchR, Hang(uR2, p.KneeR, p.FootR, p.FootPitchR), hangScale);
            }

            // Skis: snowplough when braking straight, swung across when braking in a turn,
            // angled outward by the skating leg, splayed in a V when herringbone climbing, pivoted when skidding, or crossed in a grab.
            float plough = footBrake * (1f - Mathf.Abs(i.Edge)) * 17f;
            float hockey = i.Brake * i.Edge * 38f;
            float skidPivot = skid * Mathf.Sign(Mathf.Abs(i.Edge) > 0.05f ? i.Edge : (carve >= 0f ? 1f : -1f)) * 14f;
            p.SkiYawL = plough + hockey + skidPivot - skatePush * left * 18f - hb * 28f + grabYawL;
            p.SkiYawR = -plough + hockey + skidPivot + skatePush * right * 18f + hb * 28f + grabYawR;

            // Each ski has its own edge angle and bend. The outside ski carries the weight
            // and leads the edge change, so the two are not mirror images during a turn.
            bool rightTurn = i.CarveL + i.CarveR >= 0f;
            float skidEdgeScale = 1f - 0.32f * skid;
            p.SkiRollL = i.CarveL * MaxEdgeAngle * (rightTurn ? 1f : 0.85f) * skidEdgeScale + plough * 0.9f + hb * 22f - sideStep * 10f + grabRollL;
            p.SkiRollR = i.CarveR * MaxEdgeAngle * (rightTurn ? 0.85f : 1f) * skidEdgeScale - plough * 0.9f - hb * 22f - sideStep * 10f + grabRollR;
            if (shape > 0.001f)
            {
                p.FootPitchL = SkiPitch(p.KneeL, p.FootL, p.SkiYawL) * shape;
                p.FootPitchR = SkiPitch(p.KneeR, p.FootR, p.SkiYawR) * shape;
            }
            p.SkiBendL = i.CarveL * MaxSkiBend * (rightTurn ? 1f : 1.15f) * skidEdgeScale;
            p.SkiBendR = i.CarveR * MaxSkiBend * (rightTurn ? 1.15f : 1f) * skidEdgeScale;
            float stem = (i.CarveL - i.CarveR) * 9f;       // only non-zero while changing edges
            if (rightTurn) p.SkiYawL += stem;
            else p.SkiYawR -= stem;
            if (grab > 0.001f) KeepSkisOffBody(ref p);

            // The upper body. In a turn the chest stays facing down the fall line while the legs turn
            // beneath it (counter-rotation); it turns over the gliding ski when skating, winds
            // up into a spin, looks back over a shoulder riding switch, and twists into a grab.
            float turnSide = Mathf.Clamp(carve + i.Turn * 0.6f * (1f - amount), -1f, 1f);
            float twist = 0f;
            if (i.Skiing)
            {
                twist = -turnSide * (27f + 10f * i.Speed) * (1f - 0.6f * i.Tuck) * (1f - i.Air) * (1f - 0.35f * skid);
                twist += skate * 9f * i.Push * (1f - sideStep) + i.Switch * 40f;
                twist -= 22f * sideStep;      // shoulders turned a little up the hill, to see where they are going
            }
            float slowSpin = Mathf.Clamp01(i.SlowSpin) * i.Air * (1f - grab);
            float grabTwist = grab * grabStyle switch
            {
                GrabKind.Nose => 16f + 6f * tweak,
                GrabKind.Tail => 32f + 12f * tweak,
                GrabKind.Mute => 26f + 10f * tweak,
                GrabKind.Japan => 20f + 8f * tweak,
                GrabKind.Critical => -28f - 12f * tweak,
                _ => -16f - 8f * tweak
            };
            twist += i.Spin * 38f * i.Air * (1f - 0.65f * slowSpin)
                     + Mathf.Clamp(i.WindUp, -1f, 1f) * 28f * (1f - i.Tuck)
                     + grabTwist;
            if (grabStyle == GrabKind.Twister) twist -= 42f * shape;
            p.Twist = twist;
            var chestTurn = upperTilt * Quaternion.Euler(0f, twist, 0f);
            p.ShoulderL = p.Chest + chestTurn * new Vector3(-0.23f, -0.05f, 0f);
            p.ShoulderR = p.Chest + chestTurn * new Vector3(0.23f, -0.05f, 0f);

            HandAndPole(i, p, -1f, out var handL, out var tipL);
            HandAndPole(i, p, 1f, out var handR, out var tipR);

            // Hands travel with the body; the outside one reaches forward, the inside one drops.
            var follow = new Vector3(p.Chest.x * 0.85f, 0f, 0f);
            var carveL = CarveHand(carve, -1f);
            var carveR = CarveHand(carve, 1f);
            handL += follow + carveL;
            handR += follow + carveR;
            tipL += follow + new Vector3(carveL.x, carveL.y * 0.45f, carveL.z * 0.5f);
            tipR += follow + new Vector3(carveR.x, carveR.y * 0.45f, carveR.z * 0.5f);

            if (i.Skiing)
            {
                // The hands go where the chest faces and drive forward down the hill, lower
                // and further ahead the faster it goes.
                var arms = Quaternion.Euler(0f, twist * 0.7f, 0f);
                float ready = (1f - i.Tuck) * (1f - i.Air);
                var ahead = new Vector3(0f, -0.025f * i.Speed + 0.025f * unweight - 0.038f * fatigue, 0.06f * amount + 0.07f * i.Speed + 0.03f * unweight) * ready;
                Swing(ref handL, ref tipL, p.Chest, arms, ahead);
                Swing(ref handR, ref tipR, p.Chest, arms, ahead);
                // Skidding and binding step-in widen the hands slightly for lateral balance.
                float braceOut = (skid * 0.11f + (clickLeftLift + clickRightLift) * 1.1f) * ready;
                if (braceOut > 0.001f)
                {
                    handL.x -= braceOut;
                    handR.x += braceOut;
                    tipL.x -= braceOut;
                    tipR.x += braceOut;
                }
                // Pre-jump crouch coils arms back/down; takeoff pop drives them forward/up.
                if (Mathf.Abs(pop) > 0.001f)
                {
                    var popShift = pop < 0f
                        ? new Vector3(0f, -0.10f * -pop, -0.14f * -pop)
                        : new Vector3(0f, 0.14f * pop, 0.12f * pop);
                    handL += popShift + new Vector3(-0.06f * Mathf.Abs(pop), 0f, 0f);
                    handR += popShift + new Vector3(0.06f * Mathf.Abs(pop), 0f, 0f);
                    tipL += popShift; tipR += popShift;
                }
                // Butter press spreads arms slightly for balance and style.
                if (Mathf.Abs(press) > 0.001f)
                {
                    float ap = Mathf.Abs(press);
                    handL += new Vector3(-0.18f * ap, 0.05f * ap, (press < 0f ? 0.14f : -0.04f) * ap);
                    handR += new Vector3(0.18f * ap, 0.05f * ap, (press < 0f ? 0.14f : -0.04f) * ap);
                }
                // Snowplough: arms wide and low for balance, the poles out to the sides.
                float plough01 = footBrake * (1f - Mathf.Abs(i.Edge));
                handL += new Vector3(-0.1f, -0.03f, 0.05f) * plough01;
                handR += new Vector3(0.1f, -0.03f, 0.05f) * plough01;
                tipL += new Vector3(-0.22f, 0f, 0.05f) * plough01;
                tipR += new Vector3(0.22f, 0f, 0.05f) * plough01;
                // The pole plant that times a short turn.
                float plant = ready * (1f - i.Push) * (1f - i.Brake) * (1f - i.Herringbone) * (1f - Mathf.Abs(press)) * (1f - bare);
                PlantPole(i, -1f, plant, ref handL, ref tipL);
                PlantPole(i, 1f, plant, ref handR, ref tipR);
                // Unstable on snow: arms flare wide and circle lightly to recover balance.
                float unst = Mathf.Clamp01(i.Unstable) * ready * (1f - i.Push);
                if (unst > 0.01f)
                {
                    float wL = Mathf.Sin(i.Idle * 7.8f) * 0.14f;
                    float wR = Mathf.Cos(i.Idle * 7.2f + 0.8f) * 0.14f;
                    Hold(ref handL, ref tipL, p.Chest + new Vector3(-0.56f, -0.04f + wL, 0.14f + wR * 0.5f), new Vector3(-0.25f, -0.65f, -0.7f), unst * 0.75f);
                    Hold(ref handR, ref tipR, p.Chest + new Vector3(0.56f, -0.04f - wR, 0.14f - wL * 0.5f), new Vector3(0.25f, -0.65f, -0.7f), unst * 0.75f);
                }
            }

            // Empty hands: skating, the arms swing across like a runner's; side-stepping, they are held out for balance.
            if (bare > 0.001f && i.Push > 0.001f && grab < 0.5f)
            {
                float amountBare = bare * Mathf.Clamp01(i.Push);
                float swing = skate * (1f - sideStep);
                var restL = new Vector3(Mathf.Lerp(-0.30f, -0.46f, sideStep), Mathf.Lerp(-0.34f, -0.26f, sideStep), 0.14f);
                var restR = new Vector3(-restL.x, restL.y, restL.z);
                var freeL = p.Chest + chestTurn * (restL + new Vector3(0.10f * Mathf.Max(0f, swing), 0.10f * Mathf.Abs(swing), 0.30f * swing));
                var freeR = p.Chest + chestTurn * (restR + new Vector3(-0.10f * Mathf.Max(0f, -swing), 0.10f * Mathf.Abs(swing), -0.30f * swing));
                tipL += freeL - handL; tipR += freeR - handR;
                handL = Vector3.Lerp(handL, freeL, amountBare);
                handR = Vector3.Lerp(handR, freeR, amountBare);
            }

            // Poling while the chest is turned (a turn on the flat, a skate) swung the hand that
            // is back past the hip round into the pelvis and the arm passed through the body.
            // Keep both hands (and their poles) outside the torso.
            if (i.Skiing)
            {
                var across = chestTurn * Vector3.right;
                KeepHandOffTorso(p.Hip, p.Chest, across, -1f, ref handL, ref tipL);
                KeepHandOffTorso(p.Hip, p.Chest, across, 1f, ref handR, ref tipR);
            }

            // Carrying gear: at the side (board / lift hold) or raised to steady skis resting on the right shoulder.
            handR = Vector3.Lerp(handR, new Vector3(0.36f, 0.92f, 0.1f), i.HandCarry);
            if (i.ShoulderCarry > 0.001f)
                handR = Vector3.Lerp(handR, OverShoulderSkis(p.ShoulderR, out _), Mathf.Clamp01(i.ShoulderCarry));

            if (grab > 0.001f)    // distinct grabs with the grabbing hand reaching the exact ski surface
            {
                var target = GrabAnchor(p, grabStyle, false, false);
                bool usesLeftHand = grabStyle == GrabKind.Nose || grabStyle == GrabKind.Mute;
                if (usesLeftHand)
                {
                    handL = Vector3.Lerp(handL, target, grab);
                    tipL = handL + new Vector3(-0.35f, -0.12f, -0.88f);
                    var wide = p.Chest + chestTurn * new Vector3(0.60f, 0.08f + 0.10f * tweak, -0.14f);
                    Hold(ref handR, ref tipR, wide, new Vector3(0.32f, -0.45f, -0.75f), grab * 0.85f);
                }
                else
                {
                    handR = Vector3.Lerp(handR, target, grab);
                    tipR = handR + new Vector3(0.35f, -0.1f, -0.9f);
                    float freeY = grabStyle == GrabKind.Japan ? 0.18f + 0.08f * tweak : 0.06f + 0.10f * tweak;
                    float freeZ = grabStyle == GrabKind.Tail ? 0.18f : -0.08f;
                    var wide = p.Chest + chestTurn * new Vector3(-0.62f, freeY, freeZ);
                    Hold(ref handL, ref tipL, wide, new Vector3(-0.3f, -0.5f, -0.75f), grab * 0.85f);
                }
            }
            AirArms(i, p, chestTurn, ref handL, ref tipL, ref handR, ref tipR);
            if (shape > 0.001f) ShapeArms(grabStyle, shape, p, chestTurn, ref handL, ref tipL, ref handR, ref tipR);

            // The head looks into the turn (or back over the shoulder riding switch), down at
            // a grab, at the landing, and leads a flip.
            float lookYaw = i.Skiing ? carve * 20f * (1f - 0.5f * i.Tuck) * (1f - i.Air) + i.Switch * 95f : 0f;
            lookYaw += grab * (grabStyle == GrabKind.Nose || grabStyle == GrabKind.Mute ? -10f : 14f);
            float lookPitch = grab * (grabStyle == GrabKind.Japan ? 8f : 22f)
                              + i.Land * 14f * i.Air
                              + Mathf.Clamp(i.Flip, -1f, 1f) * (i.Flip > 0f ? 30f : 26f) * i.Air;
            p.Gaze = Quaternion.Euler(lookPitch, lookYaw, 0f) * Vector3.forward;
            p.KneeHint = kneeBend;
            if (!i.Skiing && i.Walk > 0f)
            {
                var carried = handR;
                float holdR = Mathf.Clamp01(Mathf.Max(i.HandCarry, i.ShoulderCarry));
                Stride(ref p, i, ref handL, ref handR, out var bendL, out var bendR);
                handR = Vector3.Lerp(handR, carried, holdR);
                float tuck = run01 * i.Walk;
                p.HandL = Reach(p.ShoulderL, handL);
                p.HandR = Reach(p.ShoulderR, handR);
                // The elbows bend back, where the swinging arm puts them; a carrying hand keeps its own.
                float ex = Mathf.Lerp(0.22f, 0.3f, tuck), ey = -Mathf.Lerp(0.35f, 0.5f, tuck), ez = -Mathf.Lerp(0.9f, 0.85f, tuck);
                float freeL = i.Walk, freeR = i.Walk * (1f - holdR);
                var restR = Vector3.Lerp(new Vector3(ex, ey, ez), ShoulderElbow, Mathf.Clamp01(i.ShoulderCarry));
                p.ElbowL = SolveJoint(p.ShoulderL, p.HandL, UpperArm, ForeArm, Vector3.Lerp(new Vector3(-ex, ey, ez), bendL, freeL));
                p.ElbowR = SolveJoint(p.ShoulderR, p.HandR, UpperArm, ForeArm, Vector3.Lerp(restR, bendR, freeR));
            }
            else
            {
                Arms(ref p, handL, handR, i.Skiing ? i.Push * (1f - i.Tuck) * (1f - i.Air) : 0f);
                if (!i.Skiing && i.ShoulderCarry > 0.01f)
                    p.ElbowR = SolveJoint(p.ShoulderR, p.HandR, UpperArm, ForeArm, ShoulderElbow);
            }
            p.PoleTipL = AboveSnow(tipL);
            p.PoleTipR = AboveSnow(tipR);
            return p;
        }

        /// <summary>Where skis lie on the shoulder (from the shoulder joint), and which way they point: tips ahead and down.</summary>
        public static readonly Vector3 ShoulderRest = new(0.01f, 0.135f, 0f), ShoulderAlong = new Vector3(0f, -0.4f, 1f).normalized;
        /// <summary>The upper arm is lifted out to the side, so the forearm comes in over the skis.</summary>
        public static readonly Vector3 ShoulderElbow = new(0.95f, -0.12f, 0.2f);
        /// <summary>How far ahead of the shoulder the hand holds them, and from the middle of the inner ski to the edge it lies on.</summary>
        const float ShoulderHold = 0.3f, ShoulderEdge = 0.05f;

        /// <summary>The wrist for a hand closed over the top edges of skis on the shoulder; grip is where the fist holds them.</summary>
        public static Vector3 OverShoulderSkis(Vector3 shoulder, out Vector3 grip)
        {
            grip = shoulder + ShoulderRest + ShoulderAlong * ShoulderHold + new Vector3(0.028f, ShoulderEdge, 0f);
            var off = Vector3.zero;
            var hand = grip;
            for (int k = 0; k < 4; k++)
            {
                hand = Reach(shoulder, grip - off);
                var fore = hand - SolveJoint(shoulder, hand, UpperArm, ForeArm, ShoulderElbow);
                if (fore.sqrMagnitude > 1e-6f) off = fore.normalized * FingerReach;
            }
            return hand;
        }

        /// <summary>Turns a hand and its pole about the chest, then moves both.</summary>
        static void Swing(ref Vector3 hand, ref Vector3 tip, Vector3 centre, Quaternion turn, Vector3 shift)
        {
            hand = centre + turn * (hand - centre) + shift;
            tip = centre + turn * (tip - centre) + shift;
        }

        /// <summary>Moves a hand part of the way to a place, its pole pointing the given way from it.</summary>
        static void Hold(ref Vector3 hand, ref Vector3 tip, Vector3 to, Vector3 pole, float t)
        {
            hand = Vector3.Lerp(hand, to, t);
            tip = Vector3.Lerp(tip, to + pole, t);
        }

        /// <summary>
        /// A pole plant, as skiers are taught it: the wrist cocks and swings the tip forward while the old turn ends, the
        /// tip touches beside the ski tips as the new one begins, and there it stays. The skier goes by it: the hand rides
        /// over the standing pole, then breaks forward again, and the tip lifts out behind. The faster, the shorter the touch.
        /// The pole is swung by its angles. Aiming the tip at a point instead would whip it right round whenever
        /// that point passed under the hand.
        /// </summary>
        static void PlantPole(in PoseInput i, float side, float weight, ref Vector3 hand, ref Vector3 tip)
        {
            if (i.Plant <= 0f || i.PlantSide * side <= 0f || weight <= 0f) return;
            float t = Mathf.Clamp01(i.Plant);
            float stay = PolePlanter.Stay(Mathf.Lerp(2f, 22f, i.Speed)), lift = PolePlanter.Touches + stay;
            float reach = Mathf.SmoothStep(0f, 1f, t / PolePlanter.Touches);
            float by = Mathf.Clamp01((t - PolePlanter.Touches) / stay);         // how far the skier has gone by the tip
            float letGo = Mathf.SmoothStep(0f, 1f, (t - lift) / (1f - lift));
            float w = reach * (1f - letGo) * weight;
            float cock = Mathf.Sin(Mathf.Clamp01(t / (0.85f * PolePlanter.Touches)) * Mathf.PI); cock *= cock;      // up a little before it comes down
            var rest = AboveSnow(tip) - hand;       // as the pole would lie without the plant
            float over = by * by * (3f - 2f * by);
            hand += (new Vector3(side * Mathf.Lerp(0.05f, 0.09f, over), Mathf.Lerp(-0.02f, 0.025f, Mathf.Sin(by * Mathf.PI)), Mathf.Lerp(0.19f, 0.08f, over)) * w
                     + new Vector3(0f, 0.06f, 0.03f) * (cock * weight));
            float length = rest.magnitude;
            if (length < 1e-3f) return;

            // Heading: 0 straight ahead, 90 straight out to this side, 180 straight back. A
            // pole trailing a little inward counts past 180, so the way forward is always
            // round the outside, never through the legs.
            float heading = Mathf.Atan2(side * rest.x, rest.z) * Mathf.Rad2Deg;
            if (heading < -90f) heading += 360f;
            float touch = Mathf.Min(SteepestPlant, Mathf.Asin(Mathf.Clamp01((hand.y + 0.045f - SnowLine + PlantDepth) / PoleLength)) * Mathf.Rad2Deg);
            float dip = Mathf.Asin(Mathf.Clamp(-rest.y / length, -1f, 1f)) * Mathf.Rad2Deg;
            heading = Mathf.Lerp(heading, Mathf.Lerp(PlantHeading, LeaveHeading, by), w) * Mathf.Deg2Rad;
            // Swinging forward the tip skims over the snow; it comes down only at the end.
            dip = Mathf.Lerp(dip, touch, w) - 16f * cock * weight;
            dip *= Mathf.Deg2Rad;
            var way = new Vector3(side * Mathf.Sin(heading) * Mathf.Cos(dip), -Mathf.Sin(dip), Mathf.Cos(heading) * Mathf.Cos(dip));
            // With no weight this is just where the pole lay, so the plant starts and ends
            // without a jump (KeepPole makes it full length, and keeps it out of the snow).
            tip = hand + way * Mathf.Lerp(length, PoleLength, w);
        }

        /// <summary>The legs of a shape made in the air, round the hips. The boot is stiff, so the ski follows the shin (see <see cref="SkiPitch"/>).</summary>
        static void ShapeLegs(GrabKind kind, float t, float more, Vector3 hip, ref Vector3 footL, ref Vector3 footR, ref float yawL, ref float yawR, ref Vector3 knees)
        {
            Vector3 left, right;
            float turnL = 0f, turnR = 0f;
            switch (kind)
            {
                case GrabKind.Daffy:
                    left = new Vector3(-0.11f, -0.54f, 0.63f * Mathf.Min(more, 1.05f)); right = new Vector3(0.11f, -0.50f, -0.50f * more);
                    break;
                case GrabKind.BackScratcher:
                    left = new Vector3(-0.12f, -0.47f, -0.47f * more); right = new Vector3(0.12f, -0.47f, -0.47f * more);
                    break;
                case GrabKind.IronCross:
                    left = new Vector3(-0.17f, -0.44f, -0.36f * more); right = new Vector3(0.17f, -0.55f, -0.36f * more);
                    turnL = 24f * more; turnR = -24f * more;
                    break;
                case GrabKind.Twister:
                    float round = 62f * more;
                    var side = Quaternion.Euler(0f, round, 0f) * new Vector3(0.13f, 0f, 0f);
                    left = new Vector3(0f, -0.60f, 0.10f) - side; right = new Vector3(0f, -0.60f, 0.10f) + side;
                    turnL = turnR = round;
                    knees += new Vector3(1.1f, 0f, 0f) * t;
                    break;
                default:
                    left = new Vector3(-0.60f * more, -0.60f, 0.06f); right = new Vector3(0.60f * more, -0.60f, 0.06f);
                    turnL = -10f; turnR = 10f;
                    break;
            }
            footL = Vector3.Lerp(footL, hip + left, t);
            footR = Vector3.Lerp(footR, hip + right, t);
            yawL += turnL * t; yawR += turnR * t;
        }

        static void ShapeArms(GrabKind kind, float t, in RiderPose p, Quaternion chest, ref Vector3 handL, ref Vector3 tipL, ref Vector3 handR, ref Vector3 tipR)
        {
            Vector3 left, right;
            switch (kind)
            {
                case GrabKind.Daffy: left = new Vector3(-0.58f, 0.06f, -0.26f); right = new Vector3(0.56f, 0.12f, 0.32f); break;
                case GrabKind.BackScratcher: left = new Vector3(-0.50f, 0.22f, 0.30f); right = new Vector3(0.50f, 0.22f, 0.30f); break;
                case GrabKind.IronCross: left = new Vector3(-0.64f, 0.10f, 0.06f); right = new Vector3(0.64f, 0.10f, 0.06f); break;
                case GrabKind.Twister: left = new Vector3(-0.60f, 0.02f, 0.18f); right = new Vector3(0.60f, 0.02f, 0.06f); break;
                default: left = new Vector3(-0.60f, 0.24f, 0.04f); right = new Vector3(0.60f, 0.24f, 0.04f); break;
            }
            Hold(ref handL, ref tipL, p.Chest + chest * left, chest * new Vector3(-0.62f, -0.50f, -0.62f), t);
            Hold(ref handR, ref tipR, p.Chest + chest * right, chest * new Vector3(0.62f, -0.50f, -0.62f), t);
        }

        /// <summary>How far a ski's tip points up (+) or hangs down (-) when its boot, stiff and leaning 14 degrees forward, follows the shin, deg.</summary>
        static float SkiPitch(Vector3 knee, Vector3 foot, float yaw)
        {
            var shin = Quaternion.Euler(0f, -yaw, 0f) * (knee - foot);
            return Mathf.Clamp(14f - Mathf.Atan2(shin.z, Mathf.Max(0.02f, shin.y)) * Mathf.Rad2Deg, -72f, 60f);
        }

        /// <summary>Board-local grab target before the snowboard stance is turned sideways.</summary>
        static Vector3 BoardGrabLocal(Vector3 mid, GrabKind style, float back) => style switch
        {
            GrabKind.Nose => new Vector3(-back * 0.48f, mid.y - 0.01f, mid.z + 0.13f),
            GrabKind.Tail => new Vector3(back * 0.46f, mid.y - 0.01f, mid.z + 0.12f),
            GrabKind.Mute => new Vector3(-back * 0.08f, mid.y - 0.01f, mid.z + 0.15f),
            GrabKind.Japan => new Vector3(-back * 0.16f, mid.y + 0.04f, mid.z + 0.14f),
            GrabKind.Critical => new Vector3(-back * 0.14f, mid.y + 0.03f, mid.z - 0.12f),
            _ => new Vector3(back * 0.06f, mid.y - 0.01f, mid.z + 0.15f)
        };

        /// <summary>How far a ski's ends, nose and tail sample points, go into the thighs, shins or torso (m, 0 = clear).</summary>
        public static float SkiPenetration(in RiderPose p, Vector3 foot, Vector3 along, Vector3 chest)
        {
            along = along.sqrMagnitude > 1e-6f ? along.normalized : Vector3.forward;
            float worst = 0f;
            for (int k = 0; k < 6; k++)
            {
                float t = (k < 3 ? -1f : 1f) * (0.45f + 0.215f * (k % 3));      // 0.45, 0.665, 0.88 m either way from the boot
                var at = foot + along * t;
                worst = Mathf.Max(worst, SkiBodyRadius(0.11f, at, p.HipL, p.KneeL), SkiBodyRadius(0.11f, at, p.HipR, p.KneeR),
                                  SkiBodyRadius(0.085f, at, p.KneeL, p.FootL), SkiBodyRadius(0.085f, at, p.KneeR, p.FootR),
                                  SkiBodyRadius(0.17f, at, p.Hip, chest));
            }
            return worst;
        }

        static float SkiBodyRadius(float radius, Vector3 at, Vector3 a, Vector3 b)
        {
            var ab = b - a;
            float len2 = ab.sqrMagnitude;
            float u = len2 > 1e-8f ? Mathf.Clamp01(Vector3.Dot(at - a, ab) / len2) : 0f;
            return Mathf.Max(0f, radius + 0.03f - Vector3.Distance(at, a + ab * u));      // 3 cm for the ski's own half width
        }

        /// <summary>Turns a ski about <paramref name="axis"/> by the least angle (searching both ways) that takes
        /// its ends out of the legs and torso; unchanged if it is already clear or nothing clears it.</summary>
        public static Vector3 KeepSkiClear(in RiderPose p, Vector3 foot, Vector3 along, Vector3 axis, Vector3 chest)
        {
            if (SkiPenetration(p, foot, along, chest) <= 0f) return along;
            for (float deg = 4f; deg <= 90f; deg += 4f)
                for (int sign = -1; sign <= 1; sign += 2)
                {
                    var turned = Quaternion.AngleAxis(sign * deg, axis) * along;
                    if (SkiPenetration(p, foot, turned, chest) <= 0f) return turned;
                }
            return along;
        }

        /// <summary>A crossing grab folds the free leg and the torso over the skis: turn each ski (yaw) clear of them.</summary>
        /// <summary>Torso radius plus a glove, metres: how close a hand may come to the spine line.</summary>
        public const float HandClearance = 0.24f;

        /// <summary>
        /// Pushes a hand out of the torso (a capsule from hip to chest) toward its own side of the
        /// body, carrying the pole tip with it, so the arm never passes through the body.
        /// </summary>
        public static void KeepHandOffTorso(Vector3 hip, Vector3 chest, Vector3 across, float side,
                                            ref Vector3 hand, ref Vector3 tip)
        {
            // Hands down by the knees (a tuck, a pole plant) are below the torso, not in it.
            if (hand.y < hip.y - 0.12f) return;
            var axis = chest - hip;
            float len2 = axis.sqrMagnitude;
            float t = len2 > 1e-6f ? Mathf.Clamp01(Vector3.Dot(hand - hip, axis) / len2) : 0f;
            var onAxis = hip + axis * t;
            var off = Vector3.ProjectOnPlane(hand - onAxis, Vector3.up);
            var outward = Vector3.ProjectOnPlane(across, Vector3.up).normalized * side;
            if (outward.sqrMagnitude < 1e-6f) outward = Vector3.right * side;
            // A hand that has crossed to the wrong side of the spine goes back round its own side.
            float sideways = Vector3.Dot(off, outward);
            var along = off - outward * sideways;
            if (sideways < 0f) { off = along; sideways = 0f; }
            float dist = off.magnitude;
            if (dist >= HandClearance) return;
            var dir = dist > 1e-4f && sideways > 0.02f ? off / dist : (outward + along.normalized * 0.5f).normalized;
            if (dir.sqrMagnitude < 1e-6f) dir = outward;
            var push = onAxis + dir * HandClearance + Vector3.up * (hand.y - onAxis.y) - hand;
            push.y = 0f;
            hand += push;
            tip += push;
        }

        static void KeepSkisOffBody(ref RiderPose p)
        {
            var chest = p.Hip + Vector3.up * Torso;
            p.SkiYawL = ClearYaw(p, p.FootL, p.SkiYawL, chest);
            p.SkiYawR = ClearYaw(p, p.FootR, p.SkiYawR, chest);
        }

        static float ClearYaw(in RiderPose p, Vector3 foot, float yaw, Vector3 chest)
        {
            var along = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;
            var clear = KeepSkiClear(p, foot, along, Vector3.up, chest);
            return yaw + Vector3.SignedAngle(along, clear, Vector3.up);
        }

        /// <summary>
        /// Point on the ski or snowboard (in body space) that the grabbing hand reaches for,
        /// computed directly from the posed feet and ski/board orientation.
        /// </summary>
        public static Vector3 GrabAnchor(in RiderPose p, GrabKind style, bool board, bool riddenSwitch)
        {
            if (style == GrabKind.None) style = board ? GrabKind.Nose : GrabKind.Safety;
            if (board)
            {
                var turn = Quaternion.Euler(0f, p.StanceYaw, 0f);
                var localMid = Quaternion.Inverse(turn) * ((p.FootL + p.FootR) * 0.5f);
                return turn * BoardGrabLocal(localMid, style, riddenSwitch ? -1f : 1f);
            }
            static Vector3 OnSki(Vector3 foot, float yaw, float roll, Vector3 local) =>
                foot + Quaternion.Euler(0f, yaw, 0f) * Quaternion.Euler(0f, 0f, -roll) * local;
            return style switch
            {
                GrabKind.Nose => OnSki(p.FootL, p.SkiYawL, p.SkiRollL, new Vector3(-0.02f, 0.02f, 0.34f)),
                GrabKind.Tail => OnSki(p.FootR, p.SkiYawR, p.SkiRollR, new Vector3(0.04f, 0.0f, -0.22f)),
                GrabKind.Mute => OnSki(p.FootR, p.SkiYawR, p.SkiRollR, new Vector3(-0.03f, 0.01f, 0.24f)),
                GrabKind.Japan => OnSki(p.FootR, p.SkiYawR, p.SkiRollR, new Vector3(0.05f, 0.02f, 0.10f)),
                GrabKind.Critical => OnSki(p.FootL, p.SkiYawL, p.SkiRollL, new Vector3(0.04f, 0.01f, 0.22f)),
                _ => OnSki(p.FootR, p.SkiYawR, p.SkiRollR, new Vector3(0.05f, -0.02f, 0.16f))
            };
        }

        /// <summary>
        /// The arms in the air: winding up and wrapped close into a spin, opening wide to check
        /// rotation, holding the shins in a flip, wheeling round when off balance, and reaching
        /// forward as the snow comes up.
        /// </summary>
        static void AirArms(in PoseInput i, in RiderPose p, Quaternion chest, ref Vector3 handL, ref Vector3 tipL, ref Vector3 handR, ref Vector3 tipR)
        {
            float air = i.Air * (1f - i.Tuck);
            if (air < 0.01f) return;
            float free = 1f - i.Grab;
            float slow = Mathf.Clamp01(i.SlowSpin) * air * free;
            float spin = Mathf.Clamp01(Mathf.Abs(i.Spin)) * air * free * (1f - slow);
            if (spin > 0.01f)
            {
                var lead = chest * Quaternion.Euler(0f, i.Spin * 35f, 0f);
                Hold(ref handL, ref tipL, p.Chest + lead * new Vector3(-0.25f, -0.3f, 0.2f), lead * new Vector3(-0.2f, -0.55f, -0.85f), spin * 0.75f);
                Hold(ref handR, ref tipR, p.Chest + lead * new Vector3(0.25f, -0.3f, 0.2f), lead * new Vector3(0.2f, -0.55f, -0.85f), spin * 0.75f);
            }
            float wind = Mathf.Clamp01(Mathf.Abs(i.WindUp)) * air * free * (1f - spin * 0.5f);
            if (wind > 0.01f)
            {
                float dir = Mathf.Sign(i.WindUp);
                var coil = chest * Quaternion.Euler(0f, dir * 32f, 0f);
                Hold(ref handL, ref tipL, p.Chest + coil * new Vector3(-0.32f, -0.18f, dir > 0f ? 0.34f : -0.18f), coil * new Vector3(-0.2f, -0.5f, -0.85f), wind * 0.7f);
                Hold(ref handR, ref tipR, p.Chest + coil * new Vector3(0.32f, -0.18f, dir > 0f ? -0.18f : 0.34f), coil * new Vector3(0.2f, -0.5f, -0.85f), wind * 0.7f);
            }
            if (slow > 0.01f)
            {
                // Opening both arms wide to brake angular momentum and spot the landing.
                Hold(ref handL, ref tipL, p.Chest + chest * new Vector3(-0.76f, -0.02f, 0.08f), chest * new Vector3(-0.35f, -0.55f, -0.75f), slow * 0.9f);
                Hold(ref handR, ref tipR, p.Chest + chest * new Vector3(0.76f, -0.02f, 0.08f), chest * new Vector3(0.35f, -0.55f, -0.75f), slow * 0.9f);
            }
            float flip = Mathf.Clamp01(Mathf.Abs(i.Flip)) * air * free;
            if (flip > 0.01f)
            {
                var tuckL = i.Flip > 0f ? p.KneeL + new Vector3(-0.07f, -0.04f, 0.1f) : p.KneeL + new Vector3(-0.14f, 0.04f, 0.06f);
                var tuckR = i.Flip > 0f ? p.KneeR + new Vector3(0.07f, -0.04f, 0.1f) : p.KneeR + new Vector3(0.14f, 0.04f, 0.06f);
                Hold(ref handL, ref tipL, tuckL, new Vector3(-0.15f, -0.4f, -0.95f), flip * 0.85f);
                Hold(ref handR, ref tipR, tuckR, new Vector3(0.15f, -0.4f, -0.95f), flip * 0.85f);
            }
            float wheel = Mathf.Clamp01(Mathf.Max(i.Windmill, i.Unstable * 0.75f)) * air * free * (1f - spin) * (1f - flip) * (1f - slow * 0.6f);
            if (wheel > 0.01f)
            {
                // Both arms circle forward over the top, a little out of step.
                Wheel(ref handL, ref tipL, p.ShoulderL, -1f, -i.Idle * 9f, wheel);
                Wheel(ref handR, ref tipR, p.ShoulderR, 1f, -i.Idle * 9f + 0.7f, wheel);
            }
            float land = Mathf.Clamp01(i.Land) * air * free * (1f - flip);
            if (land > 0.01f)
            {
                Hold(ref handL, ref tipL, new Vector3(-0.36f, p.Hip.y + 0.2f, p.Hip.z + 0.45f), new Vector3(-0.15f, -0.75f, -0.8f), land * 0.8f);
                Hold(ref handR, ref tipR, new Vector3(0.36f, p.Hip.y + 0.2f, p.Hip.z + 0.45f), new Vector3(0.15f, -0.75f, -0.8f), land * 0.8f);
            }
        }

        static void Wheel(ref Vector3 hand, ref Vector3 tip, Vector3 shoulder, float side, float angle, float t)
        {
            var arm = new Vector3(side * 0.14f, Mathf.Sin(angle) * 0.56f, Mathf.Cos(angle) * 0.56f);
            Hold(ref hand, ref tip, shoulder + arm, arm.normalized * 0.95f, t);
        }

        public static RiderPose Between(RiderPose a, in RiderPose b, float t)
        {
            Vector3 M(Vector3 x, Vector3 y) => Vector3.Lerp(x, y, t);
            a.Hip = M(a.Hip, b.Hip); a.Chest = M(a.Chest, b.Chest); a.Head = M(a.Head, b.Head);
            a.HipL = M(a.HipL, b.HipL); a.HipR = M(a.HipR, b.HipR);
            a.FootL = M(a.FootL, b.FootL); a.FootR = M(a.FootR, b.FootR);
            a.KneeHint = M(a.KneeHint, b.KneeHint);
            if (a.KneeHint.sqrMagnitude < 1e-6f) a.KneeHint = Vector3.forward;
            a.KneeL = SolveJoint(a.HipL, a.FootL, Thigh, Shin, a.KneeHint);
            a.KneeR = SolveJoint(a.HipR, a.FootR, Thigh, Shin, a.KneeHint);
            a.ShoulderL = M(a.ShoulderL, b.ShoulderL); a.ShoulderR = M(a.ShoulderR, b.ShoulderR);
            var elbowL = M(a.ElbowL, b.ElbowL); var elbowR = M(a.ElbowR, b.ElbowR);
            a.HandL = Reach(a.ShoulderL, M(a.HandL, b.HandL));
            a.HandR = Reach(a.ShoulderR, M(a.HandR, b.HandR));
            a.ElbowL = SolveJoint(a.ShoulderL, a.HandL, UpperArm, ForeArm, BendOf(elbowL - a.ShoulderL, a.HandL - a.ShoulderL, -1f));
            a.ElbowR = SolveJoint(a.ShoulderR, a.HandR, UpperArm, ForeArm, BendOf(elbowR - a.ShoulderR, a.HandR - a.ShoulderR, 1f));
            a.PoleTipL = M(a.PoleTipL, b.PoleTipL); a.PoleTipR = M(a.PoleTipR, b.PoleTipR);
            var gaze = Vector3.Lerp(a.Gaze, b.Gaze, t);
            a.Gaze = gaze.sqrMagnitude > 1e-6f ? gaze.normalized : Vector3.forward;
            a.StanceYaw = Mathf.LerpAngle(a.StanceYaw, b.StanceYaw, t);
            a.Twist = Mathf.Lerp(a.Twist, b.Twist, t);
            a.SkiYawL = Mathf.LerpAngle(a.SkiYawL, b.SkiYawL, t);
            a.SkiYawR = Mathf.LerpAngle(a.SkiYawR, b.SkiYawR, t);
            a.SkiRollL = Mathf.Lerp(a.SkiRollL, b.SkiRollL, t);
            a.SkiRollR = Mathf.Lerp(a.SkiRollR, b.SkiRollR, t);
            a.SkiBendL = Mathf.Lerp(a.SkiBendL, b.SkiBendL, t);
            a.SkiBendR = Mathf.Lerp(a.SkiBendR, b.SkiBendR, t);
            a.FootPitchL = Mathf.Lerp(a.FootPitchL, b.FootPitchL, t);
            a.FootPitchR = Mathf.Lerp(a.FootPitchR, b.FootPitchR, t);
            // Left out, a walking hand's bend held to the end of a blend and then snapped.
            a.WristL = Mathf.Lerp(a.WristL, b.WristL, t);
            a.WristR = Mathf.Lerp(a.WristR, b.WristR, t);
            return a;
        }

        /// <summary>
        /// How far both poles are gathered into the left hand on a chairlift: 0 standing,
        /// 1 seated. Eased, so the right pole does not jump across as the body sits.
        /// </summary>
        public static float ChairPoleHand(float sit, bool chair) =>
            chair ? Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.4f, 0.9f, sit)) : 0f;

        /// <summary>Where the right hand grips skis or a board stood upright beside a seat.</summary>
        public static readonly Vector3 SeatedGrip = new(0.44f, 0.92f, 0.12f);

        static void Arms(ref RiderPose p, Vector3 handL, Vector3 handR, float poling = 0f)
        {
            p.HandL = Reach(p.ShoulderL, handL);
            p.HandR = Reach(p.ShoulderR, handR);
            p.ElbowL = SolveJoint(p.ShoulderL, p.HandL, UpperArm, ForeArm, ElbowWay(p.ShoulderL, p.HandL, -1f, poling));
            p.ElbowR = SolveJoint(p.ShoulderR, p.HandR, UpperArm, ForeArm, ElbowWay(p.ShoulderR, p.HandR, 1f, poling));
        }

        /// <summary>
        /// Which way an elbow bends: back, out and down; poling, it rises behind as the hand
        /// goes back past the hip, so it never points along the arm and flips over.
        /// </summary>
        static Vector3 ElbowWay(Vector3 shoulder, Vector3 hand, float side, float poling)
        {
            var rest = new Vector3(side * 0.45f, -0.6f, -0.55f);
            if (poling <= 0f) return rest;
            float behind = Mathf.InverseLerp(0.25f, -0.25f, hand.z - shoulder.z);
            var push = new Vector3(side * 0.5f, Mathf.Lerp(-0.45f, 0.45f, behind), -0.8f);
            return Vector3.Lerp(rest, push, poling);
        }

        static void Legs(ref RiderPose p, Vector3 hipHalf)
        {
            p.HipL = p.Hip - hipHalf;
            p.HipR = p.Hip + hipHalf;
            p.KneeL = SolveJoint(p.HipL, p.FootL, Thigh, Shin, p.KneeHint);
            p.KneeR = SolveJoint(p.HipR, p.FootR, Thigh, Shin, p.KneeHint);
        }

        /// <summary>Low on a sledge, legs forward on the front bar, hands on the rope.</summary>
        public const float SledgeHip = 0.57f;      // the seat slats are at 0.325: the hip joint rides a padded seat's depth above them

        static RiderPose OnSledge(in PoseInput i)
        {
            var p = new RiderPose { Gaze = Vector3.forward, KneeHint = new Vector3(0f, 1f, 0.1f) };
            float fit = Fit(i);
            p.Hip = new Vector3(i.Edge * 0.08f, SledgeHip * fit, -0.22f * fit);
            float rad = Mathf.Lerp(8f, -26f, i.Tuck) * Mathf.Deg2Rad;      // lies back to go faster
            p.Chest = p.Hip + new Vector3(i.Edge * 0.12f, Mathf.Cos(rad), Mathf.Sin(rad)).normalized * Torso;
            p.Head = p.Chest + new Vector3(0f, 0.2f, 0.04f);
            // Braking digs the heels into the snow.
            float heel = Mathf.Lerp(0.34f * fit, AnkleHeight - 0.02f, i.Brake);
            p.FootL = new Vector3(-0.3f, heel, (0.48f - 0.08f * i.Brake) * fit);
            p.FootR = new Vector3(0.3f, heel, (0.48f - 0.08f * i.Brake) * fit);
            Legs(ref p, new Vector3(0.13f, 0f, 0f));
            // Steering: the shoulders turn into the bend and the inside hand pulls its side of the rope back.
            var turn = Quaternion.Euler(0f, i.Edge * 12f, 0f);
            p.Twist = i.Edge * 12f;
            p.ShoulderL = p.Chest + turn * new Vector3(-0.23f, -0.05f, 0f);
            p.ShoulderR = p.Chest + turn * new Vector3(0.23f, -0.05f, 0f);
            float pullL = Mathf.Max(0f, -i.Edge), pullR = Mathf.Max(0f, i.Edge);
            Arms(ref p, new Vector3(-0.17f, p.Hip.y + 0.2f - 0.03f * pullL, 0.22f - 0.09f * pullL),
                        new Vector3(0.17f, p.Hip.y + 0.2f - 0.03f * pullR, 0.22f - 0.09f * pullR));
            p.PoleTipL = p.HandL;
            p.PoleTipR = p.HandR;
            return p;
        }

        /// <summary>Astride a horse: seat high, legs down its sides into the stirrups, reins in hand.</summary>
        static RiderPose Riding(in PoseInput i)
        {
            var p = new RiderPose { Gaze = Vector3.forward, KneeHint = new Vector3(0f, 0.2f, 1f) };
            // The seat follows the back, a little less than fully: the rider takes up some of it.
            float bounce = i.Bounce * 0.9f;
            float fit = Fit(i);
            p.Hip = new Vector3(0f, (1.69f + bounce + 0.07f * i.Tuck) * fit, -0.14f * fit);
            // Leaning into the turns with the horse, and forward as the pace rises; the trunk
            // gives with each stride (the animator feeds the seat's bounce in as Lag).
            float rad = (7f + 17f * i.Tuck) * Mathf.Deg2Rad;
            p.Chest = p.Hip + new Vector3(i.Edge * 0.1f + i.Turn * 0.05f, Mathf.Cos(rad), Mathf.Sin(rad)).normalized * Torso;
            p.Head = p.Chest + new Vector3(0f, 0.2f, 0.03f);
            // Heels stay down in the stirrups and swing a little with the stride.
            p.FootL = new Vector3(-0.42f, (0.98f + bounce * 0.3f) * fit, (0.12f - bounce * 0.15f) * fit);
            p.FootR = new Vector3(0.42f, (0.98f + bounce * 0.3f) * fit, (0.12f - bounce * 0.15f) * fit);
            Legs(ref p, new Vector3(0.19f, 0f, 0f));
            var turn = Quaternion.Euler(0f, i.Edge * 10f, 0f);
            p.Twist = i.Edge * 10f;
            p.ShoulderL = p.Chest + turn * new Vector3(-0.23f, -0.05f, 0f);
            p.ShoulderR = p.Chest + turn * new Vector3(0.23f, -0.05f, 0f);
            // The hands follow the horse's mouth: forward as its back rises and its head nods.
            float reins = (1.88f + bounce * 0.5f) * fit, ahead = (0.3f + 0.14f * i.Tuck + bounce * 0.3f) * fit;
            Arms(ref p, new Vector3(-0.13f + i.Edge * 0.14f, reins, ahead), new Vector3(0.13f + i.Edge * 0.14f, reins, ahead));
            p.PoleTipL = p.HandL;
            p.PoleTipR = p.HandR;
            return p;
        }

        /// <summary>Under the wing, on skis: sitting back in the harness, hands up on the toggles.</summary>
        static RiderPose UnderWing(in PoseInput i)
        {
            var plain = i;
            plain.Wing = 0f;
            plain.Tuck = plain.Push = 0f;
            plain.Spin = plain.Flip = plain.Windmill = plain.Land = plain.Plant = 0f;
            // Braking under the wing is the hands on the toggles, never the skis: left in, the
            // flare (S) opened the legs into a snow plough in mid-air.
            plain.Brake = plain.BrakeTurn = plain.Herringbone = plain.SideStep = plain.Climb = 0f;
            plain.CarveL = plain.CarveR = 0f;
            var p = Body(plain);
            // Steering: the body leans in the harness toward the turn, and the toggle on the
            // inside is pulled down while the other rises a touch.
            float steer = Mathf.Clamp(i.Edge, -1f, 1f);
            Bow(ref p, new Vector3(steer * 0.09f, 0f, 0f));
            p.Head += new Vector3(steer * 0.02f, 0f, 0f);
            float flare = Mathf.Max(0f, i.Brake);
            float high = Mathf.Lerp(0.2f, -0.35f, flare);
            float highL = high - Mathf.Max(0f, -steer) * 0.3f + Mathf.Max(0f, steer) * 0.05f;
            float highR = high - Mathf.Max(0f, steer) * 0.3f + Mathf.Max(0f, -steer) * 0.05f;
            // The speed bar (W): both feet push out ahead together on the bar, legs straightening,
            // skis parallel, and the body lies back a little in the harness.
            float bar = Mathf.Clamp01(i.SpeedBar);
            if (bar > 0.001f)
            {
                var push = new Vector3(0f, 0.2f, 0.42f) * bar;
                p.FootL = Vector3.Lerp(p.FootL, new Vector3(-0.11f, p.FootL.y, p.FootL.z), bar) + push;
                p.FootR = Vector3.Lerp(p.FootR, new Vector3(0.11f, p.FootR.y, p.FootR.z), bar) + push;
                p.KneeL = SolveJoint(p.HipL, p.FootL, Thigh, Shin, new Vector3(0f, 0.6f, 1f));
                p.KneeR = SolveJoint(p.HipR, p.FootR, Thigh, Shin, new Vector3(0f, 0.6f, 1f));
                Bow(ref p, new Vector3(0f, 0f, -0.07f * bar));
            }
            Arms(ref p, p.ShoulderL + new Vector3(-0.16f, highL, 0.2f), p.ShoulderR + new Vector3(0.16f, highR, 0.2f));
            p.PoleTipL = p.HandL;
            p.PoleTipR = p.HandR;
            return p;
        }

        /// <summary>
        /// Flying the wingsuit: arms out to the sides and a little back, stretching the arm wings;
        /// legs straight and apart for the wing between them. The body itself is laid out along
        /// the flight by the rider's rotation; this is in its own upright frame. A and D drop
        /// one arm a touch to bank.
        /// </summary>
        static RiderPose InSuit(in PoseInput i)
        {
            var plain = i;
            plain.Fly = plain.Wing = plain.SpeedBar = 0f;
            plain.Tuck = plain.Push = plain.Brake = plain.BrakeTurn = plain.Herringbone = plain.SideStep = plain.Climb = 0f;
            plain.Spin = plain.Flip = plain.Windmill = plain.Land = plain.Plant = 0f;
            plain.CarveL = plain.CarveR = 0f;
            var p = Body(plain);
            float steer = Mathf.Clamp(i.Edge, -1f, 1f);
            // Laid out on the air, +z (the belly) faces the ground and +y runs along the flight.
            // A flyer arches: hips pressed down toward the air, chest and legs lifted behind them.
            // The standing skier's forward lean would round the back instead, so the trunk is
            // built anew, tipped a little back (up, in flight).
            var arch = new Vector3(0f, 0f, 0.05f);
            p.Hip += arch; p.HipL += arch; p.HipR += arch;
            float back = -10f * Mathf.Deg2Rad;
            p.Chest = p.Hip + new Vector3(0f, Mathf.Cos(back), Mathf.Sin(back)) * Torso;
            // The head is held up, chin forward, looking ahead along the flight and a little down.
            // and turned into a bend before the body gets there, as a pilot's is.
            p.Head = p.Chest + new Vector3(0.045f * steer, 0.19f, -0.05f);
            p.Gaze = new Vector3(0.85f * steer, 0.82f, 0.57f - 0.2f * Mathf.Abs(steer)).normalized;
            p.Twist = 0f;
            p.ShoulderL = p.Chest + new Vector3(-0.23f, -0.05f, 0f);
            p.ShoulderR = p.Chest + new Vector3(0.23f, -0.05f, 0f);
            // Legs apart for the wing between them, knees just soft (about 25 deg): the feet
            // trail up behind, the knees toward the ground.
            var footL = p.HipL + new Vector3(-0.29f, -0.83f, -0.08f);
            var footR = p.HipR + new Vector3(0.29f, -0.83f, -0.08f);
            p.FootL = footL;
            p.FootR = footR;
            p.KneeHint = new Vector3(0f, 0f, 1f);
            p.KneeL = SolveJoint(p.HipL, footL, Thigh, Shin, p.KneeHint);
            p.KneeR = SolveJoint(p.HipR, footR, Thigh, Shin, p.KneeHint);
            // Arms nearly straight out and swept back toward the hips, stretching the arm wings.
            // To bank, the arm on the inside of the turn drops toward the ground and draws in a little,
            // the other rises and reaches out, and the shoulders tip with them.
            float dip = 0.05f * steer;
            p.ShoulderL.z -= dip; p.ShoulderR.z += dip;
            Arms(ref p, p.ShoulderL + new Vector3(-0.52f + 0.07f * Mathf.Max(0f, -steer), -0.21f + 0.08f * steer, -0.06f - 0.2f * steer),
                        p.ShoulderR + new Vector3(0.52f - 0.07f * Mathf.Max(0f, steer), -0.21f - 0.08f * steer, -0.06f + 0.2f * steer));
            p.PoleTipL = p.HandL;
            p.PoleTipR = p.HandR;
            p.SkiYawL = p.SkiYawR = 0f;
            p.SkiRollL = p.SkiRollR = 0f;
            p.SkiBendL = p.SkiBendR = 0f;
            return p;
        }

        /// <summary>
        /// What a seat, handlebar or stirrup anchor is multiplied by, in the body's own space, so that
        /// it still lands on the fitting after the body is scaled up or down (RiderStyle height 0.92..1.08).
        /// </summary>
        public static float Fit(in PoseInput i) => i.BodyScale > 0.5f ? 1f / Mathf.Min(i.BodyScale, 2f) : 1f;

        public const float SeatHeight = 0.48f;
        // The chairlift's fittings, from the sitter's feet origin; the chair is built to match.
        public const float FootrestTop = 0.02f, FootrestForward = 0.36f;
        public static readonly Vector3 BarGrip = new(0.2f, 0.815f, 0.24f);
        public static readonly Vector3 ChairRack = new(1.36f, 0.78f, -0.02f);    // the middle of racked skis
        public const float BootSole = 0.09f, SkiAndBootSole = 0.15f;            // ankle above what it rests on
        public const float ThighTop = 0.085f;       // from the thigh bone up to where a hand lies

        /// <summary>
        /// Sitting back on a seat. With skis or a board they hang at foot height, otherwise
        /// the feet rest on the floor; the hands rest on top of the thighs.
        /// </summary>
        static RiderPose OnSeat(in PoseInput i)
        {
            var p = new RiderPose { Gaze = Vector3.forward, KneeHint = new Vector3(0f, 1f, 0.4f) };
            float grip_ = i.Chair ? Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.7f, 1f, i.Bar)) : 0f;
            // On a chairlift the rider slides back into the seat and sits up against the
            // backrest (the pack just touches it), leaning forward again only to hold the bar.
            float fit = Fit(i);
            // The seat is a fixture of the world: the pelvis rests on it whatever the body's size.
            p.Hip = new Vector3(0f, SeatHeight * fit + 0.1f, (i.Chair ? -0.24f : -0.2f) * fit);
            float rad = (i.Chair ? 6f * grip_ : 6f) * Mathf.Deg2Rad;
            p.Chest = p.Hip + new Vector3(0f, Mathf.Cos(rad), Mathf.Sin(rad)) * Torso;
            p.Head = p.Chest + new Vector3(0f, 0.2f, 0.02f);
            p.FootL = new Vector3(-0.18f, AnkleHeight + 0.02f, 0.34f);
            p.FootR = new Vector3(0.18f, AnkleHeight + 0.02f, 0.34f);
            if (i.Board)
            {
                // One foot is unstrapped on a lift; both stay near the board.
                p.FootL = new Vector3(-0.26f, AnkleHeight, 0.34f);
                p.FootR = new Vector3(0.2f, AnkleHeight, 0.38f);
            }
            if (i.Chair && i.Bar > 0f)
            {
                // Once the bar is down, boots (with or without skis) settle onto its rail.
                float down = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.55f, 1f, i.Bar));
                float ankle = FootrestTop * fit + (i.Skiing ? SkiAndBootSole : BootSole);
                p.FootL = Vector3.Lerp(p.FootL, new Vector3(-0.18f, ankle, FootrestForward * fit), down);
                p.FootR = Vector3.Lerp(p.FootR, new Vector3(0.18f, ankle, FootrestForward * fit), down);
            }
            if (i.Chair)
            {
                // Hanging free, the boots (and the skis on them) swing slowly to and fro, each a
                // little out of step; on the footrest they are still.
                float dangle = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.55f, 1f, i.Bar));
                p.FootL.z += Mathf.Sin(i.Idle * 1.3f) * 0.035f * dangle;
                p.FootR.z += Mathf.Sin(i.Idle * 1.3f + 0.9f) * 0.035f * dangle;
            }
            Legs(ref p, new Vector3(0.13f, 0f, 0f));
            p.ShoulderL = p.Chest + new Vector3(-0.23f, -0.05f, 0f);
            p.ShoulderR = p.Chest + new Vector3(0.23f, -0.05f, 0f);
            // Each hand lies on its own thigh, most of the way to the knee, with the elbow
            // hanging beside the body.
            Vector3 OnThigh(Vector3 hip, Vector3 knee) => Vector3.Lerp(hip, knee, 0.62f) + Vector3.up * ThighTop;
            p.HandL = Reach(p.ShoulderL, OnThigh(p.HipL, p.KneeL));
            p.HandR = Reach(p.ShoulderR, OnThigh(p.HipR, p.KneeR));
            p.ElbowL = SolveJoint(p.ShoulderL, p.HandL, UpperArm, ForeArm, new Vector3(-0.55f, -0.2f, -1f));
            p.ElbowR = SolveJoint(p.ShoulderR, p.HandR, UpperArm, ForeArm, new Vector3(0.55f, -0.2f, -1f));
            if (grip_ > 0f)
            {
                // And the hands go to the bar.
                var bar = BarGrip * fit;
                p.HandL = Reach(p.ShoulderL, Vector3.Lerp(p.HandL, new Vector3(-bar.x, bar.y, bar.z), grip_));
                p.HandR = Reach(p.ShoulderR, Vector3.Lerp(p.HandR, bar, grip_));
                p.ElbowL = SolveJoint(p.ShoulderL, p.HandL, UpperArm, ForeArm, new Vector3(-0.8f, -0.6f, -0.3f));
                p.ElbowR = SolveJoint(p.ShoulderR, p.HandR, UpperArm, ForeArm, new Vector3(0.8f, -0.6f, -0.3f));
            }
            if (i.HandCarry > 0.01f)
            {
                var grip = Reach(p.ShoulderR, Vector3.Lerp(p.HandR, SeatedGrip, i.HandCarry));
                p.HandR = grip;
                p.ElbowR = SolveJoint(p.ShoulderR, grip, UpperArm, ForeArm, new Vector3(0.7f, -0.5f, -0.6f));
            }
            if (i.Chair)
            {
                // On a chairlift both poles are held together in the left hand, hanging down
                // outside the left leg, clear of the seat's front edge (the animator draws the
                // second one from the same hand; see ChairPoleHand).
                var hang = new Vector3(-0.25f, -1f, 0.2f).normalized * PoleLength;
                p.PoleTipL = p.HandL + hang;
                p.PoleTipR = p.HandR + hang;
                return p;
            }
            // Poles held across the lap.
            p.PoleTipL = p.HandL + new Vector3(0.95f, -0.04f, 0.12f);
            p.PoleTipR = p.HandR + new Vector3(-0.95f, -0.06f, 0.16f);
            return p;
        }

        /// <summary>Pulled along by a rope: knees soft, leaning back a touch, hands on the rope.</summary>
        static RiderPose HoldingRope(in PoseInput i)
        {
            var plain = i;
            plain.Rope = 0f;
            plain.Push = plain.Tuck = plain.Brake = plain.Plant = 0f;
            var p = Body(plain);
            var soften = new Vector3(0f, -0.04f, -0.03f);
            p.Hip += soften; p.HipL += soften; p.HipR += soften;
            p.Chest += soften; p.Head += soften;
            p.ShoulderL += soften; p.ShoulderR += soften; p.ElbowL += soften; p.ElbowR += soften;
            p.KneeL = SolveJoint(p.HipL, p.FootL, Thigh, Shin, p.KneeHint);
            p.KneeR = SolveJoint(p.HipR, p.FootR, Thigh, Shin, p.KneeHint);
            // Leaning back a little against the pull, the chest turned toward the rope.
            Bow(ref p, new Vector3(-0.03f, 0f, -0.07f));
            TwistChest(ref p, -16f);
            // The rope runs past on the left: that hand ahead on it, the other reaching across behind.
            var handL = new Vector3(-LiftLayout.RopeBeside, 1.12f, 0.34f);
            var handR = new Vector3(-LiftLayout.RopeBeside + 0.06f, 1.08f, 0.1f);
            Arms(ref p, handL, handR);
            p.ElbowR = SolveJoint(p.ShoulderR, p.HandR, UpperArm, ForeArm, new Vector3(0.2f, -0.5f, 1f));       // in front of the chest
            return p;
        }

        /// <summary>
        /// Standing on skis on a T-bar or platter lift: skis flat on the snow, knees only
        /// slightly bent, hips upright, torso leaning very slightly with the pull, one hand
        /// steadying the drag pole and the other holding the ski poles pointing back.
        /// </summary>
        static RiderPose OnDragLift(in PoseInput i)
        {
            float uphill = Mathf.Clamp(i.Uphill, 0f, 28f);
            var pivot = new Vector3(0f, AnkleHeight, 0f);
            var pitch = Quaternion.Euler(uphill, 0f, 0f);
            Vector3 Pitch(Vector3 v) => pivot + pitch * (v - pivot);

            if (i.Board)
            {
                var plain = i;
                plain.Drag = 0f;
                plain.Push = plain.Tuck = plain.Brake = plain.Plant = plain.Speed = 0f;
                var b = Body(plain);
                var rise = new Vector3(0f, 0.07f, 0f);
                var hipPitch = Quaternion.Euler(Mathf.Min(uphill, 12f), 0f, 0f);
                Vector3 PitchHip(Vector3 v) => pivot + hipPitch * (v - pivot);
                var hipBefore = b.Hip + rise;
                var hipAfter = PitchHip(hipBefore);
                var upperPitch = pitch * Quaternion.Inverse(hipPitch);
                Vector3 PitchUpper(Vector3 v) => hipAfter + upperPitch * (PitchHip(v + rise) - hipAfter);

                b.Hip = hipAfter;
                b.HipL = PitchHip(b.HipL + rise);
                b.HipR = PitchHip(b.HipR + rise);
                b.Chest = PitchUpper(b.Chest);
                b.Head = PitchUpper(b.Head);
                b.ShoulderL = PitchUpper(b.ShoulderL);
                b.ShoulderR = PitchUpper(b.ShoulderR);
                b.KneeHint = hipPitch * b.KneeHint;
                b.Gaze = pitch * b.Gaze;
                b.KneeL = SolveJoint(b.HipL, b.FootL, Thigh, Shin, b.KneeHint);
                b.KneeR = SolveJoint(b.HipR, b.FootR, Thigh, Shin, b.KneeHint);
                var boardGrip = i.Grip.sqrMagnitude > 1e-6f ? i.Grip : Pitch(i.Platter ? PlatterGrip : DragGrip);
                Arms(ref b, PitchUpper(b.HandL), boardGrip);
                b.ElbowR = SolveJoint(b.ShoulderR, b.HandR, UpperArm, ForeArm,
                                      pitch * (i.Platter ? new Vector3(0.6f, -0.5f, -0.4f) : new Vector3(0.9f, -0.2f, -0.4f)));
                b.PoleTipL = b.HandL;
                b.PoleTipR = b.HandR;
                return b;
            }

            bool rightFree = !i.Platter && i.DragSide > 0f;
            float stance = i.Platter ? 0.195f : 0.165f;
            var p = new RiderPose
            {
                FootL = new Vector3(-stance, AnkleHeight, 0f),
                FootR = new Vector3(stance, AnkleHeight, 0f),
                KneeHint = pitch * Vector3.forward,
                Gaze = pitch * Vector3.forward
            };

            // Upright hips over the boots, knees only softly unlocked, torso leaning very slightly with the pull.
            var hip = new Vector3(Mathf.Clamp(i.Edge, -1f, 1f) * 0.025f, 1.01f, 0.02f);
            float rad = 9f * Mathf.Deg2Rad;
            var chest = hip + new Vector3(0f, Mathf.Cos(rad), Mathf.Sin(rad)) * Torso;
            var head = chest + new Vector3(0f, 0.2f, 0.035f);
            float twist = i.Platter ? 0f : rightFree ? 5f : -5f;
            var chestTurn = Quaternion.Euler(0f, twist, 0f);
            var shoulderL = chest + chestTurn * new Vector3(-0.23f, -0.05f, 0f);
            var shoulderR = chest + chestTurn * new Vector3(0.23f, -0.05f, 0f);

            p.Hip = Pitch(hip);
            p.Chest = Pitch(chest);
            p.Head = Pitch(head);
            p.HipL = Pitch(hip - new Vector3(0.095f, 0f, 0f));
            p.HipR = Pitch(hip + new Vector3(0.095f, 0f, 0f));
            p.KneeL = SolveJoint(p.HipL, p.FootL, Thigh, Shin, p.KneeHint);
            p.KneeR = SolveJoint(p.HipR, p.FootR, Thigh, Shin, p.KneeHint);
            p.ShoulderL = Pitch(shoulderL);
            p.ShoulderR = Pitch(shoulderR);
            p.Twist = twist;

            // One hand steadies the T-bar/platter pole; the free hand hangs comfortably with poles pointing back.
            Vector3 defaultGrip;
            if (i.Platter) defaultGrip = PlatterGrip;
            else if (i.DragSide > 0f) defaultGrip = new Vector3(-0.25f, 1.06f, -DragPoleBehind);
            else if (i.DragSide < 0f) defaultGrip = new Vector3(0.25f, 1.06f, -DragPoleBehind);
            else defaultGrip = DragGrip;
            var poleHand = i.Grip.sqrMagnitude > 1e-6f ? i.Grip : Pitch(defaultGrip);

            float freeSide = rightFree ? 1f : -1f;
            var freeHand = Pitch(new Vector3(freeSide * 0.29f, hip.y + 0.06f, hip.z + 0.14f));
            var handL = rightFree ? poleHand : freeHand;
            var handR = rightFree ? freeHand : poleHand;
            p.HandL = Reach(p.ShoulderL, handL);
            p.HandR = Reach(p.ShoulderR, handR);

            var poleElbow = i.Platter
                ? new Vector3(0.6f, -0.5f, -0.4f)
                : new Vector3(-freeSide * 0.9f, -0.2f, -0.4f);
            var freeElbow = new Vector3(freeSide * 0.7f, -0.4f, -0.6f);
            p.ElbowL = SolveJoint(p.ShoulderL, p.HandL, UpperArm, ForeArm, pitch * (rightFree ? poleElbow : freeElbow));
            p.ElbowR = SolveJoint(p.ShoulderR, p.HandR, UpperArm, ForeArm, pitch * (rightFree ? freeElbow : poleElbow));

            // Ski poles trail cleanly back and slightly down, clear of the snow.
            p.PoleTipL = p.HandL + pitch * new Vector3(-0.07f, -0.58f, -0.95f);
            p.PoleTipR = p.HandR + pitch * new Vector3(0.07f, -0.58f, -0.95f);
            return p;
        }

        /// <summary>
        /// Stopping at speed. The legs swing the skis (or board) across the way you are
        /// travelling and dig in the uphill edges; the hips sink and stay back from the
        /// direction of travel, while the chest keeps facing down the hill.
        /// </summary>
        static RiderPose HockeyStop(in PoseInput i)
        {
            float side = Mathf.Sign(i.BrakeTurn), h = Mathf.Clamp01(Mathf.Abs(i.BrakeTurn));
            var edged = i;
            edged.BrakeTurn = 0f;
            // Everything eases in with h, so a stop that has only just begun is the pose it
            // began from: a plough and a pole plant cut off outright made the body jump.
            edged.Brake = i.Brake * (1f - h);
            edged.Tuck = i.Tuck * (1f - h);
            edged.Lean = Mathf.Lerp(i.Lean, side * 34f, h);
            edged.CarveL = Mathf.Lerp(i.CarveL, side * 0.72f, h);
            edged.CarveR = Mathf.Lerp(i.CarveR, side * 0.72f, h);
            // Body, not Posed: breathing, the steep-pitch stance and the legs' give are laid on
            // once by Compute. Done here as well, they were doubled the moment a stop began.
            var p = Body(edged);
            var hipHalf = (p.HipR - p.HipL) * 0.5f;

            var legs = Quaternion.Euler(0f, side * HockeyAngle * h, 0f);
            var chest = Quaternion.Euler(0f, side * HockeyAngle * h * 0.34f, 0f);
            var sink = Vector3.down * (0.07f * h);
            var oldHip = p.Hip;
            var hip = legs * oldHip + sink;
            Vector3 Upper(Vector3 v) => hip + chest * (v - oldHip);

            p.Chest = Upper(p.Chest); p.Head = Upper(p.Head);
            p.ShoulderL = Upper(p.ShoulderL); p.ShoulderR = Upper(p.ShoulderR);
            var handL = Upper(p.HandL + new Vector3(-0.07f, 0.04f, 0.06f) * h);
            var handR = Upper(p.HandR + new Vector3(0.07f, 0.04f, 0.06f) * h);
            var tipL = AboveSnow(Upper(p.PoleTipL));
            var tipR = AboveSnow(Upper(p.PoleTipR));
            if (!i.Board)
            {
                // The downhill pole (on the side now facing the way of travel) reaches forward
                // to touch the snow; the uphill arm goes out wide for balance.
                float down = -side;
                var reach = new Vector3(down * 0.32f, hip.y + 0.22f, 0.42f);
                var touch = new Vector3(down * 0.5f, -0.6f, 0.95f);
                var wide = new Vector3(side * 0.12f, 0.06f, -0.05f) * h;
                if (down < 0f) { Hold(ref handL, ref tipL, reach, touch - reach, h * 0.7f); handR += wide; tipR += wide; }
                else { Hold(ref handR, ref tipR, reach, touch - reach, h * 0.7f); handL += wide; tipL += wide; }
            }
            p.PoleTipL = tipL;
            p.PoleTipR = tipR;
            p.Hip = hip;
            p.FootL = legs * p.FootL;
            p.FootR = legs * p.FootR;
            p.KneeHint = legs * p.KneeHint;
            // The hips keep their own width and tilt, turned with the legs. A fixed width across
            // the body put a snowboarder's hips square to the board as the stop began.
            Legs(ref p, legs * hipHalf);
            Arms(ref p, handL, handR);
            p.SkiYawL += side * HockeyAngle * h;
            p.SkiYawR += side * HockeyAngle * h;
            p.StanceYaw += side * HockeyAngle * h * 0.55f;
            if (i.Board) p.Gaze = chest * p.Gaze;
            return p;
        }

        /// <summary>
        /// A ski slide on a rail: skis square across it, feet spread along it, knees soft,
        /// arms wide, and the chest and face turned back toward the way you are going.
        /// </summary>
        static RiderPose RailSlide(in PoseInput i)
        {
            // The whole slide is blended in from the pose before it, as sitting and the lifts
            // are: built only part of the way, its chest, gaze and zeroed lean all jumped as
            // the skis first came across.
            float a = Mathf.Clamp01(Mathf.Abs(i.RailAcross));
            var full = i;
            full.RailAcross = Mathf.Sign(i.RailAcross);
            if (a >= 0.999f) return SquareOnRail(full);
            var free = i;
            free.RailAcross = 0f;
            return Between(Body(free), SquareOnRail(full), Mathf.SmoothStep(0f, 1f, a));
        }

        static RiderPose SquareOnRail(in PoseInput i)
        {
            float side = Mathf.Sign(i.RailAcross), a = 1f;
            var plain = i;
            plain.RailAcross = 0f;
            plain.Tuck = 0f;
            plain.Lean = plain.CarveL = plain.CarveR = plain.Edge = 0f;
            var p = Body(plain);

            float wobble = Mathf.Clamp(i.RailWobble, -1f, 1f);
            float sw = Mathf.Clamp01(i.RailSwitch);
            float hop = Mathf.Sin(sw * Mathf.PI) * 0.085f;
            float press = Mathf.Clamp(i.Press, -1f, 1f);
            // Weight shifts subtly with balance wobble and strongly along the rail during a press.
            var hip = Vector3.Lerp(p.Hip, new Vector3(-side * press * 0.14f, 0.78f + hop - Mathf.Abs(wobble) * 0.04f, -0.03f + wobble * 0.07f), a);
            // Travel is to the side: to the left when the tips were turned right.
            float switchSpin = Mathf.Sin(sw * Mathf.PI) * 28f * side;
            var twist = Quaternion.Euler(0f, -side * 50f * a + switchSpin * 0.4f, 0f);
            var balanceRoll = Quaternion.Euler(wobble * -11f, 0f, -wobble * 14f);
            float rad = Mathf.Lerp(18f, 22f, a) * Mathf.Deg2Rad;
            var spine = balanceRoll * twist * new Vector3(0f, Mathf.Cos(rad), Mathf.Sin(rad));
            p.Hip = hip;
            p.Chest = hip + spine * Torso;
            p.Head = p.Chest + new Vector3(0f, 0.2f, 0.02f);
            p.FootL.x = Mathf.Lerp(p.FootL.x, -0.34f, a);
            p.FootR.x = Mathf.Lerp(p.FootR.x, 0.34f, a);
            p.FootL.y += hop * 0.7f + Mathf.Max(0f, side * press) * 0.06f;
            p.FootR.y += hop * 0.7f + Mathf.Max(0f, -side * press) * 0.06f;
            p.KneeHint = Vector3.forward;
            Legs(ref p, new Vector3(0.13f, 0f, 0f));
            var upperTurn = balanceRoll * twist;
            p.ShoulderL = p.Chest + upperTurn * new Vector3(-0.23f, -0.05f, 0f);
            p.ShoulderR = p.Chest + upperTurn * new Vector3(0.23f, -0.05f, 0f);
            // Wide active balance arms: opposite arm rises against lean, slight windmill if very unstable.
            float panic = Mathf.InverseLerp(0.55f, 1f, Mathf.Abs(wobble));
            float waveL = panic * Mathf.Sin(i.Idle * 9.5f) * 0.14f;
            float waveR = panic * Mathf.Cos(i.Idle * 9.1f + 0.6f) * 0.14f;
            var handL = Vector3.Lerp(p.HandL, p.Chest + upperTurn * new Vector3(-0.68f, -0.14f + wobble * 0.22f + waveL, 0.18f - wobble * 0.10f), a);
            var handR = Vector3.Lerp(p.HandR, p.Chest + upperTurn * new Vector3(0.68f, -0.14f - wobble * 0.22f + waveR, 0.18f + wobble * 0.10f), a);
            Arms(ref p, handL, handR);
            p.PoleTipL = p.HandL + upperTurn * new Vector3(-0.35f, -0.45f, -0.7f);
            p.PoleTipR = p.HandR + upperTurn * new Vector3(0.35f, -0.45f, -0.7f);
            p.Gaze = Quaternion.Euler(4f, -side * 72f * a, 0f) * Vector3.forward;
            p.SkiYawL = p.SkiYawR = -switchSpin;
            p.SkiRollL = p.SkiRollR = p.SkiBendL = p.SkiBendR = 0f;
            p.StanceYaw = -side * 25f * a + switchSpin * 0.5f;
            // The chest is turned the full 50 deg: the rest of it is twist above the hips, so
            // the jacket follows the shoulders (whatever twist the plain pose had is gone with it).
            p.Twist = -side * 25f * a - switchSpin * 0.1f;
            return p;
        }

        /// <summary>
        /// Walking up a steep slope: bent forward, high steps, and a pole planted ahead with
        /// the opposite foot. Blends in from the ordinary walk.
        /// </summary>
        static RiderPose Climbing(in PoseInput i)
        {
            var walk = i;
            walk.Climb = 0f;
            var p = Body(walk);

            float c = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(i.Climb));
            float swing = Mathf.Sin(i.WalkPhase), lift = Mathf.Cos(i.WalkPhase);
            var hip = new Vector3(0f, 0.9f + 0.02f * Mathf.Abs(lift) * i.Walk, -0.04f);
            float rad = 34f * Mathf.Deg2Rad;
            var chest = hip + new Vector3(0f, Mathf.Cos(rad), Mathf.Sin(rad)) * Torso;
            var shift = (chest - p.Chest) * c;
            var hipDelta = (hip - p.Hip) * c;
            p.Hip += hipDelta;
            p.Chest += shift;
            p.Head += shift;
            p.ShoulderL += shift;
            p.ShoulderR += shift;

            p.FootL.y += c * i.Walk * Mathf.Max(0f, lift) * 0.08f;
            p.FootR.y += c * i.Walk * Mathf.Max(0f, -lift) * 0.08f;
            p.HipL = Vector3.Lerp(p.HipL + hipDelta, p.Hip - new Vector3(0.095f, 0f, 0f), c);
            p.HipR = Vector3.Lerp(p.HipR + hipDelta, p.Hip + new Vector3(0.095f, 0f, 0f), c);
            p.KneeL = SolveJoint(p.HipL, p.FootL, Thigh, Shin, p.KneeHint);
            p.KneeR = SolveJoint(p.HipR, p.FootR, Thigh, Shin, p.KneeHint);

            // Each hand reaches forward together with the opposite foot.
            var handL = new Vector3(-0.34f, 1.02f - 0.05f * swing, 0.42f - 0.17f * swing);
            var handR = new Vector3(0.34f, 1.02f + 0.05f * swing, 0.42f + 0.17f * swing);
            Arms(ref p, Vector3.Lerp(p.HandL, handL, c), Vector3.Lerp(p.HandR, handR, c));
            p.PoleTipL = new Vector3(-0.42f, 0.03f + 0.18f * Mathf.Max(0f, lift) * i.Walk, 0.3f - 0.26f * swing);
            p.PoleTipR = new Vector3(0.42f, 0.03f + 0.18f * Mathf.Max(0f, -lift) * i.Walk, 0.3f + 0.26f * swing);
            return p;
        }

        /// <summary>Limbs on the ice take turns: while planted one goes down past the rising body, then it is drawn out and set higher.</summary>
        const float IceSwing = 0.3f;

        /// <summary>
        /// One limb's part of the climbing cycle: how high it is against its middle (m), how far it is drawn
        /// off the ice (0..1), and for an axe how far it is swung back.
        /// </summary>
        public static void IceLimb(float cycle, float turn, out float high, out float drawn)
        {
            float t = Mathf.Repeat(cycle + turn, 1f);
            float reach = IceClimb.Stride * (1f - IceSwing) * 0.5f;
            if (t < IceSwing)
            {
                float s = t / IceSwing;
                high = Mathf.Lerp(-reach, reach, Mathf.SmoothStep(0f, 1f, s));
                // Out quickly, and back in with a blow at the end.
                drawn = s < 0.75f ? Mathf.Sin(s / 0.75f * Mathf.PI * 0.5f) : 1f - Mathf.Pow((s - 0.75f) / 0.25f, 2f);
            }
            else
            {
                high = Mathf.Lerp(reach, -reach, (t - IceSwing) / (1f - IceSwing));
                drawn = 0f;
            }
        }

        /// <summary>When each limb moves: right axe, left foot, left axe, right foot.</summary>
        public const float IceHandR = 0f, IceFootL = 0.75f, IceHandL = 0.5f, IceFootR = 0.25f;
        /// <summary>From the fist to the point of the axe: up the shaft, and forward to the pick's tip (m).</summary>
        public const float AxeUp = 0.43f, AxeForward = 0.17f;

        /// <summary>
        /// Front-pointing up steep ice: hips close in, arms all but straight from the axes, knees out, the
        /// toes of both boots kicked in. The wall stands IceClimb.Reach ahead at hip height.
        /// </summary>
        static RiderPose OnIce(in PoseInput i)
        {
            var p = new RiderPose();
            float lean = i.IceTilt;
            float Wall(float y) => IceClimb.Reach + (y - 1f) * lean;
            IceLimb(i.IceCycle, IceHandR, out float hr, out float dr);
            IceLimb(i.IceCycle, IceHandL, out float hl, out float dl);
            IceLimb(i.IceCycle, IceFootR, out float fr, out float rr);
            IceLimb(i.IceCycle, IceFootL, out float fl, out float rl);
            // The body hangs toward the arm that holds and turns with it.
            float over = Mathf.Sin(i.IceCycle * Tau);
            p.Hip = new Vector3(over * 0.045f, 0.98f, Wall(0.98f) - 0.46f);
            p.Chest = p.Hip + new Vector3(over * 0.02f, 0.995f, 0.10f + i.IceTilt * 0.6f).normalized * Torso;
            p.Head = p.Chest + new Vector3(0f, 0.21f, -0.01f);
            p.Twist = over * -7f;
            var turn = Quaternion.Euler(0f, p.Twist, 0f);
            p.ShoulderL = p.Chest + turn * new Vector3(-0.2f, -0.02f + hl * 0.12f, 0.02f);
            p.ShoulderR = p.Chest + turn * new Vector3(0.2f, -0.02f + hr * 0.12f, 0.02f);

            Vector3 Axe(float side, float high, float drawn)
            {
                float y = 1.60f + high * 0.62f;
                return new Vector3(side * 0.2f, y, Wall(y + AxeUp) - AxeForward + 0.015f - drawn * 0.2f);
            }
            p.HandL = Reach(p.ShoulderL, Axe(-1f, hl, dl));
            p.HandR = Reach(p.ShoulderR, Axe(1f, hr, dr));
            p.ElbowL = SolveJoint(p.ShoulderL, p.HandL, UpperArm, ForeArm, new Vector3(-0.55f, -0.8f, -0.25f));
            p.ElbowR = SolveJoint(p.ShoulderR, p.HandR, UpperArm, ForeArm, new Vector3(0.55f, -0.8f, -0.25f));

            Vector3 Boot(float side, float high, float drawn)
            {
                float y = 0.33f + high * 0.6f;
                return new Vector3(side * 0.17f, y, Wall(y) - 0.215f - drawn * 0.13f);
            }
            p.FootL = Boot(-1f, fl, rl);
            p.FootR = Boot(1f, fr, rr);
            p.FootPitchL = 4f - rl * 24f;
            p.FootPitchR = 4f - rr * 24f;
            p.SkiYawL = -9f; p.SkiYawR = 9f;
            p.HipL = p.Hip - new Vector3(0.095f, 0f, 0f);
            p.HipR = p.Hip + new Vector3(0.095f, 0f, 0f);
            p.KneeHint = new Vector3(0f, 0.25f, 1f);
            p.KneeL = SolveJoint(p.HipL, p.FootL, Thigh, Shin, p.KneeHint);
            p.KneeR = SolveJoint(p.HipR, p.FootR, Thigh, Shin, p.KneeHint);
            // Eyes on the axe about to strike, and down to the feet now and then as they move.
            p.Gaze = Quaternion.Euler(-26f + 16f * Mathf.Max(rl, rr), (dr - dl) * 14f, 0f) * Vector3.forward;
            p.PoleTipL = p.HandL + Vector3.down;
            p.PoleTipR = p.HandR + Vector3.down;
            return p;
        }

        /// <summary>Sitting astride the ATV with hands on the handlebar.</summary>
        static RiderPose Seated(in PoseInput i)
        {
            var p = new RiderPose { Gaze = Vector3.forward, KneeHint = new Vector3(0f, 0.4f, 1f) };
            float fit = Fit(i);
            p.Hip = new Vector3(i.Edge * 0.07f, (i.Air > 0f ? Mathf.Lerp(0.92f, 1.04f, i.Air) : 0.92f) * fit, -0.2f * fit);
            float rad = (30f - i.Brake * 8f) * Mathf.Deg2Rad;
            p.Chest = p.Hip + new Vector3(i.Edge * 0.04f, Mathf.Cos(rad), Mathf.Sin(rad)) * Torso;
            p.Head = p.Chest + new Vector3(0f, 0.2f, 0.05f);
            p.FootL = new Vector3(-0.37f, 0.45f * fit, 0.18f * fit);
            p.FootR = new Vector3(0.37f, 0.45f * fit, 0.18f * fit);
            Legs(ref p, new Vector3(0.14f, 0f, 0f));

            p.ShoulderL = p.Chest + new Vector3(-0.23f, -0.05f, 0f);
            p.ShoulderR = p.Chest + new Vector3(0.23f, -0.05f, 0f);
            // The grips swing with the handlebar.
            var pivot = HandlebarPivot * fit;
            var steer = Quaternion.Euler(0f, i.Edge * 28f, 0f);
            Arms(ref p, pivot + steer * new Vector3(-0.31f, 0f, 0f), pivot + steer * new Vector3(0.31f, 0f, 0f));
            p.PoleTipL = p.HandL;
            p.PoleTipR = p.HandR;
            return p;
        }

        /// <summary>
        /// Snowboard stance. Built in the rider's own frame (facing the toe edge, left foot
        /// toward the nose) and then turned sideways. Lean is positive onto the toe edge.
        /// </summary>
        static RiderPose Boarding(in PoseInput i)
        {
            var p = new RiderPose();
            // With one foot off the board there is no carving stance to hold.
            float stanceLean = i.Lean * (1f - 0.85f * i.Push);
            float carve = Mathf.Clamp(stanceLean / FullCarveLean, -1f, 1f);
            float inclination = Mathf.Sin(stanceLean * Mathf.Deg2Rad);
            float cycle = i.PushPhase * Tau;
            float kick = Mathf.Max(0f, Mathf.Sin(cycle));

            float hipY = 0.88f - 0.155f * Mathf.Abs(carve) - 0.05f * i.Push * kick;
            float pop = Mathf.Clamp(i.Pop, -1f, 1f) * (1f - i.Tuck);
            hipY += pop < 0f ? 0.13f * pop : 0.08f * pop;
            hipY = Mathf.Lerp(hipY, 0.68f, i.Tuck);
            hipY = Mathf.Lerp(hipY, 0.8f, Mathf.Max(i.Brake, i.Air));
            GrabKind grabStyle = i.GrabStyle == GrabKind.None ? GrabKind.Nose : i.GrabStyle;
            float grab = Mathf.Clamp01(i.Grab);
            float tweak = Mathf.Clamp01(i.Tweak) * grab;
            float shape = grabStyle >= GrabKind.Eagle ? Mathf.SmoothStep(0f, 1f, grab) * i.Air : 0f;
            float shifty = grabStyle == GrabKind.BackScratcher ? 0f : shape, kicked = shape - shifty;
            if (grabStyle >= GrabKind.Eagle) grab = 0f;
            hipY = Mathf.Lerp(hipY, 0.86f, kicked);
            hipY = Mathf.Lerp(hipY, grabStyle == GrabKind.Critical ? 0.72f : 0.69f, grab);
            // The faster it runs, the lower the rider sits, knees working.
            hipY -= 0.09f * i.Speed * (1f - Mathf.Max(i.Air, i.Tuck));

            bool riddenSwitch = i.Switch > 0.5f;
            p.KickLeft = riddenSwitch;
            float back = riddenSwitch ? -1f : 1f;

            // A turn runs down through the body: the eyes first, then the shoulders, the hips, and the board last.
            // The edge asked for runs ahead of the lean the body has reached; the difference is what leads.
            float riding = (1f - i.Air) * (1f - i.Tuck) * (1f - Mathf.Max(i.Brake, i.Push)) * (1f - grab);
            float lead = Mathf.Clamp(i.Edge - carve, -1f, 1f) * riding;
            // Light on the board between two edges, then down into the new one.
            hipY += 0.075f * Mathf.Abs(lead) * i.Speed;
            // The legs work over the snow, and the trunk never quite stands still.
            float chatter = riding * i.Speed;
            hipY += chatter * 0.011f * (Mathf.Sin(i.Idle * 7.1f) + 0.6f * Mathf.Sin(i.Idle * 11.3f));

            // Ground/rail nose/tail butter press shifts hips over nose (-x * back) or tail (+x * back).
            float press = Mathf.Clamp(i.Press, -1f, 1f) * (1f - i.Air) * (1f - i.Tuck);
            float railWobble = Mathf.Clamp(i.RailWobble, -1f, 1f);
            float grabShiftX = grab * (grabStyle == GrabKind.Nose ? -0.10f * back : grabStyle == GrabKind.Tail ? 0.12f * back : 0f);
            // Toe edge: hips press forward over the toes. Heel edge: sit back and fold forward.
            float hipZ = inclination * 0.38f - (carve < 0f ? 0.06f * -carve : 0f) + railWobble * 0.06f - (grabStyle == GrabKind.Critical ? 0.05f * grab : 0f);
            float fold = 14f + (carve > 0f ? 6f * carve : 30f * -carve) + (pop < 0f ? 14f * -pop : 0f);
            float grabFold = grabStyle == GrabKind.Critical ? 16f : 48f;
            fold = Mathf.Lerp(fold, Mathf.Max(i.Tuck * 46f, grab * grabFold), Mathf.Max(i.Tuck, grab));
            float rad = fold * Mathf.Deg2Rad;
            // Onto the front foot to start the turn, back to the middle as it is finished.
            float forward = -back * (0.05f * Mathf.Abs(lead) - 0.03f * Mathf.Abs(carve)) * riding;
            p.Hip = new Vector3(-0.03f - back * press * 0.18f + grabShiftX + forward, hipY - Mathf.Abs(press) * 0.06f, hipZ);
            p.Chest = p.Hip + new Vector3(-0.07f - back * press * 0.10f + grabShiftX * 0.5f, Mathf.Cos(rad), Mathf.Sin(rad)).normalized * Torso;
            p.Head = p.Chest + new Vector3(-0.02f, 0.2f, 0.04f);

            float feetZ = -inclination * 0.2f;
            float lifted = Mathf.Max(i.Air * 0.18f, grab * 0.36f) * (1f - Mathf.Max(0f, pop) * 0.7f * (1f - grab));
            p.FootL = new Vector3(-0.27f, AnkleHeight + lifted, feetZ);
            p.FootR = new Vector3(0.27f, AnkleHeight + lifted, feetZ);
            // Kicked up behind: the heels toward the back pockets, the board hanging from them.
            p.FootL += new Vector3(0f, 0.12f, -0.36f) * kicked;
            p.FootR += new Vector3(0f, 0.12f, -0.36f) * kicked;
            // Bone out opposite leg on nose/tail/method grabs with tweak.
            if (grab > 0.001f)
            {
                if (grabStyle == GrabKind.Nose)
                {
                    if (riddenSwitch) { p.FootR.y += 0.06f * grab; p.FootL.y -= 0.05f * tweak; }
                    else { p.FootL.y += 0.06f * grab; p.FootR.y -= 0.05f * tweak; }
                }
                else if (grabStyle == GrabKind.Tail)
                {
                    if (riddenSwitch) { p.FootL.y += 0.06f * grab; p.FootR.y -= 0.05f * tweak; }
                    else { p.FootR.y += 0.06f * grab; p.FootL.y -= 0.05f * tweak; }
                }
                else if (grabStyle == GrabKind.Critical)
                {
                    p.FootL.z -= (0.06f + 0.05f * tweak) * grab;
                    p.FootR.z -= (0.06f + 0.05f * tweak) * grab;
                    p.FootL.y += 0.12f * grab;
                    p.FootR.y += 0.12f * grab;
                }
                p.FootL.y = Mathf.Max(AnkleHeight, p.FootL.y);
                p.FootR.y = Mathf.Max(AnkleHeight, p.FootR.y);
            }
            // Pushing: whichever foot is at the back for the way it is going steps off beside the
            // board and kicks backwards; the front foot stays strapped in.
            // A stroke: planted on the snow beside the toe edge near the front foot, swept back
            // past the tail, then lifted and brought forward again through the air.
            float phase = Mathf.Repeat(i.PushPhase, 1f);
            float sweep = phase < 0.5f ? Mathf.SmoothStep(0f, 1f, phase / 0.5f) : 1f - Mathf.SmoothStep(0f, 1f, (phase - 0.5f) / 0.5f);
            float along = Mathf.Lerp(-0.05f, 0.52f, sweep) - 0.27f;
            float lift = phase < 0.5f ? 0f : Mathf.Sin((phase - 0.5f) / 0.5f * Mathf.PI) * 0.09f;
            var kickStep = i.Push * new Vector3(back * along, lift - lifted, 0.3f);
            if (riddenSwitch) p.FootL += kickStep; else p.FootR += kickStep;
            // The shoulders are open toward the nose, so the rider looks down the board and not square across it.
            // On the heel edge they open further, round toward the inside of the turn; on the toe edge they
            // close over the toes. A grab squares them up.
            float amount = Mathf.Abs(carve);
            // Pushing, the whole upper body faces down the board, the way it is going.
            float facing = Mathf.Lerp(-22f - 4f * amount, -48f, i.Push);
            float methodTwist = grabStyle == GrabKind.Critical ? -28f * back * grab : 0f;
            float opened = back * (facing + carve * 21f + lead * 27f + chatter * 3f * Mathf.Sin(i.Idle * 2.9f)) * (1f - grab) * (1f - i.Brake * 0.6f)
                           + methodTwist - 74f * shifty
                           + Mathf.Clamp(i.WindUp, -1f, 1f) * 26f * (1f - i.Tuck);      // the chest leads into the turn or spin
            // The hips go a third of the way with them; they used to stay square, as if the trunk were on a pivot.
            p.KneeHint = Vector3.forward;
            Legs(ref p, Quaternion.Euler(0f, (opened - methodTwist) * 0.34f * (1f - grab), 0f) * new Vector3(0.13f, 0f, 0f));

            var open = Quaternion.Euler(0f, opened, 0f);      // toward whichever end leads
            // The jacket and skinned chest turn with the shoulders (a turn about the vertical,
            // as Twist is); left at zero they stayed square across the board under opened arms.
            p.Twist = opened;
            p.Chest = p.Hip + open * (p.Chest - p.Hip);
            p.Head = p.Hip + open * (p.Head - p.Hip);
            // The front shoulder rides a little lower, following the slope, and the one inside the turn dips with it.
            float dip = back * (0.018f * i.Speed + 0.012f * lead) * riding;
            p.ShoulderL = p.Chest + open * new Vector3(-0.23f, -0.05f - dip, 0f);
            p.ShoulderR = p.Chest + open * new Vector3(0.23f, -0.05f + dip, 0f);
            // Riding, the hands stay low and quiet: the front one over the front knee, the
            // back one by the back hip. Toe side they drop toward the toes; heel side the front
            // arm reaches ahead and the back hand trails down toward the snow behind.
            var front = p.Hip + new Vector3(-0.55f * back, 0.11f, 0.15f);
            var rear = p.Hip + new Vector3(0.49f * back, 0.07f, -0.03f);
            if (carve > 0f)
            {
                front += new Vector3(-0.05f * back, -0.12f, 0.18f) * amount;
                rear += new Vector3(0.06f * back, 0.16f, 0.02f) * amount;
            }
            else
            {
                front += new Vector3(-0.03f * back, 0.17f, 0.26f) * amount;
                rear += new Vector3(0.09f * back, -0.12f, -0.18f) * amount;
            }
            // Loose arms: they come round after the shoulders, lift as the board goes light, and drift.
            var late = Quaternion.Euler(0f, (opened - back * facing) * 0.5f * riding - back * lead * 9f, 0f);
            front = p.Hip + late * (front - p.Hip);
            rear = p.Hip + late * (rear - p.Hip);
            front += riding * new Vector3(0f, 0.12f * Mathf.Abs(lead) + 0.018f * Mathf.Sin(i.Idle * 0.83f) + 0.028f * i.Speed * Mathf.Sin(i.Idle * 4.3f), 0.016f * Mathf.Sin(i.Idle * 0.61f) + 0.02f * i.Speed * Mathf.Sin(i.Idle * 3.1f));
            rear += riding * new Vector3(0.022f * Mathf.Sin(i.Idle * 0.71f), 0.16f * Mathf.Abs(lead) + 0.032f * i.Speed * Mathf.Sin(i.Idle * 3.7f + 1.3f), 0f);
            var handL = back > 0f ? front : rear;
            var handR = back > 0f ? rear : front;
            // In the air, checking a spin, or balancing wobble/press, arms spread wide.
            float slowSpin = Mathf.Clamp01(i.SlowSpin) * i.Air * (1f - grab);
            float balance = Mathf.Clamp01(Mathf.Max(i.Air, Mathf.Max(Mathf.Abs(railWobble), i.Unstable)) * (1f - grab));
            float wideOut = Mathf.Lerp(0.58f, 0.74f, slowSpin);
            handL = Vector3.Lerp(handL, new Vector3(-wideOut, p.Chest.y - 0.24f + railWobble * 0.18f, p.Chest.z + 0.14f), balance);
            handR = Vector3.Lerp(handR, new Vector3(wideOut, p.Chest.y - 0.28f - railWobble * 0.18f, p.Chest.z + 0.05f), balance);
            var tuckL = new Vector3(-0.28f, p.Hip.y + 0.06f, p.Hip.z + 0.34f);
            var tuckR = new Vector3(0.2f, p.Hip.y + 0.02f, p.Hip.z + 0.34f);
            handL = Vector3.Lerp(handL, tuckL, i.Tuck);
            handR = Vector3.Lerp(handR, tuckR, i.Tuck);
            // Six distinct snowboard grabs (front hand for nose/mute/japan/method, back hand for indy/tail).
            if (grab > 0.001f)
            {
                var anchor = BoardGrabLocal((p.FootL + p.FootR) * 0.5f, grabStyle, back);
                bool frontHand = grabStyle is GrabKind.Nose or GrabKind.Mute or GrabKind.Japan or GrabKind.Critical;
                bool useRight = frontHand ? riddenSwitch : !riddenSwitch;
                if (useRight)
                {
                    handR = Vector3.Lerp(handR, anchor, grab);
                    handL = Vector3.Lerp(handL, new Vector3(-0.66f, p.Chest.y + 0.08f * tweak, p.Chest.z - 0.06f), grab * 0.85f);
                }
                else
                {
                    handL = Vector3.Lerp(handL, anchor, grab);
                    handR = Vector3.Lerp(handR, new Vector3(0.66f, p.Chest.y + 0.08f * tweak, p.Chest.z - 0.06f), grab * 0.85f);
                }
            }
            Arms(ref p, handL, handR);

            // Turn the whole stance sideways on the board; braking swings it across the slope.
            // A shifty: the legs swing the board round one way, the shoulders stay behind (see opened).
            float boardYaw = i.Brake * 55f * (i.Edge < -0.05f ? -1f : 1f) + 58f * shifty * (1f + 0.2f * tweak);
            var turn = Quaternion.Euler(0f, 90f + boardYaw, 0f);
            Vector3 Turned(Vector3 v) => turn * v;
            p.Hip = Turned(p.Hip); p.Chest = Turned(p.Chest); p.Head = Turned(p.Head);
            p.HipL = Turned(p.HipL); p.HipR = Turned(p.HipR);
            p.KneeL = Turned(p.KneeL); p.KneeR = Turned(p.KneeR);
            p.FootL = Turned(p.FootL); p.FootR = Turned(p.FootR);
            p.ShoulderL = Turned(p.ShoulderL); p.ShoulderR = Turned(p.ShoulderR);
            p.ElbowL = Turned(p.ElbowL); p.ElbowR = Turned(p.ElbowR);
            p.HandL = Turned(p.HandL); p.HandR = Turned(p.HandR);
            p.KneeHint = Turned(p.KneeHint);
            p.PoleTipL = p.HandL;
            p.PoleTipR = p.HandR;
            // The head looks over the front shoulder, down the hill: over the right one riding
            // switch, toward the end that now leads (it used to look back up the board).
            p.Gaze = Turned(Quaternion.Euler(0f, (carve * 28f + lead * 18f) * back, 0f) * new Vector3(-0.85f * back, 0f, 0.5f).normalized);
            p.StanceYaw = 90f + boardYaw;

            p.SkiYawL = boardYaw;
            p.SkiRollL = carve * 55f + 46f * kicked;
            p.SkiBendL = carve * 0.1f;
            return p;
        }

        static void HandAndPole(in PoseInput i, in RiderPose p, float side, out Vector3 hand, out Vector3 tip)
        {
            if (!i.Skiing)
            {
                float armSwing = Mathf.Sin(i.WalkPhase) * side * i.Walk;
                // Hanging loose beside the thighs, a little forward and the elbows just soft:
                // held out from the body they read as a shop dummy. The two hands are never
                // quite alike.
                hand = new Vector3(side * 0.255f, p.Hip.y - 0.165f + side * 0.008f, 0.04f + side * 0.012f + armSwing * 0.25f);
                tip = hand;
                return;
            }

            // Ready: hands forward, level and quiet in front of the torso where they can be seen.
            hand = new Vector3(side * 0.32f, p.Hip.y + 0.17f, 0.44f);
            tip = hand + new Vector3(side * 0.12f, -0.75f, -0.75f);

            // Poling: plant ahead, push back along the snow, swing forward through the air.
            float phase = Mathf.Repeat(i.PushPhase, 1f);
            bool planted = phase < 0.5f;
            float t = planted ? phase * 2f : (phase - 0.5f) * 2f;
            // The hands are placed from the shoulders, which drop and come forward as the trunk
            // crunches over the poles: placed from the hips they rose to shoulder height there,
            // the arms folded right up and the elbows flipped. Ahead and below the shoulder at the
            // plant, pressed down past it, straight back by the hip at the end; then a relaxed
            // swing forward through the air.
            float ease = Mathf.SmoothStep(0f, 1f, t);
            var shoulder = side < 0f ? p.ShoulderL : p.ShoulderR;
            var plantAt = new Vector3(side * 0.09f, -0.22f, 0.36f);
            var pushedAt = new Vector3(side * 0.06f, -0.54f, -0.28f);
            var off = planted
                ? Vector3.Lerp(plantAt, pushedAt, ease) + new Vector3(0f, -0.05f * Mathf.Sin(ease * Mathf.PI), 0f)
                : Vector3.Lerp(pushedAt, plantAt, ease) + new Vector3(side * 0.04f, 0.07f, 0f) * Mathf.Sin(ease * Mathf.PI);
            var pushHand = shoulder + off;
            var pushTip = planted
                ? new Vector3(side * 0.46f, 0.03f, Mathf.Lerp(0.42f, -0.75f, t))
                : new Vector3(side * 0.48f, 0.03f + 0.28f * Mathf.Sin(t * Mathf.PI), Mathf.Lerp(-0.75f, 0.42f, t));
            hand = Vector3.Lerp(hand, pushHand, i.Push);
            tip = Vector3.Lerp(tip, pushTip, i.Push);

            // Tuck: fists together in front of the face, poles flat along the body.
            var tuckHand = new Vector3(side * 0.16f, p.Chest.y - 0.14f, p.Chest.z + 0.22f);      // apart, or straight poles would run through the ribs
            hand = Vector3.Lerp(hand, tuckHand, i.Tuck);
            tip = Vector3.Lerp(tip, tuckHand + new Vector3(side * 0.28f, -0.08f, -1.1f), i.Tuck);

            // Airborne: arms out for balance.
            float air = i.Air * (1f - i.Tuck);
            var airHand = new Vector3(side * 0.62f, p.Chest.y - 0.1f, p.Chest.z + 0.1f);
            hand = Vector3.Lerp(hand, airHand, air);
            tip = Vector3.Lerp(tip, airHand + new Vector3(side * 0.25f, -0.55f, -0.8f), air);
        }

        static Vector3 CarveHand(float carve, float side)
        {
            float amount = Mathf.Abs(carve);
            bool inside = carve * side > 0f;
            // Keep both hands forward and composed through the turn (no exaggerated inside-arm droop).
            return inside ? new Vector3(side * 0.05f, -0.10f, 0.09f) * amount
                          : new Vector3(side * 0.06f, 0.03f, 0.13f) * amount;
        }

        static Vector3 AboveSnow(Vector3 point) => new(point.x, Mathf.Max(point.y, 0.03f), point.z);

        static Vector3 Reach(Vector3 shoulder, Vector3 hand) =>
            shoulder + Vector3.ClampMagnitude(hand - shoulder, UpperArm + ForeArm - 0.005f);

        /// <summary>1 with the boot standing on the snow, 0 once the ankle has swung 8 cm clear of it.</summary>
        public static float Planted(float ankleY) => 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.01f, 0.08f, ankleY - AnkleHeight));

        /// <summary>Tips a sole onto ground rising by <paramref name="ahead"/> and <paramref name="right"/> (rise per
        /// metre), as far as an ankle in a ski boot gives: 28 degrees.</summary>
        public static Quaternion SoleOnSlope(float ahead, float right, float planted)
        {
            var normal = new Vector3(-right, 1f, -ahead).normalized;
            var full = Quaternion.FromToRotation(Vector3.up, normal);
            float angle = Vector3.Angle(Vector3.up, normal);
            return Quaternion.Slerp(Quaternion.identity, full, Mathf.Clamp01(planted) * (angle > 28f ? 28f / angle : 1f));
        }

        /// <summary>
        /// Two-bone inverse kinematics: where the knee or elbow must be so that both bones
        /// keep their length. The joint bends toward bendHint.
        /// </summary>
        public static Vector3 SolveJoint(Vector3 root, Vector3 end, float upper, float lower, Vector3 bendHint)
        {
            var toEnd = end - root;
            var direction = toEnd.sqrMagnitude > 1e-8f ? toEnd.normalized : Vector3.down;
            float distance = Mathf.Clamp(toEnd.magnitude, Mathf.Abs(upper - lower) + 1e-3f, upper + lower - 1e-3f);
            float cos = Mathf.Clamp((upper * upper + distance * distance - lower * lower) / (2f * upper * distance), -1f, 1f);
            var side = Vector3.ProjectOnPlane(bendHint, direction);
            // A hint along the limb says nothing about the bend. Taken as it was, the joint
            // fell onto the straight line between the ends and the upper bone came out short.
            if (side.sqrMagnitude < 1e-8f)
                side = Vector3.ProjectOnPlane(Mathf.Abs(direction.z) < 0.9f ? Vector3.forward : Vector3.up, direction);
            side.Normalize();
            return root + upper * (direction * cos + side * Mathf.Sqrt(1f - cos * cos));
        }
    }
}
