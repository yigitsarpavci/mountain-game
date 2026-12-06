using UnityEngine;

namespace Mountain.EditorTools
{
    /// <summary>
    /// What stands along real groomed runs: snow guns (fan guns on their carriages and tall
    /// lances) down the lower half of each run, a few of them blowing; piste groomers parked at
    /// the foot of some runs; a slow-zone banner where a run ends; and at the top of each run a
    /// board warning that past the markers the snow is unpatrolled.
    /// </summary>
    static class PisteKitBuilder
    {
        const float GunSpacing = 170f;

        public static void Build(System.Func<string, Color, float, Material> makeMaterial, Material flake)
        {
            var root = new GameObject("Piste Kit").transform;
            var yellow = makeMaterial("GunYellow", new Color(0.93f, 0.7f, 0.06f), 0.45f);
            var grey = makeMaterial("LiftSteel", new Color(0.22f, 0.25f, 0.3f), 0.45f);
            var dark = makeMaterial("GunDark", new Color(0.07f, 0.075f, 0.08f), 0.3f);
            var red = makeMaterial("GroomerRed", new Color(0.72f, 0.08f, 0.06f), 0.5f);
            var glass = makeMaterial("GroomerGlass", new Color(0.12f, 0.16f, 0.2f), 0.85f);
            var board = makeMaterial("SignBoard", new Color(0.92f, 0.74f, 0.08f), 0.3f);
            var orange = makeMaterial("SlowOrange", new Color(0.95f, 0.38f, 0.04f), 0.3f);

            var pistes = MountainShape.Pistes;
            int gunCount = 0;
            for (int p = 0; p < pistes.Length; p++)
            {
                var run = pistes[p];
                if (run.Grade == Grade.Road || run.Points.Length < 4) continue;
                var holder = new GameObject(run.Name).transform;
                holder.SetParent(root, false);

                // Snow guns cover the lower part of a run, where the natural snow is thinnest.
                int side = p % 2 == 0 ? 1 : -1;
                for (float d = run.Length * 0.3f; d < run.Length * 0.96f; d += GunSpacing)
                {
                    if (!Edge(run, d, side, 2.6f, out var at, out var across, out var down)) { side = -side; continue; }
                    if (!Occupancy.Free(at, 2.2f)) { side = -side; continue; }
                    bool fan = gunCount % 3 != 2;
                    var gun = fan ? FanGun(holder, at, across, down, yellow, grey, dark) : Lance(holder, at, across, down, grey, dark);
                    // About one in three is blowing, a plume of new snow drifting over the run.
                    if (gunCount % 3 == 0 && flake) Plume(gun, flake, fan);
                    Occupancy.Claim(at, 2.2f);
                    gunCount++;
                    side = -side;
                }

                // A slow-zone banner where the run comes in to its end.
                if (Edge(run, run.Length - 22f, 1, 1.4f, out var slowAt, out var slowAcross, out _) && Occupancy.Free(slowAt, 1.2f))
                {
                    Sign(holder, slowAt, slowAcross, "YAVAŞ", orange, grey, Color.white);
                    Occupancy.Claim(slowAt, 1.2f);
                }

                // At the top, a board on the edge: past the markers it is off-piste.
                if (Edge(run, Mathf.Min(30f, run.Length * 0.1f), -1, 1.6f, out var warnAt, out var warnAcross, out _) && Occupancy.Free(warnAt, 1.2f))
                {
                    Sign(holder, warnAt, warnAcross, "PİST DIŞI · ÇIĞ TEHLİKESİ", board, grey, new Color(0.08f, 0.08f, 0.08f));
                    Occupancy.Claim(warnAt, 1.2f);
                }

                // A groomer parked beside the foot of every third run, ready for the night.
                if (p % 3 == 0 && Edge(run, run.Length - 45f, -1, 7f, out var parkAt, out var parkAcross, out var parkDown) && Occupancy.Free(parkAt, 5f))
                {
                    Groomer(holder, parkAt, parkDown, red, dark, glass, grey);
                    Occupancy.Claim(parkAt, 5f);
                }
            }
        }

        /// <summary>A spot just off a run's edge, a distance down it, on one side.</summary>
        static bool Edge(Piste run, float distance, int side, float outside, out Vector2 at, out Vector2 across, out Vector2 down)
        {
            at = across = down = default;
            if (distance <= 0f || distance >= run.Length) return false;
            float f = distance / run.Length * (run.Points.Length - 1);
            int i = Mathf.Clamp((int)f, 0, run.Points.Length - 2);
            var middle = Vector2.Lerp(run.Points[i], run.Points[i + 1], f - i);
            down = (run.Points[i + 1] - run.Points[i]).normalized;
            if (down.sqrMagnitude < 0.5f) return false;
            across = new Vector2(down.y, -down.x) * side;
            at = middle + across * (run.HalfWidth + outside);
            return true;
        }

        static Quaternion Facing(Vector2 way) => Quaternion.LookRotation(new Vector3(way.x, 0f, way.y));

        /// <summary>A fan gun: a big yellow drum on a wheeled carriage, aimed across and down the run.</summary>
        static Transform FanGun(Transform parent, Vector2 at, Vector2 across, Vector2 down, Material yellow, Material grey, Material dark)
        {
            var gun = new GameObject("Snow Gun").transform;
            gun.SetParent(parent, false);
            gun.SetPositionAndRotation(MountainShape.OnSnow(at), Facing(-across * 0.7f + down * 0.7f));
            // Carriage on two wheels with a tow bar.
            PrototypeSceneBuilder.Part(PrimitiveType.Cube, gun, grey, new Vector3(0f, 0.55f, 0f), new Vector3(1.5f, 0.14f, 1.2f));
            foreach (float x in new[] { -0.8f, 0.8f })
            {
                var wheel = PrototypeSceneBuilder.Part(PrimitiveType.Cylinder, gun, dark, new Vector3(x, 0.38f, -0.1f), new Vector3(0.7f, 0.1f, 0.7f));
                wheel.localRotation = Quaternion.Euler(0f, 0f, 90f);
            }
            PrototypeSceneBuilder.Part(PrimitiveType.Cube, gun, grey, new Vector3(0f, 0.5f, -1.3f), new Vector3(0.08f, 0.08f, 1.4f));
            // Yoke and the drum, tipped up to throw the snow.
            PrototypeSceneBuilder.Part(PrimitiveType.Cube, gun, grey, new Vector3(0f, 1.15f, 0f), new Vector3(0.18f, 1.1f, 0.18f));
            var drum = PrototypeSceneBuilder.Part(PrimitiveType.Cylinder, gun, yellow, new Vector3(0f, 1.85f, 0.15f), new Vector3(1.25f, 0.75f, 1.25f));
            drum.localRotation = Quaternion.Euler(70f, 0f, 0f);
            var ring = PrototypeSceneBuilder.Part(PrimitiveType.Cylinder, gun, dark, new Vector3(0f, 2.1f, 0.85f), new Vector3(1.3f, 0.06f, 1.3f));
            ring.localRotation = Quaternion.Euler(70f, 0f, 0f);
            // The hose and power line running back to the hydrant.
            var hydrant = PrototypeSceneBuilder.Part(PrimitiveType.Cylinder, gun, grey, new Vector3(-1.2f, 0.45f, -1.6f), new Vector3(0.22f, 0.45f, 0.22f));
            hydrant.name = "Hydrant";
            AddBlocker(gun, new Vector3(0f, 1.1f, 0f), new Vector3(1.8f, 2.2f, 1.8f));
            return gun;
        }

        /// <summary>A lance: a tall leaning tube with nozzles at its head, on a small foot.</summary>
        static Transform Lance(Transform parent, Vector2 at, Vector2 across, Vector2 down, Material grey, Material dark)
        {
            var gun = new GameObject("Snow Lance").transform;
            gun.SetParent(parent, false);
            gun.SetPositionAndRotation(MountainShape.OnSnow(at), Facing(-across));
            PrototypeSceneBuilder.Part(PrimitiveType.Cylinder, gun, dark, new Vector3(0f, 0.3f, 0f), new Vector3(0.6f, 0.3f, 0.6f));
            var tube = PrototypeSceneBuilder.Part(PrimitiveType.Cylinder, gun, grey, new Vector3(0f, 3.6f, 1.9f), new Vector3(0.12f, 4.1f, 0.12f));
            tube.localRotation = Quaternion.Euler(28f, 0f, 0f);
            PrototypeSceneBuilder.Part(PrimitiveType.Cube, gun, dark, new Vector3(0f, 7.25f, 3.85f), new Vector3(0.3f, 0.3f, 0.45f));
            AddBlocker(gun, new Vector3(0f, 1f, 0f), new Vector3(0.8f, 2f, 0.8f));
            return gun;
        }

        /// <summary>The cloud of new snow a working gun throws, drifting down onto the run.</summary>
        static void Plume(Transform gun, Material flake, bool fan)
        {
            var go = new GameObject("Plume");
            go.transform.SetParent(gun, false);
            go.transform.localPosition = fan ? new Vector3(0f, 2.2f, 1f) : new Vector3(0f, 7.3f, 4f);
            go.transform.localRotation = Quaternion.Euler(fan ? -20f : -10f, 0f, 0f);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.loop = true;
            main.playOnAwake = true;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = new ParticleSystem.MinMaxCurve(2.5f, 4.5f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(fan ? 9f : 5f, fan ? 15f : 8f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.35f, 1.1f);
            main.startColor = new Color(1f, 1f, 1f, 0.55f);
            main.gravityModifier = 0.12f;
            main.maxParticles = 600;
            var emission = ps.emission;
            emission.rateOverTime = fan ? 120f : 60f;
            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = fan ? 14f : 8f;
            shape.radius = fan ? 0.5f : 0.1f;
            var drag = ps.limitVelocityOverLifetime;
            drag.enabled = true;
            drag.drag = 1.1f;
            var grow = ps.sizeOverLifetime;
            grow.enabled = true;
            grow.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.5f, 1f, 2.2f));
            var fade = ps.colorOverLifetime;
            fade.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                             new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.6f, 0.15f), new GradientAlphaKey(0f, 1f) });
            fade.color = gradient;
            var noise = ps.noise;
            noise.enabled = true;
            noise.strength = 0.6f;
            noise.frequency = 0.4f;
            var renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = flake;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            ps.Play();
        }

        /// <summary>A board on two posts beside the run, its words on both faces.</summary>
        static void Sign(Transform parent, Vector2 at, Vector2 across, string words, Material face, Material post, Color ink)
        {
            var foot = MountainShape.OnSnow(at);
            float width = Mathf.Clamp(words.Length * 0.17f, 1.1f, 3.4f);
            var turn = Facing(across);
            foreach (float x in new[] { -width * 0.45f, width * 0.45f })
            {
                var leg = PrototypeSceneBuilder.Part(PrimitiveType.Cylinder, parent, post, Vector3.zero, new Vector3(0.07f, 1.05f, 0.07f));
                leg.position = foot + turn * new Vector3(x, 1.05f, 0f);
            }
            var plate = PrototypeSceneBuilder.Part(PrimitiveType.Cube, parent, face, Vector3.zero, new Vector3(width, 0.55f, 0.05f));
            plate.SetPositionAndRotation(foot + Vector3.up * 1.75f, turn);
            float yaw = turn.eulerAngles.y;
            float size = Mathf.Min(0.32f, width / Mathf.Max(3f, words.Length * 0.62f));
            SignBuilder.Text(parent, words, plate.position - turn * Vector3.forward * 0.035f, yaw, size, ink);
            SignBuilder.Text(parent, words, plate.position + turn * Vector3.forward * 0.035f, yaw + 180f, size, ink);
        }

        /// <summary>A piste groomer: tracked body, cab, front blade and the tiller at the back.</summary>
        static void Groomer(Transform parent, Vector2 at, Vector2 down, Material red, Material dark, Material glass, Material grey)
        {
            var normal = MountainShape.Normal(at.x, at.y);
            var forward = Vector3.ProjectOnPlane(new Vector3(-down.x, 0f, -down.y), normal).normalized;
            var g = new GameObject("Piste Groomer").transform;
            g.SetParent(parent, false);
            g.SetPositionAndRotation(MountainShape.OnSnow(at) - normal * 0.05f, Quaternion.LookRotation(forward, normal));
            foreach (float x in new[] { -1.55f, 1.55f })
                PrototypeSceneBuilder.Part(PrimitiveType.Cube, g, dark, new Vector3(x, 0.55f, 0f), new Vector3(1.1f, 1.05f, 4.6f));
            PrototypeSceneBuilder.Part(PrimitiveType.Cube, g, red, new Vector3(0f, 1.35f, -0.2f), new Vector3(2.2f, 0.9f, 4.2f));
            PrototypeSceneBuilder.Part(PrimitiveType.Cube, g, red, new Vector3(0f, 2.35f, 0.6f), new Vector3(2f, 1.15f, 1.9f));
            PrototypeSceneBuilder.Part(PrimitiveType.Cube, g, glass, new Vector3(0f, 2.45f, 1.56f), new Vector3(1.85f, 0.8f, 0.05f));
            foreach (float x in new[] { -1.01f, 1.01f })
                PrototypeSceneBuilder.Part(PrimitiveType.Cube, g, glass, new Vector3(x, 2.45f, 0.6f), new Vector3(0.05f, 0.75f, 1.6f));
            PrototypeSceneBuilder.Part(PrimitiveType.Cube, g, grey, new Vector3(0f, 0.6f, 3.05f), new Vector3(4.3f, 1.1f, 0.25f));
            PrototypeSceneBuilder.Part(PrimitiveType.Cube, g, dark, new Vector3(0f, 0.55f, -3.1f), new Vector3(4.2f, 0.6f, 1f));
            // A beacon on the cab roof.
            PrototypeSceneBuilder.Part(PrimitiveType.Cylinder, g, red, new Vector3(0f, 3.02f, 0.6f), new Vector3(0.22f, 0.1f, 0.22f));
            AddBlocker(g, new Vector3(0f, 1.4f, 0f), new Vector3(4.3f, 2.8f, 7f));
        }


        static void AddBlocker(Transform t, Vector3 centre, Vector3 size)
        {
            var box = t.gameObject.AddComponent<BoxCollider>();
            box.center = centre;
            box.size = size;
            t.gameObject.AddComponent<Obstacle>();
        }
    }
}
