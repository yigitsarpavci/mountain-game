using UnityEngine;

namespace Mountain
{
    /// <summary>A flag or piste marker that leans away when the rider goes through it.</summary>
    public class BendablePole : MonoBehaviour
    {
        const float HitRadius = 0.65f, ReleaseRadius = 1.1f, Height = 2f, HoldTime = 0.18f;

        static AudioClip[] hitSounds;
        static AudioSource voice;

        PoleSpring spring;
        Quaternion upright;
        Vector3 axis = Vector3.right;
        bool prepared;
        float hold, hard = 1f, twist;
        bool touching;

        public float BendAngle => spring.Angle;
        public bool Resting => !touching && spring.AtRest;

        /// <summary>A short dry "thwack": a burst of noise and a low knock, fading quickly.</summary>
        static AudioClip[] MakeHitSounds() => new[]
        {
            SoundKit.Knock("PoleHit 1", 11, 0.17f, 0.8f, 60f, 190f, 32f, 0.5f),
            SoundKit.Knock("PoleHit 2", 12, 0.15f, 0.65f, 70f, 236f, 40f, 0.45f),
            SoundKit.Knock("PoleHit 3", 13, 0.2f, 0.9f, 52f, 158f, 28f, 0.55f)
        };

        /// <summary>One voice for every pole, moved to whichever is struck, never twice at the same pitch.</summary>
        static void Thwack(Vector3 at, float volume)
        {
            if (!Application.isPlaying) return;
            if (!voice)
            {
                voice = new GameObject("Pole Hits").AddComponent<AudioSource>();
                voice.playOnAwake = false;
                voice.spatialBlend = 1f;
            }
            voice.transform.position = at;
            voice.pitch = Random.Range(0.86f, 1.16f);
            voice.PlayOneShot(hitSounds[Random.Range(0, hitSounds.Length)], volume);
        }

        /// <summary>How far over a blow lays a pole, as a share of the full bend: a brush barely tips it.</summary>
        public static float Force(float speed) => Mathf.Lerp(0.45f, 1.12f, Mathf.InverseLerp(0.5f, 16f, speed));

        /// <summary>Called by the field while the rider is near or the pole is still moving.</summary>
        public void Tick(Vector3 now, Vector3 previous, Vector3 riderVelocity, float dt)
        {
            if (!prepared)
            {
                prepared = true;
                upright = transform.rotation;
                if (hitSounds == null || !hitSounds[0]) hitSounds = MakeHitSounds();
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
                // Never struck quite square, so it does not fall quite straight.
                axis = Quaternion.Euler(0f, Random.Range(-16f, 16f), 0f) * Vector3.Cross(Vector3.up, push.normalized);
                hard = Force(push.magnitude);
                twist = Random.Range(-22f, 22f) * hard;
                hold = HoldTime;
                Thwack(transform.position, Mathf.Clamp(push.magnitude / 12f, 0.25f, 1f));
            }
            touching = hit;
            hold -= dt;

            bool pushed = hit || hold > 0f;     // even a very quick touch lays the pole over
            if (!pushed && spring.AtRest) return;

            spring.Step(pushed, dt);
            float over = spring.Angle * hard;
            transform.rotation = Quaternion.AngleAxis(over, axis) * upright
                                 * Quaternion.Euler(0f, twist * over / PoleSpring.BentAngle, 0f);
        }
    }
}
