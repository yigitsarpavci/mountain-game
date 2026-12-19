using UnityEngine;

namespace Mountain
{
    /// <summary>
    /// Cigarette smoke: a thin thread curling up from the lit tip, and a soft cloud breathed
    /// out after each drag. Its own particles: smoke is light, spreads as it rises, slows in
    /// the air and drifts with the wind, which is nothing like thrown snow.
    /// </summary>
    [DefaultExecutionOrder(55)]
    public class SmokeEffects : MonoBehaviour
    {
        public RiderMotor motor;
        public Material material;

        ParticleSystem thread, cloud;
        RiderAnimator animator;
        float lastSip, breath, due, puffDue;
        float deep = 1f, aside;     // each breath out is its own: how full, and which way it goes

        void Start()
        {
            animator = GetComponent<RiderAnimator>();
            thread = Make("Smoke Thread", 300, 2.4f, 4.5f, 0.1f);
            cloud = Make("Smoke Breath", 300, 1.5f, 6f, 0.28f);
        }

        ParticleSystem Make(string name, int count, float drag, float growth, float turbulence)
        {
            var particles = ParticleFactory.Create(name, transform, material, count, 0f, ParticleSystemSimulationSpace.World);

            var size = particles.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(growth, new AnimationCurve(new Keyframe(0f, 1f / growth), new Keyframe(1f, 1f)));

            var fade = particles.colorOverLifetime;
            fade.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                             new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.12f), new GradientAlphaKey(0.4f, 0.55f), new GradientAlphaKey(0f, 1f) });
            fade.color = gradient;

            var limit = particles.limitVelocityOverLifetime;
            limit.enabled = true;
            limit.limit = 0.12f;
            limit.dampen = drag * 0.02f;

            var noise = particles.noise;
            noise.enabled = true;
            noise.strength = turbulence;
            noise.frequency = 0.9f;
            noise.scrollSpeed = 0.35f;
            noise.damping = true;
            return particles;
        }

        void LateUpdate()
        {
            if (!motor) return;
            var emote = motor.Emote;
            bool smoking = emote == Emote.Cigarette;
            float sip = smoking ? EmoteInfo.Raise(motor.EmoteTime) : 0f;
            // The breath comes a moment after the hand starts down.
            if (smoking && lastSip > 0.6f && sip <= 0.6f)
            {
                deep = Random.Range(0.6f, 1.35f);
                aside = Random.Range(-0.35f, 0.35f);
                breath = 1.25f + Random.Range(0.1f, 0.5f);
            }
            lastSip = sip;
            if (!animator || animator.props == null) return;

            var wind = motor.Wind * 0.06f;
            int propIndex = (int)emote - 1;
            if (smoking && sip < 0.5f && propIndex >= 0 && propIndex < animator.props.Length && animator.props[propIndex])
            {
                var tip = animator.props[propIndex].TransformPoint(new Vector3(0f, 0f, 0.088f));
                // The thread thickens and thins, and sways as it climbs.
                float curl = Mathf.PerlinNoise(Time.time * 0.8f, 2.4f);
                int count = SnowSprayPhysics.ConsumePending(ref due, 22f + 24f * curl, Time.deltaTime, 12);
                for (int i = 0; i < count; i++)
                    thread.Emit(new ParticleSystem.EmitParams
                    {
                        position = tip + Random.insideUnitSphere * 0.003f,
                        velocity = Vector3.up * Random.Range(0.14f, 0.2f) + wind
                                   + new Vector3(curl - 0.5f, 0f, Mathf.PerlinNoise(2.4f, Time.time * 0.65f) - 0.5f) * 0.08f,
                        startSize = 0.011f,
                        startLifetime = Random.Range(1.1f, 1.8f),
                        startColor = new Color(0.56f, 0.59f, 0.66f, 0.44f)
                    }, 1);
            }

            if (emote == Emote.Marshmallow && motor.Eating <= 0f && motor.Roasted > EmoteInfo.GoldenAt * 1.4f
                && propIndex < animator.props.Length && animator.props[propIndex])
            {
                // Getting too hot: a wisp first, and dark smoke once it has caught.
                float burnt = Mathf.InverseLerp(EmoteInfo.GoldenAt * 1.4f, EmoteInfo.BurningAt + 2f, motor.Roasted);
                int puffsOff = SnowSprayPhysics.ConsumePending(ref due, 8f + 30f * burnt, Time.deltaTime, 8);
                for (int i = 0; i < puffsOff; i++)
                    thread.Emit(new ParticleSystem.EmitParams
                    {
                        position = animator.props[propIndex].position + Random.insideUnitSphere * 0.012f,
                        velocity = Vector3.up * Random.Range(0.2f, 0.34f) + wind + Random.insideUnitSphere * 0.03f,
                        startSize = Mathf.Lerp(0.011f, 0.024f, burnt),
                        startLifetime = Random.Range(1f, 1.7f),
                        startColor = Color.Lerp(new Color(0.6f, 0.62f, 0.67f, 0.35f), new Color(0.2f, 0.19f, 0.19f, 0.55f), burnt)
                    }, 1);
            }

            if (breath <= 0f) return;
            breath -= Time.deltaTime;
            if (breath > 1.25f) return;
            var head = animator.head;
            if (!head) return;
            var mouth = head.TransformPoint(new Vector3(0f, -0.35f, 0.62f));
            var out_ = (head.forward + head.right * aside + Vector3.down * 0.12f).normalized;
            // Strong at first, tailing off as the lungs empty.
            int puffs = SnowSprayPhysics.ConsumePending(ref puffDue, 60f * deep * Mathf.Clamp01(breath), Time.deltaTime, 16);
            for (int i = 0; i < puffs; i++)
                cloud.Emit(new ParticleSystem.EmitParams
                {
                    position = mouth + Random.insideUnitSphere * 0.012f,
                    velocity = out_ * Random.Range(0.3f, 0.75f) * Mathf.Clamp(breath, 0.4f, 1f) + Random.insideUnitSphere * 0.05f
                               + Vector3.up * 0.05f + wind,
                    startSize = Random.Range(0.022f, 0.045f),
                    startLifetime = Random.Range(1.3f, 2.4f),
                    startColor = new Color(0.64f, 0.66f, 0.72f, 0.24f)
                }, 1);
        }
    }
}
