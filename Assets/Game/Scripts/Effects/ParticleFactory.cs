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

        /// <summary>
        /// Turns a particle system into tumbling, lit 3D snow clods: random clump meshes, full 3D spin,
        /// and (on desktop) world collision so pieces bounce, skid and crumble on the slope.
        /// </summary>
        public static void MakeSolidPieces(ParticleSystem particles, Material litMaterial, bool collide)
        {
            var main = particles.main;
            main.startRotation3D = true;

            var rot = particles.rotationOverLifetime;
            rot.enabled = true;
            rot.separateAxes = true;
            rot.x = new ParticleSystem.MinMaxCurve(-9f, 9f);
            rot.y = new ParticleSystem.MinMaxCurve(-6f, 6f);
            rot.z = new ParticleSystem.MinMaxCurve(-9f, 9f);

            // Hold their size while flying, then crumble away fast at the end.
            var size = particles.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
                new Keyframe(0f, 0.85f), new Keyframe(0.12f, 1f), new Keyframe(0.72f, 0.92f), new Keyframe(1f, 0f)));

            // Solid pieces do not fade like smoke: opaque until they break up.
            var fade = particles.colorOverLifetime;
            fade.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                             new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 0.8f), new GradientAlphaKey(0f, 1f) });
            fade.color = gradient;

            var noise = particles.noise;
            noise.enabled = false;

            if (collide)
            {
                var hit = particles.collision;
                hit.enabled = true;
                hit.type = ParticleSystemCollisionType.World;
                hit.mode = ParticleSystemCollisionMode.Collision3D;
                hit.quality = ParticleSystemCollisionQuality.Medium;
                hit.dampen = new ParticleSystem.MinMaxCurve(0.45f, 0.75f);   // soft snow swallows speed
                hit.bounce = new ParticleSystem.MinMaxCurve(0.05f, 0.3f);
                hit.lifetimeLoss = 0.35f;                                   // each hit breaks a bit off
                hit.radiusScale = 0.45f;
                hit.maxCollisionShapes = 64;
                hit.enableDynamicColliders = false;
            }

            var renderer = particles.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.Mesh;
            var meshes = SnowClumpMesh.Variants;
            renderer.SetMeshes(meshes, meshes.Length);
            renderer.meshDistribution = ParticleSystemMeshDistribution.UniformRandom;
            renderer.alignment = ParticleSystemRenderSpace.World;
            renderer.sharedMaterial = litMaterial;
            renderer.enableGPUInstancing = true;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = true;
        }
    }
}
