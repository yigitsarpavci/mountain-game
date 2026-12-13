using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace Mountain.EditorTools
{
    /// <summary>
    /// The village at the foot of the first lift: a street of snowy-roofed shops, a cafe
    /// terrace, a food stand, a bar, a casino and some places that are only a funny sign.
    /// </summary>
    static class VillageBuilder
    {
        static Transform root;
        static System.Func<string, Color, float, Material> make;
        static Material timber, snow, packedSnow, door, post, window, lampGlow;
        static readonly List<Transform> npcSeats = new();
        static string houseFolder;
        // Hand-built look: grain, masonry and shingles drawn in code, shared by every house.
        static Material beam, masonry, ledge, shingle, deck, ice, red, green, logBark, logEnd, iron, flame, bulbRed, bulbGreen;
        static Material[] shutters;
        static Texture2D plankMap, plasterMap;
        static int houses;
        static readonly Dictionary<Vector3, Mesh> boxMeshes = new();
        static Mesh cone, pyramid, dome, gem, benchModel, barrelModel, trail;
        static Mesh[] drifts, icicleClumps;
        // Chalet trimmings modelled in Blender (Tools/Blender/chalet_parts.py); null when missing.
        static Mesh eaveSnow, ridgeSnow, balconyBoard, rafterEnd, chimneyHood, chimneyHoodSnow;
        static Mesh lampPlinth, lampBase, lampShaft, lampCollar, lanternFrame, lanternGlass, lanternSnow;

        static Material Glow(string folder, string name, Color day, Color night)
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
            EditorUtility.SetDirty(material);
            return material;
        }

        /// <summary>Builds the village and returns the seats where other people sit.</summary>
        public static Transform[] Build(string folder, System.Func<string, Color, float, Material> material, out CasinoFloor casinoFloor)
        {
            make = material;
            houseFolder = folder;
            npcSeats.Clear();
            var map = MountainShape.Map;
            root = new GameObject("Village").transform;
            root.SetPositionAndRotation(new Vector3(map.Village.x, MountainShape.VillageHeight, map.Village.y),
                                        Quaternion.Euler(0f, map.VillageYaw, 0f));

            timber = material("StationWood", new Color(0.42f, 0.26f, 0.13f), 0.1f);
            snow = material("SnowCap", new Color(0.86f, 0.9f, 0.96f), 0.1f);
            packedSnow = material("PackedSnow", new Color(0.74f, 0.79f, 0.87f), 0.15f);     // trodden paths: greyer, packed
            door = material("VillageDoor", new Color(0.18f, 0.1f, 0.06f), 0.2f);
            post = material("LampSteel", new Color(0.3f, 0.33f, 0.38f), 0.5f);
            MakeLook();
            window = Glow(folder, "WindowGlow", new Color(0.22f, 0.3f, 0.38f), new Color(1.45f, 0.58f, 0.17f));
            lampGlow = Glow(folder, "StreetGlow", new Color(0.8f, 0.76f, 0.6f), new Color(2.6f, 0.74f, 0.1f));
            Material Plaster(string name, Color c) => material(name, c, 0.05f);

            // The street runs along z: +z leads to the lift. Buildings stand on both sides, facing it.
            // The casino is a real room you walk into, set back from the street.
            casinoFloor = CasinoBuilder.Build(root, new Vector3(-23.6f, 0f, 22f), 90f, folder, material);

            var cafe = House(new Vector3(19f, 0f, 22f), -90f, 11f, 8f, 4.4f, Plaster("CafeWall", new Color(0.9f, 0.76f, 0.53f)),
                             "KAR KAFE", "Sıcak çikolata • Banitsa", 0f);
            Terrace(cafe);

            var shop = House(new Vector3(19f, 0f, 3f), -90f, 10f, 8f, 4.2f, Plaster("ShopWall", new Color(0.24f, 0.42f, 0.54f)),
                             "PİRİN SPOR", "Kayak • Mont • Takım", 4.6f);
            Place(shop, PlaceKind.Shop, "Pirin Spor", 4.9f);
            SkiRack(shop);

            var bar = House(new Vector3(-19f, 0f, 3f), 90f, 11f, 8f, 4.2f, Plaster("BarWall", new Color(0.58f, 0.37f, 0.2f)),
                            "MEHANA", "Après-Ski Bar", 4.6f);
            Place(bar, PlaceKind.Bar, "Mehana Après-Ski Bar", 4.9f);
            foreach (float x in new[] { -4.2f, 3.4f, 4.4f }) Barrel(bar, new Vector3(x, 0f, 4.8f), 1f);
            Mug(bar, new Vector3(-4.3f, 0.875f, 4.85f));
            Mug(bar, new Vector3(-4.05f, 0.875f, 4.7f));

            Stand(new Vector3(11.5f, 0f, -13f), -90f);

            // Places that are only a front and a name. Their doors stay shut.
            House(new Vector3(-19f, 0f, -16f), 90f, 10f, 8f, 4.4f, Plaster("ClubWall", new Color(0.27f, 0.17f, 0.34f)),
                  "BAR FLAMİNGO", "Karaoke • Canlı Müzik", 4.6f);
            House(new Vector3(19f, 0f, -28f), -90f, 9f, 7.5f, 4f, Plaster("SockWall", new Color(0.5f, 0.12f, 0.2f)),
                  "KIVILCIM", "Dağ Tekstili • Termal Giyim", 4.6f);
            House(new Vector3(-19f, 0f, -33f), 90f, 8f, 7f, 3.8f, Plaster("BarberWall", new Color(0.62f, 0.68f, 0.64f)),
                  "BANSKO KUAFÖR", "Saç • Bakım", 4.6f);
            House(new Vector3(19f, 0f, -45f), -90f, 8f, 7f, 3.8f, Plaster("PharmacyWall", new Color(0.92f, 0.93f, 0.88f)),
                  "DAĞ ECZANESİ", "İlk Yardım • Güneş Koruyucu", 4.6f);
            House(new Vector3(-19f, 0f, 40f), 90f, 9f, 7f, 3.8f, Plaster("OfficeWall", new Color(0.76f, 0.6f, 0.4f)),
                  "KAYIP EŞYA OFİSİ", "Her gün 09.00 - 17.00", 4.6f);
            House(new Vector3(19f, 0f, 40f), -90f, 9f, 7f, 3.8f, Plaster("SchoolWall", new Color(0.42f, 0.56f, 0.36f)),
                  "MASAJ & SPA", "Sporcu Masajı • Sauna", 4.6f);

            BackStreets(Plaster);
            Benches();
            FirePit(new Vector3(-6.5f, 0f, -2f));
            StreetLights();
            Snowman(new Vector3(7.4f, 0f, 33f), 200f);
            Snowman(new Vector3(-8.2f, 0f, -26f), 40f);

            var arch = Child(root, "Street Arch", new Vector3(0f, 0f, 52f), 180f);
            foreach (float x in new[] { -9f, 9f }) Box(arch, timber, new Vector3(x, 2.8f, 0f), new Vector3(0.4f, 5.6f, 0.4f), true);
            Box(arch, timber, new Vector3(0f, 5.6f, 0f), new Vector3(19f, 1.5f, 0.25f));
            string welcome = map.Id == MapId.Bansko ? "BANSKO ÇARŞI" : "ZİRVE KÖYÜ";
            SignBuilder.Text(arch, welcome, new Vector3(0f, 5.6f, -0.16f), 0f, 0.9f);
            SignBuilder.Text(arch, welcome, new Vector3(0f, 5.6f, 0.16f), 180f, 0.9f);
            DressArch(arch, map.Id == MapId.Bansko);
            return npcSeats.ToArray();
        }

        /// <summary>A second row of chalets behind each side, a skating rink and a clock tower.</summary>
        static void BackStreets(System.Func<string, Color, Material> plaster)
        {
            var places = new (Vector3 at, float yaw, float w, float d, float h, string name, string line, Color wall)[]
            {
                (new(42f, 0f, 36f), -90f, 14f, 9f, 7.2f, "OTEL PİRİN", "Konaklama • Kahvaltı", new(0.6f, 0.45f, 0.3f)),
                (new(42f, 0f, 18f), -90f, 9f, 7.5f, 4f, "BANİTSA FIRINI", "Her gün 07.00'den itibaren", new(0.78f, 0.6f, 0.36f)),
                (new(42f, 0f, -18f), -90f, 9f, 7.5f, 4f, "KAYAK OKULU", "Kayak ve Snowboard Dersleri", new(0.16f, 0.34f, 0.52f)),
                (new(42f, 0f, -34f), -90f, 10f, 7.5f, 4.2f, "UYKUCU PANDA HOSTEL", "Ekonomik Konaklama", new(0.24f, 0.42f, 0.34f)),
                (new(-44f, 0f, 38f), 90f, 10f, 8f, 4.2f, "KUTUP PİZZA", "Taş Fırın • Paket Servis", new(0.55f, 0.14f, 0.08f)),
                (new(-44f, 0f, 20f), 90f, 9f, 7.5f, 4f, "SKİPASS GİŞESİ", "Günlük • Haftalık • Sezonluk", new(0.3f, 0.3f, 0.34f)),
                (new(-44f, 0f, 2f), 90f, 10f, 8f, 4.2f, "TERMAL HAMAM", "Sauna • Buhar Odası", new(0.62f, 0.56f, 0.48f)),
                (new(-44f, 0f, -17f), 90f, 9f, 7.5f, 4f, "HEDİYELİK EŞYA", "Bansko Hatıraları", new(0.4f, 0.24f, 0.4f)),
                (new(-44f, 0f, -35f), 90f, 9f, 7.5f, 4f, "DAĞ KURTARMA", "Acil Durum: 112", new(0.7f, 0.1f, 0.08f))
            };
            foreach (var p in places)
                House(p.at, p.yaw, p.w, p.d, p.h, plaster("Back" + p.name.Replace(" ", ""), p.wall), p.name, p.line, 3.2f);

            // The rink: a sheet of ice inside low boards, with a way in.
            var rink = Child(root, "Skating Rink", new Vector3(34f, 0f, 1f), 0f);
            var rinkIce = make("RinkIce", new Color(0.55f, 0.75f, 0.9f), 0.93f);
            var boards = make("StallRed", new Color(0.66f, 0.08f, 0.07f), 0.1f);
            Box(rink, rinkIce, new Vector3(0f, 0.025f, 0f), new Vector3(11f, 0.04f, 19f));
            foreach (float x in new[] { -5.6f, 5.6f })
            foreach (float z in new[] { -5.6f, 5.6f })
                Box(rink, boards, new Vector3(x, 0.45f, z), new Vector3(0.18f, 0.9f, 7.8f), true);
            foreach (float z in new[] { -9.6f, 9.6f }) Box(rink, boards, new Vector3(0f, 0.45f, z), new Vector3(11.4f, 0.9f, 0.18f), true);
            SignBuilder.Text(rink, "BUZ PİSTİ", new Vector3(-5.71f, 0.48f, 5.6f), 90f, 0.34f);
            // Snow along the top of the boards and a lamp at each corner.
            foreach (float x in new[] { -5.6f, 5.6f })
            {
                foreach (float z in new[] { -5.6f, 5.6f }) Box(rink, snow, new Vector3(x, 0.93f, z), new Vector3(0.22f, 0.07f, 7.8f));
                foreach (float z in new[] { -9.6f, 9.6f }) Lamp(rink, new Vector3(x + Mathf.Sign(x) * 0.28f, 0f, z + Mathf.Sign(z) * 0.28f), 2.6f);
            }
            foreach (float z in new[] { -9.6f, 9.6f }) Box(rink, snow, new Vector3(0f, 0.93f, z), new Vector3(11.4f, 0.07f, 0.22f));

            // A clock tower to find your way home by.
            var tower = Child(root, "Clock Tower", new Vector3(0f, 0f, -62f), 0f);
            Solid(tower, "Shaft", new Vector3(0f, 5f, 0f), new Vector3(3.6f, 10f, 3.6f));
            Tiled(tower, masonry, new Vector3(0f, 5f, 0f), new Vector3(3.6f, 10f, 3.6f));
            // The plinth stops either side of the door, which would otherwise lose its lower 0.9 m behind it.
            Tiled(tower, ledge, new Vector3(0f, 0.45f, -0.1f), new Vector3(4f, 0.9f, 3.8f));
            foreach (float s in new[] { -1f, 1f })
                Tiled(tower, ledge, new Vector3(s * 1.35f, 0.45f, 1.9f), new Vector3(1.3f, 0.9f, 0.2f));
            Tiled(tower, ledge, new Vector3(0f, 9.85f, 0f), new Vector3(4.4f, 0.3f, 4.4f));
            // Corner stones, long and short by turns.
            foreach (float x in new[] { -1.8f, 1.8f })
            foreach (float z in new[] { -1.8f, 1.8f })
                for (int i = 0; i < 17; i++)
                    Tiled(tower, ledge, new Vector3(x, 1.15f + i * 0.5f, z),
                          i % 2 == 0 ? new Vector3(0.62f, 0.32f, 0.2f) : new Vector3(0.2f, 0.32f, 0.62f));
            // An arched door and two slit windows facing up the street.
            Box(tower, door, new Vector3(0f, 1.15f, 1.83f), new Vector3(1.2f, 2.3f, 0.08f));
            Rod(tower, door, new Vector3(0f, 2.3f, 1.82f), 1.2f, 0.08f, Quaternion.Euler(90f, 0f, 0f));
            foreach (float y in new[] { 4.6f, 7.2f })
            {
                Box(tower, window, new Vector3(0f, y, 1.82f), new Vector3(0.34f, 0.9f, 0.06f));
                Box(tower, snow, new Vector3(0f, y - 0.52f, 1.9f), new Vector3(0.6f, 0.1f, 0.24f));
            }
            Box(tower, timber, new Vector3(0f, 10.9f, 0f), new Vector3(4.2f, 1.9f, 4.2f));
            foreach (float turn in new[] { 0f, 90f, 180f, 270f })
            {
                var side = Quaternion.Euler(0f, turn, 0f);
                PrototypeSceneBuilder.Part(PrimitiveType.Cylinder, tower, snow, side * new Vector3(0f, 10.9f, 2.14f), new Vector3(1.4f, 0.04f, 1.4f))
                    .localRotation = side * Quaternion.Euler(90f, 0f, 0f);
                Box(tower, door, side * new Vector3(0f, 11.15f, 2.2f), new Vector3(0.09f, 0.55f, 0.03f)).localRotation = side;
                Box(tower, door, side * new Vector3(0.17f, 10.9f, 2.21f), new Vector3(0.4f, 0.09f, 0.03f)).localRotation = side;
            }
            // A steep four-sided roof with snow on its upper half and a weather vane.
            var turned = Quaternion.Euler(0f, 45f, 0f);
            Shape(tower, shingle, pyramid, new Vector3(0f, 11.85f, 0f), turned, new Vector3(3.35f, 3.2f, 3.35f));
            Shape(tower, snow, pyramid, new Vector3(0f, 13.4f, 0f), turned, new Vector3(1.82f, 1.69f, 1.82f));
            Box(tower, iron, new Vector3(0f, 15.4f, 0f), new Vector3(0.06f, 0.9f, 0.06f));
            Box(tower, iron, new Vector3(0.18f, 15.62f, 0f), new Vector3(0.55f, 0.2f, 0.03f));
            Shape(tower, shutters[3], gem, new Vector3(0f, 15.92f, 0f), Quaternion.identity, Vector3.one * 0.14f);

            // Lamps down the back lanes.
            for (float z = -42f; z <= 44f; z += 17f)
            foreach (float x in new[] { -37.2f, 27.5f })
            {
                if (x < 0f && z > 6f && z < 38f) continue;      // the casino's back wall is there
                Lamp(root, new Vector3(x, 0f, z), 3.4f);
            }
        }

        static Transform Child(Transform parent, string name, Vector3 position, float yaw)
        {
            var child = new GameObject(name).transform;
            child.SetParent(parent, false);
            child.localPosition = position;
            child.localRotation = Quaternion.Euler(0f, yaw, 0f);
            return child;
        }

        static Transform Box(Transform parent, Material material, Vector3 position, Vector3 size, bool solid = false)
        {
            var box = PrototypeSceneBuilder.Part(PrimitiveType.Cube, parent, material, position, size);
            if (solid)
            {
                box.gameObject.AddComponent<BoxCollider>();
                box.gameObject.AddComponent<Barrier>();
            }
            return box;
        }

        /// <summary>
        /// A chalet. Its local +z is the front, where the door and sign are. Every house takes
        /// one of three rooflines: a long roof with dormers, a gable to the street with a
        /// balcony, or a half-timbered house.
        /// </summary>
        static Transform House(Vector3 position, float yaw, float width, float depth, float height, Material wall,
                               string name, string tagline, float path)
        {
            var house = Child(root, name, position, yaw);
            var random = new System.Random(41 + houses * 17);
            bool tall = height > 6f;
            int style = tall ? 0 : houses % 3;
            houses++;
            bool streetGable = style == 1;      // planked walls and the gable end to the street
            wall.SetTexture("_BaseMap", streetGable ? plankMap : plasterMap);
            wall.SetTextureScale("_BaseMap", Vector2.one / (streetGable ? 1.6f : 2.4f));
            var paint = shutters[houses % shutters.Length];
            float front = depth * 0.5f;
            float signY = Mathf.Min(height - 0.65f, 3.55f), signWidth = width * 0.82f;

            // A footing of rough stone with a timber sill on it. Both stop either side of the
            // door: run straight across, they stood in front of its lower metre, and the door
            // looked 1.4 m high.
            Tiled(house, masonry, new Vector3(0f, 0.5f, -0.1f), new Vector3(width + 0.3f, 1f, depth + 0.1f));
            Tiled(house, beam, new Vector3(0f, 1.03f, -0.08f), new Vector3(width + 0.22f, 0.1f, depth + 0.06f));
            const float doorway = 1.0f;     // half the width of the door and its frame
            foreach (float s in new[] { -1f, 1f })
            {
                float stone = (width + 0.3f) * 0.5f - doorway, sill = (width + 0.22f) * 0.5f - doorway;
                Tiled(house, masonry, new Vector3(s * (doorway + stone * 0.5f), 0.5f, front + 0.05f), new Vector3(stone, 1f, 0.2f));
                Tiled(house, beam, new Vector3(s * (doorway + sill * 0.5f), 1.03f, front + 0.03f), new Vector3(sill, 0.1f, 0.16f));
            }
            // What stops people is a plain box the size of the walls.
            Solid(house, "Walls", new Vector3(0f, height * 0.5f, 0f), new Vector3(width, height, depth));
            Tiled(house, wall, new Vector3(0f, height * 0.5f, 0f), new Vector3(width, height, depth));
            // One box round the whole chalet, roof and all, that the camera will not enter.
            var shell = new GameObject("Camera Shell");
            shell.transform.SetParent(house, false);
            shell.transform.localPosition = new Vector3(0f, (height + 1.6f) * 0.5f, 0.15f);
            var keepOut = shell.AddComponent<BoxCollider>();
            keepOut.size = new Vector3(width + 0.5f, height + 1.6f, depth + 0.55f);
            keepOut.isTrigger = false;
            shell.AddComponent<CameraBlocker>();
            shell.AddComponent<Barrier>();

            // The roof is built with its ridge along its own x; turned for a gable to the street.
            var frame = Child(house, "Roof", Vector3.zero, streetGable ? 90f : 0f);
            float rise = streetGable ? Mathf.Clamp(width * 0.23f, 2f, 2.5f) : 1.8f + (float)random.NextDouble() * 0.45f;
            Roof(frame, streetGable ? depth : width, streetGable ? width : depth, streetGable ? 0.8f : 0.55f,
                 streetGable ? 0.55f : 0.8f, height, rise, wall, streetGable, signWidth * 0.5f + 0.15f, random);
            Chimney(frame, new Vector3((streetGable ? depth : width) * (random.Next(2) == 0 ? 0.28f : -0.28f), height,
                                       -(streetGable ? width : depth) * 0.2f), rise * 0.62f + 0.95f);

            // Timber framing: a plate under the eaves and posts at the corners.
            foreach (float z in new[] { -front - 0.03f, front + 0.03f })
                Tiled(house, beam, new Vector3(0f, height - 0.09f, z), new Vector3(width + 0.16f, 0.18f, 0.1f));
            foreach (float x in new[] { -width * 0.5f - 0.03f, width * 0.5f + 0.03f })
                Tiled(house, beam, new Vector3(x, height - 0.09f, 0f), new Vector3(0.1f, 0.18f, depth + 0.16f));
            foreach (float x in new[] { -width * 0.5f + 0.2f, width * 0.5f - 0.2f })
                Tiled(house, beam, new Vector3(x, height * 0.5f, front + 0.06f), new Vector3(0.26f, height, 0.16f));
            foreach (float x in new[] { -width * 0.5f + 0.07f, width * 0.5f - 0.07f })
                Tiled(house, beam, new Vector3(x, height * 0.5f, -front + 0.07f), new Vector3(0.22f, height, 0.22f));
            if (streetGable)
            {
                // Log ends crossing at the corners.
                int courses = Mathf.FloorToInt((height - 1.4f) / 0.34f);
                for (int i = 0; i < courses; i++)
                foreach (float x in new[] { -1f, 1f })
                foreach (float z in new[] { -1f, 1f })
                {
                    bool alongX = i % 2 == 0;
                    var at = new Vector3(x * (width * 0.5f + (alongX ? 0.14f : -0.1f)), 1.3f + i * 0.34f, z * (front + (alongX ? -0.1f : 0.14f)));
                    var turn = alongX ? Quaternion.Euler(0f, 0f, 90f) : Quaternion.Euler(90f, 0f, 0f);
                    Rod(house, beam, at, 0.26f, 0.34f, turn);
                    Rod(house, logEnd, at + (alongX ? new Vector3(x * 0.175f, 0f, 0f) : new Vector3(0f, 0f, z * 0.175f)), 0.2f, 0.015f, turn);
                }
            }

            FrontDoor(house, front, paint);
            float pane = Mathf.Min(width * 0.17f, 1.7f);
            var face = Child(house, "Front", new Vector3(0f, 0f, front), 0f);
            foreach (float x in new[] { -width * 0.31f, width * 0.31f }) Window(face, x, 1.75f, pane, 1.2f, paint, true);

            // Windows round the sides and back, which are seen from the lanes.
            var back = Child(house, "Back", new Vector3(0f, 0f, -front), 180f);
            foreach (float x in new[] { -width * 0.27f, width * 0.27f }) Window(back, x, 2.05f, 1.2f, 1.15f, paint, false);
            var sides = new[]
            {
                Child(house, "Left", new Vector3(-width * 0.5f, 0f, 0f), -90f),
                Child(house, "Right", new Vector3(width * 0.5f, 0f, 0f), 90f)
            };
            foreach (var side in sides)
            {
                foreach (float x in new[] { -depth * 0.23f, depth * 0.23f })
                {
                    Window(side, x, 2.15f, 1.05f, 1.05f, paint, false);
                    if (tall) Window(side, x, 5.3f, 1.05f, 1.2f, paint, false);
                }
                if (style == 2) HalfTimber(side, depth, height);
            }
            if (style == 2) HalfTimber(back, width, height);

            if (streetGable)
            {
                Window(face, 0f, height + 1.15f, 1.1f, 0.85f, paint, false);
                Balcony(face, height + 0.45f, Mathf.Min(width * 0.38f, 3.6f), 0.55f);
            }
            if (tall)
            {
                foreach (float x in new[] { -0.36f, -0.12f, 0.12f, 0.36f }) Window(face, x * width, 5.65f, 1.3f, 1.4f, paint, false);
                Balcony(face, 4.55f, width * 0.92f, 0.75f);
            }
            else if (style == 0)
                foreach (float x in new[] { -width * 0.24f, width * 0.24f }) Dormer(house, x, depth, height, rise, wall, paint);

            // The name on a board over the door: painted planks on two iron brackets, with two
            // small shaded lamps that only light up after dark.
            var planks = make("SignWood", Color.white, 0.05f);
            planks.SetTexture("_BaseMap", SignBuilder.WoodTexture(houseFolder));
            for (int plank = 0; plank < 3; plank++)
                Box(house, planks, new Vector3((plank % 2) * 0.03f - 0.015f, signY - 0.38f + plank * 0.38f, front + 0.2f),
                    new Vector3(signWidth - (plank % 2) * 0.12f, 0.36f, 0.09f));
            foreach (float x in new[] { -signWidth * 0.5f - 0.02f, signWidth * 0.5f + 0.02f })
                Box(house, beam, new Vector3(x, signY, front + 0.2f), new Vector3(0.1f, 1.22f, 0.13f));
            foreach (float x in new[] { -signWidth * 0.4f, signWidth * 0.4f })
                Box(house, iron, new Vector3(x, signY + 0.66f, front + 0.14f), new Vector3(0.05f, 0.18f, 0.26f));
            foreach (float x in new[] { -signWidth * 0.26f, signWidth * 0.26f })
            {
                Rail(house, iron, new Vector3(x, signY + 0.72f, front), new Vector3(x, signY + 0.77f, front + 0.4f), 0.035f);
                Box(house, iron, new Vector3(x, signY + 0.74f, front + 0.42f), new Vector3(0.26f, 0.07f, 0.17f));
                Box(house, lampGlow, new Vector3(x, signY + 0.69f, front + 0.42f), new Vector3(0.14f, 0.04f, 0.09f));
            }
            Box(house, snow, new Vector3(0f, signY + 0.6f, front + 0.2f), new Vector3(signWidth - 0.1f, 0.06f, 0.14f));
            // Text is read looking along its own +z, so it faces back out of the front.
            SignBuilder.Text(house, name, new Vector3(0f, signY + 0.2f, front + 0.27f), 180f, Mathf.Min(0.62f, signWidth / (name.Length * 0.62f)));
            SignBuilder.Text(house, tagline, new Vector3(0f, signY - 0.3f, front + 0.27f), 180f, Mathf.Min(0.3f, signWidth / (tagline.Length * 0.55f)));

            // Snow banked against the walls, wood laid in for the winter and odds and ends.
            foreach (float x in new[] { -width * 0.47f, width * 0.47f })
                Mound(house, new Vector3(x, 0f, front + 0.35f), new Vector3(0.95f, 0.45f + (float)random.NextDouble() * 0.25f, 0.6f));
            for (float x = -width * 0.4f; x <= width * 0.4f; x += 1.7f)
                Mound(back, new Vector3(x, 0f, 0.25f), new Vector3(1.25f, 0.35f + (float)random.NextDouble() * 0.5f, 0.75f));
            int woodSide = random.Next(2);
            Firewood(sides[woodSide], (float)random.NextDouble() - 0.5f, 7 + random.Next(4));
            var other = sides[1 - woodSide];
            Mound(other, new Vector3(-depth * 0.34f, 0f, 0.3f), new Vector3(1.3f, 0.6f, 0.7f));
            if (random.Next(2) == 0)
            {
                Barrel(other, new Vector3(depth * 0.2f, 0f, 0.55f), 1f);
                Barrel(other, new Vector3(depth * 0.2f + 0.72f, 0f, 0.5f), 0.8f);
            }
            else
            {
                Sled(other, new Vector3(depth * 0.12f, 0f, 0.34f));
                Crate(other, new Vector3(depth * 0.36f, 0f, 0.5f), 0.6f, 14f);
            }
            if (path > 0f) Footpath(house, front, path, random);
            return house;
        }

        /// <summary>A pitched roof thick with snow, its ridge along the frame's x, with the two gable ends.</summary>
        static void Roof(Transform frame, float length, float span, float endOver, float eaveOver, float height, float rise,
                         Material wall, bool streetGable, float clearOfSign, System.Random random)
        {
            float half = span * 0.5f + eaveOver, ridge = length + endOver * 2f;
            float slope = Mathf.Atan2(rise, half) * Mathf.Rad2Deg, run = Mathf.Sqrt(half * half + rise * rise);
            float RoofAt(float z) => height + rise * (1f - Mathf.Abs(z) / half);
            foreach (float side in new[] { -1f, 1f })
            {
                var tilt = Quaternion.Euler(side * slope, 0f, 0f);
                var at = new Vector3(0f, height + rise * 0.5f, side * half * 0.5f);
                Tiled(frame, shingle, at, new Vector3(ridge, 0.18f, run)).localRotation = tilt;
                var white = at + new Vector3(0f, 0.2f, 0f);
                float cover = run - 0.32f;
                Box(frame, snow, white, new Vector3(ridge - 0.2f, 0.2f, cover)).localRotation = tilt;
                // The snow ends in a soft rounded lip over the eaves.
                var lip = white + tilt * new Vector3(0f, -0.01f, side * cover * 0.5f);
                if (eaveSnow)
                {
                    // A cornice that bulges over the edge and sags in tongues, a metre at a time.
                    // The model reaches out along its -z and runs from x = -1 to 0.
                    var end = white + tilt * new Vector3(0f, 0f, side * cover * 0.5f);
                    float along = ridge - 0.2f;
                    int pieces = Mathf.Max(1, Mathf.RoundToInt(along));
                    float each = along / pieces;
                    var turn = tilt * (side > 0f ? Quaternion.Euler(0f, 180f, 0f) : Quaternion.identity);
                    for (int i = 0; i < pieces; i++)
                    {
                        float from = -along * 0.5f + i * each;
                        Shape(frame, snow, eaveSnow, new Vector3(side > 0f ? from : from + each, end.y, end.z), turn, new Vector3(each, 1f, 1f));
                    }
                }
                else
                    Rod(frame, snow, lip, 0.23f, ridge - 0.2f, Quaternion.Euler(0f, 0f, 90f));
                // Barge boards along the slope at both ends.
                foreach (float end in new[] { -1f, 1f })
                    Tiled(frame, beam, at + new Vector3(end * (ridge * 0.5f + 0.03f), -0.03f, 0f), new Vector3(0.09f, 0.3f, run)).localRotation = tilt;
                // Rafter ends showing under the eaves, carved with a curl at the tip.
                for (float x = -length * 0.5f + 0.25f; x <= length * 0.5f - 0.2f; x += 0.95f)
                {
                    var middle = new Vector3(x, height - 0.06f + rise * 0.3f / half, side * (half - 0.3f));
                    if (rafterEnd)
                        Shape(frame, beam, rafterEnd, middle - tilt * new Vector3(0f, 0f, side * 0.31f),
                              tilt * (side > 0f ? Quaternion.Euler(0f, 180f, 0f) : Quaternion.identity), Vector3.one);
                    else
                        Box(frame, beam, middle, new Vector3(0.13f, 0.15f, 0.62f)).localRotation = tilt;
                }
                if (icicleClumps != null)
                {
                    // Clumps of icicles a metre wide, each its own length; none hang across the sign.
                    for (float x = -ridge * 0.5f + 0.7f; x < ridge * 0.5f - 0.5f; x += 1.0f + (float)random.NextDouble() * 0.15f)
                    {
                        if (!streetGable && side > 0f && Mathf.Abs(x) - 0.5f < clearOfSign) continue;
                        var clump = icicleClumps[random.Next(icicleClumps.Length)];
                        if (!clump) continue;
                        Shape(frame, ice, clump, new Vector3(x, height - 0.06f, side * (half - 0.05f)),
                              Quaternion.Euler(0f, random.Next(2) * 180f, 0f), new Vector3(1f, 0.7f + (float)random.NextDouble() * 0.6f, 1f));
                    }
                    continue;
                }
                // Icicles of uneven lengths, in clumps; none hang across the sign.
                for (float x = -ridge * 0.5f + 0.2f; x < ridge * 0.5f - 0.15f; x += 0.13f + (float)random.NextDouble() * 0.3f)
                {
                    if (!streetGable && side > 0f && Mathf.Abs(x) < clearOfSign) continue;
                    float drop = 0.1f + (float)(random.NextDouble() * random.NextDouble()) * 0.45f;
                    Icicle(frame, new Vector3(x, height - 0.08f, side * (half - 0.05f)), drop);
                }
            }
            if (ridgeSnow)
            {
                // A soft, lumpy crest along the ridge, a metre at a time (the model runs x = -1 to 0).
                float along = ridge - 0.16f;
                int pieces = Mathf.Max(1, Mathf.RoundToInt(along));
                float each = along / pieces;
                for (int i = 0; i < pieces; i++)
                    Shape(frame, snow, ridgeSnow, new Vector3(-along * 0.5f + (i + 1) * each, height + rise + 0.15f, 0f),
                          Quaternion.identity, new Vector3(each, 1f, 0.85f));
            }
            else
                Rod(frame, snow, new Vector3(0f, height + rise + 0.26f, 0f), 0.36f, ridge - 0.16f, Quaternion.Euler(0f, 0f, 90f));

            // The gable ends, boarded, following the line of the roof.
            float w = span * 0.5f;
            var profile = new[]
            {
                new Vector2(-w, height), new Vector2(w, height), new Vector2(w, RoofAt(w)),
                new Vector2(0f, height + rise), new Vector2(-w, RoofAt(w))
            };
            var gable = Prism(profile, 0.1f);
            foreach (float end in new[] { -1f, 1f })
            {
                float x = end * (length * 0.5f - 0.05f);
                Shape(frame, streetGable ? wall : deck, gable, new Vector3(x, 0f, 0f), Quaternion.identity, Vector3.one);
                float face = x + end * 0.08f;
                Tiled(frame, beam, new Vector3(face, height + 0.06f, 0f), new Vector3(0.09f, 0.14f, span + 0.1f));
                foreach (float z in new[] { -1f, 1f })
                    Rail(frame, beam, new Vector3(face, height + 0.1f, z * w * 0.72f), new Vector3(face, RoofAt(w * 0.34f) - 0.14f, z * w * 0.34f), 0.11f);
                // The street end of a street gable keeps its middle free for the upper window.
                if (streetGable && end < 0f) continue;
                Tiled(frame, beam, new Vector3(face, height + rise * 0.5f, 0f), new Vector3(0.09f, rise - 0.1f, 0.14f));
            }
        }

        static void Chimney(Transform frame, Vector3 foot, float tall)
        {
            Tiled(frame, masonry, foot + Vector3.up * (tall * 0.5f), new Vector3(0.72f, tall, 0.72f));
            Tiled(frame, ledge, foot + Vector3.up * (tall + 0.06f), new Vector3(0.92f, 0.13f, 0.92f));
            Box(frame, snow, foot + Vector3.up * (tall + 0.17f), new Vector3(0.84f, 0.1f, 0.84f));
            if (chimneyHood && chimneyHoodSnow)
            {
                // An iron rain hood on four legs with snow lying on it.
                var at = foot + Vector3.up * (tall + 0.2f);
                Shape(frame, iron, chimneyHood, at, Quaternion.identity, Vector3.one * 0.82f);
                Shape(frame, snow, chimneyHoodSnow, at, Quaternion.identity, Vector3.one * 0.82f);
                return;
            }
            Rod(frame, iron, foot + Vector3.up * (tall + 0.36f), 0.3f, 0.34f, Quaternion.identity);
            Rod(frame, iron, foot + Vector3.up * (tall + 0.55f), 0.42f, 0.05f, Quaternion.identity);
        }

        /// <summary>A window on a wall: the face's +z points out of it.</summary>
        static void Window(Transform face, float x, float y, float width, float height, Material paint, bool flowers)
        {
            Box(face, window, new Vector3(x, y, 0.035f), new Vector3(width, height, 0.05f));
            Box(face, beam, new Vector3(x, y, 0.075f), new Vector3(0.06f, height, 0.04f));
            Box(face, beam, new Vector3(x, y + height * 0.16f, 0.075f), new Vector3(width, 0.05f, 0.04f));
            foreach (float side in new[] { -1f, 1f })
            {
                Box(face, beam, new Vector3(x + side * (width * 0.5f + 0.03f), y, 0.085f), new Vector3(0.09f, height + 0.1f, 0.09f));
                // An open shutter with two battens and a diamond cut out of it.
                float board = width * 0.31f, at = x + side * (width * 0.5f + 0.09f + board * 0.5f);
                Box(face, paint, new Vector3(at, y, 0.075f), new Vector3(board, height + 0.04f, 0.06f));
                foreach (float rung in new[] { -0.34f, 0.34f })
                    Box(face, beam, new Vector3(at, y + rung * height, 0.115f), new Vector3(board * 0.86f, 0.07f, 0.025f));
                Box(face, door, new Vector3(at, y + height * 0.08f, 0.108f), new Vector3(0.11f, 0.11f, 0.012f))
                    .localRotation = Quaternion.Euler(0f, 0f, 45f);
            }
            Box(face, beam, new Vector3(x, y + height * 0.5f + 0.08f, 0.11f), new Vector3(width + 0.28f, 0.11f, 0.15f));
            Box(face, snow, new Vector3(x, y + height * 0.5f + 0.16f, 0.12f), new Vector3(width + 0.2f, 0.05f, 0.14f));
            Box(face, beam, new Vector3(x, y - height * 0.5f - 0.06f, 0.15f), new Vector3(width + 0.24f, 0.11f, 0.3f));
            Box(face, snow, new Vector3(x, y - height * 0.5f + 0.025f, 0.2f), new Vector3(width + 0.1f, 0.08f, 0.2f));
            if (!flowers) return;
            // A box of fir sprigs and red berries under the sill.
            float low = y - height * 0.5f - 0.27f;
            Tiled(face, deck, new Vector3(x, low, 0.24f), new Vector3(width + 0.05f, 0.24f, 0.26f));
            int sprigs = Mathf.RoundToInt(width / 0.2f);
            for (int i = 0; i < sprigs; i++)
            {
                float along = x - width * 0.5f + (i + 0.5f) * width / sprigs;
                Shape(face, green, cone, new Vector3(along, low + 0.1f, 0.26f), Quaternion.Euler(14f, i * 47f, (i % 3 - 1) * 14f),
                      new Vector3(0.13f, 0.2f + (i % 2) * 0.07f, 0.13f));
                if (i % 3 == 1) Shape(face, red, gem, new Vector3(along, low + 0.17f, 0.37f), Quaternion.identity, Vector3.one * 0.06f);
            }
        }

        static void FrontDoor(Transform house, float front, Material paint)
        {
            Tiled(house, ledge, new Vector3(0f, 0.06f, front + 0.45f), new Vector3(2.3f, 0.12f, 0.7f));
            // A double door 2.2 m high (the step covers its foot), in a frame with a lintel.
            Box(house, door, new Vector3(0f, 1.1f, front + 0.05f), new Vector3(1.6f, 2.2f, 0.1f));
            for (int i = -2; i <= 2; i++)
                Box(house, beam, new Vector3(i * 0.3f, 1.1f, front + 0.105f), new Vector3(0.025f, 2.16f, 0.012f));
            foreach (float y in new[] { 0.5f, 1.85f })
                Box(house, iron, new Vector3(-0.3f, y, front + 0.118f), new Vector3(0.95f, 0.07f, 0.015f));
            Shape(house, shutters[3], gem, new Vector3(0.55f, 1.08f, front + 0.15f), Quaternion.identity, Vector3.one * 0.11f);
            foreach (float x in new[] { -0.9f, 0.9f })
                Tiled(house, beam, new Vector3(x, 1.18f, front + 0.1f), new Vector3(0.2f, 2.36f, 0.18f));
            Tiled(house, beam, new Vector3(0f, 2.38f, front + 0.12f), new Vector3(2.2f, 0.2f, 0.24f));
            // A wreath with a ribbon.
            for (int i = 0; i < 14; i++)
            {
                float a = i / 14f * Mathf.PI * 2f;
                Shape(house, green, gem, new Vector3(Mathf.Cos(a) * 0.25f, 1.6f + Mathf.Sin(a) * 0.25f, front + 0.15f),
                      Quaternion.Euler(i * 23f, i * 31f, i * 17f), Vector3.one * 0.17f);
            }
            foreach (float turn in new[] { -35f, 35f })
                Box(house, red, new Vector3(turn * 0.002f, 1.32f, front + 0.22f), new Vector3(0.07f, 0.24f, 0.02f))
                    .localRotation = Quaternion.Euler(0f, 0f, turn);
            // A lantern by the door and a little fir in a tub at each side.
            Box(house, iron, new Vector3(1.18f, 2.25f, front + 0.15f), new Vector3(0.042f, 0.042f, 0.28f));
            Rail(house, iron, new Vector3(1.18f, 2.42f, front + 0.03f), new Vector3(1.18f, 2.25f, front + 0.24f), 0.028f);
            Lantern(house, new Vector3(1.18f, 1.85f, front + 0.28f), 0.72f, false);
            foreach (float x in new[] { -1.38f, 1.38f })
            {
                Tiled(house, deck, new Vector3(x, 0.22f, front + 0.42f), new Vector3(0.48f, 0.44f, 0.48f));
                Box(house, paint, new Vector3(x, 0.37f, front + 0.42f), new Vector3(0.51f, 0.07f, 0.51f));
                Fir(house, new Vector3(x, 0.44f, front + 0.42f), 0.95f);
            }
        }

        static void Balcony(Transform face, float floor, float width, float reach)
        {
            Tiled(face, beam, new Vector3(0f, floor, reach * 0.5f), new Vector3(width, 0.1f, reach));
            Tiled(face, beam, new Vector3(0f, floor + 0.72f, reach - 0.05f), new Vector3(width + 0.06f, 0.1f, 0.13f));
            Box(face, snow, new Vector3(0f, floor + 0.8f, reach - 0.05f), new Vector3(width, 0.07f, 0.12f));
            // Sawn boards for a railing, with a gap between each pair.
            int boards = Mathf.Max(5, Mathf.RoundToInt(width / 0.24f));
            for (int i = 0; i < boards; i++)
            {
                float x = -width * 0.5f + (i + 0.5f) * width / boards;
                if (balconyBoard)
                {
                    // Sawn Alpine boards with a heart cut through; the bites in their edges meet as holes.
                    Shape(face, deck, balconyBoard, new Vector3(x, floor + 0.37f, reach - 0.05f), Quaternion.identity,
                          new Vector3(width / boards * 0.98f / 0.2f, 1f, 1f));
                    continue;
                }
                Box(face, deck, new Vector3(x, floor + 0.37f, reach - 0.05f), new Vector3(width / boards * 0.68f, 0.64f, 0.05f));
                Box(face, door, new Vector3(x, floor + 0.42f, reach - 0.022f), new Vector3(0.07f, 0.07f, 0.008f))
                    .localRotation = Quaternion.Euler(0f, 0f, 45f);
            }
            foreach (float x in new[] { -width * 0.5f, width * 0.5f })
            {
                Tiled(face, beam, new Vector3(x, floor + 0.4f, reach - 0.05f), new Vector3(0.13f, 0.85f, 0.13f));
                Tiled(face, beam, new Vector3(x, floor + 0.72f, reach * 0.5f), new Vector3(0.09f, 0.08f, reach));
                Rail(face, beam, new Vector3(x, floor - 0.38f, 0.02f), new Vector3(x, floor - 0.04f, reach - 0.12f), 0.1f);
            }
        }

        /// <summary>A little gabled window standing out of the front slope.</summary>
        static void Dormer(Transform house, float x, float depth, float height, float rise, Material wall, Material paint)
        {
            float half = depth * 0.5f + 0.8f, front = half * 0.52f;
            float foot = height + rise * (1f - front / half) + 0.16f;
            Tiled(house, wall, new Vector3(x, foot + 0.32f, front - 0.6f), new Vector3(1.25f, 0.8f, 1.2f));
            var face = Child(house, "Dormer", new Vector3(x, 0f, front), 0f);
            Window(face, 0f, foot + 0.38f, 0.62f, 0.5f, paint, false);
            var cap = Prism(new[] { new Vector2(-0.64f, 0f), new Vector2(0.64f, 0f), new Vector2(0f, 0.42f) }, 0.08f);
            Shape(house, deck, cap, new Vector3(x, foot + 0.72f, front - 0.04f), Quaternion.Euler(0f, 90f, 0f), Vector3.one);
            foreach (float side in new[] { -1f, 1f })
            {
                var tilt = Quaternion.Euler(0f, 0f, -side * 33f);
                var at = new Vector3(x + side * 0.39f, foot + 0.95f, front - 0.55f);
                Tiled(house, shingle, at, new Vector3(0.95f, 0.08f, 1.45f)).localRotation = tilt;
                Box(house, snow, at + new Vector3(0f, 0.1f, -0.02f), new Vector3(0.88f, 0.13f, 1.36f)).localRotation = tilt;
            }
        }

        static void HalfTimber(Transform face, float width, float height)
        {
            Tiled(face, beam, new Vector3(0f, 1.28f, 0.035f), new Vector3(width, 0.12f, 0.07f));
            Tiled(face, beam, new Vector3(0f, 2.95f, 0.035f), new Vector3(width, 0.12f, 0.07f));
            Tiled(face, beam, new Vector3(0f, (height + 1f) * 0.5f, 0.04f), new Vector3(0.14f, height - 1f, 0.07f));
            foreach (float side in new[] { -1f, 1f })
            {
                Rail(face, beam, new Vector3(side * 0.12f, 3f, 0.04f), new Vector3(side * width * 0.2f, height - 0.15f, 0.04f), 0.1f);
                Rail(face, beam, new Vector3(side * (width * 0.5f - 0.15f), 3f, 0.04f), new Vector3(side * width * 0.3f, height - 0.15f, 0.04f), 0.1f);
            }
        }

        /// <summary>Split logs stacked against a wall between two stakes, their ends outward.</summary>
        static void Firewood(Transform face, float x, int across)
        {
            const float size = 0.23f;
            float width = across * size;
            for (int row = 0; row < 5; row++)
            for (int i = 0; i < across - row % 2; i++)
            {
                var at = new Vector3(x - width * 0.5f + (i + 0.5f + row % 2 * 0.5f) * size, 0.14f + row * size * 0.9f,
                                     0.44f + ((i * 7 + row * 3) % 5) * 0.014f);
                var lie = Quaternion.Euler(90f, 0f, 0f);
                Rod(face, logBark, at, size, 0.52f, lie);
                Rod(face, logEnd, at + new Vector3(0f, 0f, 0.265f), size * 0.76f, 0.012f, lie);
            }
            foreach (float side in new[] { -1f, 1f })
                Box(face, beam, new Vector3(x + side * (width * 0.5f + 0.07f), 0.65f, 0.55f), new Vector3(0.09f, 1.3f, 0.09f));
            Tiled(face, deck, new Vector3(x, 1.2f, 0.45f), new Vector3(width + 0.3f, 0.05f, 0.68f));
            Box(face, snow, new Vector3(x, 1.28f, 0.45f), new Vector3(width + 0.2f, 0.13f, 0.62f));
        }

        static void Barrel(Transform parent, Vector3 foot, float size)
        {
            if (barrelModel)
            {
                // Fit to the old barrel footprint (0.66 m diameter x 0.875 m height so mugs sit on top).
                Shape(parent, deck, barrelModel, foot, Quaternion.identity,
                      PropModels.ScaleTo(barrelModel, new Vector3(0.66f * size, 0.875f * size, 0.66f * size)));
                return;
            }
            Rod(parent, deck, foot + Vector3.up * (0.43f * size), 0.58f * size, 0.86f * size, Quaternion.identity);
            Rod(parent, deck, foot + Vector3.up * (0.43f * size), 0.64f * size, 0.42f * size, Quaternion.identity);
            foreach (float y in new[] { 0.12f, 0.32f, 0.55f, 0.75f })
                Rod(parent, iron, foot + Vector3.up * (y * size), (y > 0.2f && y < 0.7f ? 0.66f : 0.6f) * size, 0.04f * size, Quaternion.identity);
            Rod(parent, logEnd, foot + Vector3.up * (0.865f * size), 0.5f * size, 0.02f, Quaternion.identity);
        }

        static void Crate(Transform parent, Vector3 foot, float size, float yaw)
        {
            var crate = Child(parent, "Crate", foot, yaw);
            Tiled(crate, deck, new Vector3(0f, size * 0.5f, 0f), Vector3.one * size);
            foreach (float x in new[] { -0.5f, 0.5f })
            foreach (float z in new[] { -0.5f, 0.5f })
                Box(crate, beam, new Vector3(x * size, size * 0.5f, z * size), new Vector3(0.07f, size + 0.02f, 0.07f));
            Box(crate, snow, new Vector3(0f, size + 0.035f, 0f), new Vector3(size * 0.86f, 0.07f, size * 0.86f));
        }

        /// <summary>A wooden sled leaning on the wall.</summary>
        static void Sled(Transform face, Vector3 foot)
        {
            var sled = Child(face, "Leaning Sled", foot, 0f);
            sled.localRotation = Quaternion.Euler(-11f, 0f, 0f);
            foreach (float x in new[] { -0.24f, 0.24f })
            {
                Box(sled, iron, new Vector3(x, 0.65f, 0.1f), new Vector3(0.05f, 1.25f, 0.04f));
                Box(sled, deck, new Vector3(x, 0.65f, 0f), new Vector3(0.06f, 1.2f, 0.07f));
                Rail(sled, iron, new Vector3(x, 1.27f, 0.1f), new Vector3(x, 1.4f, -0.06f), 0.045f);
            }
            for (int i = 0; i < 5; i++)
                Box(sled, logEnd, new Vector3(0f, 0.28f + i * 0.2f, -0.05f), new Vector3(0.58f, 0.1f, 0.035f));
        }

        static void Fir(Transform parent, Vector3 foot, float tall)
        {
            for (int tier = 0; tier < 3; tier++)
                Shape(parent, green, cone, foot + Vector3.up * (tier * tall * 0.22f), Quaternion.Euler(0f, tier * 31f, 0f),
                      new Vector3(0.28f - tier * 0.06f, tall * 0.52f, 0.28f - tier * 0.06f));
            Shape(parent, snow, cone, foot + Vector3.up * (tall * 0.76f), Quaternion.identity, new Vector3(0.08f, tall * 0.22f, 0.08f));
        }

        static void Mug(Transform parent, Vector3 foot)
        {
            if (PrototypeSceneBuilder.Coffee(parent, foot, red, 1.35f)) return;
            Rod(parent, red, foot + Vector3.up * 0.07f, 0.12f, 0.14f, Quaternion.identity);
            Box(parent, red, foot + new Vector3(0.08f, 0.07f, 0f), new Vector3(0.05f, 0.08f, 0.025f));
            Rod(parent, door, foot + Vector3.up * 0.142f, 0.095f, 0.006f, Quaternion.identity);
        }

        static void Mound(Transform parent, Vector3 at, Vector3 size)
        {
            float spin = at.x * 37f + at.z * 53f;
            if (drifts == null || !drifts[0])
            {
                Shape(parent, snow, dome, at, Quaternion.Euler(0f, spin % 14f - 7f, 0f), size);
                return;
            }
            // Each drift its own way round: they lean away from a wind, so turning them hides the repeat.
            int pick = Mathf.Abs(Mathf.RoundToInt(spin)) % drifts.Length;
            Shape(parent, snow, drifts[pick] ? drifts[pick] : dome, at + Vector3.down * 0.02f, Quaternion.Euler(0f, spin % 360f, 0f), size);
        }

        static void Icicle(Transform parent, Vector3 top, float drop) =>
            Shape(parent, ice, cone, top, Quaternion.Euler(180f, 0f, 0f), new Vector3(0.035f + drop * 0.05f, drop, 0.035f + drop * 0.05f));

        /// <summary>Flat stones trodden into the snow, from the door toward the street.</summary>
        static void Footpath(Transform house, float front, float length, System.Random random)
        {
            if (trail)
            {
                // Trodden snow with boot prints going both ways, a metre at a time.
                for (float z = front + 0.8f; z < front + length - 0.4f; z += 1f)
                    Shape(house, packedSnow, trail, new Vector3(((float)random.NextDouble() - 0.5f) * 0.06f, 0f, z), Quaternion.identity, Vector3.one);
                foreach (float x in new[] { -1.25f, 1.25f })
                for (float z = front + 1.5f; z < front + length; z += 1.15f)
                    Mound(house, new Vector3(x + ((float)random.NextDouble() - 0.5f) * 0.2f, 0f, z),
                          new Vector3(0.34f, 0.14f + (float)random.NextDouble() * 0.12f, 0.62f));
                return;
            }
            int row = 0;
            for (float z = front + 1.05f; z < front + length; z += 0.55f, row++)
                foreach (float x in new[] { -0.36f, 0.36f })
                {
                    float jitter = (float)random.NextDouble() - 0.5f;
                    Rod(house, ledge, new Vector3(x + jitter * 0.22f + (row % 2) * 0.12f - 0.06f, 0.012f, z + jitter * 0.16f),
                        0.46f + jitter * 0.2f, 0.024f, Quaternion.Euler(0f, jitter * 90f, 0f));
                }
            foreach (float x in new[] { -1.25f, 1.25f })
            for (float z = front + 1.5f; z < front + length; z += 1.15f)
                Mound(house, new Vector3(x + ((float)random.NextDouble() - 0.5f) * 0.2f, 0f, z),
                      new Vector3(0.34f, 0.14f + (float)random.NextDouble() * 0.12f, 0.62f));
        }

        static void Place(Transform house, PlaceKind kind, string title, float front)
        {
            var spot = Child(house, "Use " + title, new Vector3(0f, 0f, front), 0f).gameObject.AddComponent<Interactable>();
            spot.kind = kind;
            spot.title = title;
            spot.reach = 2.6f;
        }

        static Transform Seat(Transform parent, Vector3 position, float yaw, PlaceKind kind, string title, bool npc)
        {
            // Position and facing are those of the sitter's feet.
            var seat = Child(parent, npc ? "NPC Seat" : "Seat", position, yaw);
            if (npc)
            {
                npcSeats.Add(seat);
                return seat;
            }
            var spot = seat.gameObject.AddComponent<Interactable>();
            spot.kind = kind;
            spot.title = title;
            spot.reach = 1.3f;
            return seat;
        }

        static void Chair(Transform parent, Vector3 feet, float yaw)
        {
            var chair = Child(parent, "Chair", feet, yaw);
            Box(chair, timber, new Vector3(0f, 0.45f, -0.22f), new Vector3(0.52f, 0.08f, 0.5f));
            foreach (float x in new[] { -0.17f, 0f, 0.17f })
                Box(chair, timber, new Vector3(x, 0.78f, -0.46f), new Vector3(0.12f, 0.6f, 0.05f));
            Box(chair, timber, new Vector3(0f, 1.1f, -0.46f), new Vector3(0.54f, 0.12f, 0.07f));
            foreach (float x in new[] { -0.22f, 0.22f })
            foreach (float z in new[] { -0.43f, -0.01f })
                Box(chair, post, new Vector3(x, 0.22f, z), new Vector3(0.05f, 0.44f, 0.05f));
        }

        /// <summary>Tables outside the cafe. Half the chairs are free; others are taken.</summary>
        static void Terrace(Transform cafe)
        {
            float front = 4f;
            Tiled(cafe, deck, new Vector3(0f, 0.03f, front + 3.4f), new Vector3(11f, 0.06f, 6.2f));
            // Tubs of fir along the ends of the deck, and lamps at its outer corners.
            foreach (float x in new[] { -5.25f, 5.25f })
            {
                foreach (float z in new[] { 1.6f, 3.1f, 4.6f })
                {
                    Tiled(cafe, beam, new Vector3(x, 0.28f, front + z), new Vector3(0.4f, 0.45f, 0.9f));
                    Solid(cafe, "Planter", new Vector3(x, 0.5f, front + z), new Vector3(0.4f, 1f, 0.9f));
                    Fir(cafe, new Vector3(x, 0.46f, front + z), 0.75f);
                }
                Lamp(cafe, new Vector3(x, 0f, front + 6.3f), 2.5f);
                LightString(cafe, new Vector3(x, 2.55f, front + 6.3f), new Vector3(x, 3.2f, front + 0.3f), 0.35f, 10);
            }
            LightString(cafe, new Vector3(-5.25f, 2.55f, front + 6.3f), new Vector3(5.25f, 2.55f, front + 6.3f), 0.4f, 20);
            int table = 0;
            foreach (float x in new[] { -3.5f, 0f, 3.5f })
            {
                var centre = new Vector3(x, 0f, front + (x == 0f ? 5f : 3f));
                PrototypeSceneBuilder.Part(PrimitiveType.Cylinder, cafe, timber, centre + Vector3.up * 0.74f, new Vector3(1.05f, 0.035f, 1.05f));
                Box(cafe, post, centre + Vector3.up * 0.37f, new Vector3(0.09f, 0.74f, 0.09f));
                Solid(cafe, "Table", centre + Vector3.up * 0.4f, new Vector3(0.95f, 0.8f, 0.95f));
                Rod(cafe, iron, centre + Vector3.up * 0.04f, 0.55f, 0.06f, Quaternion.identity);
                // A cup on each side, unless someone sits there already: theirs is their own, set
                // down and lifted again (NpcCrowd), not a second one standing beside it.
                bool Taken(float side) => (table * 2 + (side > 0f ? 1 : 0)) % 3 == 1;
                if (!Taken(1f)) Mug(cafe, centre + new Vector3(0.2f, 0.775f, 0.1f));
                if (!Taken(-1f)) Mug(cafe, centre + new Vector3(-0.22f, 0.775f, -0.14f));
                Box(cafe, lampGlow, centre + new Vector3(0f, 0.85f, 0.04f), new Vector3(0.09f, 0.13f, 0.09f));
                foreach (float side in new[] { -1f, 1f })
                {
                    var feet = centre + new Vector3(side * 0.72f, 0f, 0f);
                    float yaw = side < 0f ? 90f : -90f;
                    Chair(cafe, feet, yaw);
                    bool taken = Taken(side);
                    Seat(cafe, feet, yaw, PlaceKind.CafeSeat, "Kar Kafe masası", taken);
                }
                table++;
            }
        }

        /// <summary>A stall in the street: order and eat standing up.</summary>
        static void Stand(Vector3 position, float yaw)
        {
            var stall = Child(root, "Food Stand", position, yaw);
            Solid(stall, "Counter", new Vector3(0f, 0.55f, 0f), new Vector3(3.6f, 1.1f, 1.2f));
            Tiled(stall, deck, new Vector3(0f, 0.55f, 0f), new Vector3(3.6f, 1.1f, 1.2f));
            foreach (float x in new[] { -1.8f, -0.9f, 0f, 0.9f, 1.8f })
                Box(stall, beam, new Vector3(x, 0.55f, 0.62f), new Vector3(0.12f, 1.1f, 0.06f));
            foreach (float x in new[] { -1.75f, 1.75f })
            {
                Box(stall, beam, new Vector3(x, 1.9f, 0.45f), new Vector3(0.09f, 1.6f, 0.09f));
                Lantern(stall, new Vector3(x * 0.9f, 2.21f, 0.5f), 0.75f, false);
            }
            LightString(stall, new Vector3(-1.85f, 2.55f, 1f), new Vector3(1.85f, 2.55f, 1f), 0.18f, 12);
            Mug(stall, new Vector3(1.35f, 1.17f, 0.25f));
            Mug(stall, new Vector3(1.55f, 1.17f, 0.4f));
            Barrel(stall, new Vector3(-2.35f, 0f, -0.1f), 1f);
            Crate(stall, new Vector3(2.3f, 0f, -0.2f), 0.62f, 12f);
            Crate(stall, new Vector3(2.35f, 0.62f, -0.25f), 0.45f, -18f);
            Box(stall, snow, new Vector3(0f, 1.13f, 0.1f), new Vector3(3.8f, 0.07f, 1.5f));
            foreach (float x in new[] { -1.75f, 1.75f }) Box(stall, post, new Vector3(x, 1.9f, -0.4f), new Vector3(0.1f, 1.6f, 0.1f));
            for (int i = 0; i < 6; i++)
                Box(stall, i % 2 == 0 ? red : snow, new Vector3(-1.55f + i * 0.62f, 2.72f, 0.1f), new Vector3(0.62f, 0.08f, 1.9f))
                    .localRotation = Quaternion.Euler(12f, 0f, 0f);
            foreach (float x in new[] { -1.4f, 1.4f }) Box(stall, beam, new Vector3(x, 2.86f, 0f), new Vector3(0.08f, 0.34f, 0.08f));
            Box(stall, door, new Vector3(0f, 3.04f, 0f), new Vector3(3.4f, 0.55f, 0.1f));
            SignBuilder.Text(stall, "BÜFE  •  SOSİS & BANİTSA", new Vector3(0f, 3.04f, 0.07f), 180f, 0.28f);
            for (int i = 0; i < 4; i++)
                PrototypeSceneBuilder.Part(PrimitiveType.Capsule, stall, make("Sausage", new Color(0.55f, 0.2f, 0.1f), 0.4f),
                    new Vector3(-0.9f + i * 0.6f, 1.24f, 0.2f), new Vector3(0.13f, 0.2f, 0.13f)).localRotation = Quaternion.Euler(0f, 0f, 90f);
            Place(stall, PlaceKind.FoodStand, "Büfe", 1.5f);
        }

        static void Benches()
        {
            int index = 0;
            foreach (float z in new[] { -22f, 10f, 31f, 46f })
            foreach (float x in new[] { -10.6f, 10.6f })
            {
                if (x > 0f && (z == 31f || z == 10f)) continue;        // the terrace and shop front are there
                if (x < 0f && (z == 31f || z == 10f)) continue;        // and the way into the casino
                var bench = Child(root, "Bench", new Vector3(x, 0f, z), x < 0f ? 90f : -90f);
                if (benchModel)
                {
                    // Fit the scanned bench to the old box dimensions (1.9 x 1.015 x 0.58 m), backrest on -Z.
                    Shape(bench, timber, benchModel, new Vector3(0f, -0.2f, -0.25f), Quaternion.identity,
                          PropModels.ScaleTo(benchModel, new Vector3(1.9f, 1.015f, 0.58f)));
                }
                else
                {
                    foreach (float slat in new[] { -0.37f, -0.2f, -0.03f })
                        Box(bench, timber, new Vector3(0f, 0.465f, slat), new Vector3(1.9f, 0.075f, 0.145f));
                    foreach (float slat in new[] { 0.72f, 0.93f })
                        Box(bench, timber, new Vector3(0f, slat, -0.46f), new Vector3(1.9f, 0.17f, 0.06f));
                    Box(bench, snow, new Vector3(0.1f, 1.045f, -0.46f), new Vector3(1.6f, 0.07f, 0.09f));
                    foreach (float leg in new[] { -0.82f, 0.82f })
                    {
                        Box(bench, iron, new Vector3(leg, 0.22f, -0.38f), new Vector3(0.08f, 0.44f, 0.08f));
                        Box(bench, iron, new Vector3(leg, 0.22f, -0.02f), new Vector3(0.08f, 0.44f, 0.08f));
                        Box(bench, iron, new Vector3(leg, 0.72f, -0.51f), new Vector3(0.08f, 0.62f, 0.06f));
                        Box(bench, iron, new Vector3(leg, 0.4f, -0.2f), new Vector3(0.07f, 0.05f, 0.44f));
                    }
                }
                Seat(bench, new Vector3(-0.45f, 0f, 0f), 0f, PlaceKind.Seat, "Bank", false);
                Seat(bench, new Vector3(0.5f, 0f, 0f), 0f, PlaceKind.Seat, "Bank", index++ % 3 == 0);
            }
        }

        /// <summary>A fire to sit round.</summary>
        static void FirePit(Vector3 position)
        {
            var pit = Child(root, "Fire Pit", position, 0f);
            var pitCollider = pit.gameObject.AddComponent<CapsuleCollider>();
            pitCollider.radius = 0.9f;
            pitCollider.height = 1.2f;
            pitCollider.center = new Vector3(0f, 0.5f, 0f);
            pit.gameObject.AddComponent<Barrier>();     // it stops people, but is no ground to stand on
            Rod(pit, door, new Vector3(0f, 0.03f, 0f), 1.5f, 0.06f, Quaternion.identity);
            for (int i = 0; i < 14; i++)
            {
                float a = i / 14f * Mathf.PI * 2f;
                Tiled(pit, i % 3 == 0 ? ledge : masonry, new Vector3(Mathf.Sin(a) * 0.76f, 0.17f, Mathf.Cos(a) * 0.76f),
                      new Vector3(0.34f, 0.28f + (i % 3) * 0.04f, 0.26f)).localRotation = Quaternion.Euler(0f, a * Mathf.Rad2Deg, 0f);
            }
            for (int i = 0; i < 5; i++)
            {
                var way = Quaternion.Euler(0f, i * 72f, 0f) * Vector3.forward;
                Rail(pit, logBark, way * 0.52f + Vector3.up * 0.1f, way * 0.05f + Vector3.up * 0.52f, 0.13f);
            }
            for (int i = 0; i < 7; i++)
                Shape(pit, flame, cone, new Vector3(Mathf.Sin(i * 2.5f) * 0.22f, 0.2f, Mathf.Cos(i * 2.5f) * 0.22f),
                      Quaternion.Euler(Mathf.Cos(i * 2.5f) * 9f, i * 40f, -Mathf.Sin(i * 2.5f) * 9f),
                      new Vector3(0.15f, 0.42f + (i % 3) * 0.17f, 0.15f));
            for (int i = 0; i < 4; i++)
            {
                float angle = 45f + i * 90f;
                var feet = Quaternion.Euler(0f, angle, 0f) * new Vector3(0f, 0f, 1.7f);
                Chair(pit, feet, angle + 180f);
                Seat(pit, feet, angle + 180f, PlaceKind.Seat, "Ateş başı", i == 2);
            }
            var light = new GameObject("Fire Light").AddComponent<Light>();
            light.transform.SetParent(pit, false);
            light.transform.localPosition = new Vector3(0f, 1.2f, 0f);
            light.type = LightType.Point;
            light.color = new Color(1f, 0.55f, 0.2f);
            light.range = 9f;
            light.intensity = 3f;
        }

        /// <summary>A tapered wrought-iron lamp post on a chamfered stone base, with collar, framed lantern and snow cap.</summary>
        static void Lamp(Transform parent, Vector3 foot, float tall)
        {
            Solid(parent, "Lamp Post", foot + Vector3.up * (tall * 0.5f), new Vector3(0.34f, tall, 0.34f));
            Shape(parent, ledge, lampPlinth, foot, Quaternion.identity, Vector3.one);
            Shape(parent, iron, lampBase, foot, Quaternion.identity, Vector3.one);
            float shaftHeight = Mathf.Max(0.4f, tall - 0.88f);
            Shape(parent, iron, lampShaft, foot + Vector3.up * 0.76f, Quaternion.identity, new Vector3(1f, shaftHeight, 1f));
            var head = foot + Vector3.up * tall;
            Shape(parent, iron, lampCollar, head, Quaternion.identity, Vector3.one);
            Lantern(parent, head, 1f, true);
        }

        /// <summary>A flared four-sided iron lantern with corner bars, overhanging bell cap, glowing glass and optional snow.</summary>
        static void Lantern(Transform parent, Vector3 baseAt, float scale, bool snowy)
        {
            var s = Vector3.one * scale;
            Shape(parent, iron, lanternFrame, baseAt, Quaternion.identity, s);
            Shape(parent, lampGlow, lanternGlass, baseAt, Quaternion.identity, s);
            if (snowy) Shape(parent, snow, lanternSnow, baseAt, Quaternion.identity, s);
        }

        /// <summary>A wire of little bulbs sagging between two points, mostly warm white.</summary>
        static void LightString(Transform parent, Vector3 from, Vector3 to, float sag, int count)
        {
            var last = from;
            for (int i = 1; i <= count; i++)
            {
                float t = i / (float)count;
                var at = Vector3.Lerp(from, to, t) + Vector3.down * (Mathf.Sin(t * Mathf.PI) * sag);
                Rail(parent, iron, last, at, 0.018f);
                if (i < count)
                    Shape(parent, i % 5 == 2 ? bulbRed : i % 5 == 4 ? bulbGreen : lampGlow, gem, at + Vector3.down * 0.07f,
                          Quaternion.identity, new Vector3(0.085f, 0.12f, 0.085f));
                last = at;
            }
        }

        /// <summary>Little cloth pennants on a sagging cord.</summary>
        static void Bunting(Transform parent, Vector3 from, Vector3 to, float sag)
        {
            var cloth = new[] { red, snow, shutters[3], shutters[2], shutters[1] };
            var flag = FlagCloth.Pennant();
            int count = Mathf.Max(4, Mathf.RoundToInt(Vector3.Distance(from, to) / 0.55f));
            var facing = Quaternion.Euler(0f, Mathf.Atan2(to.x - from.x, to.z - from.z) * Mathf.Rad2Deg, 0f);
            var last = from;
            for (int i = 1; i <= count; i++)
            {
                float t = i / (float)count;
                var at = Vector3.Lerp(from, to, t) + Vector3.down * (Mathf.Sin(t * Mathf.PI) * sag);
                Rail(parent, iron, last, at, 0.028f);       // thick enough to be seen holding them up
                // Its face across the cord, so the top edge lies along it.
                if (i < count) Shape(parent, FlagCloth.Of(cloth[i % cloth.Length]), flag, at, facing * Quaternion.Euler(0f, 90f, 0f), Vector3.one);
                last = at;
            }
        }

        static void StreetLights()
        {
            for (float z = -48f; z <= 48f; z += 16f)
            {
                foreach (float x in new[] { -9.4f, 9.4f })
                {
                    Lamp(root, new Vector3(x, 0f, z), 3.8f);
                    // Snow shovelled into a heap round the foot of the post.
                    Mound(root, new Vector3(x + Mathf.Sign(x) * 0.35f, 0f, z + 0.4f), new Vector3(0.65f, 0.28f, 0.9f));
                    if (z < 48f) Bunting(root, new Vector3(x, 3.55f, z), new Vector3(x, 3.55f, z + 16f), 0.5f);
                }
                // A string of bulbs sagging across the street.
                LightString(root, new Vector3(-9.4f, 3.82f, z), new Vector3(9.4f, 3.82f, z), 0.55f, 24);
            }
        }

        /// <summary>Stone feet, braces, a ridge of snow, lanterns and two flags for the street arch.</summary>
        static void DressArch(Transform arch, bool bansko)
        {
            foreach (float x in new[] { -9f, 9f })
            {
                float inward = -Mathf.Sign(x);
                Tiled(arch, masonry, new Vector3(x, 0.4f, 0f), new Vector3(0.75f, 0.8f, 0.75f));
                Solid(arch, "Arch Foot", new Vector3(x, 1.2f, 0f), new Vector3(0.75f, 2.4f, 0.75f));
                Box(arch, snow, new Vector3(x, 0.85f, 0f), new Vector3(0.7f, 0.1f, 0.7f));
                Rail(arch, beam, new Vector3(x, 3.5f, 0f), new Vector3(x + inward * 1.45f, 4.9f, 0f), 0.2f);
                Box(arch, iron, new Vector3(x + inward * 1.9f, 4.74f, 0f), new Vector3(0.028f, 0.16f, 0.028f));
                Lantern(arch, new Vector3(x + inward * 1.9f, 4.16f, 0f), 0.95f, false);
                // A flag on top of each post: the colours of Bulgaria, or red and white.
                Box(arch, post, new Vector3(x, 7.3f, 0f), new Vector3(0.08f, 2f, 0.08f));
                var bands = bansko ? new[] { snow, shutters[1], red } : new[] { red, snow, red };
                for (int i = 0; i < 3; i++)
                    Shape(arch, FlagCloth.Of(bands[i]), FlagCloth.Sheet($"Arch Band {i}", 0f, 1.15f, -0.12f, 0.12f, 1.15f),
                          new Vector3(x + inward * 0.035f, 8.1f - i * 0.24f, 0f), Quaternion.Euler(0f, inward > 0f ? 0f : 180f, 0f), Vector3.one);
            }
            Tiled(arch, beam, new Vector3(0f, 4.8f, 0f), new Vector3(19.3f, 0.16f, 0.38f));
            Tiled(arch, beam, new Vector3(0f, 6.42f, 0f), new Vector3(19.5f, 0.16f, 0.5f));
            Rod(arch, snow, new Vector3(0f, 6.53f, 0f), 0.34f, 19.3f, Quaternion.Euler(0f, 0f, 90f));
            for (float x = -8f; x < 8f; x += 0.45f)
                Icicle(arch, new Vector3(x + Mathf.Sin(x * 7f) * 0.12f, 4.73f, 0f), 0.1f + Mathf.Abs(Mathf.Sin(x * 13f)) * 0.2f);
        }

        static void SkiRack(Transform shop)
        {
            var colours = new[] { make("StallRed", new Color(0.66f, 0.08f, 0.07f), 0.1f), make("CabinTeal", new Color(0.05f, 0.45f, 0.5f), 0.4f), make("RackYellow", new Color(0.9f, 0.65f, 0.05f), 0.4f) };
            foreach (float y in new[] { 0.35f, 0.8f }) Box(shop, timber, new Vector3(4.2f, y, 4.5f), new Vector3(1.9f, 0.1f, 0.12f));
            foreach (float x in new[] { 3.25f, 5.15f }) Box(shop, beam, new Vector3(x, 0.45f, 4.5f), new Vector3(0.1f, 0.9f, 0.14f));
            var lean = Quaternion.Euler(-9f, 0f, 0f);
            for (int i = 0; i < 6; i++)
            {
                var at = new Vector3(3.5f + i * 0.27f, 0.9f, 4.64f);
                Box(shop, colours[i % 3], at, new Vector3(0.09f, 1.65f, 0.03f)).localRotation = lean;
                // The turned-up tip and the binding.
                Box(shop, colours[i % 3], at + lean * new Vector3(0f, 0.9f, 0.025f), new Vector3(0.075f, 0.18f, 0.025f))
                    .localRotation = Quaternion.Euler(8f, 0f, 0f);
                Box(shop, iron, at + lean * new Vector3(0f, -0.05f, 0.04f), new Vector3(0.1f, 0.24f, 0.05f)).localRotation = lean;
            }
            // Two snowboards stood up on the other side of the door.
            for (int i = 0; i < 2; i++)
            {
                var at = new Vector3(-3.9f - i * 0.5f, 0.82f, 4.42f);
                var board = colours[(i + 1) % 3];
                Box(shop, board, at, new Vector3(0.3f, 1.25f, 0.04f)).localRotation = lean;
                foreach (float end in new[] { -0.625f, 0.625f })
                    Rod(shop, board, at + lean * new Vector3(0f, end, 0f), 0.3f, 0.04f, lean * Quaternion.Euler(90f, 0f, 0f));
                foreach (float y in new[] { -0.24f, 0.24f })
                    Box(shop, iron, at + lean * new Vector3(0f, y, 0.045f), new Vector3(0.22f, 0.12f, 0.05f)).localRotation = lean;
            }
        }

        static void Snowman(Vector3 position, float yaw)
        {
            var man = Child(root, "Snowman", position, yaw);
            Solid(man, "Body", new Vector3(0f, 0.9f, 0f), new Vector3(0.9f, 1.8f, 0.9f));
            PrototypeSceneBuilder.Part(PrimitiveType.Sphere, man, snow, new Vector3(0f, 0.45f, 0f), Vector3.one * 1f);
            PrototypeSceneBuilder.Part(PrimitiveType.Sphere, man, snow, new Vector3(0f, 1.12f, 0f), Vector3.one * 0.68f);
            PrototypeSceneBuilder.Part(PrimitiveType.Sphere, man, snow, new Vector3(0f, 1.63f, 0f), Vector3.one * 0.45f);
            foreach (float x in new[] { -0.08f, 0.08f })
                PrototypeSceneBuilder.Part(PrimitiveType.Sphere, man, door, new Vector3(x, 1.7f, 0.2f), Vector3.one * 0.06f);
            PrototypeSceneBuilder.Part(PrimitiveType.Capsule, man, make("Carrot", new Color(0.95f, 0.45f, 0.05f), 0.2f),
                new Vector3(0f, 1.62f, 0.3f), new Vector3(0.07f, 0.14f, 0.07f)).localRotation = Quaternion.Euler(90f, 0f, 0f);
            PrototypeSceneBuilder.Part(PrimitiveType.Cylinder, man, red, new Vector3(0f, 1.92f, 0f), new Vector3(0.3f, 0.12f, 0.3f));
            Rod(man, door, new Vector3(0f, 1.83f, 0f), 0.44f, 0.04f, Quaternion.identity);
            // A scarf, three buttons and two arms of twig.
            Rod(man, shutters[2], new Vector3(0f, 1.43f, 0f), 0.44f, 0.1f, Quaternion.identity);
            Box(man, shutters[2], new Vector3(0.12f, 1.24f, 0.3f), new Vector3(0.12f, 0.36f, 0.05f)).localRotation = Quaternion.Euler(-8f, 0f, 10f);
            foreach (float y in new[] { 0.98f, 1.12f, 1.26f })
                Shape(man, door, gem, new Vector3(0f, y, y == 1.12f ? 0.345f : 0.32f), Quaternion.identity, Vector3.one * 0.07f);
            foreach (float side in new[] { -1f, 1f })
            {
                Rail(man, logBark, new Vector3(side * 0.3f, 1.2f, 0f), new Vector3(side * 0.82f, 1.42f, 0.05f), 0.045f);
                Rail(man, logBark, new Vector3(side * 0.66f, 1.35f, 0.03f), new Vector3(side * 0.76f, 1.56f, 0.04f), 0.03f);
            }
        }

        // ----- the shapes and textures the village is put together from -----

        static Material Textured(string name, Color colour, float smoothness, Texture2D map, float metres)
        {
            var material = make(name, colour, smoothness);
            material.SetTexture("_BaseMap", map);
            material.SetTextureScale("_BaseMap", Vector2.one / metres);
            return material;
        }

        static void MakeLook()
        {
            houses = 0;
            boxMeshes.Clear();
            cone = Cone(7);
            pyramid = Cone(4);
            dome = Dome();
            // Wind-shaped drifts and a trodden path modelled in Blender (Tools/Blender/snow_shapes.py).
            var driftA = SpruceModels.LoadSingle("SnowDriftA");
            drifts = driftA ? new[] { driftA, SpruceModels.LoadSingle("SnowDriftB"), SpruceModels.LoadSingle("SnowDriftC") } : null;
            trail = SpruceModels.LoadSingle("SnowTrail", lengthAlongZ: true);
            eaveSnow = SpruceModels.LoadSingle("SnowEave");
            ridgeSnow = SpruceModels.LoadSingle("SnowRidge");
            var icicleA = SpruceModels.LoadSingle("IcicleA");
            icicleClumps = icicleA ? new[] { icicleA, SpruceModels.LoadSingle("IcicleB"), SpruceModels.LoadSingle("IcicleC") } : null;
            balconyBoard = SpruceModels.LoadSingle("BalconyBoard");
            rafterEnd = SpruceModels.LoadSingle("RafterEnd");
            chimneyHood = SpruceModels.LoadSingle("ChimneyHood");
            chimneyHoodSnow = SpruceModels.LoadSingle("ChimneyHoodSnow");
            gem = Gem();
            lampPlinth = LampPlinthMesh();
            lampBase = LampBaseMesh();
            lampShaft = LampShaftMesh();
            lampCollar = LampCollarMesh();
            lanternFrame = LanternFrameMesh();
            lanternGlass = LanternGlassMesh();
            lanternSnow = LanternSnowMesh();
            benchModel = PropModels.LoadBench();
            barrelModel = PropModels.LoadBarrel();
            plankMap = Draw("ChaletPlanks", PlankPixel);
            plasterMap = Draw("ChaletPlaster", PlasterPixel);
            var stones = Draw("ChaletStones", StonePixel);
            beam = Textured("ChaletBeam", new Color(0.36f, 0.22f, 0.12f), 0.08f, plankMap, 1.3f);
            deck = Textured("ChaletBoards", new Color(0.62f, 0.43f, 0.25f), 0.08f, plankMap, 1.1f);
            masonry = Textured("ChaletStone", new Color(0.68f, 0.64f, 0.58f), 0.06f, stones, 1.5f);
            ledge = Textured("ChaletLedge", new Color(0.6f, 0.59f, 0.57f), 0.06f, plasterMap, 1.2f);
            shingle = Textured("ChaletShingle", new Color(0.36f, 0.2f, 0.14f), 0.08f, Draw("ChaletShingles", ShinglePixel), 1.4f);
            ice = make("Icicle", new Color(0.72f, 0.86f, 0.98f), 0.9f);
            red = make("StallRed", new Color(0.66f, 0.08f, 0.07f), 0.1f);
            green = make("FirGreen", new Color(0.07f, 0.22f, 0.12f), 0.05f);
            logBark = make("LogBark", new Color(0.24f, 0.15f, 0.09f), 0.04f);
            logEnd = make("LogEnd", new Color(0.62f, 0.46f, 0.27f), 0.05f);
            iron = make("WroughtIron", new Color(0.08f, 0.085f, 0.095f), 0.35f);
            shutters = new[]
            {
                red,
                make("ShutterGreen", new Color(0.1f, 0.34f, 0.2f), 0.15f),
                make("ShutterBlue", new Color(0.1f, 0.27f, 0.46f), 0.15f),
                make("ShutterOchre", new Color(0.78f, 0.52f, 0.12f), 0.15f)
            };
            flame = Glow(houseFolder, "FireGlow", new Color(1f, 0.42f, 0.05f), new Color(6f, 2f, 0.3f));
            bulbRed = Glow(houseFolder, "BulbRed", new Color(0.55f, 0.14f, 0.1f), new Color(4.5f, 0.8f, 0.4f));
            bulbGreen = Glow(houseFolder, "BulbGreen", new Color(0.14f, 0.38f, 0.2f), new Color(0.7f, 3.6f, 1.3f));
        }

        static Texture2D Draw(string name, System.Func<float, float, float> shade)
        {
            const int size = 256;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, true)
                { name = name, wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear, anisoLevel = 4 };
            var pixels = new Color[size * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float value = Mathf.Clamp01(shade(x / (float)size, y / (float)size));
                pixels[y * size + x] = new Color(value, value, value, 1f);
            }
            texture.SetPixels(pixels);
            texture.Apply();
            string path = $"{houseFolder}/{name}.asset";
            AssetDatabase.DeleteAsset(path);
            AssetDatabase.CreateAsset(texture, path);
            return texture;
        }

        /// <summary>A number from 0 to 1 that depends only on the two it is given.</summary>
        static float Hash(int a, int b)
        {
            unchecked
            {
                uint n = (uint)(a * 374761393 + b * 668265263);
                n = (n ^ (n >> 13)) * 1274126177u;
                return ((n ^ (n >> 16)) & 0xffff) / 65535f;
            }
        }

        static int Wrap(int a, int n) => (a % n + n) % n;

        /// <summary>Value noise that repeats exactly, with so many cells across and up.</summary>
        static float Noise(float u, float v, int across, int up)
        {
            float x = u * across, y = v * up;
            int x0 = Mathf.FloorToInt(x), y0 = Mathf.FloorToInt(y);
            float tx = Mathf.SmoothStep(0f, 1f, x - x0), ty = Mathf.SmoothStep(0f, 1f, y - y0);
            float At(int i, int j) => Hash(Wrap(i, across), Wrap(j, up));
            return Mathf.Lerp(Mathf.Lerp(At(x0, y0), At(x0 + 1, y0), tx), Mathf.Lerp(At(x0, y0 + 1), At(x0 + 1, y0 + 1), tx), ty);
        }

        /// <summary>Eight boards, each its own shade, with long grain, knots and dark joints.</summary>
        static float PlankPixel(float u, float v)
        {
            int board = Mathf.FloorToInt(v * 8f);
            float inside = v * 8f - board;
            float warp = Noise(u, v, 5, 8) * 0.06f;
            float grain = Noise(u, v + warp, 6, 64) * 0.6f + Noise(u, v + warp, 24, 128) * 0.4f;
            float value = 0.78f + Hash(board, 3) * 0.2f + (grain - 0.5f) * 0.3f;
            var knot = new Vector2((u - Hash(board, 9)) * 14f, (inside - 0.5f) * 3.4f);
            value -= Mathf.Clamp01(1f - knot.magnitude) * 0.35f;
            float butt = Mathf.Abs(u - Hash(board, 21));
            if (inside < 0.08f || butt < 0.006f) value *= 0.52f;
            else if (inside > 0.92f) value *= 1.1f;
            return value;
        }

        /// <summary>Lime plaster: soft blotches and a fine tooth.</summary>
        static float PlasterPixel(float u, float v) =>
            0.84f + Noise(u, v, 5, 5) * 0.13f + Noise(u, v, 19, 19) * 0.07f + (Noise(u, v, 96, 96) - 0.5f) * 0.13f;

        /// <summary>Rough stones of different sizes set in pale mortar.</summary>
        static float StonePixel(float u, float v)
        {
            const int across = 4, up = 6;
            float x = u * across, y = v * up;
            float first = 9f, second = 9f, tone = 0f;
            for (int j = Mathf.FloorToInt(y) - 1; j <= Mathf.FloorToInt(y) + 1; j++)
            for (int i = Mathf.FloorToInt(x) - 1; i <= Mathf.FloorToInt(x) + 1; i++)
            {
                int a = Wrap(i, across), b = Wrap(j, up);
                float dx = x - i - 0.2f - Hash(a, b) * 0.6f, dy = y - j - 0.3f - Hash(b + 7, a) * 0.4f;
                float d = Mathf.Sqrt(dx * dx + dy * dy);
                if (d < first) { second = first; first = d; tone = Hash(a + 13, b + 5); }
                else if (d < second) second = d;
            }
            float rough = (Noise(u, v, 24, 24) - 0.5f) * 0.18f + (Noise(u, v, 80, 80) - 0.5f) * 0.12f;
            if (second - first < 0.09f) return 0.93f + rough * 0.4f;
            return 0.56f + tone * 0.34f + rough - first * 0.08f;
        }

        /// <summary>Rows of wooden shingles, staggered, each casting a line of shade.</summary>
        static float ShinglePixel(float u, float v)
        {
            int row = Mathf.FloorToInt(v * 7f);
            float inside = v * 7f - row, along = u * 8f + (row % 2) * 0.5f + Hash(row, 4) * 0.25f;
            int tile = Wrap(Mathf.FloorToInt(along), 8);
            float value = 0.74f + Hash(tile, row) * 0.26f + (Noise(u, v, 64, 14) - 0.5f) * 0.22f;
            if (inside < 0.14f) value *= 0.58f;
            else if (along - Mathf.Floor(along) < 0.07f) value *= 0.7f;
            return value;
        }

        /// <summary>
        /// A closed convex shape from its flat faces. The winding is worked out from the shape's
        /// middle, and the texture is laid on in metres so it is never stretched.
        /// </summary>
        static Mesh Faceted(List<Vector3[]> faces)
        {
            var middle = Vector3.zero;
            int total = 0;
            foreach (var face in faces)
                foreach (var corner in face) { middle += corner; total++; }
            middle /= total;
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
                float x = Mathf.Abs(normal.x), y = Mathf.Abs(normal.y), z = Mathf.Abs(normal.z);
                foreach (var p in corners)
                {
                    vertices.Add(p);
                    normals.Add(normal);
                    uvs.Add(y > x && y > z ? new Vector2(p.x, p.z) : x > z ? new Vector2(p.z, p.y) : new Vector2(p.x, p.y));
                }
                for (int i = 1; i < corners.Length - 1; i++)
                {
                    triangles.Add(start);
                    triangles.Add(start + i);
                    triangles.Add(start + i + 1);
                }
            }
            var mesh = new Mesh();
            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>A flat convex outline, drawn as (z, y), given a thickness along x.</summary>
        static Mesh Prism(Vector2[] outline, float thickness)
        {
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
            return Faceted(faces);
        }

        static Mesh BoxMesh(Vector3 size)
        {
            if (boxMeshes.TryGetValue(size, out var mesh)) return mesh;
            float y = size.y * 0.5f, z = size.z * 0.5f;
            return boxMeshes[size] = Prism(new[] { new Vector2(-z, -y), new Vector2(z, -y), new Vector2(z, y), new Vector2(-z, y) }, size.x);
        }

        /// <summary>A cone of radius and height one, standing on its base. Four sides make a pyramid.</summary>
        static Mesh Cone(int sides)
        {
            var faces = new List<Vector3[]>();
            var ring = new Vector3[sides];
            for (int i = 0; i < sides; i++)
            {
                float a = i / (float)sides * Mathf.PI * 2f;
                ring[i] = new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a));
            }
            for (int i = 0; i < sides; i++) faces.Add(new[] { ring[i], ring[(i + 1) % sides], Vector3.up });
            faces.Add(ring);
            return Faceted(faces);
        }

        /// <summary>A smooth half ball of radius and height one, for heaps of snow.</summary>
        static Mesh Dome()
        {
            const int around = 14, up = 4;
            Vector3 At(int i, int j)
            {
                float a = i / (float)around * Mathf.PI * 2f, b = j / (float)up * Mathf.PI * 0.5f;
                return new Vector3(Mathf.Sin(a) * Mathf.Cos(b), Mathf.Sin(b), Mathf.Cos(a) * Mathf.Cos(b));
            }
            var faces = new List<Vector3[]>();
            for (int j = 0; j < up; j++)
            for (int i = 0; i < around; i++)
                faces.Add(j == up - 1 ? new[] { At(i, j), At(i + 1, j), Vector3.up }
                                      : new[] { At(i, j), At(i + 1, j), At(i + 1, j + 1), At(i, j + 1) });
            var mesh = Faceted(faces);
            var points = mesh.vertices;
            var smooth = new Vector3[points.Length];
            for (int i = 0; i < points.Length; i++) smooth[i] = points[i].normalized;
            mesh.normals = smooth;
            return mesh;
        }

        /// <summary>An eight-sided bead one across, far lighter than a sphere.</summary>
        static Mesh Gem()
        {
            var faces = new List<Vector3[]>();
            foreach (float x in new[] { -0.5f, 0.5f })
            foreach (float y in new[] { -0.5f, 0.5f })
            foreach (float z in new[] { -0.5f, 0.5f })
                faces.Add(new[] { new Vector3(x, 0f, 0f), new Vector3(0f, y, 0f), new Vector3(0f, 0f, z) });
            return Faceted(faces);
        }

        // ----- procedural meshes for alpine street lamps and lanterns (shared across every lamp) -----

        static Mesh FinishMesh(string name, List<Vector3> verts, List<Vector3> norms, List<Vector2> uvs, List<int> tris)
        {
            var mesh = new Mesh { name = name };
            mesh.SetVertices(verts);
            mesh.SetNormals(norms);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>
        /// Appends a lathed solid of revolution along +Y from (y, radius) rings, with sharp horizontal
        /// creases between bands so architectural bevels and collars catch light cleanly.
        /// </summary>
        static void AddLathe(List<Vector3> verts, List<Vector3> norms, List<Vector2> uvs, List<int> tris,
                             int sides, (float y, float r)[] rings, float angleOffset,
                             bool smoothAround, bool capBottom, bool capTop)
        {
            float step = Mathf.PI * 2f / sides;
            float flatFactor = smoothAround ? 1f : Mathf.Cos(Mathf.PI / sides);

            for (int k = 0; k + 1 < rings.Length; k++)
            {
                var r0 = rings[k];
                var r1 = rings[k + 1];
                float dy = r1.y - r0.y, dr = (r1.r - r0.r) * flatFactor;
                float len = Mathf.Sqrt(dy * dy + dr * dr);
                if (len < 1e-5f) continue;
                float nr = dy / len, ny = -dr / len;
                float perim = (r0.r + r1.r) * Mathf.PI;

                if (smoothAround)
                {
                    int start = verts.Count;
                    for (int i = 0; i <= sides; i++)
                    {
                        float a = angleOffset + i * step;
                        float ca = Mathf.Cos(a), sa = Mathf.Sin(a);
                        var n = new Vector3(ca * nr, ny, sa * nr).normalized;
                        float u = i / (float)sides * perim;
                        verts.Add(new Vector3(ca * r0.r, r0.y, sa * r0.r));
                        norms.Add(n);
                        uvs.Add(new Vector2(u, r0.y));
                        verts.Add(new Vector3(ca * r1.r, r1.y, sa * r1.r));
                        norms.Add(n);
                        uvs.Add(new Vector2(u, r1.y));
                    }
                    for (int i = 0; i < sides; i++)
                    {
                        int b0 = start + i * 2, t0 = b0 + 1, b1 = b0 + 2, t1 = b0 + 3;
                        tris.Add(b0); tris.Add(t0); tris.Add(b1);
                        tris.Add(b1); tris.Add(t0); tris.Add(t1);
                    }
                }
                else
                {
                    for (int i = 0; i < sides; i++)
                    {
                        float a0 = angleOffset + i * step, a1 = a0 + step, am = a0 + step * 0.5f;
                        float c0 = Mathf.Cos(a0), s0 = Mathf.Sin(a0), c1 = Mathf.Cos(a1), s1 = Mathf.Sin(a1);
                        var n = new Vector3(Mathf.Cos(am) * nr, ny, Mathf.Sin(am) * nr).normalized;
                        float u0 = i / (float)sides * perim, u1 = (i + 1) / (float)sides * perim;
                        int v = verts.Count;
                        verts.Add(new Vector3(c0 * r0.r, r0.y, s0 * r0.r)); norms.Add(n); uvs.Add(new Vector2(u0, r0.y));
                        verts.Add(new Vector3(c0 * r1.r, r1.y, s0 * r1.r)); norms.Add(n); uvs.Add(new Vector2(u0, r1.y));
                        verts.Add(new Vector3(c1 * r0.r, r0.y, s1 * r0.r)); norms.Add(n); uvs.Add(new Vector2(u1, r0.y));
                        verts.Add(new Vector3(c1 * r1.r, r1.y, s1 * r1.r)); norms.Add(n); uvs.Add(new Vector2(u1, r1.y));
                        tris.Add(v); tris.Add(v + 1); tris.Add(v + 2);
                        tris.Add(v + 2); tris.Add(v + 1); tris.Add(v + 3);
                    }
                }
            }

            void AddCap(float y, float r, bool top)
            {
                if (r < 1e-4f) return;
                int center = verts.Count;
                var n = top ? Vector3.up : Vector3.down;
                verts.Add(new Vector3(0f, y, 0f));
                norms.Add(n);
                uvs.Add(Vector2.zero);
                for (int i = 0; i <= sides; i++)
                {
                    float a = angleOffset + i * step;
                    float px = Mathf.Cos(a) * r, pz = Mathf.Sin(a) * r;
                    verts.Add(new Vector3(px, y, pz));
                    norms.Add(n);
                    uvs.Add(new Vector2(px, pz));
                }
                for (int i = 0; i < sides; i++)
                {
                    int c0 = center + 1 + i, c1 = c0 + 1;
                    if (top) { tris.Add(center); tris.Add(c1); tris.Add(c0); }
                    else { tris.Add(center); tris.Add(c0); tris.Add(c1); }
                }
            }
            if (capBottom) AddCap(rings[0].y, rings[0].r, false);
            if (capTop) AddCap(rings[rings.Length - 1].y, rings[rings.Length - 1].r, true);
        }

        /// <summary>Appends a four-sided tapered iron bar between two points, oriented radially.</summary>
        static void AddStrut(List<Vector3> verts, List<Vector3> norms, List<Vector2> uvs, List<int> tris,
                             Vector3 a, Vector3 b, float widthA, float widthB, Vector3 radialHint)
        {
            var delta = b - a;
            float len = delta.magnitude;
            if (len < 1e-5f) return;
            var axis = delta / len;
            var right = Vector3.Cross(axis, radialHint);
            if (right.sqrMagnitude < 1e-6f) right = Vector3.Cross(axis, Vector3.right);
            right.Normalize();
            var fwd = Vector3.Cross(right, axis).normalized;

            float ha = widthA * 0.5f, hb = widthB * 0.5f;
            var offsets = new[] { right + fwd, -right + fwd, -right - fwd, right - fwd };
            for (int f = 0; f < 4; f++)
            {
                var o0 = offsets[f];
                var o1 = offsets[(f + 1) & 3];
                Vector3 p00 = a + o0 * ha, p01 = b + o0 * hb, p10 = a + o1 * ha, p11 = b + o1 * hb;
                var n = Vector3.Cross(p01 - p00, p10 - p00).normalized;
                int v = verts.Count;
                verts.Add(p00); norms.Add(n); uvs.Add(new Vector2(0f, 0f));
                verts.Add(p01); norms.Add(n); uvs.Add(new Vector2(0f, len));
                verts.Add(p10); norms.Add(n); uvs.Add(new Vector2(widthA, 0f));
                verts.Add(p11); norms.Add(n); uvs.Add(new Vector2(widthB, len));
                tris.Add(v); tris.Add(v + 1); tris.Add(v + 2);
                tris.Add(v + 2); tris.Add(v + 1); tris.Add(v + 3);
            }
        }

        /// <summary>Chamfered octagonal stone plinth sitting at the foot of each street lamp.</summary>
        static Mesh LampPlinthMesh()
        {
            var v = new List<Vector3>(); var n = new List<Vector3>(); var uv = new List<Vector2>(); var t = new List<int>();
            AddLathe(v, n, uv, t, 8, new[]
            {
                (-0.05f, 0.195f), (0.13f, 0.19f), (0.18f, 0.155f)
            }, Mathf.PI / 8f, smoothAround: false, capBottom: false, capTop: true);
            return FinishMesh("LampPlinth", v, n, uv, t);
        }

        /// <summary>Moulded cast-iron pedestal base with flared skirt and waist collar.</summary>
        static Mesh LampBaseMesh()
        {
            var v = new List<Vector3>(); var n = new List<Vector3>(); var uv = new List<Vector2>(); var t = new List<int>();
            AddLathe(v, n, uv, t, 8, new[]
            {
                (0.16f, 0.148f), (0.205f, 0.148f), (0.22f, 0.132f),
                (0.35f, 0.102f), (0.62f, 0.088f),
                (0.65f, 0.110f), (0.685f, 0.110f), (0.715f, 0.082f),
                (0.78f, 0.068f)
            }, Mathf.PI / 8f, smoothAround: true, capBottom: false, capTop: false);
            return FinishMesh("LampBase", v, n, uv, t);
        }

        /// <summary>Unit-height tapered octagonal iron shaft (scaled in Y to match any lamp height).</summary>
        static Mesh LampShaftMesh()
        {
            var v = new List<Vector3>(); var n = new List<Vector3>(); var uv = new List<Vector2>(); var t = new List<int>();
            AddLathe(v, n, uv, t, 8, new[]
            {
                (0f, 0.068f), (0.5f, 0.055f), (1f, 0.044f)
            }, Mathf.PI / 8f, smoothAround: true, capBottom: false, capTop: false);
            return FinishMesh("LampShaft", v, n, uv, t);
        }

        /// <summary>Upper neck collar, flared capital and four corner scroll brackets under the lantern.</summary>
        static Mesh LampCollarMesh()
        {
            var v = new List<Vector3>(); var n = new List<Vector3>(); var uv = new List<Vector2>(); var t = new List<int>();
            AddLathe(v, n, uv, t, 8, new[]
            {
                (-0.27f, 0.048f), (-0.25f, 0.072f), (-0.22f, 0.072f), (-0.20f, 0.047f),
                (-0.12f, 0.045f), (-0.07f, 0.062f), (-0.02f, 0.105f), (0.008f, 0.118f)
            }, Mathf.PI / 8f, smoothAround: true, capBottom: false, capTop: false);

            foreach (float sx in new[] { -1f, 1f })
            foreach (float sz in new[] { -1f, 1f })
            {
                var hint = new Vector3(sx, 0f, sz);
                var low = new Vector3(sx * 0.048f, -0.22f, sz * 0.048f);
                var mid = new Vector3(sx * 0.095f, -0.105f, sz * 0.095f);
                var top = new Vector3(sx * 0.116f, 0.008f, sz * 0.116f);
                AddStrut(v, n, uv, t, low, mid, 0.022f, 0.020f, hint);
                AddStrut(v, n, uv, t, mid, top, 0.020f, 0.022f, hint);
            }
            return FinishMesh("LampCollar", v, n, uv, t);
        }

        /// <summary>Four-sided wrought-iron lantern cage: base tray, flared mullions, overhanging bell cap and finial.</summary>
        static Mesh LanternFrameMesh()
        {
            const float Sq = 1.41421356f;
            var v = new List<Vector3>(); var n = new List<Vector3>(); var uv = new List<Vector2>(); var t = new List<int>();
            AddLathe(v, n, uv, t, 4, new[]
            {
                (0.0f, 0.112f * Sq), (0.015f, 0.132f * Sq), (0.042f, 0.132f * Sq), (0.052f, 0.116f * Sq)
            }, Mathf.PI / 4f, smoothAround: false, capBottom: true, capTop: true);

            foreach (float sx in new[] { -1f, 1f })
            foreach (float sz in new[] { -1f, 1f })
                AddStrut(v, n, uv, t,
                         new Vector3(sx * 0.114f, 0.040f, sz * 0.114f),
                         new Vector3(sx * 0.164f, 0.366f, sz * 0.164f),
                         0.024f, 0.026f, new Vector3(sx, 0f, sz));

            AddLathe(v, n, uv, t, 4, new[]
            {
                (0.352f, 0.162f * Sq), (0.368f, 0.178f * Sq), (0.382f, 0.215f * Sq), (0.398f, 0.212f * Sq),
                (0.448f, 0.132f * Sq), (0.502f, 0.068f * Sq), (0.520f, 0.044f * Sq),
                (0.535f, 0.060f * Sq), (0.555f, 0.036f * Sq), (0.625f, 0.005f * Sq)
            }, Mathf.PI / 4f, smoothAround: false, capBottom: true, capTop: true);
            return FinishMesh("LanternFrame", v, n, uv, t);
        }

        /// <summary>Tapered four-sided glowing glass inset inside the lantern mullions.</summary>
        static Mesh LanternGlassMesh()
        {
            const float Sq = 1.41421356f;
            var v = new List<Vector3>(); var n = new List<Vector3>(); var uv = new List<Vector2>(); var t = new List<int>();
            AddLathe(v, n, uv, t, 4, new[]
            {
                (0.048f, 0.102f * Sq), (0.356f, 0.150f * Sq)
            }, Mathf.PI / 4f, smoothAround: false, capBottom: true, capTop: true);
            return FinishMesh("LanternGlass", v, n, uv, t);
        }

        /// <summary>Soft sculpted snow cap settled on the lantern bell hood around its finial.</summary>
        static Mesh LanternSnowMesh()
        {
            const int sides = 8;
            var v = new List<Vector3>(); var uv = new List<Vector2>(); var t = new List<int>();
            // Five rings from lower eave lip over the bell hood to a collar around the vent neck.
            (float y, float cornerR, float midR)[] rings =
            {
                (0.390f, 0.298f, 0.212f),
                (0.414f, 0.312f, 0.228f),
                (0.462f, 0.212f, 0.165f),
                (0.512f, 0.105f, 0.088f),
                (0.512f, 0.056f, 0.044f)
            };
            int stride = sides + 1;
            for (int r = 0; r < rings.Length; r++)
            for (int i = 0; i <= sides; i++)
            {
                float a = Mathf.PI / 4f + i * Mathf.PI * 2f / sides;
                bool corner = (i & 1) == 0;
                float rad = corner ? rings[r].cornerR : rings[r].midR;
                float droop = r == 1 && !corner ? -0.008f : 0f;
                float px = Mathf.Cos(a) * rad, pz = Mathf.Sin(a) * rad;
                v.Add(new Vector3(px, rings[r].y + droop, pz));
                uv.Add(new Vector2(px, pz));
            }
            for (int r = 0; r + 1 < rings.Length; r++)
            for (int i = 0; i < sides; i++)
            {
                int b0 = r * stride + i, b1 = b0 + 1, t0 = b0 + stride, t1 = t0 + 1;
                t.Add(b0); t.Add(t0); t.Add(b1);
                t.Add(b1); t.Add(t0); t.Add(t1);
            }
            var mesh = new Mesh { name = "LanternSnow" };
            mesh.SetVertices(v);
            mesh.SetUVs(0, uv);
            mesh.SetTriangles(t, 0);
            mesh.RecalculateNormals();
            // Stitch smooth normals across the wrap seam so no shading line runs down one corner.
            var smooth = mesh.normals;
            for (int r = 0; r < rings.Length; r++)
            {
                int a = r * stride, b = a + sides;
                smooth[a] = smooth[b] = (smooth[a] + smooth[b]).normalized;
            }
            mesh.SetNormals(smooth);
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            return mesh;
        }

        static Transform Shape(Transform parent, Material material, Mesh mesh, Vector3 position, Quaternion rotation, Vector3 scale)
        {
            var go = new GameObject("Shape");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = position;
            go.transform.localRotation = rotation;
            go.transform.localScale = scale;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = material;
            return go.transform;
        }

        /// <summary>A box whose texture keeps its size however big the box is.</summary>
        static Transform Tiled(Transform parent, Material material, Vector3 position, Vector3 size) =>
            Shape(parent, material, BoxMesh(size), position, Quaternion.identity, Vector3.one);

        /// <summary>An upright round piece of the given width and length, turned as asked.</summary>
        static void Rod(Transform parent, Material material, Vector3 position, float width, float length, Quaternion rotation) =>
            PrototypeSceneBuilder.Part(PrimitiveType.Cylinder, parent, material, position, new Vector3(width, length * 0.5f, width))
                .localRotation = rotation;

        /// <summary>A square bar from one point to another.</summary>
        static void Rail(Transform parent, Material material, Vector3 from, Vector3 to, float thick) =>
            Box(parent, material, (from + to) * 0.5f, new Vector3(thick, thick, Vector3.Distance(from, to)))
                .localRotation = Quaternion.LookRotation(to - from);

        /// <summary>Something with no picture that stops people: a box of exactly this size.</summary>
        static void Solid(Transform parent, string name, Vector3 position, Vector3 size)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = position;
            go.transform.localScale = size;
            go.AddComponent<BoxCollider>();
            go.AddComponent<Barrier>();
        }
    }
}
