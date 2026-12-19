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
        public const float MostBank = 78f;                          // deg
        public const float SafeLanding = 17f;
        // Rocket wing: a small motor on the back that pushes along the flight path for a good while.
        public const float RocketPush = 30f;                        // m/s^2
        public const float RocketSeconds = 50f;                     // a full tank, refilled on the ground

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
        /// The turn a banked suit carves, unlike the canopy's wide sweep: up to this many degrees a second, held back only by the
        /// side pull a body can stand, so a slow suit turns tighter than a fast one. Pulling (S) tightens it. It costs speed.
        /// </summary>
        public const float TurnRate = 135f;
        public const float SidePull = 72f;                          // m/s^2, about 7 g

        public static float TurnRateAt(float speed, float bank, float pull = 0f)
        {
            float lean = Mathf.Sin(Mathf.Clamp(bank, -MostBank, MostBank) * Mathf.Deg2Rad) / Mathf.Sin(MostBank * Mathf.Deg2Rad);
            float most = Mathf.Min(TurnRate, SidePull / Mathf.Max(speed, 1f) * Mathf.Rad2Deg);
            return lean * most * (1f + 0.3f * Mathf.Clamp01(pull));
        }

        public static Vector3 Turn(Vector3 velocity, float bank, float dt, Vector3 wind = default, float pull = 0f)
        {
            var air = velocity - wind;
            float rate = TurnRateAt(air.magnitude, bank, pull);
            if (Mathf.Abs(rate) < 0.5f) return velocity;
            var turned = Quaternion.AngleAxis(rate * dt, Vector3.up) * air;
            return wind + turned * (1f - 0.13f * Mathf.Abs(rate) / TurnRate * dt);
        }

        /// <summary>The steepest dive and zoom the body can be pointed into, degrees of flight path.</summary>
        public const float SteepestDive = -72f, SteepestClimb = 42f;

        /// <summary>
        /// The nose: W points the flight path down, S pulls it up, at once rather than waiting for lift to bend it. It only
        /// turns the flow, so a climb is paid for with the speed a dive earned. Let go, the suit finds its own glide.
        /// </summary>
        public static Vector3 Nose(Vector3 velocity, float pitch, float dt, Vector3 wind = default)
        {
            var air = velocity - wind;
            float speed = air.magnitude;
            var level = Vector3.Cross(Vector3.up, air);
            if (Mathf.Abs(pitch) < 0.02f || speed < 3f || level.sqrMagnitude < 1e-3f) return velocity;
            float path = Mathf.Asin(Mathf.Clamp(air.y / speed, -1f, 1f)) * Mathf.Rad2Deg;
            float left = pitch > 0f ? path - SteepestDive : SteepestClimb - path;       // degrees still to go
            if (left <= 0f) return velocity;
            float rate = Mathf.Min(85f, 48f / speed * Mathf.Rad2Deg) * Mathf.InverseLerp(6f, 24f, speed) * Mathf.Clamp01(left / 18f);
            return wind + Quaternion.AngleAxis(pitch * rate * dt, level.normalized) * air;
        }

        /// <summary>The body rolling toward a bank: a quick, damped throw of the arms with a little weight in it.</summary>
        public static void Roll(ref float bank, ref float rate, float wanted, float dt)
        {
            const float Stiff = 95f, Damp = 17.5f;
            // Two small steps, steady at any frame length the game runs at.
            for (int i = 0; i < 2; i++)
            {
                rate += ((wanted - bank) * Stiff - rate * Damp) * dt * 0.5f;
                rate = Mathf.Clamp(rate, -420f, 420f);
                bank = Mathf.Clamp(bank + rate * dt * 0.5f, -MostBank - 6f, MostBank + 6f);
            }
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
            float b = Mathf.Clamp(bank, -MostBank, MostBank) * 0.72f * Mathf.Deg2Rad;     // the legs' wing keeps some lift under a steep bank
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
