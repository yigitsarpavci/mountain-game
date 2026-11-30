using UnityEngine;
using UnityEngine.Rendering;

namespace Mountain
{
    /// <summary>Creates CPU particle systems that only emit when code asks them to.</summary>
    public static class ParticleFactory
    {
        public static ParticleSystem Create(string name, Transform parent, Material material,
                                            int maxParticles, float gravity, ParticleSystemSimulationSpace space)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var particles = go.AddComponent<ParticleSystem>();
            particles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            var main = particles.main;
            main.loop = true;
            main.playOnAwake = false;
            main.maxParticles = maxParticles;
            main.gravityModifier = gravity;
            main.simulationSpace = space;
            main.startSpeed = 0f;

            var emission = particles.emission;
            emission.enabled = false;
            var shape = particles.shape;
            shape.enabled = false;

            var fade = particles.colorOverLifetime;
            fade.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                             new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.7f, 0.5f), new GradientAlphaKey(0f, 1f) });
            fade.color = gradient;

            var renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            particles.Play();
            return particles;
        }

        /// <summary>
        /// Creates a world-space snow particle system pre-configured with air drag, wind force,
        /// size evolution, soft fade-in/out, spin and light turbulence. Zero per-frame allocations.
        /// </summary>
        public static ParticleSystem CreateSnow(string name, Transform parent, Material material,
                                                int maxParticles, float gravity, float velocityLimit,
                                                float dragDampen, float startScale, float midScale,
                                                float endScale, float turbulence, float spinSpeed)
        {
            var particles = Create(name, parent, material, maxParticles, gravity, ParticleSystemSimulationSpace.World);

            var size = particles.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
                new Keyframe(0f, startScale),
                new Keyframe(0.45f, midScale),
                new Keyframe(1f, endScale)));

            var fade = particles.colorOverLifetime;
            fade.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[]
                {
                    new GradientAlphaKey(0f, 0f),
                    new GradientAlphaKey(1f, 0.08f),
                    new GradientAlphaKey(0.78f, 0.55f),
                    new GradientAlphaKey(0f, 1f)
                });
            fade.color = gradient;

            var limit = particles.limitVelocityOverLifetime;
            limit.enabled = true;
            limit.limit = velocityLimit;
            limit.dampen = dragDampen;

            var force = particles.forceOverLifetime;
            force.enabled = true;
            force.space = ParticleSystemSimulationSpace.World;
            force.x = 0f;
            force.y = 0f;
            force.z = 0f;

            if (spinSpeed > 0f)
            {
                var rot = particles.rotationOverLifetime;
                rot.enabled = true;
                rot.z = new ParticleSystem.MinMaxCurve(-spinSpeed, spinSpeed);
            }

            if (turbulence > 0f)
            {
                var noise = particles.noise;
                noise.enabled = true;
                noise.strength = turbulence;
                noise.frequency = 1.1f;
                noise.scrollSpeed = 0.35f;
                noise.damping = true;
            }

            return particles;
        }
    }
}
