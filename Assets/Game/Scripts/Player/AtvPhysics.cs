using UnityEngine;

namespace Mountain
{
    /// <summary>What makes one vehicle drive differently from another.</summary>
    public readonly struct VehicleTuning
    {
        public readonly float MaxSpeed, MaxReverse, Engine, Brake, TurnRate, Grip;

        public VehicleTuning(float maxSpeed, float maxReverse, float engine, float brake, float turnRate, float grip)
        {
            MaxSpeed = maxSpeed; MaxReverse = maxReverse; Engine = engine;
            Brake = brake; TurnRate = turnRate; Grip = grip;
        }

        /// <summary>Light and nimble.</summary>
        public static readonly VehicleTuning Atv = new(19f, 5f, 5.2f, 6.0f, 56f, 7.5f);
        /// <summary>Built for snow: the quickest, with a tail that likes to slide.</summary>
        public static readonly VehicleTuning Snowmobile = new(26f, 4f, 6.8f, 6.2f, 52f, 5.0f);
        /// <summary>Slow beside an engine, but sure-footed and quick to turn.</summary>
        public static readonly VehicleTuning Horse = new(11.5f, 1.8f, 5.2f, 8f, 70f, 22f);
        public static VehicleTuning For(MoveKind kind) =>
            kind == MoveKind.Car ? Car : kind == MoveKind.Snowmobile ? Snowmobile : kind == MoveKind.Horse ? Horse : Atv;

        /// <summary>Faster flat out, but heavier: slower to pull away and wider turns.</summary>
        public static readonly VehicleTuning Car = new(23f, 6f, 4.0f, 4.8f, 40f, 5.5f);
    }

    /// <summary>Arcade vehicle maths. No scene needed. Negative speed means reversing.</summary>
    public static class VehiclePhysics
    {
        const float ReverseEngine = 4f, ParkingSpeed = 1.5f, RollingDrag = 1.2f;
        const float BrakeGrip = 9.81f * 0.58f;      // all the locked brake can hold: about 35 degrees

        /// <param name="slopeAccel">Gravity along the direction the vehicle faces: negative uphill.</param>
        /// <param name="kind">Which machine, for how it copes with a climb.</param>
        public static float StepSpeed(in VehicleTuning v, float speed, float throttle, float slopeAccel, float dt, MoveKind kind = MoveKind.Atv)
        {
            // The steeper the snow, the less speed the machine can hold; past its limit the
            // wheels or the track only spin, and it slides back.
            float climbing = throttle > 0f && slopeAccel < 0f ? Mathf.Asin(Mathf.Clamp(-slopeAccel / 9.81f, 0f, 1f)) * Mathf.Rad2Deg
                           : throttle < 0f && slopeAccel > 0f && speed <= 0f ? Mathf.Asin(Mathf.Clamp(slopeAccel / 9.81f, 0f, 1f)) * Mathf.Rad2Deg : 0f;
            float pace = Uphill.PaceKept(kind, climbing);
            bool spinning = climbing > Uphill.Steepest(kind);
            // With no throttle at walking pace the parking brake holds up to static snow grip (~22 deg car, ~28 deg ATV/snowmobile).
            float holdSin = kind == MoveKind.Car ? 0.38f : 0.48f;
            if (Mathf.Approximately(throttle, 0f) && Mathf.Abs(speed) < ParkingSpeed && Mathf.Abs(slopeAccel) < 9.81f * holdSin)
                return Mathf.MoveTowards(speed, 0f, v.Brake * dt);

            if (throttle > 0f)
            {
                if (speed < -0.5f) speed = Mathf.MoveTowards(speed, 0f, v.Brake * dt);
                else if (!spinning)
                {
                    float top = v.MaxSpeed * pace;
                    // The engine gives what the climb takes, and a bit more until it reaches the speed it can hold.
                    if (speed < top) speed += (v.Engine * throttle + Mathf.Max(0f, -slopeAccel)) * dt;
                    else if (climbing > 4f) speed = Mathf.MoveTowards(speed, top, (v.Engine + 3f) * dt);
                }
            }
            else if (throttle < 0f)
            {
                // Steeper than the brake can hold, it only slows the slide down the hill.
                if (speed > 0f && slopeAccel >= BrakeGrip)
                    speed = Mathf.MoveTowards(speed, 0f, (BrakeGrip - RollingDrag) * -throttle * dt);
                else if (speed > 0.5f) speed = Mathf.MoveTowards(speed, 0f, v.Brake * -throttle * dt);
                else if (!spinning && speed > -v.MaxReverse * pace)
                {
                    speed += ReverseEngine * throttle * dt;
                    // Holding the brake holds against creep only as far as it grips.
                    if (speed + slopeAccel * dt > 0f && speed <= 0.5f && slopeAccel < BrakeGrip)
                        return Mathf.MoveTowards(speed, 0f, v.Brake * -throttle * dt);
                }
            }

            speed = Mathf.MoveTowards(speed, 0f, (RollingDrag + 0.003f * speed * speed) * dt);
            speed += slopeAccel * dt;
            // Downhill adds only a little: engine braking (or the horse's own sense) holds it there.
            float limit = (speed >= 0f ? v.MaxSpeed : v.MaxReverse) * 1.15f;
            if (Mathf.Abs(speed) > limit) speed = Mathf.MoveTowards(speed, Mathf.Sign(speed) * limit, (Mathf.Abs(slopeAccel) + 4f) * dt);
            return speed;
        }

        /// <summary>A vehicle only turns while rolling, and turns the other way in reverse.</summary>
        public static float TurnRate(in VehicleTuning v, float speed, float steer) =>
            steer * v.TurnRate * Mathf.Clamp(speed / 4f, -1f, 1f)
            * Mathf.Lerp(1f, 0.55f, Mathf.InverseLerp(5f, v.MaxSpeed, Mathf.Abs(speed)));
    }
}
