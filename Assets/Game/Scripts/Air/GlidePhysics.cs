using UnityEngine;

namespace Mountain
{
    /// <summary>
    /// A small fast wing (speed riding): flying forward, it always sinks. Pulling the toggles
    /// flares it: slower and flatter. Letting it run dives faster. No scene needed.
    /// </summary>
    public static class GlidePhysics
    {
        public const float TurnRate = 48f;      // deg/s
        const float StallSpeed = 7.5f, FlyingSpeed = 10.5f;      // m/s: stalling drops hard, full lift above flying speed

        /// <summary>The forward speed and sinking speed the wing settles toward.</summary>
        public static (float forward, float sink) Trim(float control) =>
            // A speed wing comes down steeply: it must be able to meet a slope that itself
            // drops one metre in three. Diving (the speed bar, W) trades height for speed, about 67 km/h
            // and 8-9 m/s down at full bar; flaring slows but still sinks.
            control >= 0f ? (Mathf.Lerp(14.5f, 18.5f, control), Mathf.Lerp(3.9f, 8.6f, control))
                          : (Mathf.Lerp(14.5f, 8.2f, -control), Mathf.Lerp(3.9f, 2.4f, -control));

        public const float MostBank = 50f;      // deg
        const float LineLength = 2.9f;          // harness to wing, m: sets how fast the rider swings under it

        /// <summary>
        /// A banked wing turns at the rate a coordinated turn gives: g·tan(bank)/speed, in deg/s.
        /// Slow it turns tightly, fast it needs more bank for the same turn.
        /// </summary>
        public static float TurnRateFor(float bankDegrees, float speed) =>
            Mathf.Rad2Deg * Physics.gravity.magnitude * Mathf.Tan(Mathf.Clamp(bankDegrees, -70f, 70f) * Mathf.Deg2Rad) / Mathf.Max(speed, 6f);

        /// <summary>
        /// The rider hangs from the wing like a pendulum. Rolling into a turn, the wing goes
        /// first and the rider swings out after it, overshooting a little; when the wing speeds
        /// up the rider is left behind and swings forward under it again, and the other way
        /// when it slows. Integrates both swings one step.
        /// </summary>
        public static void Swing(ref float bank, ref float bankRate, float wantedBank,
                                 ref float pitch, ref float pitchRate, float alongAcceleration, float dt)
        {
            float omega = Mathf.Sqrt(Physics.gravity.magnitude / LineLength);
            // Roll: the wing banks under the pilot's weight shift and toggle, quickly and with
            // a little overshoot, so it answers the hands at once and then settles.
            float rollOmega = omega * 1.7f;
            bankRate += (rollOmega * rollOmega * (wantedBank - bank) - 2f * 0.62f * rollOmega * bankRate) * dt;
            bank += bankRate * dt;
            // Pitch: a speeding wing leaves the rider behind (feet back, negative), a slowing one
            // lets the feet swing ahead; the swing dies away over a few periods.
            float rest = -Mathf.Atan2(alongAcceleration, Physics.gravity.magnitude) * Mathf.Rad2Deg;
            pitchRate += (omega * omega * (rest - pitch) - 2f * 0.3f * omega * pitchRate) * dt;
            pitch = Mathf.Clamp(pitch + pitchRate * dt, -35f, 35f);
        }

        /// <param name="control">+1 dive .. -1 flare.</param>
        public static Vector3 Step(Vector3 velocity, Vector3 heading, float control, float dt, float bankDegrees = 0f) =>
            Step(velocity, Vector3.zero, heading, control, dt, bankDegrees);

        /// <summary>
        /// One step in moving air: trim, turn rate, stall and sink act on the air velocity
        /// (velocity - wind) and the wind is added back, consistent with the wingsuit.
        /// </summary>
        /// <param name="control">+1 dive .. -1 flare.</param>
        public static Vector3 Step(Vector3 velocity, Vector3 wind, Vector3 heading, float control, float dt, float bankDegrees = 0f)
        {
            control = Mathf.Clamp(control, -1f, 1f);
            var (forward, sink) = Trim(control);
            // Banked, the wing must carry more than the weight: it sinks faster and speeds up (a spiral).
            float load = 1f / Mathf.Max(0.4f, Mathf.Cos(Mathf.Clamp(bankDegrees, -70f, 70f) * Mathf.Deg2Rad));
            sink *= load;
            forward *= Mathf.Sqrt(load);
            var air = velocity - wind;
            var flat = new Vector3(air.x, 0f, air.z);
            var nose = new Vector3(heading.x, 0f, heading.z).normalized;
            // In a turn the wing swings the flight round, bleeding a little speed.
            float along = flat.magnitude;
            if (along > 0.5f) flat = Vector3.RotateTowards(flat, nose * along, Mathf.Max(TurnRate * 1.4f, Mathf.Abs(TurnRateFor(bankDegrees, along)) * 1.2f) * Mathf.Deg2Rad * dt, 0f);
            // Diving trades altitude for speed; flaring brakes; no jet thrust from zero.
            float accel = control > 0f ? Mathf.Lerp(2.2f, 5.5f, control) : control < 0f ? 4.5f : 1.6f;
            if (along < 1f && control <= 0f) accel = 0.5f;
            flat = Vector3.MoveTowards(flat, nose * forward, accel * dt);
            float speed = flat.magnitude;
            // Below stall speed the canopy stalls and drops sharply instead of floating.
            float lift = Mathf.InverseLerp(StallSpeed * 0.65f, FlyingSpeed, speed);
            float targetSink = speed < StallSpeed ? Mathf.Lerp(8.8f, sink, Mathf.InverseLerp(4f, StallSpeed, speed)) : sink;
            // Always toward that sink: gravity takes it there when stalled, and a fall faster
            // than it is checked too, if only gently with little air over the wing.
            float response = Mathf.Lerp(air.y > -targetSink ? 9.81f : 5f, 11f, lift);
            float vertical = Mathf.MoveTowards(air.y, -targetSink, response * dt);
            return new Vector3(flat.x, vertical, flat.z) + wind;
        }
    }
}
