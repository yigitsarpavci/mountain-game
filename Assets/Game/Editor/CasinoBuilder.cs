using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace Mountain.EditorTools
{
    /// <summary>
    /// The casino you can walk into: four slot machines, roulette, blackjack and poker tables
    /// to sit at, a cashier, a bar, and the people who work and play there. In the building's
    /// own space the origin is the middle of the floor and +z is the front, with the door.
    /// </summary>
    static class CasinoBuilder
    {
        public const float Width = 24f, Depth = 18f, Height = 5.2f, Door = 3.4f, DoorHeight = 3.1f, Wall = 0.3f;
        const float TableTop = 0.775f;

        static Transform root, fixtures;
        static System.Func<string, Color, float, Material> make;
        static string folder;
        static Material wall, wood, darkWood, gold, felt, feltRed, velvet, metal, black, white, cream, skinGreen;
        static Material bulbOn, bulbOff, window, carpet, roofing, snowCap, glass;
        static readonly List<Transform> standing = new(), seated = new(), idlers = new();

        static Material Glow(string name, Color day, Color night)
        {
            string path = $"{folder}/{name}.mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!material)
            {
                material = new Material(Shader.Find("Mountain/LampGlow"));
                AssetDatabase.CreateAsset(material, path);
            }
            material.SetColor("_DayColor", day);
            material.SetColor("_NightColor", night);
            return material;
        }

        /// <summary>A carpet: deep red with a trellis of gold diamonds.</summary>
        static Texture2D Carpet()
        {
            const int size = 128;
            var texture = new Texture2D(size, size, TextureFormat.RGB24, true) { wrapMode = TextureWrapMode.Repeat };
            var random = new System.Random(5);
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float u = Mathf.Abs((x + 0.5f) / size - 0.5f), v = Mathf.Abs((y + 0.5f) / size - 0.5f);
                float diamond = Mathf.Abs(u + v - 0.5f);
                var colour = new Color(0.28f, 0.035f, 0.06f);
                if (diamond < 0.025f) colour = new Color(0.62f, 0.45f, 0.14f);
                else if (u + v < 0.12f) colour = new Color(0.13f, 0.05f, 0.18f);
                else if (u + v < 0.15f) colour = new Color(0.55f, 0.38f, 0.12f);
                colour *= 0.92f + (float)random.NextDouble() * 0.16f;      // the pile of the weave
                texture.SetPixel(x, y, colour);
            }
            texture.Apply();
            string path = $"{folder}/Carpet.asset";
            AssetDatabase.DeleteAsset(path);
            AssetDatabase.CreateAsset(texture, path);
            return texture;
        }

        static Transform Child(Transform parent, string name, Vector3 position, float yaw = 0f)
        {
            var child = new GameObject(name).transform;
            child.SetParent(parent, false);
            child.localPosition = position;
            child.localRotation = Quaternion.Euler(0f, yaw, 0f);
            return child;
        }

        static Transform Part(PrimitiveType type, Transform parent, Material material, Vector3 at, Vector3 size, Vector3 turn = default)
        {
            var part = PrototypeSceneBuilder.Part(type, parent, material, at, size);
            part.localRotation = Quaternion.Euler(turn);
            return part;
        }

        static Transform Box(Transform parent, Material material, Vector3 at, Vector3 size, Vector3 turn = default) =>
            Part(PrimitiveType.Cube, parent, material, at, size, turn);

        /// <summary>Something that stops both people and the camera, with no picture of its own.</summary>
        static void Solid(Transform parent, Vector3 at, Vector3 size, bool hidesCamera)
        {
            var go = new GameObject("Solid");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = at;
            go.AddComponent<BoxCollider>().size = size;
            go.AddComponent<Barrier>();
            if (hidesCamera) go.AddComponent<CameraBlocker>();
        }

        static void Words(Transform parent, string text, Vector3 at, float yaw, float size, Color? colour = null) =>
            SignBuilder.Text(parent, text, at, yaw, size, colour);

        static readonly System.Collections.Generic.Dictionary<string, Mesh> models = new();

        /// <summary>A Blender model (Tools/Blender/casino_parts.py) laid in as a child; false if it is missing.</summary>
        static bool Model(Transform parent, Vector3 at, params (string name, Material material)[] parts)
        {
            var meshes = new Mesh[parts.Length];
            for (int i = 0; i < parts.Length; i++)
            {
                if (!models.TryGetValue(parts[i].name, out meshes[i]) || !meshes[i])
                    meshes[i] = models[parts[i].name] = SpruceModels.LoadSingle(parts[i].name);
                if (!meshes[i]) return false;
            }
            for (int i = 0; i < parts.Length; i++)
            {
                var go = new GameObject(parts[i].name);
                go.transform.SetParent(parent, false);
                go.transform.localPosition = at;
                go.AddComponent<MeshFilter>().sharedMesh = meshes[i];
                go.AddComponent<MeshRenderer>().sharedMaterial = parts[i].material;
            }
            return true;
        }

        static void Chair(Transform parent, Vector3 feet, float yaw, float seat = 0.45f)
        {
            var chair = Child(parent, "Chair", feet, yaw);
            // Tufted velvet on a brass frame, modelled for the usual seat height.
            if (Mathf.Approximately(seat, 0.45f) && Model(chair, Vector3.zero, ("CasinoChairVelvet", velvet), ("CasinoChairGold", gold)))
                return;
            Box(chair, velvet, new Vector3(0f, seat, -0.24f), new Vector3(0.52f, 0.09f, 0.46f));
            Box(chair, velvet, new Vector3(0f, seat + 0.42f, -0.47f), new Vector3(0.52f, 0.66f, 0.08f));
            Box(chair, gold, new Vector3(0f, seat + 0.77f, -0.47f), new Vector3(0.56f, 0.05f, 0.1f));
            Box(chair, gold, new Vector3(0f, seat * 0.5f, -0.26f), new Vector3(0.07f, seat, 0.07f));
            Part(PrimitiveType.Cylinder, chair, gold, new Vector3(0f, 0.025f, -0.26f), new Vector3(0.44f, 0.02f, 0.44f));
        }

        static Interactable PlaySeat(Transform parent, Vector3 feet, float yaw, string title, CasinoStation station)
        {
            Chair(fixtures, parent.localPosition + parent.localRotation * feet, parent.localEulerAngles.y + yaw);
            var seat = Child(parent, "Seat " + title, feet, yaw).gameObject.AddComponent<Interactable>();
            seat.kind = PlaceKind.CasinoSeat;
            seat.title = title;
            seat.station = station;
            seat.reach = 1.35f;
            return seat;
        }

        static Transform Spot(Transform parent, string name, Vector3 at, float yaw = 0f) => Child(parent, name, at, yaw);

        public static CasinoFloor Build(Transform village, Vector3 position, float yaw, string folderPath,
                                        System.Func<string, Color, float, Material> material)
        {
            make = material;
            folder = folderPath;
            standing.Clear();
            seated.Clear();
            idlers.Clear();

            wall = material("CasinoWall", new Color(0.34f, 0.07f, 0.1f), 0.08f);
            // The same timber as the lift stations, but its own material: wood outdoors gathers
            // snow on its top faces, and the bar and tables in here must not.
            wood = material("CasinoTimber", new Color(0.42f, 0.26f, 0.13f), 0.1f);
            darkWood = material("CasinoWood", new Color(0.18f, 0.08f, 0.04f), 0.35f);
            gold = material("CasinoGold", new Color(0.83f, 0.62f, 0.18f), 0.72f);
            felt = material("CasinoFelt", new Color(0.03f, 0.3f, 0.16f), 0.03f);
            feltRed = material("CasinoFeltRed", new Color(0.5f, 0.04f, 0.05f), 0.03f);
            velvet = material("CasinoVelvet", new Color(0.3f, 0.02f, 0.09f), 0.06f);
            metal = material("RailSteel", new Color(0.72f, 0.76f, 0.8f), 0.82f);
            black = material("Dark", new Color(0.06f, 0.065f, 0.08f), 0.4f);
            white = material("CardWhite", new Color(0.93f, 0.92f, 0.88f), 0.15f);
            cream = material("CasinoCream", new Color(0.72f, 0.62f, 0.44f), 0.1f);
            skinGreen = material("BillGreen", new Color(0.25f, 0.46f, 0.28f), 0.05f);
            roofing = material("VillageRoof", new Color(0.24f, 0.12f, 0.09f), 0.1f);
            snowCap = material("SnowCap", new Color(0.86f, 0.9f, 0.96f), 0.1f);
            bulbOn = Glow("BulbOn", new Color(2.6f, 1.8f, 0.5f), new Color(3.4f, 2.3f, 0.6f));
            bulbOff = Glow("BulbOff", new Color(0.2f, 0.13f, 0.05f), new Color(0.24f, 0.16f, 0.06f));
            window = Glow("WindowGlow", new Color(0.22f, 0.3f, 0.38f), new Color(1.45f, 0.58f, 0.17f));
            carpet = material("CasinoCarpet", Color.white, 0.02f);
            carpet.SetTexture("_BaseMap", Carpet());
            carpet.SetTextureScale("_BaseMap", new Vector2(Width / 1.6f, Depth / 1.6f));

            root = Child(village, "Casino", position, yaw);
            // The village's still things are fused into big meshes; the casino is kept apart
            // so that what moves in it stays separate.
            root.SetParent(null, true);
            fixtures = Child(root, "Casino Fixtures", Vector3.zero);

            Shell();
            var floor = root.gameObject.AddComponent<CasinoFloor>();
            var area = Child(root, "Casino Room", Vector3.zero).gameObject.AddComponent<IndoorArea>();
            area.size = new Vector3(Width - Wall * 2f, Height - 0.15f, Depth - Wall * 2f);
            floor.room = area;
            floor.cardRed = material("CardRed", new Color(0.7f, 0.03f, 0.04f), 0.1f);
            floor.cardBlack = material("CardBlack", new Color(0.04f, 0.04f, 0.05f), 0.1f);
            floor.chipColours = new[]
            {
                material("Chip1", new Color(0.9f, 0.9f, 0.9f), 0.4f), material("Chip5", new Color(0.75f, 0.05f, 0.06f), 0.4f),
                material("Chip25", new Color(0.05f, 0.5f, 0.2f), 0.4f), material("Chip100", new Color(0.06f, 0.06f, 0.07f), 0.5f),
                material("Chip500", new Color(0.42f, 0.1f, 0.6f), 0.5f)
            };
            Templates(floor);

            // Slot machines down the left wall, facing into the room.
            for (int i = 0; i < SlotMachine.All.Length; i++) Slot(floor, i, new Vector3(-Width * 0.5f + 0.75f, 0f, -6.8f + i * 2.25f));
            Roulette(floor, new Vector3(-4.6f, 0f, -4.2f));
            Blackjack(floor, new Vector3(1.2f, 0f, -4.6f));
            Poker(floor, new Vector3(7.2f, 0f, -3.6f));
            Cashier(floor, new Vector3(8.3f, 0f, 5.2f));
            Bar(floor, new Vector3(-8.2f, 0f, 5.2f));
            Decoration();
            Details();
            Customers();

            floor.standing = standing.ToArray();
            floor.seated = seated.ToArray();
            floor.idlers = idlers.ToArray();
            floor.waiterHome = Spot(root, "Waiter Home", new Vector3(-4.9f, 0f, 4.4f), 90f);
            floor.aisle = Spot(root, "Aisle", new Vector3(0f, 0f, 1.7f));
            return floor;
        }

        /// <summary>The room can't be made out through the door from further off than this, m.</summary>
        const float InsideSeen = 60f;

        /// <summary>
        /// Fuses what stands still, the building and the room apart, and stops the room being
        /// drawn from far off. What turns, swings or changes colour stays on its own, as do the
        /// things copied while the game runs.
        /// </summary>
        public static int Optimise(string folder, CasinoFloor floor)
        {
            var casino = floor.transform;
            var templates = floor.cardTemplate.parent;
            var apart = new List<Transform> { templates };
            var lamps = new HashSet<Renderer>();
            foreach (var slot in casino.GetComponentsInChildren<SlotStation>())
            {
                StaticMerger.Fuse("Slot Lever", slot.lever);
                apart.Add(slot.lever);
                foreach (var lamp in slot.lamps) lamps.Add(lamp);
            }
            foreach (var roulette in casino.GetComponentsInChildren<RouletteStation>())
            {
                StaticMerger.Fuse("Roulette Wheel", roulette.wheel);
                apart.Add(roulette.wheel);
                apart.Add(roulette.ball);
            }

            bool Still(MeshRenderer renderer) =>
                !lamps.Contains(renderer) && !apart.Exists(part => renderer.transform.IsChildOf(part));
            bool InRoom(Renderer renderer)
            {
                var at = casino.InverseTransformPoint(renderer.bounds.center);
                return Mathf.Abs(at.x) < Width * 0.5f - 0.1f && Mathf.Abs(at.z) < Depth * 0.5f - 0.1f && at.y < Height - 0.05f;
            }

            // The carpet stays with the building, so the doorway never shows snow for a floor.
            var inside = new List<Renderer>();
            int meshes = StaticMerger.Merge(folder, "CasinoRoom", new[] { casino }, 1000f,
                                            r => Still(r) && InRoom(r) && r.sharedMaterial != carpet, made: inside);
            meshes += StaticMerger.Merge(folder, "Casino", new[] { casino }, 1000f, Still);

            foreach (var renderer in casino.GetComponentsInChildren<MeshRenderer>(true))
                if (!renderer.transform.IsChildOf(templates) && InRoom(renderer)) inside.Add(renderer);
            // The roof keeps the sun off all of it: nothing in the room need cast a shadow.
            foreach (var renderer in inside) renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            var room = new Bounds(casino.TransformPoint(new Vector3(0f, Height * 0.5f, 0f)), Vector3.zero);
            foreach (float x in new[] { -0.5f, 0.5f })
            foreach (float z in new[] { -0.5f, 0.5f })
            foreach (float y in new[] { 0f, 1f })
                room.Encapsulate(casino.TransformPoint(new Vector3(x * Width, y * Height, z * Depth)));
            StaticMerger.Cull(room, inside, InsideSeen);
            return meshes;
        }

        // ----- the building -----
        static void Shell()
        {
            float hw = Width * 0.5f, hd = Depth * 0.5f;
            Box(fixtures, carpet, new Vector3(0f, 0.012f, 0f), new Vector3(Width - Wall, 0.03f, Depth - Wall));

            void WallPiece(Vector3 at, Vector3 size)
            {
                Box(fixtures, wall, at, size);
                Solid(root, at, size, true);
            }
            WallPiece(new Vector3(0f, Height * 0.5f, -hd), new Vector3(Width + Wall, Height, Wall));
            foreach (float x in new[] { -hw, hw }) WallPiece(new Vector3(x, Height * 0.5f, 0f), new Vector3(Wall, Height, Depth));
            float side = (Width - Door) * 0.5f;
            foreach (float x in new[] { -(Door + side) * 0.5f, (Door + side) * 0.5f })
                WallPiece(new Vector3(x, Height * 0.5f, hd), new Vector3(side, Height, Wall));
            WallPiece(new Vector3(0f, (Height + DoorHeight) * 0.5f, hd), new Vector3(Door, Height - DoorHeight, Wall));

            // Wooden panelling and a gold line round the inside.
            foreach (float y in new[] { 0.55f, 1.12f })
            {
                var m = y > 1f ? gold : darkWood;
                var h = y > 1f ? 0.05f : 1.1f;
                Box(fixtures, m, new Vector3(0f, y, -hd + 0.19f), new Vector3(Width - Wall, h, 0.07f));
                foreach (float x in new[] { -hw + 0.19f, hw - 0.19f }) Box(fixtures, m, new Vector3(x, y, 0f), new Vector3(0.07f, h, Depth - Wall));
                foreach (float x in new[] { -(Door + side) * 0.5f, (Door + side) * 0.5f })
                    Box(fixtures, m, new Vector3(x, y, hd - 0.19f), new Vector3(side - 0.15f, h, 0.07f));
            }

            // Ceiling with beams, and the roof above it.
            Box(fixtures, darkWood, new Vector3(0f, Height, 0f), new Vector3(Width, 0.16f, Depth));
            Solid(root, new Vector3(0f, Height + 1.1f, 0f), new Vector3(Width + 0.6f, 2.2f, Depth + 0.6f), true);
            for (float x = -9f; x <= 9f; x += 4.5f)
                Box(fixtures, wood, new Vector3(x, Height - 0.17f, 0f), new Vector3(0.22f, 0.2f, Depth - Wall));
            float rise = 2.4f, half = hd + 0.9f;
            float slope = Mathf.Atan2(rise, half) * Mathf.Rad2Deg, run = Mathf.Sqrt(half * half + rise * rise);
            foreach (float s in new[] { -1f, 1f })
            {
                var at = new Vector3(0f, Height + 0.1f + rise * 0.5f, s * half * 0.5f);
                Box(fixtures, roofing, at, new Vector3(Width + 1.2f, 0.22f, run), new Vector3(s * slope, 0f, 0f));
                Box(fixtures, snowCap, at + new Vector3(0f, 0.22f, 0f), new Vector3(Width + 1f, 0.22f, run - 0.25f), new Vector3(s * slope, 0f, 0f));
            }
            // The gable ends: one board following the underside of the roof (four stacked boxes
            // made a staircase under it).
            var gable = Gable(hd, Height + 0.1f + rise * (1f - hd / half) - 0.12f, Height + 0.1f + rise - 0.12f, 0.16f);
            foreach (float x in new[] { -hw + 0.1f, hw - 0.1f })
            {
                var end = new GameObject("Gable");
                end.transform.SetParent(fixtures, false);
                end.transform.localPosition = new Vector3(x, 0f, 0f);
                end.AddComponent<MeshFilter>().sharedMesh = gable;
                end.AddComponent<MeshRenderer>().sharedMaterial = wood;
            }

            // The front: lit windows, open doors, the sign.
            foreach (float x in new[] { -9f, -5.2f, 5.2f, 9f })
            {
                Box(fixtures, window, new Vector3(x, 2f, hd + 0.17f), new Vector3(2.2f, 1.5f, 0.05f));
                Box(fixtures, gold, new Vector3(x, 2.8f, hd + 0.2f), new Vector3(2.4f, 0.1f, 0.06f));
                Box(fixtures, darkWood, new Vector3(x, 2f, hd + 0.2f), new Vector3(0.09f, 1.55f, 0.05f));
                Box(fixtures, snowCap, new Vector3(x, 1.2f, hd + 0.3f), new Vector3(2.4f, 0.1f, 0.28f));
            }
            foreach (float s in new[] { -1f, 1f })
            {
                // The doors stand open against the outside wall.
                Box(fixtures, darkWood, new Vector3(s * (Door * 0.5f + 0.78f), DoorHeight * 0.5f, hd + 0.27f), new Vector3(1.55f, DoorHeight - 0.1f, 0.09f));
                Box(fixtures, gold, new Vector3(s * (Door * 0.5f + 0.2f), 1.4f, hd + 0.34f), new Vector3(0.06f, 0.4f, 0.06f));
                Box(fixtures, gold, new Vector3(s * (Door * 0.5f + 0.04f), DoorHeight * 0.5f, hd), new Vector3(0.12f, DoorHeight, Wall + 0.08f));
            }
            var planks = make("SignWood", Color.white, 0.05f);
            planks.SetTexture("_BaseMap", SignBuilder.WoodTexture(folder));
            for (int plank = 0; plank < 3; plank++)
                Box(fixtures, planks, new Vector3(0f, 3.62f + plank * 0.42f, hd + 0.28f), new Vector3(10f - (plank % 2) * 0.2f, 0.4f, 0.1f));
            Words(root, "ŞANSLI AYI", new Vector3(0f, 4.3f, hd + 0.36f), 180f, 0.82f, new Color(1f, 0.82f, 0.35f));
            Words(root, "KUMARHANE • yalnızca oyun parası • Hoş Geldiniz", new Vector3(0f, 3.68f, hd + 0.36f), 180f, 0.3f);
            for (int i = 0; i <= 24; i++)
                Part(PrimitiveType.Sphere, fixtures, i % 2 == 0 ? bulbOn : gold, new Vector3(-5.2f + i * (10.4f / 24f), 4.95f, hd + 0.36f), Vector3.one * 0.13f);
            // A mat and two lanterns at the door.
            Box(fixtures, feltRed, new Vector3(0f, 0.02f, hd + 0.9f), new Vector3(Door - 0.2f, 0.03f, 1.5f));
            foreach (float x in new[] { -Door * 0.5f - 1.9f, Door * 0.5f + 1.9f })
                Part(PrimitiveType.Sphere, fixtures, bulbOn, new Vector3(x, 3f, hd + 0.4f), Vector3.one * 0.3f);

            // Light: three warm lamps, each under a chandelier.
            foreach (var at in new[] { new Vector3(-6.4f, 4.2f, -2.4f), new Vector3(5f, 4.2f, -2.4f), new Vector3(0f, 4.2f, 5f) })
            {
                var light = Child(root, "Chandelier Light", at).gameObject.AddComponent<Light>();
                light.type = LightType.Point;
                light.color = new Color(1f, 0.78f, 0.52f);
                light.range = 15f;
                light.intensity = 17f;
                Box(fixtures, gold, at + Vector3.up * 0.62f, new Vector3(0.05f, 0.75f, 0.05f));
                Part(PrimitiveType.Cylinder, fixtures, gold, at + Vector3.up * 0.26f, new Vector3(1.1f, 0.025f, 1.1f));
                for (int i = 0; i < 8; i++)
                    Part(PrimitiveType.Sphere, fixtures, bulbOn, at + Quaternion.Euler(0f, i * 45f, 0f) * new Vector3(0f, 0.36f, 0.52f), Vector3.one * 0.13f);
            }
        }

        /// <summary>
        /// A board shaped like a gable end, across x: from the wall top up to the roof's
        /// underside at the eaves and the ridge. Faces are wound outward from its middle.
        /// </summary>
        static Mesh Gable(float halfDepth, float eave, float apex, float thickness)
        {
            var outline = new[]
            {
                new Vector2(-halfDepth, Height), new Vector2(halfDepth, Height), new Vector2(halfDepth, eave),
                new Vector2(0f, apex), new Vector2(-halfDepth, eave)
            };
            var faces = new List<Vector3[]>();
            var near = new Vector3[outline.Length];
            var far = new Vector3[outline.Length];
            for (int i = 0; i < outline.Length; i++)
            {
                near[i] = new Vector3(-thickness * 0.5f, outline[i].y, outline[i].x);
                far[i] = new Vector3(thickness * 0.5f, outline[i].y, outline[i].x);
            }
            faces.Add(near);
            faces.Add(far);
            for (int i = 0; i < outline.Length; i++)
            {
                int next = (i + 1) % outline.Length;
                faces.Add(new[] { near[i], near[next], far[next], far[i] });
            }
            var middle = new Vector3(0f, (Height + apex) * 0.5f, 0f);
            var vertices = new List<Vector3>();
            var normals = new List<Vector3>();
            var uvs = new List<Vector2>();
            var triangles = new List<int>();
            foreach (var face in faces)
            {
                var corners = (Vector3[])face.Clone();
                var normal = Vector3.Cross(corners[1] - corners[0], corners[2] - corners[0]).normalized;
                var centre = Vector3.zero;
                foreach (var corner in corners) centre += corner / corners.Length;
                if (Vector3.Dot(normal, centre - middle) < 0f)
                {
                    System.Array.Reverse(corners);
                    normal = -normal;
                }
                int start = vertices.Count;
                foreach (var p in corners)
                {
                    vertices.Add(p);
                    normals.Add(normal);
                    uvs.Add(Mathf.Abs(normal.x) > 0.5f ? new Vector2(p.z, p.y) : new Vector2(p.x + p.z, p.y));
                }
                for (int i = 1; i < corners.Length - 1; i++)
                {
                    triangles.Add(start);
                    triangles.Add(start + i);
                    triangles.Add(start + i + 1);
                }
            }
            var mesh = new Mesh { name = "Casino Gable" };
            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateBounds();
            return mesh;
        }

        // ----- things that are copied while the game runs -----
        static void Templates(CasinoFloor floor)
        {
            var shelf = Child(root, "Templates", new Vector3(0f, -5f, 0f));

            var card = Child(shelf, "Card Template", Vector3.zero);
            card.localScale = Vector3.one * 1.38f;          // big enough to read from the seat
            Box(card, white, new Vector3(0f, 0.001f, 0f), new Vector3(0.105f, 0.002f, 0.152f));
            Box(card, feltRed, new Vector3(0f, -0.001f, 0f), new Vector3(0.105f, 0.0018f, 0.152f));
            var face = Child(card, "Face", new Vector3(0f, 0.0028f, 0f));
            face.localRotation = Quaternion.Euler(90f, 0f, 0f);
            Words(face, "A\n♠", Vector3.zero, 0f, 0.064f, Color.black);
            card.gameObject.SetActive(false);
            floor.cardTemplate = card;

            var chip = Part(PrimitiveType.Cylinder, shelf, white, Vector3.zero, new Vector3(0.052f, 0.005f, 0.052f));
            chip.name = "Chip Template";
            chip.gameObject.SetActive(false);
            floor.chipTemplate = chip;

            var note = Box(shelf, skinGreen, Vector3.zero, new Vector3(0.19f, 0.004f, 0.095f));
            note.name = "Note Template";
            note.gameObject.SetActive(false);
            floor.noteTemplate = note;

            var tray = Child(shelf, "Tray Template", Vector3.zero);
            Part(PrimitiveType.Cylinder, tray, metal, Vector3.zero, new Vector3(0.38f, 0.008f, 0.38f));
            var amber = make("Beer", new Color(0.85f, 0.52f, 0.06f), 0.8f);
            foreach (float x in new[] { -0.07f, 0.08f })
            {
                if (PrototypeSceneBuilder.Beer(tray, new Vector3(x, 0.008f, x * 0.5f), 0.85f)) continue;
                Part(PrimitiveType.Cylinder, tray, amber, new Vector3(x, 0.075f, x * 0.5f), new Vector3(0.07f, 0.065f, 0.07f));
                Part(PrimitiveType.Cylinder, tray, white, new Vector3(x, 0.146f, x * 0.5f), new Vector3(0.073f, 0.012f, 0.073f));
            }
            tray.gameObject.SetActive(false);
            floor.trayTemplate = tray;
        }

        static T Station<T>(CasinoFloor floor, Transform at, CasinoGame game, Vector3 eye, Vector3 focus) where T : CasinoStation
        {
            var station = at.gameObject.AddComponent<T>();
            station.game = game;
            station.floor = floor;
            station.eye = Spot(at, "Eye", eye);
            station.focus = Spot(at, "Focus", focus);
            return station;
        }

        // ----- slot machines -----
        static void Slot(CasinoFloor floor, int index, Vector3 at)
        {
            var machine = SlotMachine.All[index];
            var colours = new[] { new Color(0.62f, 0.4f, 0.06f), new Color(0.12f, 0.45f, 0.12f), new Color(0.08f, 0.24f, 0.55f), new Color(0.4f, 0.08f, 0.48f) };
            var paint = make($"Slot{index}", colours[index], 0.55f);
            var slot = Child(root, machine.Name, at, 90f);          // its front faces into the room
            Box(slot, paint, new Vector3(0f, 0.48f, 0f), new Vector3(1.1f, 0.96f, 0.62f));
            Box(slot, paint, new Vector3(0f, 1.52f, -0.05f), new Vector3(1.04f, 1.12f, 0.5f));
            Box(slot, gold, new Vector3(0f, 0.98f, 0.01f), new Vector3(1.14f, 0.07f, 0.66f));
            Box(slot, white, new Vector3(0f, 1.43f, 0.205f), new Vector3(0.86f, 0.36f, 0.02f));      // behind the glass
            foreach (float y in new[] { 1.24f, 1.62f }) Box(slot, gold, new Vector3(0f, y, 0.23f), new Vector3(0.94f, 0.05f, 0.06f));
            foreach (float x in new[] { -0.45f, -0.145f, 0.145f, 0.45f }) Box(slot, gold, new Vector3(x, 1.43f, 0.225f), new Vector3(0.025f, 0.36f, 0.035f));
            Box(slot, darkWood, new Vector3(0f, 1.87f, 0.215f), new Vector3(0.94f, 0.3f, 0.03f));
            Words(slot, machine.Name.ToUpper(new System.Globalization.CultureInfo("tr-TR")), new Vector3(0f, 1.9f, 0.24f), 180f, 0.115f, new Color(1f, 0.85f, 0.4f));
            Words(slot, $"büyük ödül {machine.Top}x", new Vector3(0f, 1.78f, 0.24f), 180f, 0.065f);
            var tray = Box(slot, gold, new Vector3(0f, 1.045f, 0.4f), new Vector3(0.66f, 0.03f, 0.22f));
            Box(slot, gold, new Vector3(0f, 1.075f, 0.505f), new Vector3(0.66f, 0.06f, 0.02f));
            Solid(slot, new Vector3(0f, 1.05f, 0f), new Vector3(1.16f, 2.1f, 0.66f), false);

            var station = Station<SlotStation>(floor, slot, CasinoGame.Slot, new Vector3(0.06f, 1.66f, 1.34f), new Vector3(0f, 1.14f, 0.2f));
            station.machine = index;
            station.tray = Spot(slot, "Chip Tray", new Vector3(0f, 1.066f, 0.4f));
            station.reels = new TextMesh[3];
            for (int i = 0; i < 3; i++)
            {
                // The reel's place holds the symbol; the symbol alone moves up and down in it.
                var window_ = Spot(slot, "Reel " + i, new Vector3((i - 1) * 0.295f, 1.43f, 0.225f));
                Words(window_, machine.Symbols[i], Vector3.zero, 180f, 0.082f, new Color(0.1f, 0.05f, 0.2f));
                station.reels[i] = window_.GetComponentInChildren<TextMesh>();
            }
            var lever = Spot(slot, "Lever", new Vector3(0.62f, 1.22f, 0.02f));
            Box(lever, metal, new Vector3(0f, 0.24f, 0f), new Vector3(0.04f, 0.48f, 0.04f));
            Part(PrimitiveType.Sphere, lever, feltRed, new Vector3(0f, 0.5f, 0f), Vector3.one * 0.12f);
            station.lever = lever;
            var lamps = new List<Renderer>();
            for (int i = 0; i < 9; i++)
                lamps.Add(Part(PrimitiveType.Sphere, slot, bulbOff, new Vector3(-0.44f + i * 0.11f, 2.12f, 0.17f), Vector3.one * 0.065f).GetComponent<Renderer>());
            station.lamps = lamps.ToArray();
            station.lampOn = bulbOn;
            station.lampOff = bulbOff;
            PlaySeat(slot, new Vector3(0f, 0f, 0.96f), 180f, machine.Name, station);
        }

        // ----- roulette -----
        static Mesh WheelMesh()
        {
            int pockets = RouletteStation.Order.Length;
            var vertices = new List<Vector3>();
            var parts = new[] { new List<int>(), new List<int>(), new List<int>() };      // green, red, black
            for (int i = 0; i < pockets; i++)
            {
                int number = RouletteStation.Order[i];
                var list = parts[number == 0 ? 0 : CasinoGames.IsRed(number) ? 1 : 2];
                float a0 = (i - 0.5f) * 360f / pockets, a1 = (i + 0.5f) * 360f / pockets;
                Vector3 P(float angle, float radius, float y) => Quaternion.Euler(0f, angle, 0f) * new Vector3(0f, y, radius);
                int first = vertices.Count;
                vertices.Add(P(a0, 0.18f, 0.035f)); vertices.Add(P(a1, 0.18f, 0.035f));
                vertices.Add(P(a1, 0.39f, 0.04f)); vertices.Add(P(a0, 0.39f, 0.04f));
                list.AddRange(new[] { first, first + 2, first + 1, first, first + 3, first + 2 });
            }
            var mesh = new Mesh { name = "RouletteWheel" };
            mesh.SetVertices(vertices);
            mesh.subMeshCount = 3;
            for (int i = 0; i < 3; i++) mesh.SetTriangles(parts[i], i);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            string path = $"{folder}/RouletteWheel.asset";
            AssetDatabase.DeleteAsset(path);
            AssetDatabase.CreateAsset(mesh, path);
            return mesh;
        }

        static void Table(Transform table, Material cloth, Vector3 centre, float width, float depth)
        {
            // Rounded top, a padded arm rail and turned pedestals, modelled at both table sizes.
            string size = Mathf.Approximately(width, 2.9f) && Mathf.Approximately(depth, 1.25f) ? "29"
                        : Mathf.Approximately(width, 2.1f) && Mathf.Approximately(depth, 0.95f) ? "21" : null;
            if (size != null && Model(table, centre, ("CasinoTable" + size + "Wood", darkWood), ("CasinoTable" + size + "Felt", cloth),
                                      ("CasinoTable" + size + "Pad", black), ("CasinoTable" + size + "Gold", gold)))
                return;
            Box(table, darkWood, centre + Vector3.up * (TableTop - 0.05f), new Vector3(width + 0.14f, 0.08f, depth + 0.14f));
            Box(table, cloth, centre + Vector3.up * (TableTop - 0.01f), new Vector3(width, 0.02f, depth));
            foreach (float x in new[] { -width * 0.36f, width * 0.36f })
            {
                Box(table, darkWood, centre + new Vector3(x, (TableTop - 0.09f) * 0.5f, 0f), new Vector3(0.16f, TableTop - 0.09f, depth * 0.35f));
                Box(table, gold, centre + new Vector3(x, 0.04f, 0f), new Vector3(0.3f, 0.06f, depth * 0.55f));
            }
        }

        static void Roulette(CasinoFloor floor, Vector3 at)
        {
            var table = Child(root, "Roulette", at);
            Table(table, felt, Vector3.zero, 2.9f, 1.25f);
            Solid(table, new Vector3(0f, 0.45f, 0f), new Vector3(3f, 0.9f, 1.35f), false);

            var bowl = new Vector3(-0.86f, TableTop, 0f);
            Part(PrimitiveType.Cylinder, table, darkWood, bowl + Vector3.up * 0.03f, new Vector3(1.04f, 0.035f, 1.04f));
            Part(PrimitiveType.Cylinder, table, wood, bowl + Vector3.up * 0.055f, new Vector3(0.94f, 0.025f, 0.94f));
            var spinning = Spot(table, "Wheel", bowl + Vector3.up * 0.05f);
            var face = new GameObject("Pockets");
            face.transform.SetParent(spinning, false);
            face.transform.localPosition = Vector3.up * 0.002f;
            face.AddComponent<MeshFilter>().sharedMesh = WheelMesh();
            face.AddComponent<MeshRenderer>().sharedMaterials = new[]
            {
                make("Chip25", new Color(0.05f, 0.5f, 0.2f), 0.4f), make("Chip5", new Color(0.75f, 0.05f, 0.06f), 0.4f), black
            };
            Part(PrimitiveType.Cylinder, spinning, gold, Vector3.up * 0.05f, new Vector3(0.34f, 0.02f, 0.34f));
            Part(PrimitiveType.Sphere, spinning, gold, Vector3.up * 0.11f, new Vector3(0.1f, 0.14f, 0.1f));
            foreach (float turn in new[] { 0f, 90f })
                Box(spinning, gold, Vector3.up * 0.11f, new Vector3(0.28f, 0.016f, 0.022f), new Vector3(0f, turn, 0f));
            for (int i = 0; i < RouletteStation.Order.Length; i++)
            {
                var holder = Spot(spinning, "Number", Quaternion.Euler(0f, i * 360f / 37f, 0f) * new Vector3(0f, 0.047f, 0.348f), i * 360f / 37f);
                var flat = Spot(holder, "Flat", Vector3.zero);
                flat.localRotation = Quaternion.Euler(90f, 0f, 0f);
                Words(flat, RouletteStation.Order[i].ToString(), Vector3.zero, 0f, 0.032f, Color.white);
            }
            var ball = Part(PrimitiveType.Sphere, table, white, bowl + new Vector3(0f, 0.14f, 0.43f), Vector3.one * 0.036f);

            var station = Station<RouletteStation>(floor, table, CasinoGame.Roulette, new Vector3(0.42f, 1.92f, 1.14f), new Vector3(-0.12f, 0.52f, -0.12f));
            station.wheel = spinning;
            station.ball = ball;
            // The cloth: a grid of the numbers with the zero beside it, the dozens and the even-money
            // bets below, and the three columns at the end. Seen from the seat, left is +x.
            var spots = new Transform[CasinoRules.SpotCount];
            var green = make("Chip25", new Color(0.05f, 0.5f, 0.2f), 0.4f);
            const float Cell = 0.1f, Near = 0.12f;            // a number's cell, and the z of the row of 1, 4, 7 ...
            float Z(int row) => Near - row * Cell;
            Box(table, cream, new Vector3(0.6f, TableTop + 0.001f, 0.12f), new Vector3(1.5f, 0.0015f, 0.52f));
            void Cloth(int spot, Material colour, string label, Vector3 centre, Vector2 size, float text)
            {
                var place = new Vector3(centre.x, TableTop + 0.004f, centre.z);
                Box(table, colour, place, new Vector3(size.x - 0.008f, 0.003f, size.y - 0.008f));
                if (label.Length > 0)
                {
                    var flat = Spot(table, "Label", place + new Vector3(0f, 0.003f, 0f));
                    flat.localRotation = Quaternion.Euler(90f, 180f, 0f);
                    Words(flat, label, Vector3.zero, 0f, text);
                }
                spots[spot] = Spot(table, "Bet " + spot, place + new Vector3(0f, 0.004f, 0f));
            }
            Cloth(0, green, "0", new Vector3(1.25f, 0f, Z(1)), new Vector2(Cell, Cell * 3f), 0.05f);
            for (int n = 1; n <= 36; n++)
            {
                int column = (n - 1) / 3, row = (n - 1) % 3;
                var colour = CasinoGames.IsRed(n) ? feltRed : black;
                Cloth(n, colour, n.ToString(), new Vector3(1.15f - column * Cell, 0f, Z(row)), new Vector2(Cell, Cell), 0.042f);
            }
            for (int d = 0; d < 3; d++)
                Cloth(37 + d, felt, $"{d * 12 + 1}-{d * 12 + 12}", new Vector3(1f - d * 0.4f, 0f, Z(0) + Cell), new Vector2(0.4f, Cell), 0.05f);
            for (int c = 0; c < 3; c++)
                Cloth(40 + c, felt, "2:1", new Vector3(-0.05f, 0f, Z(c)), new Vector2(Cell, Cell), 0.04f);
            // Low, even, red, black, odd, high.
            (int spot, Material colour, string label)[] outside =
            {
                (43, felt, "1-18"), (44, felt, "ÇİFT"), (45, feltRed, "KIRMIZI"), (46, black, "SİYAH"), (47, felt, "TEK"), (48, felt, "19-36")
            };
            for (int k = 0; k < outside.Length; k++)
                Cloth(outside[k].spot, outside[k].colour, outside[k].label, new Vector3(1.1f - k * 0.2f, 0f, Z(0) + Cell * 2f), new Vector2(0.2f, Cell), 0.04f);
            // A board that shows the number that came up.
            Box(table, black, new Vector3(1.28f, TableTop + 0.28f, -0.5f), new Vector3(0.34f, 0.26f, 0.05f));
            Box(table, gold, new Vector3(1.28f, TableTop + 0.08f, -0.5f), new Vector3(0.04f, 0.16f, 0.04f));
            var shown = Spot(table, "Number Board", new Vector3(1.28f, TableTop + 0.28f, -0.468f));
            Words(shown, "-", Vector3.zero, 180f, 0.16f, new Color(1f, 0.85f, 0.35f));
            station.display = shown.GetComponentInChildren<TextMesh>();
            station.betSpots = spots;

            PlaySeat(table, new Vector3(0.45f, 0f, 0.76f), 180f, "Rulet masası", station);
            standing.Add(Spot(root, "Croupier", at + new Vector3(0.1f, 0f, -1.05f), 0f));
        }

        // ----- cards -----
        static void Blackjack(CasinoFloor floor, Vector3 at)
        {
            var table = Child(root, "Blackjack", at);
            // A half-moon table: flat toward the dealer.
            Table(table, felt, new Vector3(0f, 0f, 0.18f), 2.1f, 0.95f);
            foreach (float x in new[] { -1.05f, 1.05f })
            {
                Part(PrimitiveType.Cylinder, table, darkWood, new Vector3(x, TableTop - 0.052f, 0.18f), new Vector3(1.09f, 0.04f, 1.09f));
                Part(PrimitiveType.Cylinder, table, felt, new Vector3(x, TableTop - 0.012f, 0.18f), new Vector3(0.95f, 0.011f, 0.95f));
            }
            Box(table, gold, new Vector3(0f, TableTop + 0.001f, 0.12f), new Vector3(1.9f, 0.002f, 0.012f));
            var words = Spot(table, "Cloth Words", new Vector3(0f, TableTop + 0.004f, 0.27f));
            words.localRotation = Quaternion.Euler(90f, 180f, 0f);
            Words(words, "BLACKJACK 3 : 2  •  KASA 17'DE DURUR", Vector3.zero, 0f, 0.06f, new Color(0.9f, 0.75f, 0.35f));
            Solid(table, new Vector3(0f, 0.45f, 0.18f), new Vector3(2.9f, 0.9f, 1.05f), false);
            var shoe = Box(table, black, new Vector3(0.82f, TableTop + 0.06f, -0.06f), new Vector3(0.17f, 0.11f, 0.26f), new Vector3(0f, -25f, 0f));

            var station = Station<CardStation>(floor, table, CasinoGame.Blackjack, new Vector3(0f, 1.95f, 1.2f), new Vector3(0f, 0.48f, 0.04f));
            station.shoe = shoe;
            station.hands = new[]
            {
                Spot(table, "Your Cards", new Vector3(0f, TableTop, 0.45f), 180f),
                Spot(table, "Dealer Cards", new Vector3(0f, TableTop, -0.08f), 180f),
                Spot(table, "Split Cards", new Vector3(0f, TableTop, 0.45f), 180f)
            };
            // Your bet, the bet on a split hand, and insurance.
            station.chipSpots = new[]
            {
                Spot(table, "Your Bet", new Vector3(0.38f, TableTop, 0.52f)),
                Spot(table, "Split Bet", new Vector3(-0.38f, TableTop, 0.52f)),
                Spot(table, "Insurance", new Vector3(0.72f, TableTop, 0.26f))
            };
            var insured = Spot(table, "Insurance Words", new Vector3(0.72f, TableTop + 0.004f, 0.14f));
            insured.localRotation = Quaternion.Euler(90f, 180f, 0f);
            Words(insured, "SİGORTA", Vector3.zero, 0f, 0.04f, new Color(0.9f, 0.75f, 0.35f));
            PlaySeat(table, new Vector3(0f, 0f, 0.8f), 180f, "Blackjack masası", station);
            Chair(fixtures, at + new Vector3(-1.2f, 0f, 0.8f), 180f);
            seated.Add(Spot(root, "Blackjack Guest", at + new Vector3(-1.2f, 0f, 0.8f), 180f));
            Chair(fixtures, at + new Vector3(1.2f, 0f, 0.8f), 180f);
            standing.Add(Spot(root, "Blackjack Dealer", at + new Vector3(0f, 0f, -0.82f), 0f));
        }

        static void Poker(CasinoFloor floor, Vector3 at)
        {
            var table = Child(root, "Poker", at);
            Part(PrimitiveType.Cylinder, table, darkWood, new Vector3(0f, TableTop - 0.05f, 0f), new Vector3(3.55f, 0.04f, 2.3f));
            Part(PrimitiveType.Cylinder, table, black, new Vector3(0f, TableTop - 0.017f, 0f), new Vector3(3.42f, 0.014f, 2.18f));
            Part(PrimitiveType.Cylinder, table, felt, new Vector3(0f, TableTop - 0.008f, 0f), new Vector3(3.1f, 0.008f, 1.9f));
            Part(PrimitiveType.Cylinder, table, darkWood, new Vector3(0f, 0.36f, 0f), new Vector3(0.8f, 0.34f, 0.8f));
            Part(PrimitiveType.Cylinder, table, gold, new Vector3(0f, 0.03f, 0f), new Vector3(1.4f, 0.025f, 1.4f));
            Solid(table, new Vector3(0f, 0.45f, 0f), new Vector3(3.1f, 0.9f, 2.05f), false);
            var shoe = Box(table, black, new Vector3(0.62f, TableTop + 0.04f, -0.42f), new Vector3(0.14f, 0.08f, 0.2f), new Vector3(0f, 30f, 0f));

            var station = Station<CardStation>(floor, table, CasinoGame.Poker, new Vector3(0f, 2.08f, 1.65f), new Vector3(0f, 0.42f, 0.05f));
            station.shoe = shoe;
            station.hands = new[]
            {
                Spot(table, "Your Cards", new Vector3(0f, TableTop, 0.7f), 180f),
                Spot(table, "Mira Cards", new Vector3(-1.2f, TableTop, 0f), 90f),
                Spot(table, "Kaya Cards", new Vector3(0f, TableTop, -0.7f), 0f),
                Spot(table, "Deniz Cards", new Vector3(1.2f, TableTop, 0f), -90f),
                Spot(table, "Board", new Vector3(0f, TableTop, 0.02f), 180f)
            };
            station.chipSpots = new[] { Spot(table, "Pot", new Vector3(0f, TableTop, -0.3f)) };
            PlaySeat(table, new Vector3(0f, 0f, 1.2f), 180f, "Poker masası", station);
            foreach (var (name, place, turn) in new[]
                     {
                         ("Mira", new Vector3(-1.85f, 0f, 0f), 90f), ("Kaya", new Vector3(0f, 0f, -1.22f), 0f), ("Deniz", new Vector3(1.85f, 0f, 0f), -90f)
                     })
            {
                Chair(fixtures, at + place, turn);
                seated.Add(Spot(root, name, at + place, turn));
            }
        }

        // ----- the cashier and the bar -----
        static void Cashier(CasinoFloor floor, Vector3 at)
        {
            var desk = Child(root, "Cashier", at);
            Box(desk, darkWood, new Vector3(0f, 0.55f, 0f), new Vector3(3.8f, 1.1f, 0.75f));
            Box(desk, gold, new Vector3(0f, 1.13f, 0f), new Vector3(3.95f, 0.06f, 0.86f));
            Solid(desk, new Vector3(0f, 0.65f, 0f), new Vector3(3.95f, 1.3f, 0.86f), false);
            // The window: brass bars either side of an open middle.
            for (float x = -1.85f; x <= 1.86f; x += 0.185f)
                if (Mathf.Abs(x) > 0.75f) Box(desk, gold, new Vector3(x, 1.75f, -0.16f), new Vector3(0.025f, 1.2f, 0.025f));
            Box(desk, darkWood, new Vector3(0f, 2.52f, -0.16f), new Vector3(3.95f, 0.46f, 0.14f));
            foreach (float x in new[] { -1.93f, 1.93f }) Box(desk, darkWood, new Vector3(x, 1.75f, -0.16f), new Vector3(0.12f, 1.2f, 0.12f));
            Words(desk, "KASA  •  FİŞ AL / BOZDUR", new Vector3(0f, 2.52f, -0.082f), 180f, 0.2f, new Color(1f, 0.85f, 0.4f));
            for (int i = 0; i < 5; i++)
                for (int k = 0; k < 6 - i % 3; k++)
                    Part(PrimitiveType.Cylinder, desk, floor.chipColours[i], new Vector3(-1.6f + i * 0.13f, 1.168f + k * 0.011f, -0.2f), new Vector3(0.1f, 0.005f, 0.1f));

            var station = desk.gameObject.AddComponent<CashierStation>();
            station.floor = floor;
            station.yours = Spot(desk, "Your Side", new Vector3(0f, 1.17f, 0.25f));
            station.theirs = Spot(desk, "Cashier Side", new Vector3(0f, 1.17f, -0.24f));
            floor.cashier = station;
            station.eye = Spot(desk, "Eye", new Vector3(1.55f, 2.2f, 0.95f));
            station.focus = Spot(desk, "Focus", new Vector3(0.05f, 0.82f, -0.05f));
            var use = Spot(desk, "Use Cashier", new Vector3(0f, 0f, 1.05f)).gameObject.AddComponent<Interactable>();
            use.kind = PlaceKind.Cashier;
            use.title = "Kasa";
            use.cashier = station;
            use.reach = 1.6f;
            // Third of the standing staff.
            standing.Add(Spot(root, "Cashier Clerk", at + new Vector3(0f, 0f, -0.78f), 0f));
        }

        static void Bar(CasinoFloor floor, Vector3 at)
        {
            var bar = Child(root, "Casino Bar", at);
            Box(bar, darkWood, new Vector3(0f, 0.55f, 0f), new Vector3(4.8f, 1.1f, 0.65f));
            Box(bar, wood, new Vector3(0f, 1.13f, 0.03f), new Vector3(5f, 0.07f, 0.82f));
            Box(bar, gold, new Vector3(0f, 0.2f, 0.42f), new Vector3(4.8f, 0.04f, 0.04f));
            Solid(bar, new Vector3(0f, 0.65f, 0f), new Vector3(5f, 1.3f, 0.82f), false);
            // Shelves of bottles behind the barman.
            Box(bar, darkWood, new Vector3(0f, 1.45f, -1.75f), new Vector3(4.6f, 2.5f, 0.2f));
            var bottles = new[]
            {
                make("BottleGreen", new Color(0.05f, 0.35f, 0.15f), 0.85f), make("Beer", new Color(0.85f, 0.52f, 0.06f), 0.8f),
                make("BottleRed", new Color(0.35f, 0.02f, 0.04f), 0.85f), make("BottleClear", new Color(0.6f, 0.75f, 0.8f), 0.9f)
            };
            for (int shelf = 0; shelf < 3; shelf++)
            {
                Box(bar, gold, new Vector3(0f, 1.2f + shelf * 0.55f, -1.57f), new Vector3(4.4f, 0.035f, 0.22f));
                for (int i = 0; i < 22; i++)
                {
                    var m = bottles[(i * 7 + shelf * 3) % bottles.Length];
                    float tall = 0.14f + ((i + shelf) % 3) * 0.025f;
                    // Filled bottles of tinted glass with labels; plain cylinders if the model is missing.
                    if (PrototypeSceneBuilder.Bottle(bar, new Vector3(-2.1f + i * 0.2f, 1.22f + shelf * 0.55f, -1.57f), tall * 2.53f / 0.318f,
                                                     (i * 7 + shelf * 3) % bottles.Length)) continue;
                    Part(PrimitiveType.Cylinder, bar, m, new Vector3(-2.1f + i * 0.2f, 1.22f + shelf * 0.55f + tall, -1.57f), new Vector3(0.09f, tall, 0.09f));
                    Part(PrimitiveType.Cylinder, bar, m, new Vector3(-2.1f + i * 0.2f, 1.22f + shelf * 0.55f + tall * 2.25f, -1.57f), new Vector3(0.035f, tall * 0.28f, 0.035f));
                }
            }
            Words(bar, "BAR", new Vector3(0f, 2.95f, -1.63f), 180f, 0.34f, new Color(1f, 0.85f, 0.4f));
            for (int i = 0; i < 4; i++)
            {
                var stool = new Vector3(-1.5f + i * 1f, 0f, 0.82f);
                Chair(fixtures, at + stool, 180f);
                if (i == 1) seated.Add(Spot(root, "Bar Guest", at + stool, 180f));
            }
            var use = Spot(bar, "Use Bar", new Vector3(1.5f, 0f, 1.3f)).gameObject.AddComponent<Interactable>();
            use.kind = PlaceKind.Bar;
            use.title = "Kumarhane barı";
            use.reach = 1.8f;
            standing.Add(Spot(root, "Barman", at + new Vector3(0.2f, 0f, -0.85f), 0f));
        }

        /// <summary>A person standing about with nothing to do but watch, chat and drink.</summary>
        static void Idler(string name, Vector3 at, float yaw) => idlers.Add(Spot(root, name, at, yaw));

        /// <summary>The casino's idle customers: they watch the games, chat over a drink and wait at the cashier.</summary>
        static void Customers()
        {
            Idler("Slot Watcher", new Vector3(-9.3f, 0f, -5.7f), -90f);
            Idler("Roulette Punter", new Vector3(-2.7f, 0f, -4f), -90f);
            Idler("Poker Railbird", new Vector3(4.7f, 0f, -4f), 90f);
            Idler("Chatter A", new Vector3(3.1f, 0f, 3.1f), 90f);
            Idler("Chatter B", new Vector3(4.2f, 0f, 3.1f), -90f);
            Idler("Cashier Queue", new Vector3(7f, 0f, 6.6f), 180f);
            Idler("Bar Regular", new Vector3(-5f, 0f, 5.9f), -90f);
            // The second chair at the blackjack table has someone in it too.
            seated.Add(Spot(root, "Blackjack Guest 2", new Vector3(2.4f, 0f, -3.8f), 180f));

            // A cocktail table for the two who are chatting, with their drinks on it.
            var table = Child(fixtures, "Cocktail Table", new Vector3(3.65f, 0f, 3.1f));
            Part(PrimitiveType.Cylinder, table, darkWood, new Vector3(0f, 0.55f, 0f), new Vector3(0.7f, 0.025f, 0.7f));
            Part(PrimitiveType.Cylinder, table, gold, new Vector3(0f, 0.28f, 0f), new Vector3(0.06f, 0.28f, 0.06f));
            Part(PrimitiveType.Cylinder, table, gold, new Vector3(0f, 0.015f, 0f), new Vector3(0.4f, 0.015f, 0.4f));
            Part(PrimitiveType.Cylinder, table, darkWood, new Vector3(0f, 1.02f, 0f), new Vector3(0.7f, 0.05f, 0.7f));
            Part(PrimitiveType.Cylinder, table, gold, new Vector3(0f, 0.76f, 0f), new Vector3(0.07f, 0.24f, 0.07f));
            var amber = make("Beer", new Color(0.85f, 0.52f, 0.06f), 0.8f);
            foreach (float x in new[] { -0.15f, 0.12f })
                if (!PrototypeSceneBuilder.Beer(table, new Vector3(x, 1.045f, 0.05f), 0.8f))
                    Part(PrimitiveType.Cylinder, table, amber, new Vector3(x, 1.1f, 0.05f), new Vector3(0.07f, 0.06f, 0.07f));
            Solid(table, new Vector3(0f, 0.55f, 0f), new Vector3(0.7f, 1.1f, 0.7f), false);
        }

        /// <summary>
        /// The room's finishing touches: rugs under the tables, lamps over them, framed pictures,
        /// sconces, curtains at the windows and a jackpot sign over the slot machines.
        /// </summary>
        static void Details()
        {
            float hw = Width * 0.5f, hd = Depth * 0.5f;
            var shade = make("LampShade", new Color(0.05f, 0.3f, 0.18f), 0.5f);
            var rug = make("TableRug", new Color(0.22f, 0.03f, 0.1f), 0.04f);
            var tables = new[]
            {
                (at: new Vector3(-4.6f, 0f, -4.2f), radius: 2f), (at: new Vector3(1.2f, 0f, -4.6f), radius: 2.1f), (at: new Vector3(7.2f, 0f, -3.6f), radius: 2.5f)
            };
            foreach (var (at, radius) in tables)
            {
                // A round rug with a gold ring, and a green-shaded lamp hanging over the table.
                Part(PrimitiveType.Cylinder, fixtures, gold, at + new Vector3(0f, 0.031f, 0f), new Vector3(radius * 2f + 0.14f, 0.005f, radius * 2f + 0.14f));
                Part(PrimitiveType.Cylinder, fixtures, rug, at + new Vector3(0f, 0.035f, 0f), new Vector3(radius * 2f, 0.005f, radius * 2f));
                Box(fixtures, black, at + new Vector3(0f, (Height + 3.45f) * 0.5f, 0f), new Vector3(0.012f, Height - 3.45f, 0.012f));
                Part(PrimitiveType.Cylinder, fixtures, shade, at + new Vector3(0f, 3.45f, 0f), new Vector3(0.62f, 0.05f, 0.62f));
                Part(PrimitiveType.Cylinder, fixtures, gold, at + new Vector3(0f, 3.4f, 0f), new Vector3(0.66f, 0.01f, 0.66f));
                Part(PrimitiveType.Sphere, fixtures, bulbOn, at + new Vector3(0f, 3.32f, 0f), Vector3.one * 0.12f);
            }

            // Framed pictures of the mountain: on the right wall and either side of the bear.
            var sky = make("PaintingSky", new Color(0.1f, 0.2f, 0.4f), 0.1f);
            var rock = make("PaintingRock", new Color(0.18f, 0.2f, 0.26f), 0.1f);
            void Picture(Vector3 at, float yaw, float height)
            {
                var frame = Child(fixtures, "Picture", at, yaw);
                Box(frame, gold, Vector3.zero, new Vector3(1.5f, height + 0.12f, 0.05f));
                Box(frame, sky, new Vector3(0f, 0f, -0.03f), new Vector3(1.38f, height, 0.02f));
                Box(frame, rock, new Vector3(0.1f, -height * 0.12f, -0.045f), new Vector3(0.5f, 0.5f, 0.01f), new Vector3(0f, 0f, 45f));
                Box(frame, rock, new Vector3(-0.32f, -height * 0.2f, -0.045f), new Vector3(0.34f, 0.34f, 0.01f), new Vector3(0f, 0f, 45f));
                Box(frame, snowCap, new Vector3(0.1f, height * 0.04f, -0.052f), new Vector3(0.16f, 0.16f, 0.01f), new Vector3(0f, 0f, 45f));
            }
            // A picture faces the way its -z side points.
            foreach (float z in new[] { -6.2f, -2.4f, 1.4f }) Picture(new Vector3(hw - 0.19f, 2.55f, z), 90f, 1f);
            foreach (float x in new[] { -7.6f, 7.6f }) Picture(new Vector3(x, 2.55f, -hd + 0.19f), 180f, 1f);

            // Wall lamps between the pictures.
            foreach (var (at, yaw) in new[]
                     {
                         (new Vector3(hw - 0.2f, 2.9f, -4.3f), 90f), (new Vector3(hw - 0.2f, 2.9f, -0.5f), 90f), (new Vector3(hw - 0.2f, 2.9f, 3.4f), 90f),
                         (new Vector3(-4f, 2.9f, -hd + 0.2f), 180f), (new Vector3(4f, 2.9f, -hd + 0.2f), 180f)
                     })
            {
                var lamp = Child(fixtures, "Wall Lamp", at, yaw);
                Box(lamp, gold, Vector3.zero, new Vector3(0.22f, 0.4f, 0.04f));
                Box(lamp, gold, new Vector3(0f, 0f, -0.08f), new Vector3(0.05f, 0.05f, 0.14f));
                Part(PrimitiveType.Sphere, lamp, bulbOn, new Vector3(0f, 0.16f, -0.15f), Vector3.one * 0.16f);
            }

            // Curtains and a pelmet at each window on the front wall.
            foreach (float x in new[] { -9f, -5.2f, 5.2f, 9f })
            {
                foreach (float side in new[] { -1.4f, 1.4f })
                {
                    Box(fixtures, velvet, new Vector3(x + side, 1.95f, hd - 0.3f), new Vector3(0.5f, 2.5f, 0.12f));
                    Box(fixtures, gold, new Vector3(x + side, 0.68f, hd - 0.3f), new Vector3(0.52f, 0.04f, 0.14f));
                }
                Box(fixtures, velvet, new Vector3(x, 3.2f, hd - 0.3f), new Vector3(3.3f, 0.24f, 0.16f));
                Box(fixtures, gold, new Vector3(x, 3.06f, hd - 0.3f), new Vector3(3.3f, 0.03f, 0.18f));
            }

            // A jackpot sign over the slot machines, with a row of bulbs under it.
            Box(fixtures, black, new Vector3(-hw + 0.17f, 3.45f, -3.45f), new Vector3(0.06f, 0.95f, 7.8f));
            Box(fixtures, gold, new Vector3(-hw + 0.2f, 3.45f, -3.45f), new Vector3(0.03f, 1.05f, 7.9f));
            Words(fixtures, "JACKPOT", new Vector3(-hw + 0.22f, 3.5f, -3.45f), -90f, 0.55f, new Color(1f, 0.82f, 0.35f));
            Words(fixtures, "dört makine • dört şans", new Vector3(-hw + 0.22f, 3.08f, -3.45f), -90f, 0.2f);
            for (int i = 0; i <= 10; i++)
                Part(PrimitiveType.Sphere, fixtures, i % 2 == 0 ? bulbOn : gold, new Vector3(-hw + 0.24f, 2.85f, -7.1f + i * 0.72f), Vector3.one * 0.09f);

            // Gold medallions on the ceiling beams.
            foreach (float x in new[] { -9f, -4.5f, 4.5f, 9f })
                Part(PrimitiveType.Cylinder, fixtures, gold, new Vector3(x, Height - 0.28f, 0f), new Vector3(0.5f, 0.02f, 0.5f));
        }

        static void Decoration()
        {
            var leaf = make("PineNeedles", new Color(0.06f, 0.22f, 0.12f), 0.05f);
            foreach (var at in new[] { new Vector3(-2.6f, 0f, 8.1f), new Vector3(2.6f, 0f, 8.1f), new Vector3(11f, 0f, 1f), new Vector3(11f, 0f, -7.8f), new Vector3(-1.7f, 0f, -8f) })
            {
                Part(PrimitiveType.Cylinder, fixtures, gold, at + Vector3.up * 0.28f, new Vector3(0.6f, 0.28f, 0.6f));
                Solid(fixtures, at + Vector3.up * 0.9f, new Vector3(0.7f, 1.8f, 0.7f), false);
                for (int i = 0; i < 4; i++)
                    Part(PrimitiveType.Sphere, fixtures, leaf, at + Vector3.up * (0.75f + i * 0.3f), new Vector3(0.75f - i * 0.15f, 0.42f, 0.75f - i * 0.15f));
            }
            // A red carpet from the door, with brass posts and ropes.
            Box(fixtures, feltRed, new Vector3(0f, 0.032f, 5.4f), new Vector3(2.2f, 0.012f, 6.8f));
            foreach (float x in new[] { -1.35f, 1.35f })
            {
                for (float z = 4.4f; z <= 8.1f; z += 1.8f)
                {
                    Part(PrimitiveType.Cylinder, fixtures, gold, new Vector3(x, 0.5f, z), new Vector3(0.07f, 0.5f, 0.07f));
                    Part(PrimitiveType.Sphere, fixtures, gold, new Vector3(x, 1.02f, z), Vector3.one * 0.13f);
                }
                Box(fixtures, velvet, new Vector3(x, 0.88f, 6.2f), new Vector3(0.05f, 0.05f, 3.6f));
                // The rope line is a railing: nobody walks through it.
                Solid(fixtures, new Vector3(x, 0.55f, 6.25f), new Vector3(0.2f, 1.1f, 3.85f), false);
            }
            // The house's bear, and the rules of the house.
            Words(fixtures, "ŞANSLI AYI", new Vector3(0f, 3.7f, -Depth * 0.5f + 0.2f), 180f, 0.7f, new Color(1f, 0.82f, 0.35f));
            Words(fixtures, "Yalnızca oyun parası ile oynanır.", new Vector3(0f, 3.05f, -Depth * 0.5f + 0.2f), 180f, 0.24f);
        }
    }
}
