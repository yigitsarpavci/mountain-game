using UnityEngine;

namespace Mountain
{
    /// <summary>
    /// A wingsuit flown as a point mass: lift across the air flow, drag along it, gravity.
    /// Numbers as real suits fly: best glide a little under 3 to 1 at about 140 km/h, a dive
    /// steeper and faster, a flare slower and flatter for a moment. Banking turns it.
    /// Pure maths, so it can be tested.
    /// </summary>
    public static class WingsuitPhysics
    {
        // Lift and drag per kilogram: a = Air * v^2 * coefficient.
        public const float Air = 0.0096f;
        const float DragZero = 0.111f, Induced = 0.309f;        // best lift over drag ~2.7 at lift 0.6
        public const float LiftDive = 0.22f, LiftCruise = 0.6f, LiftFlare = 1.05f;
        public const float MostBank = 62f;                          // deg
        public const float SafeLanding = 17f;
        // Rocket wing: a small motor on the back that pushes along the flight path for a few seconds.
        public const float RocketPush = 11f;                        // m/s^2
        public const float RocketSeconds = 7f;                      // a full tank, refilled on the ground

        /// <summary>The rocket's push for one step, along the air flow, while there is fuel.</summary>
        public static Vector3 Rocket(Vector3 velocity, float dt, Vector3 wind = default)
        {
            var air = velocity - wind;
            return air.sqrMagnitude > 0.25f ? air.normalized * (RocketPush * dt) : Vector3.zero;
        }

        /// <summary>
        /// Flaring hard (S) spreads the whole suit as an air brake: it bleeds airspeed along the
        /// flow, so a gentle landing on the snow is possible. Returns the new ground velocity.
        /// </summary>
        public static Vector3 Brake(Vector3 velocity, float flare, float dt, Vector3 wind = default)
        {
            var air = velocity - wind;
            float speed = air.magnitude;
            if (flare <= 0f || speed < 1f) return velocity;
            float slow = Mathf.Min(speed - 1f, (4f + 0.35f * speed) * flare * dt);
            return wind + air - air / speed * slow;
        }

        /// <summary>
        /// The turn a banked suit makes: lying over on a side swings the air velocity round in the
        /// level at up to this many degrees a second, a little speed lost in the turn.
        /// </summary>
        public const float TurnRate = 62f;

        public static Vector3 Turn(Vector3 velocity, float bank, float dt, Vector3 wind = default)
        {
            float lean = Mathf.Clamp(bank / (MostBank * 0.4f), -1f, 1f);   // full turn well before full bank
            if (Mathf.Abs(lean) < 0.01f) return velocity;
            var air = velocity - wind;
            var turned = Quaternion.AngleAxis(lean * TurnRate * dt, Vector3.up) * air;
            return wind + turned * (1f - 0.05f * Mathf.Abs(lean) * dt);
        }

        public static float Lift(float pitch) =>
            pitch >= 0f ? Mathf.Lerp(LiftCruise, LiftDive, pitch) : Mathf.Lerp(LiftCruise, LiftFlare, -pitch);

        public static float GlideRatio(float lift) => lift / (DragZero + Induced * lift * lift);

        /// <summary>
        /// One step. velocity is the body's, wind the air's own motion; pitch -1 (flare, S) .. 1
        /// (dive, W); bank in degrees, positive to the right. Returns the new velocity.
        /// </summary>
        public static Vector3 Step(Vector3 velocity, Vector3 wind, float pitch, float bank, float dt)
        {
            var air = velocity - wind;
            float speed = air.magnitude;
            if (speed < 0.5f) return velocity + Physics.gravity * dt;
            var along = air / speed;
            float lift = Lift(Mathf.Clamp(pitch, -1f, 1f));
            // Lift is square to the flow, tipped over by the bank.
            var level = Vector3.Cross(Vector3.up, along);
            if (level.sqrMagnitude < 1e-4f) level = Vector3.right;
            level.Normalize();                                      // to the right of the flow
            var up = Vector3.Cross(along, level).normalized;        // square to the flow, upward
            float b = Mathf.Clamp(bank, -MostBank, MostBank) * Mathf.Deg2Rad;
            var liftWay = up * Mathf.Cos(b) + level * Mathf.Sin(b);
            float q = Air * speed * speed;
            var accel = liftWay * (q * lift) - along * (q * (DragZero + Induced * lift * lift)) + Physics.gravity;
            return velocity + accel * dt;
        }

        /// <summary>How hard landing at this velocity on ground with this normal is, m/s into and along it.</summary>
        public static bool Survivable(Vector3 velocity, Vector3 normal) =>
            velocity.magnitude < SafeLanding || (Mathf.Abs(Vector3.Dot(velocity, normal)) < 4f && velocity.magnitude < SafeLanding * 1.6f);
    }
}
