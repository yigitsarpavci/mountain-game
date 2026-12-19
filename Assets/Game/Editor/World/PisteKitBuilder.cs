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
            // Weathered safety yellow, not a toy's.
            var yellow = makeMaterial("GunYellow", new Color(0.8f, 0.6f, 0.1f), 0.4f);
            var grey = makeMaterial("LiftSteel", new Color(0.22f, 0.25f, 0.3f), 0.45f);
            var dark = makeMaterial("GunDark", new Color(0.07f, 0.075f, 0.08f), 0.3f);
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
                    // The same detailed machine as at the summit (tracks, cab, blade, tiller),
                    // a size up, nose uphill.
                    SummitBuilder.BuildGroomer(holder, "Piste Groomer", parkAt, Mathf.Atan2(-parkDown.x, -parkDown.y) * Mathf.Rad2Deg, 1.2f);
                    Occupancy.Claim(parkAt, 5f);
                }
            }

            // Small orange cliff warning boards tucked on the outer approach shoulder of each cliff.
            var cliffsHolder = new GameObject("Cliff Signs").transform;
            cliffsHolder.SetParent(root, false);
            var tr = new System.Globalization.CultureInfo("tr-TR");
            foreach (var cliff in Cliffs.Current)
            {
                var signAt = Cliffs.LipPoint(cliff, -(cliff.HalfWidth + 3.6f), -6.5f);
                if (!Occupancy.Free(signAt, 1.2f)) continue;
                Sign(cliffsHolder, signAt, -cliff.Direction, $"UÇURUM · {cliff.Name.ToUpper(tr)}", orange, grey, Color.white);
                Occupancy.Claim(signAt, 1.2f);
            }

            // Heli pickup pads at the ends of the flank lines: a flat orange-ringed disc, a tall flag and a board.
            // Interaction hook (not wired here): HeliMountain.NearestPickup(x, z, radius) tells Air/HeliSki that the rider stands on a pad.
            if (MountainShape.Map.Heli != null)
            {
                var padHolder = new GameObject("Heli Pickups").transform;
                padHolder.SetParent(root, false);
                foreach (var pk in MountainShape.Map.Heli.Pickups)
                {
                    var foot = new Vector3(pk.At.x, pk.FloorY, pk.At.y);
                    float r = HeliMountain.PickupPadRadius * 0.9f;
                    var ring = PrototypeSceneBuilder.Part(PrimitiveType.Cylinder, padHolder, orange, foot + Vector3.up * 0.01f, new Vector3(r * 2f, 0.01f, r * 2f));
                    var disc = PrototypeSceneBuilder.Part(PrimitiveType.Cylinder, padHolder, board, foot + Vector3.up * 0.02f, new Vector3(r * 1.7f, 0.01f, r * 1.7f));
                    foreach (var part in new[] { ring, disc }) { var c = part.GetComponent<Collider>(); if (c) Object.DestroyImmediate(c); }
                    var mast = PrototypeSceneBuilder.Part(PrimitiveType.Cylinder, padHolder, grey, foot + Vector3.up * 3.2f, new Vector3(0.12f, 3.2f, 0.12f));
                    var cloth = PrototypeSceneBuilder.Part(PrimitiveType.Cube, padHolder, FlagCloth.Of(orange), foot + new Vector3(0.06f, 5.75f, 0f), Vector3.one);
                    cloth.GetComponent<MeshFilter>().sharedMesh = FlagCloth.Sheet("Heli Flag", 0f, 1.5f, -0.45f, 0.45f, 1.5f);
                    foreach (var part in new[] { mast, cloth }) { var c = part.GetComponent<Collider>(); if (c) Object.DestroyImmediate(c); }
                    var signAt = new Vector2(pk.At.x + 3.2f, pk.At.y);
                    Sign(padHolder, signAt, Vector2.left, "HELİ NOKTASI", orange, grey, Color.white);
                    Occupancy.Claim(pk.At, HeliMountain.PickupPadRadius);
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
            at = middle + across * (run.HalfWidthAt(distance) + outside);
            return true;
        }

        static Quaternion Facing(Vector2 way) => Quaternion.LookRotation(new Vector3(way.x, 0f, way.y));

        /// <summary>A fan gun: a big yellow drum on a wheeled carriage, aimed across and down the run.</summary>
        static Transform FanGun(Transform parent, Vector2 at, Vector2 across, Vector2 down, Material yellow, Material grey, Material dark)
        {
            var gun = new GameObject("Snow Gun").transform;
            gun.SetParent(parent, false);
            // The carriage stands on the slope as it was towed there: both wheels and the tow
            // bar's foot on the snow, not level with the downhill wheel in the air.
            var normal = MountainShape.Normal(at.x, at.y);
            var aim = -across * 0.7f + down * 0.7f;
            var forward = Vector3.ProjectOnPlane(new Vector3(aim.x, 0f, aim.y), normal).normalized;
            gun.SetPositionAndRotation(MountainShape.OnSnow(at) - normal * 0.04f, Quaternion.LookRotation(forward, normal));
            Transform Add(PrimitiveType type, Material material, Vector3 at_, Vector3 size, float pitch = 0f, float roll = 0f)
            {
                var part = PrototypeSceneBuilder.Part(type, gun, material, at_, size);
                part.localRotation = Quaternion.Euler(pitch, 0f, roll);
                return part;
            }
            // Chassis: a frame on an axle and two wheels, the tow bar down to a jockey foot.
            Add(PrimitiveType.Cube, grey, new Vector3(0f, 0.52f, -0.1f), new Vector3(1.3f, 0.12f, 1f));
            Add(PrimitiveType.Cube, dark, new Vector3(0f, 0.35f, -0.1f), new Vector3(1.56f, 0.08f, 0.08f));
            foreach (float x in new[] { -0.82f, 0.82f })
            {
                Add(PrimitiveType.Cylinder, dark, new Vector3(x, 0.35f, -0.1f), new Vector3(0.7f, 0.09f, 0.7f), 0f, 90f);
                Add(PrimitiveType.Cylinder, grey, new Vector3(x * 1.07f, 0.35f, -0.1f), new Vector3(0.3f, 0.02f, 0.3f), 0f, 90f);
            }
            Bar(gun, grey, new Vector3(0f, 0.5f, -0.6f), new Vector3(0f, 0.2f, -1.9f), 0.08f);
            Add(PrimitiveType.Cube, dark, new Vector3(0f, 0.08f, -1.9f), new Vector3(0.18f, 0.24f, 0.18f));
            // The turret and its yoke, holding the fan drum by two pins, tipped up to throw.
            Add(PrimitiveType.Cylinder, grey, new Vector3(0f, 0.95f, 0f), new Vector3(0.24f, 0.4f, 0.24f));
            Add(PrimitiveType.Cube, grey, new Vector3(0f, 1.27f, 0.1f), new Vector3(1.56f, 0.1f, 0.14f));
            foreach (float x in new[] { -0.74f, 0.74f })
            {
                Add(PrimitiveType.Cube, grey, new Vector3(x, 1.6f, 0.1f), new Vector3(0.09f, 0.72f, 0.14f));
                Add(PrimitiveType.Cylinder, dark, new Vector3(x * 0.92f, 1.9f, 0.1f), new Vector3(0.2f, 0.05f, 0.2f), 0f, 90f);
            }
            var axis = Quaternion.Euler(70f, 0f, 0f) * Vector3.up;
            var middle = new Vector3(0f, 1.9f, 0.1f);
            var drum = new GameObject("Drum").transform;
            drum.SetParent(gun, false);
            drum.localPosition = middle;
            drum.localRotation = Quaternion.Euler(70f, 0f, 0f);       // its own y runs out of the mouth
            Transform Lathe(string name, Material material, params Vector2[] line)
            {
                var part = new GameObject(name).transform;
                part.SetParent(drum, false);
                part.gameObject.AddComponent<MeshFilter>().sharedMesh = Turned(name, line);
                part.gameObject.AddComponent<MeshRenderer>().sharedMaterial = material;
                return part;
            }
            // A pressed-steel barrel, open right through: flared intake, two stiffening ribs, a rolled lip, and the inside seen past it.
            Lathe("Gun barrel", yellow, new(0.7f, -0.72f), new(0.64f, -0.6f), new(0.62f, -0.34f), new(0.645f, -0.31f), new(0.645f, -0.26f), new(0.62f, -0.23f),
                  new(0.62f, 0.2f), new(0.645f, 0.23f), new(0.645f, 0.28f), new(0.62f, 0.31f), new(0.6f, 0.66f));
            Lathe("Gun throat", dark, new(0.57f, 0.7f), new(0.565f, 0.2f), new(0.58f, -0.1f), new(0.6f, -0.7f), new(0.7f, -0.72f));
            // The nozzle ring round the mouth: a manifold with two rows of brass-tipped jets looking inwards and out.
            Lathe("Gun manifold", grey, new(0.57f, 0.64f), new(0.6f, 0.6f), new(0.69f, 0.62f), new(0.705f, 0.7f), new(0.69f, 0.78f), new(0.62f, 0.8f), new(0.57f, 0.76f), new(0.57f, 0.64f));
            for (int i = 0; i < 24; i++)
            {
                var out_ = Quaternion.Euler(0f, i * 15f, 0f);
                var jet = PrototypeSceneBuilder.Part(PrimitiveType.Cylinder, drum, i % 2 == 0 ? yellow : dark, out_ * new Vector3(0.64f, 0.82f, 0f), new Vector3(0.045f, 0.035f, 0.045f));
                jet.localRotation = out_ * Quaternion.Euler(0f, 0f, -12f);
            }
            // The fan: a rounded hub on its motor, and pitched blades.
            Lathe("Gun hub", grey, new(0f, -0.57f), new(0.1f, -0.56f), new(0.16f, -0.5f), new(0.16f, 0.04f), new(0.14f, 0.13f), new(0.08f, 0.185f), new(0f, 0.2f));
            for (int i = 0; i < 8; i++)
            {
                var round = Quaternion.Euler(0f, i * 45f, 0f);
                var blade = PrototypeSceneBuilder.Part(PrimitiveType.Cube, drum, grey, round * new Vector3(0.36f, 0.02f, 0f), new Vector3(0.42f, 0.015f, 0.15f));
                blade.localRotation = round * Quaternion.Euler(38f, 0f, 0f);
            }
            // Wire guard over the intake.
            for (int i = 0; i < 4; i++)
            {
                float r = 0.16f + i * 0.15f;
                Lathe("Gun guard " + i, dark, new(r, -0.74f), new(r + 0.014f, -0.725f), new(r, -0.71f), new(r - 0.014f, -0.725f), new(r, -0.74f));
            }
            for (int i = 0; i < 4; i++)
                PrototypeSceneBuilder.Part(PrimitiveType.Cube, drum, dark, new Vector3(0f, -0.725f, 0f), new Vector3(1.36f, 0.018f, 0.018f)).localRotation = Quaternion.Euler(0f, i * 45f, 0f);
            // Compressor box and control cabinet on the frame.
            Add(PrimitiveType.Cube, yellow, new Vector3(0f, 0.74f, -0.42f), new Vector3(0.62f, 0.36f, 0.34f));
            Add(PrimitiveType.Cube, dark, new Vector3(0f, 0.76f, -0.6f), new Vector3(0.46f, 0.22f, 0.03f));
            // The hydrant it draws water and power from, and the hose between them.
            var hydrant = Add(PrimitiveType.Cylinder, grey, new Vector3(-1.3f, 0.4f, -1.7f), new Vector3(0.22f, 0.5f, 0.22f));
            hydrant.name = "Hydrant";
            Add(PrimitiveType.Cylinder, yellow, new Vector3(-1.3f, 0.92f, -1.7f), new Vector3(0.28f, 0.04f, 0.28f));
            Bar(gun, dark, new Vector3(-1.22f, 0.25f, -1.6f), new Vector3(-0.55f, 0.5f, -0.55f), 0.07f);
            AddBlocker(gun, new Vector3(0f, 1.1f, 0f), new Vector3(1.8f, 2.2f, 1.8f));
            return gun;
        }

        static readonly System.Collections.Generic.Dictionary<string, Mesh> turned = new();

        /// <summary>A shape turned on a lathe round the y axis: x is the distance from it, y the height. Faces outwards where the line climbs, inwards where it falls.</summary>
        static Mesh Turned(string name, Vector2[] line)
        {
            if (turned.TryGetValue(name, out var made) && made) return made;
            const int Sides = 24;
            var corners = new System.Collections.Generic.List<Vector3>();
            var uvs = new System.Collections.Generic.List<Vector2>();
            var triples = new System.Collections.Generic.List<int>();
            for (int i = 0; i < line.Length; i++)
            for (int k = 0; k <= Sides; k++)
            {
                float a = k * Mathf.PI * 2f / Sides;
                corners.Add(new Vector3(Mathf.Cos(a) * line[i].x, line[i].y, Mathf.Sin(a) * line[i].x));
                uvs.Add(new Vector2(k * 4f / Sides, line[i].y));
                if (i == line.Length - 1 || k == Sides) continue;
                int n = i * (Sides + 1) + k;
                triples.AddRange(new[] { n, n + Sides + 1, n + 1, n + 1, n + Sides + 1, n + Sides + 2 });
            }
            var mesh = new Mesh { name = name };
            mesh.SetVertices(corners);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(triples, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            return turned[name] = mesh;
        }

        /// <summary>A square bar between two points of a piece's own space.</summary>
        static Transform Bar(Transform parent, Material material, Vector3 from, Vector3 to, float thick)
        {
            var bar = PrototypeSceneBuilder.Part(PrimitiveType.Cube, parent, material, (from + to) * 0.5f,
                                                 new Vector3(thick, thick, Vector3.Distance(from, to)));
            bar.localRotation = Quaternion.LookRotation(to - from);
            return bar;
        }

        /// <summary>A lance: a tall leaning tube with nozzles at its head, on a small foot.</summary>
        static Transform Lance(Transform parent, Vector2 at, Vector2 across, Vector2 down, Material grey, Material dark)
        {
            var gun = new GameObject("Snow Lance").transform;
            gun.SetParent(parent, false);
            gun.SetPositionAndRotation(MountainShape.OnSnow(at), Facing(-across));
            // The foot is set a little into the snow, so its downhill rim does not show a gap.
            PrototypeSceneBuilder.Part(PrimitiveType.Cylinder, gun, dark, new Vector3(0f, 0.2f, 0f), new Vector3(0.6f, 0.3f, 0.6f));
            var tube = PrototypeSceneBuilder.Part(PrimitiveType.Cylinder, gun, grey, new Vector3(0f, 3.6f, 1.9f), new Vector3(0.12f, 4.1f, 0.12f));
            tube.localRotation = Quaternion.Euler(28f, 0f, 0f);
            PrototypeSceneBuilder.Part(PrimitiveType.Cube, gun, dark, new Vector3(0f, 7.25f, 3.85f), new Vector3(0.3f, 0.3f, 0.45f));
            // A leaning lance is held up by a bipod in front of it, each leg on its own snow.
            var held = new Vector3(0f, 2.54f, 1.34f);
            foreach (float x in new[] { -0.6f, 0.6f })
            {
                var leg = gun.TransformPoint(new Vector3(x, 0f, 1.75f));
                float ground = MountainShape.Height(leg.x, leg.z) - gun.position.y - 0.15f;
                Bar(gun, grey, new Vector3(x, ground, 1.75f), held, 0.06f);
            }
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
            main.startSize = new ParticleSystem.MinMaxCurve(0.12f, 0.4f); // fine mist, not cotton balls
            main.startColor = new Color(1f, 1f, 1f, 0.38f);
            main.gravityModifier = 0.12f;
            main.maxParticles = 900;
            var emission = ps.emission;
            emission.rateOverTime = fan ? 180f : 90f;
            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = fan ? 14f : 8f;
            shape.radius = fan ? 0.5f : 0.1f;
            var drag = ps.limitVelocityOverLifetime;
            drag.enabled = true;
            drag.drag = 1.1f;
            var grow = ps.sizeOverLifetime;
            grow.enabled = true;
            grow.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.6f, 1f, 1.6f));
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
            go.AddComponent<SnowGunPlume>();
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            ps.Play();
        }

        /// <summary>A board on two posts beside the run, its words on both faces.</summary>
        static void Sign(Transform parent, Vector2 at, Vector2 across, string words, Material face, Material post, Color ink)
        {
            var foot = MountainShape.OnSnow(at);
            float width = Mathf.Clamp(words.Length * 0.17f, 1.1f, 3.4f);
            var turn = Facing(across);
            // The board runs down the fall line, so each leg reaches its own snow: one stood on
            // the snow at the middle left the downhill leg short of the ground.
            float top = foot.y + 2.02f;
            foreach (float x in new[] { -width * 0.45f, width * 0.45f })
            {
                var at_ = foot + turn * new Vector3(x, 0f, 0f);
                float bottom = Mathf.Min(MountainShape.Height(at_.x, at_.z), foot.y + 0.6f) - 0.3f;
                var leg = PrototypeSceneBuilder.Part(PrimitiveType.Cylinder, parent, post, Vector3.zero, new Vector3(0.07f, (top - bottom) * 0.5f, 0.07f));
                leg.position = new Vector3(at_.x, (top + bottom) * 0.5f, at_.z);
            }
            var plate = PrototypeSceneBuilder.Part(PrimitiveType.Cube, parent, face, Vector3.zero, new Vector3(width, 0.55f, 0.05f));
            plate.SetPositionAndRotation(foot + Vector3.up * 1.75f, turn);
            float yaw = turn.eulerAngles.y;
            float size = Mathf.Min(0.32f, width / Mathf.Max(3f, words.Length * 0.62f));
            SignBuilder.Text(parent, words, plate.position - turn * Vector3.forward * 0.035f, yaw, size, width - 0.2f, ink);
            SignBuilder.Text(parent, words, plate.position + turn * Vector3.forward * 0.035f, yaw + 180f, size, width - 0.2f, ink);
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
