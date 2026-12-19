using UnityEngine;

namespace Mountain
{
    /// <summary>
    /// Ice skates on the village rink: strokes that build up a glide, edges that hold a curve, a hockey
    /// stop, spins on the spot and small jumps that turn in the air.
    /// </summary>
    public static class SkatePhysics
    {
        public const float Easy = 4.2f, Fast = 6.2f, Back = 2.6f;      // m/s; the rink is 11 m by 19 m
        const float Stroke = 2.6f, Glide = 0.16f, Stop = 5.2f;
        /// <summary>The sideways pull an edge can take, m/s².</summary>
        public const float EdgeHold = 6f;
        public const float SpinRate = 540f, AirSpin = 430f, JumpSpeed = 3.1f;

        /// <summary>Speed along the skates after a moment: pushed on by W, held back by S, else gliding on.</summary>
        public static float StepSpeed(float speed, float throttle, bool sprint, float dt)
        {
            if (throttle > 0.1f)
            {
                float top = (sprint ? Fast : Easy) * throttle;
                // Each stroke is worth less the faster it already goes.
                if (speed < top) return Mathf.Min(top, speed + Stroke * (sprint ? 1.35f : 1f) * Mathf.Lerp(1f, 0.35f, Mathf.Clamp01(speed / top)) * dt);
            }
            else if (throttle < -0.1f)
                return speed > 0.15f ? Mathf.Max(0f, speed - Stop * dt) : Mathf.Max(-Back, speed - 1.4f * dt);
            return Mathf.MoveTowards(speed, 0f, (Glide + 0.012f * speed * speed) * dt);
        }

        /// <summary>Degrees a second the curve turns at most: tight when slow, as wide as the edge needs when fast.</summary>
        public static float TurnRate(float speed) => Mathf.Min(165f, EdgeHold / Mathf.Max(0.6f, Mathf.Abs(speed)) * Mathf.Rad2Deg);

        /// <summary>How far over the body leans to stay on that curve, degrees (positive = right).</summary>
        public static float Lean(float speed, float yawRate) => Mathf.Atan(speed * yawRate * Mathf.Deg2Rad / 9.81f) * Mathf.Rad2Deg;
    }

    public class SkateMode : ILocomotionMode
    {
        public MoveKind Kind => MoveKind.Walk;          // on foot as far as everything else is concerned
        public string DisplayName => "Buz pateni";

        /// <summary>0..1 round one stroke of each foot, and how much of a stroke is being made.</summary>
        public float Phase { get; private set; }
        public float Push { get; private set; }
        /// <summary>0..1, how far into a spin on the spot.</summary>
        public float Spin { get; private set; }

        public void Tick(RiderMotor motor, RiderInput input, float dt)
        {
            motor.Climbing = false;
            if (!motor.Grounded)
            {
                // In the air the turn goes on, quicker with the arms in.
                Push = Mathf.MoveTowards(Push, 0f, 4f * dt);
                motor.YawRate = Mathf.MoveTowards(motor.YawRate, input.Steer * SkatePhysics.AirSpin, 1500f * dt);
                motor.Heading += motor.YawRate * dt;
                return;
            }
            var body = motor.Body;
            var normal = motor.GroundNormal;
            var velocity = body.linearVelocity;
            var along = Vector3.ProjectOnPlane(velocity, normal);
            float speed = Vector3.Dot(along, motor.ForwardOn(normal));

            bool spinning = input.Sprint && Mathf.Abs(input.Steer) > 0.3f && Mathf.Abs(speed) < 1.4f && input.Throttle < 0.3f;
            Spin = Mathf.MoveTowards(Spin, spinning ? 1f : 0f, dt / (spinning ? 0.8f : 0.5f));
            float wanted = input.Steer * Mathf.Lerp(SkatePhysics.TurnRate(speed), SkatePhysics.SpinRate, Spin);
            motor.YawRate = Mathf.MoveTowards(motor.YawRate, wanted, Mathf.Lerp(420f, 620f, Spin) * dt);
            motor.Heading += motor.YawRate * dt;
            motor.Edge = Mathf.MoveTowards(motor.Edge, Mathf.Clamp(SkatePhysics.Lean(speed, motor.YawRate) / 30f, -1f, 1f) * (1f - Spin), 4f * dt);

            speed = SkatePhysics.StepSpeed(speed, spinning ? 0f : input.Throttle, input.Sprint, dt);
            bool pushing = input.Throttle > 0.1f && !spinning && speed < (input.Sprint ? SkatePhysics.Fast : SkatePhysics.Easy) * 1.02f;
            Push = Mathf.MoveTowards(Push, pushing ? 1f : 0f, 3.5f * dt);
            if (Push > 0.01f) Phase = Mathf.Repeat(Phase + dt * (input.Sprint ? 0.95f : 0.7f), 1f);
            motor.Braking = input.Throttle < -0.1f && speed > 0.5f;
            motor.BrakeAmount = Mathf.MoveTowards(motor.BrakeAmount, motor.Braking ? 1f : 0f, 5f * dt);

            // The blades only run lengthways: what is left across them is scraped off quickly.
            var facing = motor.ForwardOn(normal);
            var right = Vector3.Cross(normal, facing);
            float side = Mathf.MoveTowards(Vector3.Dot(along, right), 0f, 16f * dt);
            motor.SlipSpeed = Mathf.Abs(side);
            body.linearVelocity = facing * speed + right * side + normal * Mathf.Min(0f, Vector3.Dot(velocity, normal));
            body.AddForce(-Vector3.ProjectOnPlane(Physics.gravity, normal), ForceMode.Acceleration);
            if (input.JumpPressed) motor.Jump(SkatePhysics.JumpSpeed);
        }

        public void Rest() { Push = Spin = 0f; Phase = 0f; }
    }
}
