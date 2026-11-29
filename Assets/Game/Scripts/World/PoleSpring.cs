using UnityEngine;

namespace Mountain
{
    /// <summary>
    /// How a flexible pole moves: shoved over quickly while touched, then springing back
    /// upright with a small wobble. No scene needed.
    /// </summary>
    public struct PoleSpring
    {
        public const float BentAngle = 68f;

        public float Angle;         // degrees from upright
        public float Velocity;      // degrees per second

        public void Step(bool pushed, float dt)
        {
            // Stiff and fully damped while being pushed; looser afterwards so it wobbles.
            float target = pushed ? BentAngle : 0f;
            float stiffness = pushed ? 600f : 90f;
            float damping = pushed ? 45f : 7f;

            // Small fixed sub-steps keep the spring stable at low frame rates.
            for (float left = Mathf.Min(dt, 0.1f); left > 0f; left -= 0.005f)
            {
                float h = Mathf.Min(left, 0.005f);
                Velocity += ((target - Angle) * stiffness - Velocity * damping) * h;
                Angle += Velocity * h;
            }
        }

        public bool AtRest => Mathf.Abs(Angle) < 0.05f && Mathf.Abs(Velocity) < 0.5f;

        /// <summary>
        /// Ground distance from a pole to the path moved since the last frame, so a fast
        /// rider cannot skip past a pole between two frames.
        /// </summary>
        public static float DistanceToPath(Vector3 pole, Vector3 from, Vector3 to)
        {
            Vector2 p = new(pole.x, pole.z), a = new(from.x, from.z), b = new(to.x, to.z);
            var ab = b - a;
            float t = ab.sqrMagnitude > 1e-8f ? Mathf.Clamp01(Vector2.Dot(p - a, ab) / ab.sqrMagnitude) : 0f;
            return Vector2.Distance(p, a + ab * t);
        }
    }
}
