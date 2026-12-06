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
        /// Energy kept when edges redirect sideways motion. Engaged, clean carving holds nearly
        /// all of its speed; skidding wide or washing out flat loses far more.
        /// </summary>
        public static float SlipRetention(SkiSettings s, float slip, float edge, float speed)
        {
            float absSlip = Mathf.Abs(slip);
            float ratio = absSlip / Mathf.Max(speed, 3f);
            float skid = Mathf.Max(Mathf.InverseLerp(s.carveSlip, s.skidSlip, absSlip),
                                   Mathf.InverseLerp(0.10f, 0.38f, ratio));
            float engaged = Mathf.InverseLerp(0.2f, 0.85f, Mathf.Abs(edge)) * (1f - skid);
            float carve = Mathf.Lerp(s.carveRetention, 0.96f, engaged);
            return Mathf.Lerp(carve, s.skidRetention, skid);
        }

        /// <summary>Extra scraping deceleration when skidding sideways beyond a clean carve, m/s^2.</summary>
        public static float SkidDeceleration(SkiSettings s, float slipSpeed, float edge, float speed)
        {
            float excess = Mathf.Max(0f, Mathf.Abs(slipSpeed) - s.carveSlip);
            if (excess <= 0f) return 0f;
            float skid = Mathf.Clamp01(excess / Mathf.Max(0.5f, s.skidSlip - s.carveSlip));
            float flatFactor = Mathf.Lerp(1.15f, 0.85f, Mathf.Clamp01(Mathf.Abs(edge)));
            return skid * Mathf.InverseLerp(2f, 14f, speed) * 2.1f * flatFactor;
        }

        /// <summary>
        /// Subtle ski flutter (deg/s yaw oscillation) at very high speed on flat bases.
        /// Setting an edge settles the skis at once; ice amplifies the chatter slightly.
        /// </summary>
        public static float SpeedWobble(float speed, float edge, float time, float ice = 0f)
        {
            float high = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(20f, 34f, speed));
            if (high <= 0f) return 0f;
            float flat = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.08f, 0.35f, Mathf.Abs(edge)));
            if (flat <= 0f) return 0f;
            float wave = Mathf.Sin(time * 13.7f) * 0.65f + Mathf.Sin(time * 21.3f + 1.1f) * 0.35f;
            return wave * high * flat * (1f + 0.35f * Mathf.Clamp01(ice)) * 4.5f;
        }

        /// <summary>How well the skis are planing on top of deep powder, 0 (sunk) .. 1 (floating).</summary>
        public static float PowderFloat(float speed, float powder) =>
            Mathf.Clamp01(powder) * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(5f, 17f, speed));

        /// <summary>Powder friction multiplier: boggy when slow, eased once the skis rise onto plane.</summary>
        public static float PowderDragScale(float speed, float powder)
        {
            float p = Mathf.Clamp01(powder);
            return 1f + p * Mathf.Lerp(0.65f, 0.24f, PowderFloat(speed, p));
        }

        /// <summary>Multiplier on powder plough resistance: planing speed sheds some of the snow pushback.</summary>
        public static float PowderPloughScale(float speed, float powder) =>
            1f - 0.42f * PowderFloat(speed, powder);

        /// <summary>
        /// Jump speed with timed takeoff pop: springing off a rising lip or out of loaded leg
        /// compression / crouch adds crisp lift; a flat upright hop keeps base jump speed.
        /// </summary>
        public static float JumpPopSpeed(SkiSettings s, float upwardSpeed, float legCompression, float tuck)
        {
            if (s.jumpSpeed <= 0f) return 0f;
            float lip = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.6f, 5.5f, upwardSpeed));
            float preload = Mathf.Max(Mathf.InverseLerp(0.02f, 0.16f, legCompression),
                                      Mathf.Clamp01(tuck) * 0.65f);
            float boost = 1f + lip * 0.26f + preload * 0.12f;
            return s.jumpSpeed * Mathf.Min(boost, 1.35f);
        }

        /// <summary>
        /// Speed scrubbed along the snow on landing (m/s). Aligned touchdowns on a steep hill
        /// keep their speed; hard flat hits and crooked angles dig in and cost momentum, with
        /// soft powder cushioning part of the vertical drop.
        /// </summary>
        public static float LandingSpeedLoss(SkiSettings s, float impact, float misalignment, float speed, float softSnow = 0f)
        {
            float cushion = 1f - 0.25f * Mathf.Clamp01(softSnow);
            float dropLoss = Mathf.Clamp(impact - 1.5f, 0f, 12f) * 0.14f * cushion;
            float badAngle = Mathf.InverseLerp(12f, Mathf.Max(20f, s.crashAngle), Mathf.Abs(misalignment));
            float angleLoss = Mathf.Max(0f, speed) * badAngle * badAngle * 0.28f;
            return Mathf.Min(Mathf.Max(0f, speed), dropLoss + angleLoss);
        }

        /// <summary>Effective impact load driving leg compression and body shock on landing.</summary>
        public static float LandingImpactLoad(float impact, float misalignment, float speed)
        {
            float badAngle = Mathf.InverseLerp(12f, 55f, Mathf.Abs(misalignment));
            float fast = Mathf.InverseLerp(4f, 20f, speed);
            return Mathf.Clamp(Mathf.Max(0f, impact) + badAngle * fast * 4.5f, 0f, 12f);
        }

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
