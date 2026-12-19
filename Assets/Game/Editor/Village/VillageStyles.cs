using UnityEngine;

namespace Mountain.EditorTools
{
    /// <summary>
    /// The two kinds of house. The old town's: a ground floor of rough stone, a timbered upper floor jutting out over the lane and a
    /// tiled roof the snow has half slid off. Zirve's: glass, pale slats and concrete under one long sloping roof.
    /// </summary>
    static partial class VillageBuilder
    {
        static Material slats, concrete, metal, balustrade, darkBoards, tiles;

        static void MakeStyles()
        {
            slats = Textured("ResortSlats", new Color(0.74f, 0.56f, 0.36f), 0.12f, plankMap, 0.9f);
            concrete = Textured("ResortConcrete", new Color(0.56f, 0.57f, 0.58f), 0.12f, plasterMap, 3.4f);
            metal = make("ResortMetal", new Color(0.13f, 0.14f, 0.155f), 0.45f);
            balustrade = make("ResortGlass", new Color(0.42f, 0.55f, 0.62f), 0.92f);
            darkBoards = Textured("TownBoards", new Color(0.27f, 0.155f, 0.085f), 0.08f, plankMap, 1.2f);
            tiles = Textured("TownTiles", new Color(0.46f, 0.2f, 0.13f), 0.08f, shingle.GetTexture("_BaseMap") as Texture2D, 1.2f);
        }

        /// <summary>What stops people, and the box round it all that the camera will not enter.</summary>
        static void Shell(Transform house, float width, float depth, float height, float roof, float jut)
        {
            Solid(house, "Walls", new Vector3(0f, height * 0.5f, 0f), new Vector3(width, height, depth));
            var shell = new GameObject("Camera Shell");
            shell.transform.SetParent(house, false);
            shell.transform.localPosition = new Vector3(0f, (height + roof) * 0.5f, 0.15f);
            var keepOut = shell.AddComponent<BoxCollider>();
            keepOut.size = new Vector3(width + 0.5f + jut, height + roof, depth + 0.55f + jut);
            keepOut.isTrigger = false;
            shell.AddComponent<CameraBlocker>();
            shell.AddComponent<Barrier>();
        }

        // ---------------------------------------------------------------- the old town

        static Transform Townhouse(in VillagePlan.House h, int index)
        {
            float width = h.Width, depth = h.Depth, height = h.Height;
            var house = Child(root, h.Name, new Vector3(h.At.x, 0f, h.At.y), h.Yaw);
            var random = new System.Random(71 + index * 23);
            bool big = height > 7f;
            int style = index % 3;          // 0 a bay over the door, 1 a boarded upper floor with a gallery, 2 a timbered one
            const float ground = 2.75f, jut = 0.45f;
            float front = depth * 0.5f, over = front + jut, wide = width + 0.3f;
            var paint = shutters[(index + 1) % shutters.Length];
            var wall = make(h.Key, h.Wall, 0.05f);
            wall.SetTexture("_BaseMap", plasterMap);
            wall.SetTextureScale("_BaseMap", Vector2.one / 2.4f);
            var upper = style == 1 ? darkBoards : wall;
            Shell(house, width, depth, height, 2f, jut);

            // Stone below, its corners dressed, and a step of rubble at its foot.
            Tiled(house, masonry, new Vector3(0f, ground * 0.5f, 0f), new Vector3(width, ground, depth));
            foreach (float x in new[] { -1f, 1f })
                for (int i = 0; i < 6; i++)
                    Tiled(house, ledge, new Vector3(x * (width * 0.5f - (i % 2 == 0 ? 0.24f : 0.14f)), 0.25f + i * 0.45f, front + 0.02f),
                          new Vector3(i % 2 == 0 ? 0.54f : 0.34f, 0.36f, 0.1f));
            foreach (float s in new[] { -1f, 1f })
                Tiled(house, ledge, new Vector3(s * (width * 0.25f + 0.55f), 0.16f, front + 0.1f), new Vector3(width * 0.5f - 1.1f, 0.32f, 0.24f));

            // The upper floor rests on joists whose ends show over the lane.
            float tall = height - ground;
            Tiled(house, upper, new Vector3(0f, ground + tall * 0.5f, 0f), new Vector3(wide, tall, depth + jut * 2f));
            Tiled(house, beam, new Vector3(0f, ground + 0.02f, 0f), new Vector3(wide + 0.1f, 0.16f, depth + jut * 2f + 0.1f));
            for (float x = -width * 0.5f + 0.3f; x <= width * 0.5f - 0.2f; x += 0.62f)
            foreach (float z in new[] { -1f, 1f })
                Box(house, beam, new Vector3(x, ground - 0.13f, z * (front + jut * 0.5f + 0.03f)), new Vector3(0.14f, 0.16f, jut + 0.1f));
            // Braces at the corners, from the stone out to the jetty.
            foreach (float x in new[] { -width * 0.5f + 0.18f, width * 0.5f - 0.18f })
                Rail(house, beam, new Vector3(x, ground - 0.85f, front + 0.03f), new Vector3(x, ground - 0.06f, over - 0.08f), 0.14f);
            foreach (float x in new[] { -1f, 1f })
            foreach (float z in new[] { -1f, 1f })
                Tiled(house, beam, new Vector3(x * wide * 0.5f, ground + tall * 0.5f, z * over), new Vector3(0.22f, tall, 0.22f));
            foreach (float z in new[] { -over - 0.02f, over + 0.02f })
                Tiled(house, beam, new Vector3(0f, height - 0.1f, z), new Vector3(wide + 0.1f, 0.2f, 0.12f));

            var frame = Child(house, "Roof", Vector3.zero, 0f);
            float rise = 2.1f + (float)random.NextDouble() * 0.5f;
            Roof(frame, wide, depth + jut * 2f, 0.5f, 0.75f, height, rise, upper, false, 0f, random, tiles, 0.34f);
            Chimney(frame, new Vector3(width * (index % 2 == 0 ? 0.27f : -0.27f), height, -depth * 0.16f), rise * 0.7f + 1.1f);

            FrontDoor(house, front, paint);
            var face = Child(house, "Front", new Vector3(0f, 0f, front), 0f);
            foreach (float x in new[] { -width * 0.33f, width * 0.33f }) Window(face, x, 1.55f, Mathf.Min(width * 0.12f, 1.1f), 0.95f, paint, false);

            // The sign hangs on the upper floor, with the windows over it.
            float signY = ground + 0.16f, signWidth = width * 0.74f;
            SignBoard(house, h.Name, h.Line, signY, over + 0.02f, signWidth, 0.84f);
            var above = Child(house, "Upper", new Vector3(0f, 0f, over), 0f);
            float panes = ground + 1.85f;
            if (style == 0)
            {
                // A bay with windows on three sides, carried on two brackets over the sign.
                const float reach = 0.7f;
                float bay = width * 0.34f, foot = ground + 1.22f, top = height - 0.1f;
                Tiled(above, wall, new Vector3(0f, (foot + top) * 0.5f, reach * 0.5f), new Vector3(bay, top - foot, reach));
                Tiled(above, beam, new Vector3(0f, foot, reach * 0.5f), new Vector3(bay + 0.12f, 0.12f, reach + 0.1f));
                foreach (float x in new[] { -bay * 0.5f, bay * 0.5f })
                    Tiled(above, beam, new Vector3(x, (foot + top) * 0.5f, reach), new Vector3(0.13f, top - foot, 0.13f));
                Window(Child(above, "Bay", new Vector3(0f, 0f, reach), 0f), 0f, foot + (top - foot) * 0.52f, bay * 0.42f, 0.85f, paint, false);
                foreach (float x in new[] { -width * 0.36f, width * 0.36f }) Window(above, x, panes, 0.75f, 0.95f, paint, true);
            }
            else if (style == 1)
            {
                foreach (float x in new[] { -width * 0.34f, 0f, width * 0.34f }) Window(above, x, panes + 0.1f, 0.85f, 0.9f, paint, false);
                // An open gallery under the eaves along the gable side.
                var gable = Child(house, "Gallery", new Vector3(wide * 0.5f, 0f, 0f), 90f);
                Balcony(gable, ground + 0.35f, depth * 0.7f, 0.95f);
            }
            else
            {
                foreach (float x in new[] { -width * 0.34f, 0f, width * 0.34f }) Window(above, x, panes, 0.85f, 0.95f, paint, x != 0f);
                foreach (float x in new[] { -width * 0.17f, width * 0.17f })
                    Tiled(above, beam, new Vector3(x, ground + 1.9f, 0.03f), new Vector3(0.14f, tall - 1.2f, 0.08f));
            }
            if (big)
                foreach (float x in new[] { -0.4f, -0.2f, 0f, 0.2f, 0.4f }) Window(above, x * width, ground + 3.9f, 0.95f, 1.1f, paint, false);

            // Sides and back, seen from the lanes.
            foreach (float side in new[] { -1f, 1f })
            {
                var flank = Child(house, side < 0f ? "Left" : "Right", new Vector3(side * wide * 0.5f, 0f, 0f), side * 90f);
                foreach (float x in new[] { -depth * 0.24f, depth * 0.24f })
                {
                    Window(flank, x, ground + 1.6f, 0.85f, 0.95f, paint, false);
                    if (big) Window(flank, x, ground + 3.9f, 0.85f, 1f, paint, false);
                }
                if (style == 2)
                    foreach (float s in new[] { -1f, 1f })
                        Rail(flank, beam, new Vector3(s * depth * 0.1f, ground + 0.15f, 0.03f), new Vector3(s * depth * 0.02f, height - 0.2f, 0.03f), 0.11f);
            }
            var back = Child(house, "Back", new Vector3(0f, 0f, -over), 180f);
            foreach (float x in new[] { -width * 0.27f, width * 0.27f }) Window(back, x, ground + 1.6f, 0.95f, 0.95f, paint, false);

            var yard = Child(house, "Yard", new Vector3((index % 2 == 0 ? -1f : 1f) * width * 0.5f, 0f, 0f), index % 2 == 0 ? -90f : 90f);
            Firewood(yard, (float)random.NextDouble() - 0.5f, 7 + random.Next(5));
            var lee = Child(house, "Lee", new Vector3((index % 2 == 0 ? 1f : -1f) * width * 0.5f, 0f, 0f), index % 2 == 0 ? 90f : -90f);
            if (random.Next(2) == 0) Barrel(lee, new Vector3(depth * 0.2f, 0f, 0.55f), 1f);
            else Sled(lee, new Vector3(depth * 0.12f, 0f, 0.34f));
            Mound(lee, new Vector3(-depth * 0.3f, 0f, 0.3f), new Vector3(1.3f, 0.6f, 0.7f));
            foreach (float x in new[] { -width * 0.46f, width * 0.46f })
                Mound(house, new Vector3(x, 0f, front + 0.35f), new Vector3(0.95f, 0.4f + (float)random.NextDouble() * 0.25f, 0.6f));
            // Ground floor within the stone, the upper ones as far out as the jetty.
            if (big) ShopInsides.House(house, h.Name, window, width - 0.3f, (over - 0.05f) * 2f, 0f, (0.06f, ground - 0.12f), (ground + 0.12f, ground + 2.75f), (ground + 2.85f, height + 0.1f));
            else ShopInsides.House(house, h.Name, window, width - 0.3f, (over - 0.05f) * 2f, 0f, (0.06f, ground - 0.12f), (ground + 0.12f, height + 0.1f));
            if (h.Path > 0f) Footpath(house, front, h.Path, random);
            return house;
        }

        /// <summary>The old church on the square: a stone nave, and the bell tower standing before it.</summary>
        static void Church(VillagePlan.Spot at)
        {
            var church = Child(root, "Church", new Vector3(at.At.x, 0f, at.At.y), at.Yaw);
            var nave = Child(church, "Nave", new Vector3(0f, 0f, -2f), 0f);
            const float width = 8f, length = 10f, height = 4.6f;
            Solid(nave, "Walls", new Vector3(0f, height * 0.5f, 0f), new Vector3(width, height, length));
            Tiled(nave, masonry, new Vector3(0f, height * 0.5f, 0f), new Vector3(width, height, length));
            Tiled(nave, ledge, new Vector3(0f, 0.35f, 0f), new Vector3(width + 0.3f, 0.7f, length + 0.3f));
            Tiled(nave, ledge, new Vector3(0f, height - 0.12f, 0f), new Vector3(width + 0.3f, 0.24f, length + 0.3f));
            Roof(Child(nave, "Roof", Vector3.zero, 90f), length, width, 0.3f, 0.5f, height, 2.9f, masonry, true, 0f, new System.Random(5), tiles, 0.3f);
            foreach (float side in new[] { -1f, 1f })
            {
                var flank = Child(nave, "Side", new Vector3(side * width * 0.5f, 0f, 0f), side * 90f);
                foreach (float x in new[] { -3.2f, 0f, 3.2f })
                {
                    // Tall narrow windows with a round head, and a buttress between each two.
                    Box(flank, window, new Vector3(x, 2.4f, 0.03f), new Vector3(0.6f, 1.7f, 0.05f));
                    Rod(flank, window, new Vector3(x, 3.25f, 0.03f), 0.6f, 0.05f, Quaternion.Euler(90f, 0f, 0f));
                    Tiled(flank, ledge, new Vector3(x, 1.46f, 0.1f), new Vector3(0.9f, 0.14f, 0.24f));
                    Box(flank, iron, new Vector3(x, 2.6f, 0.065f), new Vector3(0.04f, 1.9f, 0.03f));
                }
                foreach (float x in new[] { -1.6f, 1.6f })
                    Tiled(flank, masonry, new Vector3(x, 1.7f, 0.2f), new Vector3(0.5f, 3.4f, 0.5f));
            }
            Tower(Child(church, "Bell Tower", new Vector3(0f, 0f, 4.6f), 0f), true);
        }

        // ---------------------------------------------------------------- Zirve

        static Transform Lodge(in VillagePlan.House h, int index)
        {
            float width = h.Width, depth = h.Depth, height = h.Height;
            var house = Child(root, h.Name, new Vector3(h.At.x, 0f, h.At.y), h.Yaw);
            var random = new System.Random(31 + index * 19);
            float front = depth * 0.5f;
            int floors = Mathf.Max(1, Mathf.RoundToInt((height - 1.5f) / 3f));
            float storey = height / floors, pier = Mathf.Min(1.1f, width * 0.1f);
            var accent = make(h.Key, h.Wall, 0.2f);
            // The roof climbs toward the square, or away from it.
            bool open = index % 3 != 1;
            float rise = Mathf.Min(2.4f, depth * 0.26f);
            Shell(house, width, depth, height, rise, 0f);

            // A concrete core and end walls; glass all along the front; pale slats round the rest.
            Tiled(house, slats, new Vector3(0f, height * 0.5f, -0.2f), new Vector3(width - 0.3f, height, depth - 0.4f));
            foreach (float x in new[] { -1f, 1f })
                Tiled(house, concrete, new Vector3(x * (width * 0.5f - pier * 0.5f), height * 0.5f, front - 0.45f), new Vector3(pier, height, 1.3f));
            Tiled(house, concrete, new Vector3(0f, 0.3f, -0.05f), new Vector3(width + 0.16f, 0.6f, depth - 0.12f));
            float glass = width - pier * 2f;
            for (int floor = 0; floor < floors; floor++)
            {
                float low = floor * storey, sill = floor == 0 ? 0.35f : low + 0.28f, head = low + storey - 0.42f;
                bool rooms = floor > 0;
                int bays = Mathf.Max(3, Mathf.RoundToInt(glass / (rooms ? 2.4f : 1.9f)));
                for (int i = 0; i < bays; i++)
                {
                    float wide = glass / bays, x = -glass * 0.5f + (i + 0.5f) * wide;
                    bool doorway = floor == 0 && Mathf.Abs(x) < 1.15f;
                    // Not every room has its lights on.
                    bool dark = rooms && Hash(index * 31 + floor, i) < 0.35f;
                    if (!doorway)
                        Box(house, dark ? balustrade : window, new Vector3(x, (sill + head) * 0.5f, front - 0.02f), new Vector3(wide - 0.1f, head - sill, 0.06f));
                    Box(house, metal, new Vector3(x - wide * 0.5f, (sill + head) * 0.5f, front + 0.03f), new Vector3(0.09f, head - sill + 0.1f, 0.12f));
                }
                Box(house, metal, new Vector3(glass * 0.5f, (sill + head) * 0.5f, front + 0.03f), new Vector3(0.09f, head - sill + 0.1f, 0.12f));
                Tiled(house, rooms ? slats : metal, new Vector3(0f, head + 0.21f, front + 0.02f), new Vector3(glass + 0.1f, 0.42f, 0.16f));
                if (!rooms) continue;
                // A balcony along each upper floor, its rail a sheet of glass.
                float deckY = low + 0.08f;
                Tiled(house, concrete, new Vector3(0f, deckY, front + 0.6f), new Vector3(glass, 0.18f, 1.2f));
                Box(house, balustrade, new Vector3(0f, deckY + 0.6f, front + 1.14f), new Vector3(glass - 0.1f, 0.84f, 0.035f));
                Box(house, metal, new Vector3(0f, deckY + 1.05f, front + 1.14f), new Vector3(glass, 0.06f, 0.08f));
                Box(house, snow, new Vector3(0f, deckY + 1.1f, front + 1.14f), new Vector3(glass - 0.15f, 0.05f, 0.1f));
                for (float x = -glass * 0.5f; x <= glass * 0.5f + 0.01f; x += glass / Mathf.Max(2, Mathf.RoundToInt(glass / 4.8f)))
                    Tiled(house, slats, new Vector3(x, deckY + storey * 0.5f, front + 0.62f), new Vector3(0.12f, storey - 0.2f, 1.15f));
            }

            // Bands of windows down the sides and the back.
            foreach (float side in new[] { -1f, 1f })
            {
                var flank = Child(house, side < 0f ? "Left" : "Right", new Vector3(side * (width * 0.5f - 0.15f), 0f, 0f), side * 90f);
                for (int floor = 0; floor < floors; floor++) Band(flank, -depth * 0.06f, floor * storey + storey * 0.55f, depth * 0.42f, 1.05f);
                // Uprights over the slats give the wall its shadow lines.
                for (float x = -depth * 0.5f + 0.45f; x < depth * 0.5f - 1.2f; x += 0.75f)
                    if (Mathf.Abs(x + depth * 0.06f) > depth * 0.22f) Tiled(flank, slats, new Vector3(x, height * 0.5f + 0.2f, 0.04f), new Vector3(0.09f, height - 0.5f, 0.09f));
            }
            var back = Child(house, "Back", new Vector3(0f, 0f, -front), 180f);
            for (int floor = 0; floor < floors; floor++) Band(back, 0f, floor * storey + storey * 0.58f, width * 0.5f, 0.95f);

            ShedRoof(house, width, depth, height, rise, open, random);

            // Sliding glass doors under a thin canopy, with the name in pale letters on a dark band over them.
            Tiled(house, concrete, new Vector3(0f, 0.06f, front + 0.6f), new Vector3(3.4f, 0.12f, 1.1f));
            foreach (float x in new[] { -0.5f, 0.5f })
            {
                Box(house, window, new Vector3(x, 1.16f, front + 0.02f), new Vector3(0.92f, 2.16f, 0.05f));
                Box(house, metal, new Vector3(x * 0.16f, 1.1f, front + 0.07f), new Vector3(0.04f, 0.7f, 0.05f));
                Box(house, metal, new Vector3(x * 2.1f, 1.16f, front + 0.04f), new Vector3(0.1f, 2.2f, 0.14f));
            }
            Box(house, metal, new Vector3(0f, 2.3f, front + 0.04f), new Vector3(2.2f, 0.1f, 0.14f));
            // Under a roof that comes down to the front, with its snow and icicles, it hangs lower.
            float signWidth = Mathf.Min(width * 0.72f, 11f), signY = storey - 0.12f + (floors > 1 ? 0.2f : open ? -0.28f : -0.85f), face = front + (floors > 1 ? 1.26f : 0.34f);
            Box(house, metal, new Vector3(0f, signY, face - 0.06f), new Vector3(signWidth, 1.02f, 0.14f));
            Box(house, accent, new Vector3(0f, signY - 0.55f, face - 0.05f), new Vector3(signWidth, 0.08f, 0.18f));
            Box(house, snow, new Vector3(0f, signY + 0.54f, face - 0.06f), new Vector3(signWidth - 0.06f, 0.07f, 0.18f));
            foreach (float x in new[] { -signWidth * 0.46f, signWidth * 0.46f })
                Box(house, lampGlow, new Vector3(x, signY - 0.02f, face + 0.03f), new Vector3(0.05f, 0.7f, 0.04f));
            SignBuilder.Text(house, h.Name, new Vector3(0f, signY + 0.14f, face + 0.03f), 180f, 0.58f, signWidth * 0.86f);
            SignBuilder.Text(house, h.Line, new Vector3(0f, signY - 0.32f, face + 0.03f), 180f, 0.27f, signWidth * 0.86f);

            // Long concrete troughs of fir, and snow pushed up against the walls.
            foreach (float x in new[] { -1f, 1f })
            {
                float at = x * (width * 0.32f);
                Tiled(house, concrete, new Vector3(at, 0.3f, front + 0.75f), new Vector3(width * 0.2f, 0.6f, 0.6f));
                Solid(house, "Planter", new Vector3(at, 0.5f, front + 0.75f), new Vector3(width * 0.2f, 1f, 0.6f));
                for (int i = 0; i < 3; i++) Fir(house, new Vector3(at + (i - 1) * width * 0.06f, 0.58f, front + 0.75f), 0.7f + (i % 2) * 0.35f);
            }
            for (float x = -width * 0.42f; x <= width * 0.42f; x += 2.2f)
                Mound(back, new Vector3(x, 0f, 0.3f), new Vector3(1.7f, 0.45f + (float)random.NextDouble() * 0.5f, 0.9f));
            var storeys = new (float, float)[floors + 1];
            for (int floor = 0; floor < floors; floor++) storeys[floor] = (floor * storey + (floor == 0 ? 0.08f : 0.12f), (floor + 1) * storey - 0.16f);
            storeys[floors] = (height + 0.02f, height + rise);      // the wedge of glass under the roof
            ShopInsides.House(house, h.Name, window, width - 0.36f, depth - 0.3f, 0f, storeys);
            if (h.Path > 0f) Footpath(house, front, h.Path, random);
            return house;
        }

        /// <summary>One long window with a dark frame.</summary>
        static void Band(Transform face, float x, float y, float width, float height)
        {
            Box(face, window, new Vector3(x, y, 0.06f), new Vector3(width, height, 0.05f));
            foreach (float s in new[] { -1f, 1f })
            {
                Box(face, metal, new Vector3(x, y + s * (height * 0.5f + 0.04f), 0.08f), new Vector3(width + 0.16f, 0.09f, 0.14f));
                Box(face, metal, new Vector3(x + s * (width * 0.5f + 0.04f), y, 0.08f), new Vector3(0.09f, height, 0.14f));
            }
            for (float at = x - width * 0.5f + 1.2f; at < x + width * 0.5f - 0.4f; at += 1.2f)
                Box(face, metal, new Vector3(at, y, 0.08f), new Vector3(0.06f, height, 0.1f));
            Box(face, snow, new Vector3(x, y - height * 0.5f + 0.03f, 0.15f), new Vector3(width, 0.06f, 0.14f));
        }

        /// <summary>One slope from the low side to the high one, deep in snow, with glass filling the wedge at the high end.</summary>
        static void ShedRoof(Transform house, float width, float depth, float height, float rise, bool toFront, System.Random random)
        {
            var frame = Child(house, "Roof", Vector3.zero, toFront ? 0f : 180f);
            const float out_ = 1.15f;
            float w = depth * 0.5f, run = depth + out_ * 2f, slope = Mathf.Atan2(rise, depth) * Mathf.Rad2Deg, length = width + 1f;
            var tilt = Quaternion.Euler(-slope, 0f, 0f);
            float along = run / Mathf.Cos(slope * Mathf.Deg2Rad);
            var middle = new Vector3(0f, height + rise * 0.5f + 0.14f, 0f);
            Tiled(frame, metal, middle, new Vector3(length, 0.2f, along)).localRotation = tilt;
            Tiled(frame, slats, middle - tilt * new Vector3(0f, 0.13f, 0f), new Vector3(length - 0.3f, 0.07f, along - 0.3f)).localRotation = tilt;
            Box(frame, snow, middle + tilt * new Vector3(0f, 0.27f, -0.05f), new Vector3(length - 0.16f, 0.36f, along - 0.4f)).localRotation = tilt;
            // Rounded lips of snow along both edges.
            foreach (float s in new[] { -1f, 1f })
                Rod(frame, snow, middle + tilt * new Vector3(0f, 0.24f, s * (along * 0.5f - 0.24f)), 0.4f, length - 0.2f, Quaternion.Euler(0f, 0f, 90f));
            if (eaveSnow)
            {
                var edge = middle + tilt * new Vector3(0f, 0.2f, -(along * 0.5f - 0.2f));
                int pieces = Mathf.Max(1, Mathf.RoundToInt(length - 0.4f));
                float each = (length - 0.4f) / pieces;
                for (int i = 0; i < pieces; i++)
                    Shape(frame, snow, eaveSnow, new Vector3(-(length - 0.4f) * 0.5f + (i + 1) * each, edge.y, edge.z), tilt, new Vector3(each, 1f, 1f));
            }
            if (icicleClumps != null)
                for (float x = -length * 0.5f + 0.8f; x < length * 0.5f - 0.6f; x += 1.4f + (float)random.NextDouble() * 1.6f)
                    Shape(frame, ice, icicleClumps[random.Next(icicleClumps.Length)], middle + tilt * new Vector3(0f, -0.08f, -along * 0.5f + 0.06f) + new Vector3(x, 0f, 0f),
                          Quaternion.identity, new Vector3(1f, 0.6f + (float)random.NextDouble() * 0.5f, 1f));
            // The wedge between wall and roof: slatted sides, glass at the high end.
            var wedge = Prism(new[] { new Vector2(-w, height - 0.05f), new Vector2(w, height - 0.05f), new Vector2(w, height + rise) }, 0.16f);
            foreach (float s in new[] { -1f, 1f }) Shape(frame, slats, wedge, new Vector3(s * (width * 0.5f - 0.23f), 0f, 0f), Quaternion.identity, Vector3.one);
            Box(frame, window, new Vector3(0f, height + rise * 0.5f, w - 0.1f), new Vector3(width - 0.5f, rise - 0.05f, 0.08f));
            for (float x = -width * 0.5f + 0.25f; x <= width * 0.5f - 0.2f; x += (width - 0.5f) / Mathf.Max(3, Mathf.RoundToInt(width / 2.2f)))
                Box(frame, metal, new Vector3(x, height + rise * 0.5f, w - 0.04f), new Vector3(0.1f, rise, 0.12f));
            // Struts of round timber carry the high eave.
            foreach (float x in new[] { -width * 0.5f + 0.45f, width * 0.5f - 0.45f })
                Rail(frame, slats, new Vector3(x, height - 0.7f, w - 0.02f), new Vector3(x, height + rise + 0.1f, w + out_ - 0.15f), 0.16f);
        }

        /// <summary>A plain dark post with a bar of light along its arm.</summary>
        static void ResortLamp(Vector3 foot, float yaw)
        {
            const float tall = 4.6f;
            var lamp = Child(root, "Resort Lamp", foot, yaw);
            Solid(lamp, "Lamp Post", new Vector3(0f, tall * 0.5f, 0f), new Vector3(0.34f, tall, 0.34f));
            Tiled(lamp, concrete, new Vector3(0f, 0.2f, 0f), new Vector3(0.42f, 0.4f, 0.42f));
            Box(lamp, metal, new Vector3(0f, tall * 0.5f, 0f), new Vector3(0.12f, tall, 0.12f));
            Box(lamp, metal, new Vector3(0f, tall, 0.5f), new Vector3(0.14f, 0.1f, 1.1f));
            Box(lamp, lampGlow, new Vector3(0f, tall - 0.07f, 0.58f), new Vector3(0.1f, 0.05f, 0.8f));
            Box(lamp, snow, new Vector3(0f, tall + 0.09f, 0.48f), new Vector3(0.15f, 0.09f, 1.08f));
            Mound(lamp, new Vector3(0.3f, 0f, 0.25f), new Vector3(0.7f, 0.26f, 0.8f));
        }

        /// <summary>The resort's landmark: a slatted mast with a lit clock on each side, seen over the roofs.</summary>
        static void ClockMast(VillagePlan.Spot at)
        {
            var mast = Child(root, "Clock Tower", new Vector3(at.At.x, 0f, at.At.y), at.Yaw);
            const float tall = 17f;
            Solid(mast, "Shaft", new Vector3(0f, 5f, 0f), new Vector3(3.2f, 10f, 3.2f));
            Tiled(mast, concrete, new Vector3(0f, 1.1f, 0f), new Vector3(3.2f, 2.2f, 3.2f));
            Box(mast, window, new Vector3(0f, tall * 0.5f, 0f), new Vector3(1.5f, tall - 2f, 1.5f));
            foreach (float x in new[] { -1f, 1f })
            foreach (float z in new[] { -1f, 1f })
                Tiled(mast, metal, new Vector3(x * 1.25f, tall * 0.5f, z * 1.25f), new Vector3(0.22f, tall, 0.22f));
            for (float y = 2.6f; y < tall - 3.4f; y += 0.62f)
            foreach (float s in new[] { -1f, 1f })
            {
                Tiled(mast, slats, new Vector3(0f, y, s * 1.3f), new Vector3(2.7f, 0.2f, 0.08f));
                Tiled(mast, slats, new Vector3(s * 1.3f, y, 0f), new Vector3(0.08f, 0.2f, 2.7f));
            }
            Tiled(mast, metal, new Vector3(0f, tall - 1.5f, 0f), new Vector3(3f, 3f, 3f));
            for (int i = 0; i < 4; i++)
            {
                var side = Child(mast, "Clock", new Vector3(0f, tall - 1.5f, 0f), i * 90f);
                Rod(side, snow, new Vector3(0f, 0f, 1.52f), 2.3f, 0.05f, Quaternion.Euler(90f, 0f, 0f));
                for (int hour = 0; hour < 12; hour++)
                {
                    var turn = Quaternion.Euler(0f, 0f, hour * 30f);
                    Box(side, metal, new Vector3(0f, 0f, 1.555f) + turn * new Vector3(0f, 0.95f, 0f), new Vector3(hour % 3 == 0 ? 0.1f : 0.05f, 0.2f, 0.02f)).localRotation = turn;
                }
                Box(side, metal, new Vector3(0f, 0.36f, 1.57f), new Vector3(0.08f, 0.8f, 0.02f));
                Box(side, red, new Vector3(0.22f, 0.13f, 1.575f), new Vector3(0.55f, 0.1f, 0.02f)).localRotation = Quaternion.Euler(0f, 0f, 30f);
            }
            Tiled(mast, metal, new Vector3(0f, tall + 0.1f, 0f), new Vector3(3.6f, 0.2f, 3.6f));
            Box(mast, snow, new Vector3(0f, tall + 0.38f, 0f), new Vector3(3.5f, 0.36f, 3.5f));
            if (dome) Shape(mast, snow, dome, new Vector3(0f, tall + 0.5f, 0f), Quaternion.identity, new Vector3(3.2f, 0.5f, 3.2f));
        }

        /// <summary>Zirve's way in: two leaning timber blades with the name slung between them.</summary>
        static void ResortGate(VillagePlan.Spot at, string welcome)
        {
            var gate = Child(root, "Street Arch", new Vector3(at.At.x, 0f, at.At.y), at.Yaw);
            foreach (float x in new[] { -1f, 1f })
            {
                Tiled(gate, concrete, new Vector3(x * 9f, 0.5f, 0f), new Vector3(1.5f, 1f, 1.3f));
                Solid(gate, "Arch Foot", new Vector3(x * 9f, 1.2f, 0f), new Vector3(1.5f, 2.4f, 1.3f));
                Box(gate, snow, new Vector3(x * 9f, 1.04f, 0f), new Vector3(1.4f, 0.1f, 1.2f));
                var lean = Quaternion.Euler(0f, 0f, x * 11f);
                var middle = new Vector3(x * 8.5f, 4.4f, 0f);
                foreach (float z in new[] { -0.28f, 0.28f }) Tiled(gate, slats, middle + new Vector3(0f, 0f, z), new Vector3(0.62f, 7.6f, 0.18f)).localRotation = lean;
                Box(gate, lampGlow, middle - new Vector3(x * 0.2f, 0f, 0f), new Vector3(0.05f, 6.4f, 0.2f)).localRotation = lean;
            }
            Box(gate, metal, new Vector3(0f, 5.9f, 0f), new Vector3(15.4f, 1.35f, 0.24f));
            Box(gate, red, new Vector3(0f, 5.16f, 0f), new Vector3(15.4f, 0.12f, 0.3f));
            Box(gate, snow, new Vector3(0f, 6.64f, 0f), new Vector3(15.3f, 0.16f, 0.34f));
            SignBuilder.Text(gate, welcome, new Vector3(0f, 5.92f, -0.15f), 0f, 0.95f);
            SignBuilder.Text(gate, welcome, new Vector3(0f, 5.92f, 0.15f), 180f, 0.95f);
            // Tall banners either side, in the resort's colours.
            for (int i = 0; i < 2; i++)
            {
                float x = i == 0 ? -11.6f : 11.6f;
                Box(gate, metal, new Vector3(x, 3.6f, 0f), new Vector3(0.09f, 7.2f, 0.09f));
                Shape(gate, FlagCloth.Of(i == 0 ? red : shutters[2]), FlagCloth.Sheet("Resort Flag", 0f, 1.5f, -0.5f, 0.5f, 1.5f), new Vector3(x + 0.04f, 6.5f, 0f), Quaternion.identity, Vector3.one);
            }
        }
    }
}
