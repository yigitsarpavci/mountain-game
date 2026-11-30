using UnityEngine;

namespace Mountain
{
    /// <summary>
    /// Pure ski maths: no scene, no components, so it can be unit tested.
    /// Velocities are expressed along the skis: x = sideways, y = forward.
    /// Gravity is not here; Unity's physics engine applies it.
    /// </summary>
    public static class SkiPhysics
    {
        /// <summary>How fast a spin gets going or stops in the air, deg/s per second.</summary>
        public const float AirSpinEase = 900f;

        /// <summary>
        /// Edges resist sideways motion. Part of the removed sideways energy turns into
        /// forward speed (carving). Total speed never increases because retention is at most 1.
        /// </summary>
        public static Vector2 ApplyEdgeGrip(Vector2 v, float grip, float retention, float dt)
        {
            float side = Mathf.MoveTowards(v.x, 0f, grip * dt);
            float freed = v.x * v.x - side * side;
            float forward = Mathf.Sqrt(v.y * v.y + freed * Mathf.Clamp01(retention));
            // Skis can run backwards too; keep the direction they were already going.
            return new Vector2(side, v.y < 0f ? -forward : forward);
        }

        /// <summary>Share of full grip: some even on flat skis, all of it once they are on edge.</summary>
        public static float EdgeBite(float edge) => Mathf.Lerp(0.5f, 1f, Mathf.Clamp01(Mathf.Abs(edge) * 1.6f));

        /// <summary>How much of a stop is a sideways hockey stop (1) rather than a plough (0).</summary>
        public static float HockeyShare(float speed) => Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(2f, 5.5f, speed));

        /// <summary>
        /// Braking force builds with how far the edges are set, and bites harder at speed
        /// where the skis throw more snow.
        /// </summary>
        public static float BrakeDeceleration(SkiSettings s, float amount, float speed) =>
            amount * amount * (s.brakeDecel * 0.65f + Mathf.Min(speed, 22f) * 0.2f);

        /// <summary>Snow friction, braking and air drag. Slows toward zero, never reverses.</summary>
        public static float ApplyResistance(float speed, float friction, float normalAccel,
                                            float drag, float brake, float dt)
        {
            float decel = friction * normalAccel + drag * speed * speed + brake;
            return Mathf.MoveTowards(speed, 0f, decel * dt);
        }

        public static float TurnRate(SkiSettings s, float speed) =>
            Mathf.Lerp(s.turnRateSlow, s.turnRateFast, Mathf.InverseLerp(0f, s.fastSpeed, speed));

        /// <summary>The edges tip in gradually and flatten faster than they engage.</summary>
        public static float UpdateEdge(float edge, float steer, float engageRate, float releaseRate, float dt)
        {
            bool engaging = Mathf.Abs(steer) > Mathf.Abs(edge) && edge * steer >= 0f;
            return Mathf.MoveTowards(edge, steer, (engaging ? engageRate : releaseRate) * dt);
        }

        /// <summary>A clean carve keeps its speed; the more the skis skid, the more is lost.</summary>
        public static float SlipRetention(SkiSettings s, float slip) =>
            Mathf.Lerp(s.carveRetention, s.skidRetention,
                       Mathf.InverseLerp(s.carveSlip, s.skidSlip, Mathf.Abs(slip)));

        /// <summary>
        /// Turn rate on the snow. A carving ski can only turn as tightly as its edges can
        /// hold, so the faster you go the wider the arc. Braking breaks the skis loose and
        /// allows the full (skidding) turn rate.
        /// </summary>
        public static float GroundTurnRate(SkiSettings s, float speed, bool skidding)
        {
            float free = TurnRate(s, speed);
            // A stopped sled cannot spin in place.
            if (s.jumpSpeed <= 0f)
            {
                // At speed its runners hold no tighter an arc than they can.
                if (!skidding && speed >= 1.5f) return Mathf.Min(free, s.carveAccel / speed * Mathf.Rad2Deg);
                return free * Mathf.InverseLerp(0.2f, 1.5f, speed);
            }
            if (skidding) return free * Mathf.Lerp(0.35f, 1f, Mathf.InverseLerp(0.1f, 1.8f, speed));
            if (speed < 1.8f) return Mathf.Lerp(32f, free, Mathf.InverseLerp(0.1f, 1.8f, speed));
            return Mathf.Min(free, s.carveAccel / speed * Mathf.Rad2Deg);
        }

        /// <summary>How far the body leans into a turn, in degrees (positive = to the right).</summary>
        public static float LeanAngle(float speed, float yawRateDeg, float maxLean) =>
            Mathf.Clamp(Mathf.Atan(speed * yawRateDeg * Mathf.Deg2Rad / 9.81f) * Mathf.Rad2Deg, -maxLean, maxLean);

        /// <summary>
        /// Angle between where the skis point and where the rider is travelling, 0..90.
        /// Landing backwards counts as aligned.
        /// </summary>
        public static float Misalignment(Vector3 skiForward, Vector3 velocity)
        {
            var a = Vector3.ProjectOnPlane(skiForward, Vector3.up);
            var b = Vector3.ProjectOnPlane(velocity, Vector3.up);
            if (a.sqrMagnitude < 1e-4f || b.sqrMagnitude < 1e-4f) return 0f;
            float angle = Vector3.Angle(a, b);
            return Mathf.Min(angle, 180f - angle);
        }

        public const float HopSpinRate = 70f;       // deg/s you can turn the skis on a little unplanned hop
        public const float HopAirTime = 0.8f;       // s: shorter than this, an unplanned lift-off is only a hop

        /// <summary>
        /// How fast the body can spin in the air. A real jump can be wound up; skimming off a
        /// bump with a key held for turning must not swing the skis sideways.
        /// </summary>
        public static float AirTurnRate(SkiSettings s, bool jumped) => jumped ? s.airSpinRate : HopSpinRate;

        /// <summary>Coming down from a bump you never meant to jump forgives far more than a jump does.</summary>
        public static bool IsCrashLanding(SkiSettings s, float misalignment, float speed, float impact, bool jumped, float airTime)
        {
            if (jumped || airTime >= HopAirTime) return IsCrashLanding(s, misalignment, speed, impact);
            return impact > s.crashImpact || (speed > 6f && misalignment > Mathf.Max(s.crashAngle, 75f));
        }

        public static bool IsCrashLanding(SkiSettings s, float misalignment, float speed, float impact) =>
            impact > s.crashImpact || (speed > 6f && misalignment > s.crashAngle);
    }
}
