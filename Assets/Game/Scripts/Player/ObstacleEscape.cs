using UnityEngine;

namespace Mountain
{
    /// <summary>
    /// Getting clear of a tree or a rock. Standing nose to a trunk on a steep slope a horse would neither go
    /// on nor back off, and the hollow round the trunk drew it in again. After a moment of trying to get away
    /// the rider is walked round the side of what is in the way.
    /// </summary>
    public struct ObstacleEscape
    {
        public const float Patience = 0.45f, Lasts = 1.1f, Speed = 2.4f;
        const float Stopped = 0.7f;         // m/s; slower than this is not getting anywhere

        Vector3 away;
        float sinceTouch, trying, going, side;

        /// <summary>True while the rider is being taken round.</summary>
        public bool Active => going > 0f;

        /// <summary>Something solid is being leaned on: which way is off it.</summary>
        public void Touch(Vector3 normal)
        {
            normal.y = 0f;
            if (normal.sqrMagnitude < 0.04f) return;
            normal.Normalize();
            // Between two trunks, off both of them.
            away = sinceTouch < 0.1f && (away + normal).sqrMagnitude > 0.1f ? (away * 2f + normal).normalized : normal;
            sinceTouch = 0f;
        }

        /// <param name="wants">The rider is pressing some way to go.</param>
        /// <param name="back">They are pressing backwards.</param>
        /// <returns>The velocity to take over the ground, or zero when nothing is in the way.</returns>
        public Vector3 Step(bool wants, bool back, float steer, float flatSpeed, Vector3 facing, float dt)
        {
            sinceTouch += dt;
            if (going > 0f)
            {
                going -= dt;
                // Off the trunk first, then along past it.
                float off = going > Lasts * 0.6f ? 1f : 0.35f;
                var past = Vector3.Cross(Vector3.up, away) * side;
                return ((away * off + past * (back ? 0.15f : 0.9f)).normalized) * Speed;
            }
            bool held = wants && sinceTouch < 0.25f && flatSpeed < Stopped;
            trying = held ? trying + dt : Mathf.Max(0f, trying - dt * 2f);
            if (trying < Patience) return Vector3.zero;
            trying = 0f;
            going = Lasts;
            var across = Vector3.Cross(Vector3.up, away);
            // Round the side being steered to, or else the one already faced.
            var right = Vector3.Cross(Vector3.up, facing);
            float lean = Mathf.Abs(steer) > 0.2f ? Vector3.Dot(right * steer, across) : Vector3.Dot(facing, across);
            side = lean >= 0f ? 1f : -1f;
            return away * Speed;
        }

        public void Reset() => this = new ObstacleEscape { sinceTouch = 1f };
    }
}
