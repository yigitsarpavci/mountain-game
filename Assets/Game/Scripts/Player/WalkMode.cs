using UnityEngine;

namespace Mountain
{
    public class WalkMode : ILocomotionMode
    {
        // In ski boots, on snow: a brisk walk and a heavy run.
        const float WalkSpeed = 1.5f, RunSpeed = 4.5f, TurnRate = 105f, TurnEase = 340f, Accel = 7.5f, JumpSpeed = 2.4f;
        const float ClimbSpeed = 1.15f, ClimbHurrySpeed = 1.65f;
        public const float ClimbStartAngle = 17f, ClimbStopAngle = 13f;

        /// <summary>
        /// Poles come out going up a steep pitch. Two thresholds stop it flickering on and off.
        /// </summary>
        public static bool ShouldClimb(bool climbing, float uphillAngle) =>
            uphillAngle > (climbing ? ClimbStopAngle : ClimbStartAngle);

        public MoveKind Kind => MoveKind.Walk;
        public string DisplayName => "Yürüyüş";

        public void Tick(RiderMotor motor, RiderInput input, float dt)
        {
            if (!motor.Grounded)
            {
                motor.Climbing = false;
                motor.YawRate = Mathf.MoveTowards(motor.YawRate, 0f, TurnEase * dt);
                return;
            }
            // The body takes a moment to start and stop turning.
            motor.YawRate = Mathf.MoveTowards(motor.YawRate, input.Steer * TurnRate, TurnEase * dt);
            motor.Heading += motor.YawRate * dt;

            var body = motor.Body;
            var normal = motor.GroundNormal;
            var forward = motor.ForwardOn(normal);
            float uphill = input.Throttle != 0f
                ? Mathf.Asin(Mathf.Clamp(forward.y * Mathf.Sign(input.Throttle), -1f, 1f)) * Mathf.Rad2Deg : 0f;
            motor.Climbing = ShouldClimb(motor.Climbing, uphill);
            float pace = motor.Climbing ? (input.Sprint ? ClimbHurrySpeed : ClimbSpeed)
                                        : (input.Sprint ? RunSpeed : WalkSpeed);
            float speed = input.Throttle * pace;

            var velocity = body.linearVelocity;
            var along = Vector3.ProjectOnPlane(velocity, normal);
            along = Vector3.MoveTowards(along, forward * speed, Accel * dt);
            // Legs never throw a walker up off a crest: only speed into the ground is kept.
            body.linearVelocity = along + normal * Mathf.Min(0f, Vector3.Dot(velocity, normal));

            // Boots hold on a slope: cancel the downhill part of gravity.
            body.AddForce(-Vector3.ProjectOnPlane(Physics.gravity, normal), ForceMode.Acceleration);

            if (input.JumpPressed && !motor.Climbing) motor.Jump(JumpSpeed);
        }
    }
}
