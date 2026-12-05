using UnityEngine;

namespace Mountain
{
    public enum Gait { Halt, Walk, Trot, Canter, Gallop }

    /// <summary>
    /// How a horse behaves: it has gaits and takes strides to change between them, slows
    /// going uphill, picks its way down steep ground, and has the sense to check its pace
    /// and edge aside when a tree is coming. No scene needed.
    /// </summary>
    public static class HorseMotion
    {
        public const float WalkSpeed = 1.9f, TrotSpeed = 4.2f, CanterSpeed = 6.8f, GallopSpeed = 11f, BackSpeed = 1.1f;
        const float Urge = 2.4f, ReinIn = 5.5f, SettleDown = 1.7f;

        public static Gait GaitAt(float speed)
        {
            float s = Mathf.Abs(speed);
            return s < 0.15f ? Gait.Halt : s < 2.7f ? Gait.Walk : s < 5.4f ? Gait.Trot : s < 8.4f ? Gait.Canter : Gait.Gallop;
        }

        /// <summary>
        /// The pace being asked for. Pressing forward walks on, then trots, then canters the
        /// longer it is kept up; the gallop is asked for with Shift.
        /// </summary>
        /// <param name="urged">Seconds forward has been held.</param>
        /// <param name="uphill">How steeply the horse faces uphill: sine of the angle, negative downhill.</param>
        /// <param name="groundSlopeDeg">Total terrain slope in degrees, regardless of heading.</param>
        public static float Wanted(bool forward, bool gallop, float urged, float uphill, float groundSlopeDeg = 0f)
        {
            if (!forward) return 0f;
            // Too steep to go up or across safely; down is the one way off, at a walk.
            if (groundSlopeDeg > 27f) return uphill < -0.25f ? WalkSpeed : 0f;
            float pace = gallop ? GallopSpeed : urged < 0.9f ? WalkSpeed : urged < 3.2f ? TrotSpeed : CanterSpeed;
            // An ordinary piste (about 20 degrees) is trotting ground; only steeper makes it walk.
            if (groundSlopeDeg > 24f) pace = Mathf.Min(pace, WalkSpeed);
            else if (groundSlopeDeg > 17f) pace = Mathf.Min(pace, TrotSpeed);
            if (uphill > 0f) pace *= 1f - Mathf.Clamp(uphill * 1.5f, 0f, 0.72f);
            if (uphill > 0.45f) pace = 0f;             // steeper than ~27 degrees uphill, it refuses
            else if (uphill < -0.25f) pace = Mathf.Min(pace, TrotSpeed);     // careful on steep descents
            return pace;
        }

        /// <summary>How well the hooves can stop it: all of it up to 24 degrees, nothing from 32.</summary>
        public static float Grip(float slopeDeg)
        {
            float hold = 1f - Mathf.InverseLerp(24f, 32f, slopeDeg);
            return hold * hold;
        }

        /// <param name="grip">See <see cref="Grip"/>: steep snow takes the stopping power away.</param>
        public static float StepSpeed(float speed, float wanted, bool reining, float dt, bool steepBackUphill = false, float grip = 1f)
        {
            if (reining)
            {
                if (speed > 0.2f || steepBackUphill) return Mathf.MoveTowards(speed, 0f, ReinIn * grip * dt);
                return Mathf.MoveTowards(speed, -BackSpeed, 1.4f * dt);
            }
            float change = wanted > speed ? Urge : SettleDown;
            if (speed * (wanted - speed) < 0f) change *= grip;     // slowing down needs a footing
            return Mathf.MoveTowards(speed, wanted, change * dt);
        }

        /// <summary>Nimble at a walk, wider turns at the gallop.</summary>
        public static float TurnRate(float speed) => Mathf.Lerp(82f, 24f, Mathf.InverseLerp(1f, GallopSpeed, Mathf.Abs(speed)));
    }

    /// <summary>
    /// The passage from one gait to the next. A horse does not change its legs' order in an
    /// instant, nor dither at the edge of a speed: it must be clearly past that speed, it goes
    /// one gait at a time, and each change is eased over a stride or so.
    /// </summary>
    public struct GaitBlend
    {
        public const float Duration = 0.55f, Margin = 0.22f;
        bool going;
        public Gait From { get; private set; }
        public Gait To { get; private set; }
        float t;
        /// <summary>How far over to the new gait, eased, 0..1.</summary>
        public float Weight => going ? Mathf.SmoothStep(0f, 1f, t) : 1f;

        // The speeds that part the gaits, as in GaitAt.
        static float Edge(int below) => below == 0 ? 0.15f : below == 1 ? 2.7f : below == 2 ? 5.4f : 8.4f;

        /// <summary>The gait a horse in <paramref name="now"/> would move to next, if any.</summary>
        public static Gait Next(Gait now, float speed)
        {
            int g = (int)now;
            float s = Mathf.Abs(speed);
            if (g < (int)Gait.Gallop && s > Edge(g) + (g == 0 ? 0.08f : Margin)) return (Gait)(g + 1);
            if (g > 0 && s < Edge(g - 1) - (g == 1 ? 0.05f : Margin)) return (Gait)(g - 1);
            return now;
        }

        public void Step(float speed, float dt)
        {
            if (going)
            {
                t += dt / Duration;
                if (t < 1f) return;                 // one change is finished before the next
                going = false;
                From = To;
            }
            var next = Next(To, speed);
            if (next == To) return;
            From = To;
            To = next;
            t = 0f;
            going = true;
        }

        /// <summary>A share of a stride part of the way from one to another, the short way round.</summary>
        public static float Around(float from, float to, float weight) =>
            Mathf.Repeat(from + Mathf.DeltaAngle(from * 360f, to * 360f) / 360f * weight, 1f);
    }

    public class HorseMode : ILocomotionMode
    {
        const float JumpSpeed = 4.6f;

        float urged;
        readonly RaycastHit[] ahead = new RaycastHit[8];

        public MoveKind Kind => MoveKind.Horse;
        public string DisplayName => "At";

        public void Tick(RiderMotor motor, RiderInput input, float dt)
        {
            bool forwardHeld = input.Throttle > 0.2f;
            urged = forwardHeld ? urged + dt : 0f;
            motor.Edge = Mathf.MoveTowards(motor.Edge, input.Steer, 3f * dt);
            if (!motor.Grounded)
            {
                motor.YawRate = 0f;
                CapFlat(motor.Body);
                return;
            }

            var body = motor.Body;
            var normal = motor.GroundNormal;
            var velocity = body.linearVelocity;
            var along = Vector3.ProjectOnPlane(velocity, normal);
            var facing = motor.ForwardOn(normal);
            float speed = Vector3.Dot(along, facing);

            float steer = motor.Edge;
            float slopeDeg = Mathf.Acos(Mathf.Clamp(normal.y, -1f, 1f)) * Mathf.Rad2Deg;
            float wanted = HorseMotion.Wanted(forwardHeld, input.Sprint, urged, facing.y, slopeDeg);

            // The horse looks where it is going: a tree ahead and it checks and swerves.
            if (speed > 1.5f && SeesObstacle(motor, facing, speed * 0.55f + 1.6f, out float side))
            {
                wanted = Mathf.Min(wanted, HorseMotion.WalkSpeed);
                if (Mathf.Abs(input.Steer) < 0.3f) steer = Mathf.Clamp(steer + side * 0.9f, -1f, 1f);
            }

            float yaw = steer * HorseMotion.TurnRate(speed);
            motor.YawRate = Mathf.MoveTowards(motor.YawRate, yaw, 220f * dt);
            motor.Heading += motor.YawRate * dt;
            float grip = HorseMotion.Grip(slopeDeg);
            speed = HorseMotion.StepSpeed(speed, wanted, input.Throttle < -0.2f, dt, facing.y < -0.25f, grip);

            // Hooves grip on moderate snow; on very steep faces (>24 deg) gravity pulls them downhill
            // including sideways across the fall line so the horse never freezes sideways on a cliff.
            facing = motor.ForwardOn(normal);
            var right = Vector3.Cross(normal, facing);
            var downhill = Vector3.ProjectOnPlane(Physics.gravity, normal);
            float hold = 1f - Mathf.InverseLerp(24f, 32f, slopeDeg);
            float sideSpeed = Mathf.MoveTowards(Vector3.Dot(along, right), 0f, 18f * grip * dt);
            // A horse is never faster than its flat-out gallop: on a face too steep to grip it
            // slithers down, it does not fall like a stone (it reached 300 km/h on the heli peak).
            speed = Mathf.Clamp(speed, -TopSpeed, TopSpeed);
            sideSpeed = Mathf.Clamp(sideSpeed, -TopSpeed, TopSpeed);
            body.linearVelocity = facing * speed + right * sideSpeed + Vector3.Project(velocity, normal);
            if (Vector3.Dot(along, downhill) <= 0f || along.magnitude < TopSpeed)
                body.AddForce(-downhill * hold, ForceMode.Acceleration);
            CapFlat(body);
            motor.Throttle = input.Throttle;

            if (input.JumpPressed && speed > 3f) motor.Jump(JumpSpeed);
        }

        /// <summary>The fastest a horse goes, downhill included (about 58 km/h).</summary>
        public const float TopSpeed = HorseMotion.GallopSpeed * 1.45f;

        static void CapFlat(Rigidbody body)
        {
            var v = body.linearVelocity;
            var flat = new Vector3(v.x, 0f, v.z);
            if (flat.magnitude > TopSpeed) flat = flat.normalized * TopSpeed;
            body.linearVelocity = new Vector3(flat.x, Mathf.Max(v.y, -TopSpeed * 1.6f), flat.z);
        }

        bool SeesObstacle(RiderMotor motor, Vector3 facing, float reach, out float side)
        {
            side = 0f;
            // Starts inside the horse, so that nothing close ahead is already past the start.
            var origin = motor.Body.position + Vector3.up * 1f;
            int count = Physics.SphereCastNonAlloc(origin, 0.55f, facing, ahead, reach + 0.9f, ~0, QueryTriggerInteraction.Ignore);
            float nearest = float.MaxValue;
            for (int i = 0; i < count; i++)
            {
                var hit = ahead[i];
                if (hit.distance <= 0f || hit.distance >= nearest) continue;
                if (!hit.collider.GetComponentInParent<Obstacle>() && !hit.collider.GetComponentInParent<Barrier>()) continue;
                nearest = hit.distance;
                // Steer away from whichever side the near point is on.
                side = Vector3.Cross(facing, hit.point - motor.Body.position).y > 0f ? -1f : 1f;
            }
            return nearest < float.MaxValue;
        }
    }
}
