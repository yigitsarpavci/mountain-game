using UnityEngine;

namespace Mountain
{
    /// <summary>
    /// What a vehicle's body does when it strikes something or comes down hard: it pitches,
    /// rolls and is knocked round, according to where and how fast it was hit. Pure maths.
    /// </summary>
    public struct VehicleJolt
    {
        const float Stiffness = 130f, Damping = 8f, Most = 22f;

        public float Pitch, Roll;       // deg: positive = nose down, positive = right side up
        float pitchSpeed, rollSpeed, yawSpeed;

        /// <param name="away">Out of what was hit, in the vehicle's own space.</param>
        /// <param name="side">How far right of the middle it struck, m.</param>
        /// <param name="chance">0..1: no two knocks are quite alike.</param>
        public void Hit(Vector3 away, float speed, float side, float chance)
        {
            float hard = Mathf.Min(speed, 20f), vary = 0.75f + chance * 0.5f;
            pitchSpeed += -away.z * hard * 11f * vary;      // stopped at the front, the nose digs in
            rollSpeed += -away.x * hard * 13f * (1.5f - chance * 0.6f);
            rollSpeed += Mathf.Clamp(side, -1f, 1f) * hard * 5f;
            // Caught on one corner, it swings round that corner.
            float corner = Mathf.Abs(side) > 0.08f ? Mathf.Sign(side) : chance < 0.5f ? -1f : 1f;
            yawSpeed += corner * hard * (4f + 9f * chance) * Mathf.Max(0.25f, -away.z);
        }

        /// <param name="tilt">-1..1, how far across a slope it came down.</param>
        public void Land(float impact, float tilt, float chance)
        {
            float hard = Mathf.Min(impact, 16f);
            pitchSpeed += hard * (chance < 0.35f ? -7f : 9f) * (0.6f + chance);
            rollSpeed += hard * (tilt * 14f + (chance - 0.5f) * 8f);
        }

        /// <summary>Moves on a step and returns how far the vehicle was knocked round, degrees.</summary>
        public float Step(float dt)
        {
            pitchSpeed += (-Pitch * Stiffness - pitchSpeed * Damping) * dt;
            rollSpeed += (-Roll * Stiffness - rollSpeed * Damping) * dt;
            Pitch = Mathf.Clamp(Pitch + pitchSpeed * dt, -Most, Most);
            Roll = Mathf.Clamp(Roll + rollSpeed * dt, -Most, Most);
            float turned = yawSpeed * dt;
            yawSpeed *= Mathf.Exp(-4.5f * dt);
            return turned;
        }
    }
}
