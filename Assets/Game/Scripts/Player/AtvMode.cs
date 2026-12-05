using UnityEngine;

namespace Mountain
{
    /// <summary>Driving. The ATV and the car share this; their tuning differs.</summary>
    public class VehicleMode : ILocomotionMode
    {
        const float SteerRate = 2.4f, SteerReturn = 3.6f;      // a wheel takes time to turn

        readonly VehicleTuning v;

        public MoveKind Kind { get; }
        public string DisplayName { get; }

        public VehicleMode(in VehicleTuning tuning, MoveKind kind, string name)
        {
            v = tuning;
            Kind = kind;
            DisplayName = name;
        }

        public void Tick(RiderMotor motor, RiderInput input, float dt)
        {
            motor.Edge = SkiPhysics.UpdateEdge(motor.Edge, input.Steer, SteerRate, SteerReturn, dt);
            motor.Throttle = input.Throttle;
            if (!motor.Grounded) { motor.YawRate = 0f; return; }

            var body = motor.Body;
            var normal = motor.GroundNormal;
            var velocity = body.linearVelocity;
            var alongGround = Vector3.ProjectOnPlane(velocity, normal);

            float rolling = Vector3.Dot(alongGround, motor.ForwardOn(normal));
            motor.Braking = input.Throttle < -0.1f && rolling > 0.5f;
            motor.YawRate = VehiclePhysics.TurnRate(v, rolling, motor.Edge);
            motor.Heading += motor.YawRate * dt;

            var forward = motor.ForwardOn(normal);
            var right = Vector3.Cross(normal, forward);
            float side = Mathf.MoveTowards(Vector3.Dot(alongGround, right), 0f, v.Grip * dt);
            var downhill = Vector3.ProjectOnPlane(Physics.gravity, normal);
            float speed = VehiclePhysics.StepSpeed(v, Vector3.Dot(alongGround, forward), input.Throttle,
                                                   Vector3.Dot(downhill, forward), dt, Kind);
            motor.SlipSpeed = Mathf.Abs(side);

            body.linearVelocity = right * side + forward * speed + Vector3.Project(velocity, normal);
            // Slope gravity is already part of the vehicle's own speed calculation.
            body.AddForce(-downhill, ForceMode.Acceleration);
        }
    }
}
