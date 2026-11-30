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
            // drops one metre in three. Diving trades height for speed; flaring slows but still sinks.
            control >= 0f ? (Mathf.Lerp(14.5f, 22f, control), Mathf.Lerp(4.8f, 11.5f, control))
                          : (Mathf.Lerp(14.5f, 8.2f, -control), Mathf.Lerp(4.8f, 2.5f, -control));

        /// <param name="control">+1 dive .. -1 flare.</param>
        public static Vector3 Step(Vector3 velocity, Vector3 heading, float control, float dt)
        {
            control = Mathf.Clamp(control, -1f, 1f);
            var (forward, sink) = Trim(control);
            var flat = new Vector3(velocity.x, 0f, velocity.z);
            var nose = new Vector3(heading.x, 0f, heading.z).normalized;
            // In a turn the wing swings the flight round, bleeding a little speed.
            float along = flat.magnitude;
            if (along > 0.5f) flat = Vector3.RotateTowards(flat, nose * along, TurnRate * 1.4f * Mathf.Deg2Rad * dt, 0f);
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
            float response = Mathf.Lerp(velocity.y > -targetSink ? 9.81f : 5f, 11f, lift);
            float vertical = Mathf.MoveTowards(velocity.y, -targetSink, response * dt);
            return new Vector3(flat.x, vertical, flat.z);
        }
    }
}
