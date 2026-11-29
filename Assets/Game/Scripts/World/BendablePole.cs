using UnityEngine;

namespace Mountain
{
    /// <summary>A flag or piste marker that leans away when the rider goes through it.</summary>
    public class BendablePole : MonoBehaviour
    {
        const float HitRadius = 0.65f, ReleaseRadius = 1.1f, Height = 2f, HoldTime = 0.18f;

        static AudioClip hitSound;

        PoleSpring spring;
        Quaternion upright;
        Vector3 axis = Vector3.right;
        bool prepared;
        float hold;
        bool touching;

        public float BendAngle => spring.Angle;
        public bool Resting => !touching && spring.AtRest;

        /// <summary>A short dry "thwack": a burst of noise and a low knock, fading quickly.</summary>
        static AudioClip MakeHitSound()
        {
            const int rate = 22050;
            var data = new float[rate / 6];
            var random = new System.Random(11);
            for (int i = 0; i < data.Length; i++)
            {
                float t = i / (float)rate;
                float noise = (float)random.NextDouble() * 2f - 1f;
                data[i] = noise * Mathf.Exp(-t * 60f) * 0.6f
                          + Mathf.Sin(t * 2f * Mathf.PI * 190f) * Mathf.Exp(-t * 32f) * 0.5f;
            }
            var clip = AudioClip.Create("PoleHit", data.Length, 1, rate, false);
            clip.SetData(data, 0);
            return clip;
        }

        /// <summary>Called by the field while the rider is near or the pole is still moving.</summary>
        public void Tick(Vector3 now, Vector3 previous, Vector3 riderVelocity, float dt)
        {
            if (!prepared)
            {
                prepared = true;
                upright = transform.rotation;
                if (!hitSound) hitSound = MakeHitSound();
            }

            float rise = now.y - transform.position.y;
            float distance = PoleSpring.DistanceToPath(transform.position, previous, now);
            bool level = rise > -1.5f && rise < Height;
            bool hit = level && distance < (touching ? ReleaseRadius : HitRadius);

            if (hit && !touching)
            {
                // Fall away in the direction the rider is travelling.
                var push = Vector3.ProjectOnPlane(riderVelocity, Vector3.up);
                if (push.sqrMagnitude < 0.04f) push = Vector3.ProjectOnPlane(transform.position - now, Vector3.up);
                axis = Vector3.Cross(Vector3.up, push.normalized);
                hold = HoldTime;
                AudioSource.PlayClipAtPoint(hitSound, transform.position, Mathf.Clamp(push.magnitude / 12f, 0.25f, 1f));
            }
            touching = hit;
            hold -= dt;

            bool pushed = hit || hold > 0f;     // even a very quick touch lays the pole over
            if (!pushed && spring.AtRest) return;

            spring.Step(pushed, dt);
            transform.rotation = Quaternion.AngleAxis(spring.Angle, axis) * upright;
        }
    }
}
