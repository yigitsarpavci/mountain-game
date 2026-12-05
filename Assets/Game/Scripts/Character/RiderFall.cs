using UnityEngine;

namespace Mountain
{
    /// <summary>What brought the rider down.</summary>
    public enum FallCause { Auto, LostBalance, CaughtEdge, FlipLanding, HardLanding, HitObstacle }

    /// <summary>How the body has ended up lying, which decides how it gets up.</summary>
    public enum FallRest { Sitting, Back, Front, LeftSide, RightSide }

    /// <summary>Everything about the moment a fall starts.</summary>
    public struct FallStart
    {
        public MoveKind Kind;
        public FallCause Cause;
        public Vector3 Position;        // the rider's feet in the world
        public Quaternion Frame;        // the way the rider was facing
        public Vector3 Velocity;        // m/s, from before whatever stopped it
        public float YawRate;           // deg/s, positive = right
        public float FlipRate;          // deg/s, positive = forward
        public float FlipError;         // deg from upright, positive = tipped forward
        public float Impact;            // speed into the snow on landing, m/s
        public Vector3 HitNormal;       // out of what was hit, toward the rider
        public Vector3 HitPoint;
        public int Seed;                // the small things nobody could predict
    }

    /// <summary>Something that has come off in a fall, or may: it slides on the snow by itself.</summary>
    public struct LooseGear
    {
        public bool Present;            // the rider had one
        public bool Loose;
        public float ReleaseAt;         // s into the fall; negative: stays on
        public bool Upright;            // a horse stays on its legs
        public Vector3 Position, Velocity, Spin;        // spin in deg/s about world axes
        public Quaternion Rotation;
        public float Friction, HalfLength, Height;     // Height: how far the middle rests above the snow
        Vector3 lastPosition;
        Quaternion lastRotation;
        float age;

        public Vector3 PositionAt(float alpha) => Vector3.Lerp(lastPosition, Position, alpha);
        public Quaternion RotationAt(float alpha) => Quaternion.Slerp(lastRotation, Rotation, alpha);

        public void Release(Vector3 position, Quaternion rotation, Vector3 velocity, Vector3 spin)
        {
            Loose = true;
            Position = lastPosition = position;
            Rotation = lastRotation = rotation;
            Velocity = velocity;
            Spin = spin;
            age = 0f;
        }

        public void Step(float dt, IFallGround ground)
        {
            if (!Loose) return;
            lastPosition = Position;
            lastRotation = Rotation;
            age += dt;
            Velocity.y -= 9.81f * dt;
            Position += Velocity * dt;
            if (Spin.sqrMagnitude > 1f) Rotation = Quaternion.AngleAxis(Spin.magnitude * dt, Spin.normalized) * Rotation;
            ground.Sample(Position, out float height, out var up);
            // How low the lower end reaches: nothing long may poke into the snow.
            var along = Rotation * Vector3.forward;
            float low = Upright ? 0f : Mathf.Abs(along.y) * HalfLength;
            float gap = (Position.y - height) * up.y - Height - low;
            if (gap > 0.04f) return;
            if (gap < 0f) Position += up * -gap;
            float into = Vector3.Dot(Velocity, up);
            if (into < 0f) Velocity -= up * (into * (into < -2f ? 1.22f : 1f));
            // The longer it slides, the sooner it catches in the snow.
            float loss = (Friction + Mathf.Max(0f, age - 3f) * 0.2f) * 9.81f * up.y * dt;
            var slide = Velocity - up * Vector3.Dot(Velocity, up);
            float speed = slide.magnitude;
            if (speed > 0f) Velocity -= slide * Mathf.Min(1f, (loss + speed * 0.12f * dt) / speed);
            // It comes to lie flat on the snow, still turning a little as it slides.
            var flat = Vector3.ProjectOnPlane(Upright && Velocity.sqrMagnitude > 1f ? Velocity : Rotation * Vector3.forward, up);
            if (flat.sqrMagnitude < 1e-4f) flat = Vector3.ProjectOnPlane(Vector3.forward, up);
            var lying = Quaternion.LookRotation(flat.normalized, up);
            Rotation = Quaternion.Slerp(Rotation, lying, 1f - Mathf.Exp((Upright ? -4f : -11f) * dt));
            var turning = up * (Vector3.Dot(Spin, up) * Mathf.Exp(-2.2f * dt));
            Spin = Upright ? Vector3.zero : turning;
        }
    }

    /// <summary>
    /// A whole fall: the body tumbles and slides as a ragdoll, starting from how it was
    /// really moving and what went wrong; whatever came off slides away by itself; then the
    /// rider gets up from however they ended. No scene needed.
    /// </summary>
    public class RiderFall
    {
        public const int SkiLeft = 0, SkiRight = 1, PoleLeft = 2, PoleRight = 3, Mount = 4;      // a snowboard is in SkiLeft
        public const int GearCount = 5;
        const float LongestTumble = 7.5f, LongestInAir = 25f, WalkLean = 0.12f, MostSwing = 5.5f;

        public FallRagdoll Ragdoll { get; } = new FallRagdoll();
        public readonly LooseGear[] Gear = new LooseGear[GearCount];

        public bool Active { get; private set; }
        public bool GettingUp { get; private set; }
        public FallCause Cause { get; private set; }
        public MoveKind Kind { get; private set; }
        /// <summary>True when skis or a snowboard stayed on the feet through the fall.</summary>
        public bool KeptGear => (Kind == MoveKind.Ski && Gear[SkiLeft].Present && !Gear[SkiLeft].Loose && Gear[SkiRight].Present && !Gear[SkiRight].Loose)
                                || (Kind == MoveKind.Snowboard && Gear[SkiLeft].Present && !Gear[SkiLeft].Loose);
        /// <summary>0 a gentle sit-down .. 1 a really bad one.</summary>
        public float Severity { get; private set; }
        public float Time { get; private set; }
        /// <summary>0..1 through getting up.</summary>
        public float GetUpProgress => GettingUp ? Mathf.Clamp01(upTime / upLength) : 0f;
        public FallRest Rest { get; private set; }
        /// <summary>Which way to face once up, degrees.</summary>
        public float Heading { get; private set; }
        /// <summary>The ground under the hips: where the rider counts as being.</summary>
        public Vector3 Root { get; private set; }
        public Vector3 GroundNormal { get; private set; } = Vector3.up;
        public bool Touching => GettingUp || Ragdoll.Contacts > 0;
        readonly Vector3[] joints = new Vector3[FallRagdoll.Count], speeds = new Vector3[FallRagdoll.Count];

        /// <summary>Ends the fall at once: the rider has been put somewhere else.</summary>
        public void Cancel() => Active = false;

        IFallGround ground;
        Dice dice;
        float still, lieFor, upTime, upLength;

        // Getting up passes through up to five whole positions.
        readonly Vector3[][] keys = new Vector3[5][];
        readonly float[] keyAt = new float[5];
        int keyCount;
        readonly Vector3[] blended = new Vector3[FallRagdoll.Count], risen = new Vector3[FallRagdoll.Count],
                           risenBefore = new Vector3[FallRagdoll.Count], between = new Vector3[FallRagdoll.Count];
        Vector3 upGround, upNormal;

        public RiderFall()
        {
            for (int i = 0; i < keys.Length; i++) keys[i] = new Vector3[FallRagdoll.Count];
        }

        /// <summary>A tiny repeatable random number maker, so the same seed gives the same fall.</summary>
        struct Dice
        {
            uint state;
            public Dice(int seed) => state = (uint)seed * 2654435761u + 1013904223u;
            public float Next()
            {
                state ^= state << 13; state ^= state >> 17; state ^= state << 5;
                return (state & 0xFFFFFF) / (float)0x1000000;
            }
            public float Range(float from, float to) => from + (to - from) * Next();
            public float Side() => Next() < 0.5f ? -1f : 1f;
            public Vector3 Scatter(float size) => new(Range(-size, size), Range(-size, size), Range(-size, size));
        }

        public static float SeverityOf(FallCause cause, float speed, float impact)
        {
            if (cause == FallCause.LostBalance) return Mathf.Clamp(speed / 20f, 0f, 0.15f);
            float s = Mathf.Max((speed - 2.5f) / 17f, (impact - 5f) / 10f);
            s += cause == FallCause.HitObstacle ? 0.25f : cause == FallCause.FlipLanding ? 0.2f
               : cause == FallCause.HardLanding ? 0.15f : 0f;
            return Mathf.Clamp01(s);
        }

        /// <param name="pose">How the rider was standing or sitting, in the world.</param>
        public void Begin(in RiderPose pose, in FallStart start, IFallGround snow)
        {
            ground = snow;
            dice = new Dice(start.Seed);
            Kind = start.Kind;
            var velocity = start.Velocity;
            var flat = new Vector3(velocity.x, 0f, velocity.z);
            float speed = flat.magnitude;
            Cause = start.Cause != FallCause.Auto ? start.Cause : speed < 3f ? FallCause.LostBalance : FallCause.CaughtEdge;
            Severity = SeverityOf(Cause, speed, start.Impact);
            Time = still = upTime = 0f;
            Active = true;
            GettingUp = false;
            lieFor = 0.15f + Severity * 0.45f + dice.Range(0f, 0.2f);

            FallRagdoll.Read(pose, joints);
            Throw(joints, speeds, start, flat, speed);
            float tone = Cause == FallCause.LostBalance ? 0.9f : Mathf.Lerp(0.8f, 0.12f, Severity);
            if (Cause == FallCause.HardLanding) tone *= 0.4f;
            Ragdoll.Begin(start.Position, joints, speeds, tone, ground);
            Equip(start);
            Follow();
        }

        /// <summary>How each part of the body is sent on its way, by what went wrong.</summary>
        void Throw(Vector3[] joints, Vector3[] speeds, in FallStart start, Vector3 flat, float speed)
        {
            var facing = start.Frame * Vector3.forward;
            var across = start.Frame * Vector3.right;
            var way = speed > 0.3f ? flat / speed : new Vector3(facing.x, 0f, facing.z).normalized;
            var tumble = Vector3.Cross(Vector3.up, way);        // turning about this, the top goes the way of travel
            var velocity = start.Velocity;
            velocity.y = Mathf.Clamp(velocity.y, -14f, 8f);
            var spin = Vector3.up * (start.YawRate * Mathf.Deg2Rad * 0.7f);
            bool seated = start.Kind is MoveKind.Horse or MoveKind.Sled;
            float lower = 1f, upper = 1f;       // how much of the speed the legs and the trunk keep

            switch (Cause)
            {
                case FallCause.LostBalance:
                {
                    // The feet shoot out from under, or one side just gives.
                    float pick = dice.Next();
                    var toward = pick < 0.55f ? -facing : pick < 0.72f ? facing : across * dice.Side();
                    spin += Vector3.Cross(Vector3.up, toward) * dice.Range(1.2f, 2.4f);
                    velocity += Vector3.down * dice.Range(0.5f, 1.1f);
                    break;
                }
                case FallCause.CaughtEdge:
                {
                    // The edge stops the feet; the rest of the body carries on over them.
                    lower = dice.Range(0.45f, 0.75f);
                    upper = dice.Range(1f, 1.1f);
                    spin += tumble * (Mathf.Clamp(speed * 0.28f, 1.2f, 4.8f) * dice.Range(0.6f, 1.25f));
                    spin += way * (dice.Side() * dice.Range(0.6f, 0.24f * speed + 1.1f));
                    spin += Vector3.up * dice.Range(-2.5f, 2.5f);
                    velocity += Vector3.up * dice.Range(0.1f, 0.35f + Mathf.Min(0.9f, speed * 0.05f));
                    break;
                }
                case FallCause.FlipLanding:
                {
                    // Still turning as it was, and tipped the way it came down short or long.
                    float error = Mathf.Clamp(start.FlipError / 90f, -1.5f, 1.5f);
                    spin += across * (start.FlipRate * Mathf.Deg2Rad * 0.45f + error * 1.6f);
                    spin += tumble * dice.Range(0f, speed * 0.1f) + Vector3.up * dice.Range(-1f, 1f);
                    lower = 0.8f;
                    break;
                }
                case FallCause.HardLanding:
                {
                    // The legs give way and everything comes down on them.
                    spin += tumble * (Mathf.Min(3f, speed * 0.18f) * dice.Range(0.6f, 1.3f)) + dice.Scatter(0.9f);
                    velocity.y = Mathf.Min(velocity.y, -start.Impact * 0.35f);
                    break;
                }
                case FallCause.HitObstacle:
                {
                    var out_ = new Vector3(start.HitNormal.x, 0f, start.HitNormal.z);
                    out_ = out_.sqrMagnitude > 1e-4f ? out_.normalized : -way;
                    float into = Mathf.Max(0f, -Vector3.Dot(flat, out_));
                    var along = flat + out_ * into;
                    var offset = start.HitPoint - start.Position;
                    float side = Vector3.Cross(way, offset).y;
                    side = Mathf.Abs(side) > 0.05f ? Mathf.Sign(side) : dice.Side();
                    if (seated)
                    {
                        // The sledge or horse stops dead and the rider goes on over the front.
                        velocity = flat * 0.45f + Vector3.up * (1.8f + into * 0.14f);
                        spin += tumble * Mathf.Clamp(into * 0.42f, 1.5f, 6f);
                    }
                    else
                    {
                        // Stopped dead and thrown back off it, turning round whichever side struck.
                        velocity = along * 0.45f + out_ * (into * 0.24f) + Vector3.up * dice.Range(0.3f, 1.2f);
                        spin += Vector3.Cross(Vector3.up, out_) * (Mathf.Clamp(into * 0.34f, 1.2f, 5f) * dice.Range(0.7f, 1.2f));
                    }
                    spin += Vector3.up * (-side * into * dice.Range(0.12f, 0.35f));
                    break;
                }
            }
            if (start.Kind == MoveKind.Horse && Cause != FallCause.LostBalance)
            {
                // Out of the saddle to one side or the other.
                velocity += across * (dice.Side() * dice.Range(0.8f, 2.2f)) + Vector3.up * dice.Range(0.6f, 1.8f);
            }

            var centre = (joints[FallRagdoll.Hip] + joints[FallRagdoll.Chest]) * 0.5f;
            var sideways = new Vector3(velocity.x, 0f, velocity.z);
            for (int i = 0; i < FallRagdoll.Count; i++)
            {
                bool feet = i == FallRagdoll.FootL || i == FallRagdoll.FootR;
                bool legs = feet || i == FallRagdoll.KneeL || i == FallRagdoll.KneeR;
                float keep = feet ? lower : legs ? (lower + 1f) * 0.5f : i <= FallRagdoll.HandR ? upper : 1f;
                speeds[i] = sideways * keep + Vector3.up * velocity.y + Vector3.Cross(spin, joints[i] - centre)
                            + dice.Scatter(0.25f + Severity * 0.9f);
            }
            if (Cause == FallCause.HardLanding)
            {
                var knees = facing * Mathf.Min(3f, start.Impact * 0.22f);
                speeds[FallRagdoll.KneeL] += knees + across * dice.Range(-1.2f, 0.4f);
                speeds[FallRagdoll.KneeR] += knees + across * dice.Range(-0.4f, 1.2f);
            }
            // Arms reach forward and out to brace against the fall rather than flinging straight sideways.
            float fling = 0.4f + Severity * 1.6f;
            speeds[FallRagdoll.HandL] += (-across * dice.Range(0.2f, 0.65f) + facing * dice.Range(0.35f, 0.9f) + Vector3.down * dice.Range(0f, 0.4f)) * fling;
            speeds[FallRagdoll.HandR] += (across * dice.Range(0.2f, 0.65f) + facing * dice.Range(0.35f, 0.9f) + Vector3.down * dice.Range(0f, 0.4f)) * fling;
        }

        /// <summary>What was on the rider, and which of it this fall is hard enough to knock off.</summary>
        void Equip(in FallStart start)
        {
            System.Array.Clear(Gear, 0, Gear.Length);
            bool gentle = Cause == FallCause.LostBalance;
            float Release(float needed) =>
                !gentle && Severity + dice.Range(-0.18f, 0.18f) > needed ? dice.Range(0.02f, 0.3f) : -1f;
            if (start.Kind == MoveKind.Ski)
            {
                for (int i = SkiLeft; i <= SkiRight; i++)
                    Gear[i] = new LooseGear { Present = true, ReleaseAt = Release(0.45f), Friction = 0.58f, HalfLength = 0.85f, Height = 0.03f };
                for (int i = PoleLeft; i <= PoleRight; i++)
                    Gear[i] = new LooseGear { Present = true, ReleaseAt = Release(0.3f), Friction = 0.62f, HalfLength = RiderPoser.PoleLength * 0.5f, Height = 0.025f };
            }
            else if (start.Kind == MoveKind.Snowboard)      // strapped to both feet, it rarely comes off
                Gear[SkiLeft] = new LooseGear { Present = true, ReleaseAt = Release(0.86f), Friction = 0.42f, HalfLength = 0.75f, Height = 0.03f };
            else if (start.Kind is MoveKind.Horse or MoveKind.Sled)
            {
                // A sledge or a horse and its rider part company at once.
                bool horse = start.Kind == MoveKind.Horse;
                var velocity = new Vector3(start.Velocity.x, 0f, start.Velocity.z);
                if (Cause == FallCause.HitObstacle) velocity *= horse ? 0.05f : -0.18f;
                var turn = horse ? Vector3.zero : Vector3.up * (dice.Side() * dice.Range(40f, 90f + Severity * 260f));
                Gear[Mount] = new LooseGear
                {
                    Present = true, ReleaseAt = 0f, Upright = horse,
                    Friction = horse ? 0.65f : 0.24f, HalfLength = horse ? 0f : 0.6f, Height = 0f
                };
                Gear[Mount].Release(start.Position, start.Frame, velocity * (horse ? 0.8f : 0.9f), turn);
            }
        }

        /// <summary>Lets go of whatever is due to come off.</summary>
        void LetGo()
        {
            for (int i = 0; i < Mount; i++)
            {
                if (!Gear[i].Present || Gear[i].Loose || Gear[i].ReleaseAt < 0f || Time < Gear[i].ReleaseAt) continue;
                var pose = Ragdoll.Pose(1f);
                Vector3 position;
                Quaternion rotation;
                int joint;
                if (i >= PoleLeft)
                {
                    joint = i == PoleLeft ? FallRagdoll.HandL : FallRagdoll.HandR;
                    var hand = i == PoleLeft ? pose.HandL : pose.HandR;
                    var along = (PoleTip(pose, i == PoleLeft) - hand).normalized;
                    position = hand + along * (RiderPoser.PoleLength * 0.5f);
                    rotation = Quaternion.LookRotation(along, Vector3.up);
                }
                else
                {
                    joint = i == SkiRight ? FallRagdoll.FootR : FallRagdoll.FootL;
                    OnFeet(pose, i, out position, out rotation);
                }
                float scatter = 1f + Severity * 2.5f;
                var velocity = Ragdoll.JointVelocity(joint) * dice.Range(0.55f, 1.05f)
                               + new Vector3(dice.Range(-1f, 1f), dice.Range(0.3f, 1.3f), dice.Range(-1f, 1f)) * scatter;
                var spin = dice.Scatter(90f + Severity * 280f);
                Gear[i].Release(position, rotation, velocity, spin);
            }
        }

        public void Step(float dt)
        {
            if (!Active || dt <= 0f) return;
            Time += dt;
            if (GettingUp)
            {
                upTime += dt;
                Rise(dt);
                for (int i = 0; i < GearCount; i++) Gear[i].Step(dt, ground);
                if (upTime >= upLength) Active = false;
                return;
            }
            Ragdoll.Step(dt);
            LetGo();
            for (int i = 0; i < GearCount; i++) Gear[i].Step(dt, ground);
            Follow();

            bool resting = Ragdoll.Contacts >= 2 && Ragdoll.Velocity.magnitude < 0.6f && Ragdoll.Restless < 1f;
            still = resting ? still + dt : Mathf.Max(0f, still - dt * 2f);
            bool tooLong = (Time > LongestTumble && Ragdoll.Contacts > 0) || Time > LongestInAir;
            if (still >= lieFor || tooLong) StartGettingUp();
        }

        void Follow()
        {
            var hip = Ragdoll.Joint(FallRagdoll.Hip);
            ground.Sample(hip, out float height, out var normal);
            GroundNormal = normal;
            // Off a drop the body is in the air, and where it counts as being goes with it.
            Root = new Vector3(hip.x, Mathf.Max(height, hip.y - 1f), hip.z);
        }

        /// <summary>Something solid held the body back: it is moved by this much and stops going that way.</summary>
        public void Block(Vector3 push)
        {
            if (!Active || push.sqrMagnitude < 1e-8f) return;
            if (!GettingUp)
            {
                Root += push;
                Ragdoll.Block(push);
                return;
            }
            var moved = upGround + push;
            ground.Sample(moved, out float y, out var n);
            var shift = new Vector3(push.x, y - upGround.y, push.z);
            upGround = new Vector3(moved.x, y, moved.z);
            GroundNormal = upNormal = n;
            Root = new Vector3(Root.x + push.x, y, Root.z + push.z);
            for (int i = 0; i < FallRagdoll.Count; i++)
            {
                risen[i] += shift;
                risenBefore[i] += shift;
            }
            for (int k = 0; k < keyCount; k++)
                for (int i = 0; i < FallRagdoll.Count; i++) keys[k][i] += shift;
        }

        /// <summary>The body in the world, between the last two steps (alpha 0..1).</summary>
        public RiderPose Pose(float alpha)
        {
            RiderPose pose;
            if (GettingUp)
            {
                for (int i = 0; i < FallRagdoll.Count; i++) between[i] = Vector3.Lerp(risenBefore[i], risen[i], alpha);
                FallRagdoll.Rectify(between, upGround, upNormal);
                pose = FallRagdoll.Write(between);
            }
            else pose = Ragdoll.Pose(alpha);
            pose.PoleTipL = PoleTip(pose, true);
            pose.PoleTipR = PoleTip(pose, false);
            return pose;
        }

        /// <summary>A pole still in the hand trails along behind it, resting on the snow rather than in it.</summary>
        Vector3 PoleTip(in RiderPose p, bool left)
        {
            var hand = left ? p.HandL : p.HandR;
            var elbow = left ? p.ElbowL : p.ElbowR;
            var way = (hand - elbow).normalized * 0.45f - (p.Chest - p.Hip).normalized
                      + p.ChestFacing * new Vector3(left ? -0.35f : 0.35f, 0f, -0.2f);
            var tip = hand + way.normalized * RiderPoser.PoleLength;
            ground.Sample(tip, out float height, out _);
            if (tip.y >= height + 0.03f) return tip;
            float rise = Mathf.Clamp((height + 0.03f - hand.y) / RiderPoser.PoleLength, -1f, 1f);
            var level = new Vector3(way.x, 0f, way.z);
            level = level.sqrMagnitude > 1e-6f ? level.normalized : Vector3.forward;
            return hand + (level * Mathf.Sqrt(1f - rise * rise) + Vector3.up * rise) * RiderPoser.PoleLength;
        }

        /// <summary>Where a ski (or the board) still on the feet lies: under the sole, square to the shin.</summary>
        void OnFeet(in RiderPose p, int slot, out Vector3 middle, out Quaternion rotation)
        {
            var toes = p.PelvisFacing * Vector3.forward;
            Vector3 ankle, sole, along;
            if (Kind == MoveKind.Snowboard)
            {
                ankle = (p.FootL + p.FootR) * 0.5f;
                along = p.FootL - p.FootR;
                sole = (p.KneeL + p.KneeR) * 0.5f - ankle;
                if (along.sqrMagnitude < 1e-4f) along = toes;
            }
            else
            {
                ankle = slot == SkiRight ? p.FootR : p.FootL;
                sole = (slot == SkiRight ? p.KneeR : p.KneeL) - ankle;
                along = toes;
            }
            sole.Normalize();
            // Getting up, the boots are brought round flat under the body.
            sole = Vector3.Slerp(sole, GroundNormal, Mathf.SmoothStep(0f, 1f, GetUpProgress * 2.5f));
            along = Vector3.ProjectOnPlane(along, sole);
            if (along.sqrMagnitude < 1e-4f) along = Vector3.ProjectOnPlane(p.PelvisFacing * Vector3.up, sole);
            along.Normalize();
            middle = ankle - sole * (RiderPoser.AnkleHeight - 0.027f);
            rotation = Quaternion.LookRotation(along, sole);
            // A long ski cannot go into the snow: whichever end would, rests on it.
            float half = Kind == MoveKind.Snowboard ? 0.75f : 0.88f;
            var front = middle + along * half;
            var back = middle - along * half;
            ground.Sample(front, out float frontHeight, out _);
            ground.Sample(back, out float backHeight, out _);
            float frontLow = frontHeight + 0.03f - front.y, backLow = backHeight + 0.03f - back.y;
            if (frontLow <= 0f && backLow <= 0f) return;
            // Pivot the ski about the boot first so the binding stays on the sole while ends clear the snow.
            float lift = Mathf.Max(0f, Mathf.Min(frontLow, backLow));
            if (lift > 0f) { middle.y += lift; frontLow -= lift; backLow -= lift; }
            float tilt = Mathf.Clamp((Mathf.Max(0f, frontLow) - Mathf.Max(0f, backLow)) / half, -0.85f, 0.85f);
            var level = (along + Vector3.up * tilt).normalized;
            float clear = Mathf.Max(frontHeight + 0.03f - (middle.y + level.y * half),
                                    backHeight + 0.03f - (middle.y - level.y * half));
            if (clear > 0f) middle.y += clear;
            rotation = Quaternion.LookRotation(level, Vector3.ProjectOnPlane(sole, level).sqrMagnitude > 1e-4f ? sole : GroundNormal);
        }

        /// <summary>Where a ski, the board, a pole, the sledge or the horse is now (its middle, or its feet for a mount).</summary>
        public void GearPlace(int slot, in RiderPose pose, float alpha, out Vector3 position, out Quaternion rotation)
        {
            if (Gear[slot].Loose)
            {
                position = Gear[slot].PositionAt(alpha);
                rotation = Gear[slot].RotationAt(alpha);
                return;
            }
            if (slot >= PoleLeft)
            {
                var hand = slot == PoleLeft ? pose.HandL : pose.HandR;
                var along = (slot == PoleLeft ? pose.PoleTipL : pose.PoleTipR) - hand;
                position = hand + along * 0.5f;
                rotation = Quaternion.LookRotation(along.normalized, Vector3.up);
                return;
            }
            OnFeet(pose, slot, out position, out rotation);
        }

        // ---------------------------------------------------------------- getting up

        /// <summary>Which way up a settled body lies.</summary>
        public static FallRest RestOf(in RiderPose p, Vector3 normal)
        {
            var spine = (p.Chest - p.Hip).normalized;
            if (Vector3.Dot(spine, normal) > 0.62f) return FallRest.Sitting;
            float chest = Vector3.Dot(p.ChestFacing * Vector3.forward, normal);
            if (chest > 0.55f) return FallRest.Back;
            if (chest < -0.55f) return FallRest.Front;
            return Vector3.Dot(p.ChestFacing * Vector3.right, normal) < 0f ? FallRest.RightSide : FallRest.LeftSide;
        }

        /// <summary>One position on the way up, in the rising body's own space (y up from the snow, z forward).</summary>
        readonly struct Stance
        {
            public readonly Vector3 Hip, Spine, FootL, FootR, KneeL, KneeR, HandL, HandR, ElbowL, ElbowR;
            public Stance(Vector3 hip, Vector3 spine, Vector3 footL, Vector3 footR, Vector3 kneeL, Vector3 kneeR,
                          Vector3 handL, Vector3 handR, Vector3 elbowL, Vector3 elbowR)
            {
                Hip = hip; Spine = spine; FootL = footL; FootR = footR; KneeL = kneeL; KneeR = kneeR;
                HandL = handL; HandR = handR; ElbowL = elbowL; ElbowR = elbowR;
            }
        }

        // Sat up, knees drawn in, propped on one hand (left or right).
        static readonly Stance SatUp = new(new(0f, 0.2f, -0.05f), new(0.1f, 0.95f, 0.12f),
            new(-0.2f, 0.12f, 0.5f), new(0.3f, 0.13f, 0.4f), new(0f, 1f, 0.2f), new(0.2f, 1f, 0.2f),
            new(-0.38f, 0.06f, -0.3f), new(0.18f, 0.55f, 0.35f), new(-0.5f, 0f, -1f), new(0.7f, -0.4f, -0.5f));
        static readonly Stance SatUpRight = new(new(0f, 0.2f, -0.05f), new(-0.1f, 0.95f, 0.12f),
            new(-0.3f, 0.13f, 0.4f), new(0.2f, 0.12f, 0.5f), new(-0.2f, 1f, 0.2f), new(0f, 1f, 0.2f),
            new(-0.18f, 0.55f, 0.35f), new(0.38f, 0.06f, -0.3f), new(-0.7f, -0.4f, -0.5f), new(0.5f, 0f, -1f));
        // Pushed up off the chest on both hands.
        static readonly Stance PushedUp = new(new(0f, 0.2f, -0.14f), new(0f, 0.42f, 0.9f),
            new(-0.18f, 0.11f, -1f), new(0.2f, 0.11f, -0.98f), new(0f, -1f, 0.2f), new(0f, -1f, 0.2f),
            new(-0.3f, 0.06f, 0.42f), new(0.3f, 0.06f, 0.42f), new(-1f, 0.2f, -0.5f), new(1f, 0.2f, -0.5f));
        static readonly Stance AllFours = new(new(0f, 0.5f, -0.22f), new(0f, 0.3f, 0.95f),
            new(-0.17f, 0.1f, -0.62f), new(0.17f, 0.1f, -0.62f), new(0f, -1f, 0.6f), new(0f, -1f, 0.6f),
            new(-0.25f, 0.06f, 0.3f), new(0.25f, 0.06f, 0.3f), new(-0.7f, 0f, -0.7f), new(0.7f, 0f, -0.7f));
        // Propped on the elbow side, legs drawn up; written for lying on the right, mirrored for the left.
        static readonly Stance PropRight = new(new(0f, 0.2f, -0.1f), new(0.6f, 0.76f, 0.22f),
            new(-0.38f, 0.12f, 0.28f), new(-0.1f, 0.13f, 0.46f), new(0f, 0.8f, 0.6f), new(0f, 0.8f, 0.6f),
            new(0.05f, 0.42f, 0.3f), new(0.62f, 0.06f, 0.12f), new(-0.7f, -0.3f, -0.6f), new(0.2f, 0f, -1f));
        static readonly Stance PropLeft = new(new(0f, 0.2f, -0.1f), new(-0.6f, 0.76f, 0.22f),
            new(0.1f, 0.13f, 0.46f), new(0.38f, 0.12f, 0.28f), new(0f, 0.8f, 0.6f), new(0f, 0.8f, 0.6f),
            new(-0.62f, 0.06f, 0.12f), new(-0.05f, 0.42f, 0.3f), new(-0.2f, 0f, -1f), new(0.7f, -0.3f, -0.6f));
        // One foot planted, the other knee on the snow (left or right foot leading).
        static readonly Stance OnAKnee = new(new(0f, 0.55f, -0.04f), new(0f, 0.8f, 0.6f),
            new(-0.18f, 0.13f, 0.3f), new(0.2f, 0.11f, -0.38f), new(0f, 0.3f, 1f), new(0f, -1f, 0.6f),
            new(-0.3f, 0.44f, 0.45f), new(0.35f, 0.55f, 0.4f), new(-0.7f, -0.4f, -0.6f), new(0.7f, -0.4f, -0.6f));
        static readonly Stance OnAKneeRight = new(new(0f, 0.55f, -0.04f), new(0f, 0.8f, 0.6f),
            new(-0.2f, 0.11f, -0.38f), new(0.18f, 0.13f, 0.3f), new(0f, -1f, 0.6f), new(0f, 0.3f, 1f),
            new(-0.35f, 0.55f, 0.4f), new(0.3f, 0.44f, 0.45f), new(-0.7f, -0.4f, -0.6f), new(0.7f, -0.4f, -0.6f));
        // Both boots planted parallel in a low crouch, pushing up off the snow (used with skis on, and as a varied rise).
        static readonly Stance SquatRise = new(new(0f, 0.46f, -0.14f), new(0f, 0.68f, 0.73f),
            new(-0.2f, 0.15f, 0.08f), new(0.2f, 0.15f, 0.08f), new(-0.15f, 0.35f, 1f), new(0.15f, 0.35f, 1f),
            new(-0.34f, 0.22f, 0.26f), new(0.34f, 0.22f, 0.26f), new(-0.7f, 0.1f, -0.7f), new(0.7f, 0.1f, -0.7f));

        static void Build(in Stance s, Vector3 origin, Quaternion frame, Vector3[] j)
        {
            var spine = s.Spine.normalized;
            var across = Vector3.ProjectOnPlane(Vector3.right, spine).normalized;
            var chest = s.Hip + spine * RiderPoser.Torso;
            j[FallRagdoll.Hip] = s.Hip;
            j[FallRagdoll.Chest] = chest;
            j[FallRagdoll.Head] = chest + (spine + new Vector3(0f, 0.5f, 0.15f)).normalized * FallRagdoll.NeckLength;
            j[FallRagdoll.ShoulderL] = chest - across * 0.23f - spine * 0.05f;
            j[FallRagdoll.ShoulderR] = chest + across * 0.23f - spine * 0.05f;
            var hipHalf = new Vector3(FallRagdoll.HipOut, 0f, 0f);
            j[FallRagdoll.HipL] = s.Hip - hipHalf;
            j[FallRagdoll.HipR] = s.Hip + hipHalf;
            j[FallRagdoll.FootL] = s.FootL; j[FallRagdoll.FootR] = s.FootR;
            j[FallRagdoll.HandL] = s.HandL; j[FallRagdoll.HandR] = s.HandR;
            j[FallRagdoll.KneeL] = RiderPoser.SolveJoint(j[FallRagdoll.HipL], s.FootL, RiderPoser.Thigh, RiderPoser.Shin, s.KneeL);
            j[FallRagdoll.KneeR] = RiderPoser.SolveJoint(j[FallRagdoll.HipR], s.FootR, RiderPoser.Thigh, RiderPoser.Shin, s.KneeR);
            j[FallRagdoll.ElbowL] = RiderPoser.SolveJoint(j[FallRagdoll.ShoulderL], s.HandL, RiderPoser.UpperArm, RiderPoser.ForeArm, s.ElbowL);
            j[FallRagdoll.ElbowR] = RiderPoser.SolveJoint(j[FallRagdoll.ShoulderR], s.HandR, RiderPoser.UpperArm, RiderPoser.ForeArm, s.ElbowR);
            for (int i = 0; i < FallRagdoll.Count; i++) j[i] = origin + frame * j[i];
        }

        void AddKey(in Stance stance, float after, Quaternion frame)
        {
            Build(stance, upGround, frame, keys[keyCount]);
            keyAt[keyCount] = keyAt[keyCount - 1] + after;
            keyCount++;
        }

        void StartGettingUp()
        {
            var settled = Ragdoll.Pose(1f);
            ground.Sample(settled.Hip, out float height, out var normal);
            upNormal = normal;
            upGround = new Vector3(settled.Hip.x, height, settled.Hip.z);
            Root = upGround;
            GroundNormal = normal;
            Rest = RestOf(settled, normal);

            // Which way round to get up follows from how the body lies.
            var forward = Rest switch
            {
                FallRest.Back => settled.Hip - settled.Head,        // sitting up, facing past the feet
                FallRest.Front => settled.Head - settled.Hip,       // pushing up, head first
                _ => settled.ChestFacing * Vector3.forward
            };
            forward.y = 0f;
            if (forward.sqrMagnitude < 1e-4f) forward = settled.ChestFacing * Vector3.up;
            forward.y = 0f;
            if (forward.sqrMagnitude < 1e-4f) forward = Vector3.forward;
            forward.Normalize();
            Heading = Mathf.Atan2(forward.x, forward.z) * Mathf.Rad2Deg;
            var slope = Quaternion.LookRotation(Vector3.ProjectOnPlane(forward, normal).normalized, normal);

            FallRagdoll.Read(settled, keys[0]);
            FallRagdoll.Read(settled, risen);
            FallRagdoll.Read(settled, risenBefore);
            keyAt[0] = 0f;
            keyCount = 1;
            bool kept = KeptGear;
            bool mirror = dice.Next() < 0.5f;
            bool squat = kept || dice.Next() < 0.4f;
            var knee = mirror ? OnAKneeRight : OnAKnee;
            var sat = mirror ? SatUpRight : SatUp;
            switch (Rest)
            {
                case FallRest.Back:
                    AddKey(sat, 0.95f, slope);
                    AddKey(squat ? SquatRise : knee, 0.8f, slope);
                    break;
                case FallRest.Front:
                    AddKey(PushedUp, 0.75f, slope);
                    if (kept || (squat && Severity < 0.5f)) AddKey(SquatRise, 0.8f, slope);
                    else
                    {
                        AddKey(AllFours, 0.6f, slope);
                        AddKey(knee, 0.65f, slope);
                    }
                    break;
                case FallRest.LeftSide:
                    AddKey(PropLeft, 0.9f, slope);
                    AddKey(squat ? SquatRise : knee, 0.8f, slope);
                    break;
                case FallRest.RightSide:
                    AddKey(PropRight, 0.9f, slope);
                    AddKey(squat ? SquatRise : knee, 0.8f, slope);
                    break;
                default:
                    AddKey(squat ? SquatRise : knee, 0.9f, slope);
                    break;
            }
            // Stand up into ski/board stance when gear stayed on, otherwise into ordinary walking stance.
            // End exactly as the stance that follows stands, so the hand-over does not pop.
            var endUp = kept ? normal : Vector3.Slerp(Vector3.up, normal, WalkLean);
            var standing = Quaternion.LookRotation(Vector3.ProjectOnPlane(forward, endUp).normalized, endUp);
            var endPose = kept ? new PoseInput { Skiing = Kind == MoveKind.Ski, Board = Kind == MoveKind.Snowboard } : new PoseInput();
            FallRagdoll.Read(RiderPoser.Compute(endPose), keys[keyCount]);
            for (int i = 0; i < FallRagdoll.Count; i++) keys[keyCount][i] = upGround + standing * keys[keyCount][i];
            keyAt[keyCount] = keyAt[keyCount - 1] + 0.9f;
            keyCount++;

            float total = keyAt[keyCount - 1];
            // The worse the fall, the slower and stiffer the way up.
            upLength = total * (0.32f + Severity * 0.18f) * dice.Range(0.9f, 1.1f);
            for (int k = 0; k < keyCount; k++) keyAt[k] /= total;
            upTime = 0f;
            GettingUp = true;
        }

        /// <summary>Where the body should be, t (0..1) of the way up.</summary>
        void Aim(float t)
        {
            int k = 0;
            while (k < keyCount - 2 && t > keyAt[k + 1]) k++;
            var a = keys[k];
            var b = keys[k + 1];
            float u = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(keyAt[k], keyAt[k + 1], t));
            // The hips move across and every bone turns about the one it hangs from: blending
            // places would fold the body up halfway.
            blended[FallRagdoll.Hip] = Vector3.Lerp(a[FallRagdoll.Hip], b[FallRagdoll.Hip], u);
            Turn(a, b, u, FallRagdoll.Hip, FallRagdoll.Chest);
            Turn(a, b, u, FallRagdoll.Chest, FallRagdoll.Head);
            for (int side = 0; side < 2; side++)
            {
                Turn(a, b, u, FallRagdoll.Chest, FallRagdoll.ShoulderL + side);
                Turn(a, b, u, FallRagdoll.ShoulderL + side, FallRagdoll.ElbowL + side);
                Turn(a, b, u, FallRagdoll.ElbowL + side, FallRagdoll.HandL + side);
                Turn(a, b, u, FallRagdoll.Hip, FallRagdoll.HipL + side);
                Turn(a, b, u, FallRagdoll.HipL + side, FallRagdoll.KneeL + side);
                Turn(a, b, u, FallRagdoll.KneeL + side, FallRagdoll.FootL + side);
            }
            FallRagdoll.Rectify(blended, upGround, upNormal);
        }

        void Turn(Vector3[] a, Vector3[] b, float u, int parent, int child) =>
            blended[child] = blended[parent] + Vector3.Slerp(a[child] - a[parent], b[child] - b[parent], u);

        /// <summary>
        /// Moves the rising body one step toward where it should be by now. No joint may go
        /// faster than a limb can swing, so nothing ever jumps from one place to another.
        /// </summary>
        void Rise(float dt)
        {
            System.Array.Copy(risen, risenBefore, risen.Length);
            Aim(Mathf.Clamp01(upTime / upLength));
            var carried = blended[FallRagdoll.Hip] - risen[FallRagdoll.Hip];
            for (int i = 0; i < FallRagdoll.Count; i++)
                risen[i] = Vector3.MoveTowards(risen[i] + carried, blended[i], MostSwing * dt);
            FallRagdoll.Rectify(risen, upGround, upNormal);
        }
    }
}
