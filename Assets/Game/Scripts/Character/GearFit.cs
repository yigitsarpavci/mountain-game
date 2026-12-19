using UnityEngine;

namespace Mountain
{
    /// <summary>
    /// Numbers the modelled rider gear (Tools/Blender/rider_gear.py) is fitted with. The editor
    /// bakes them into the meshes (CharacterBuilder) and RiderAnimator reads them at run time,
    /// so both sides always agree.
    /// </summary>
    public static class GearFit
    {
        /// <summary>
        /// Degrees a glove is turned about its forearm so the palm curls inward and the grip's
        /// axis (the model's x) runs along the pole, not across the arm.
        /// </summary>
        public const float GloveRoll = 90f;

        /// <summary>
        /// Where the pole's grip centre lies in a glove's own space once rolled (m). The glove
        /// model has it at (0, -0.072, +0.036) before the roll.
        /// </summary>
        public static Vector3 GripInGlove(bool left) =>
            left ? new Vector3(0.036f, -0.072f, 0f) : new Vector3(-0.036f, -0.072f, 0f);

        /// <summary>
        /// Degrees to turn a glove (orientation <paramref name="rot"/>, in the body's space) about its
        /// own forearm so the fist's axis, its local z, runs along <paramref name="axis"/> (the way the
        /// pole points). Folded to +-90 so the fist never turns right round, and faded out as the axis
        /// nears the forearm itself, where the turn means nothing.
        /// </summary>
        public static float GripRoll(Quaternion rot, Vector3 axis)
        {
            if (axis.sqrMagnitude < 1e-8f) return 0f;
            var local = Quaternion.Inverse(rot) * axis.normalized;
            float flat = Mathf.Sqrt(local.x * local.x + local.z * local.z);
            if (flat < 1e-3f) return 0f;
            float roll = Mathf.Atan2(local.x, local.z) * Mathf.Rad2Deg;
            if (roll > 90f) roll -= 180f; else if (roll < -90f) roll += 180f;
            return roll * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.12f, 0.45f, flat));
        }

        /// <summary>The modelled pole is 1.20 m; the game's poles are PoleLength, so it is squeezed to fit.</summary>
        public const float ModelPoleLength = 1.20f;

        /// <summary>A ski pole is drawn in a stretched unit cylinder: its width (x and z) in m.</summary>
        public const float PoleWidth = 0.025f;

        /// <summary>How far the modelled binding is sunk into the deck so the boot sole meets its pads (m).</summary>
        public const float BindingSink = 0.014f;

        /// <summary>The scale RiderAnimator.Bone gives a pole of the game's length.</summary>
        public static float PoleHalfHeight => RiderPoser.PoleLength * 0.5f + PoleWidth * 0.15f;

        /// <summary>
        /// Takes a point of the pole model (origin at the grip, shaft down -y, 1.20 m) into the
        /// unit space a pole is drawn in: grip at the hand (-1), tip at +1, tip toward +y.
        /// </summary>
        public static Matrix4x4 PoleToBone()
        {
            float squeeze = RiderPoser.PoleLength / ModelPoleLength;
            return Matrix4x4.Scale(new Vector3(1f / PoleWidth, 1f / PoleHalfHeight, 1f / PoleWidth))
                   * Matrix4x4.Translate(new Vector3(0f, -RiderPoser.PoleLength * 0.5f, 0f))
                   * Matrix4x4.Scale(new Vector3(1f, -squeeze, -1f));
        }
    }
}
