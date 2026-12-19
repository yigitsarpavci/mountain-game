using UnityEngine;

namespace Mountain.EditorTools
{
    /// <summary>The house round the casino's room, in the style of the village it stands in.</summary>
    static partial class VillageBuilder
    {
        const float CasinoHw = (CasinoBuilder.Width + CasinoBuilder.Wall) * 0.5f, CasinoHd = (CasinoBuilder.Depth + CasinoBuilder.Wall) * 0.5f;
        const string CasinoName = "ŞANSLI AYI", CasinoLine = "CASINO • BAR";

        static void CasinoHouse(Transform casino, bool oldTown)
        {
            var house = Child(casino, "Casino House", Vector3.zero, 0f);
            if (oldTown) TownCasino(house); else ResortCasino(house);
            ShopInsides.OpenCasino(casino, window, CasinoHw, CasinoHd, CasinoBuilder.Height - 0.16f);
        }

        /// <summary>A plain piece of building, its stuff laid on at the usual size.</summary>
        public static void Piece(Transform parent, Material material, Vector3 position, Vector3 size) => Tiled(parent, material, position, size);

        /// <summary>A skin round the four walls from one height to another, left open at the door when asked.</summary>
        static void Skin(Transform house, Material material, float low, float high, float thick, bool doorway)
        {
            float mid = (low + high) * 0.5f, tall = high - low, wide = (CasinoHw + thick) * 2f;
            foreach (float x in new[] { -1f, 1f })
                Tiled(house, material, new Vector3(x * (CasinoHw + thick * 0.5f), mid, 0f), new Vector3(thick, tall, CasinoHd * 2f)).name = "Cut";
            Tiled(house, material, new Vector3(0f, mid, -CasinoHd - thick * 0.5f), new Vector3(wide, tall, thick)).name = "Cut";
            float z = CasinoHd + thick * 0.5f;
            if (!doorway) { Tiled(house, material, new Vector3(0f, mid, z), new Vector3(wide, tall, thick)).name = "Cut"; return; }
            float open = CasinoBuilder.Door * 0.5f + 0.06f, side = wide * 0.5f - open;
            foreach (float x in new[] { -1f, 1f })
                Tiled(house, material, new Vector3(x * (open + side * 0.5f), mid, z), new Vector3(side, tall, thick)).name = "Cut";
            if (high > CasinoBuilder.DoorHeight + 0.02f)
                Tiled(house, material, new Vector3(0f, (CasinoBuilder.DoorHeight + high) * 0.5f, z), new Vector3(open * 2f, high - CasinoBuilder.DoorHeight, thick)).name = "Cut";
        }

        /// <summary>The old town: an old inn of stone and dark timber, a gabled porch over the door.</summary>
        static void TownCasino(Transform house)
        {
            const float ground = 3.3f, height = 6f, jut = 0.4f, rise = 4.1f, skin = 0.12f;
            var random = new System.Random(907);
            var paint = shutters[0];
            var wall = make("CasinoPlaster", new Color(0.86f, 0.78f, 0.64f), 0.05f);
            wall.SetTexture("_BaseMap", plasterMap);
            wall.SetTextureScale("_BaseMap", Vector2.one / 2.4f);
            float front = CasinoHd + skin, over = CasinoHd + jut, wide = (CasinoHw + jut) * 2f;

            Skin(house, masonry, 0f, ground, skin, true);
            Skin(house, wall, ground, height, jut, false);
            foreach (float x in new[] { -1f, 1f })
                for (int i = 0; i < 7; i++)
                    Tiled(house, ledge, new Vector3(x * (CasinoHw + skin - (i % 2 == 0 ? 0.27f : 0.17f)), 0.25f + i * 0.45f, front + 0.02f),
                          new Vector3(i % 2 == 0 ? 0.58f : 0.38f, 0.36f, 0.1f));
            foreach (float y in new[] { ground + 0.04f, height - 0.1f })
            foreach (float s in new[] { -1f, 1f })
            {
                Tiled(house, beam, new Vector3(0f, y, s * (over + 0.03f)), new Vector3(wide + 0.16f, 0.2f, 0.1f));
                Tiled(house, beam, new Vector3(s * (wide * 0.5f + 0.03f), y, 0f), new Vector3(0.1f, 0.2f, over * 2f));
            }
            for (float x = -CasinoHw + 0.4f; x <= CasinoHw - 0.3f; x += 0.75f)
            foreach (float s in new[] { -1f, 1f })
                Box(house, beam, new Vector3(x, ground - 0.1f, s * (CasinoHd + jut * 0.5f + 0.06f)), new Vector3(0.15f, 0.17f, jut));
            foreach (float s in new[] { -1f, 1f })
                for (float x = -wide * 0.5f + 0.11f; x <= wide * 0.5f; x += (wide - 0.22f) / 8f)
                    Tiled(house, beam, new Vector3(x, (ground + height) * 0.5f, s * (over + 0.02f)), new Vector3(0.18f, height - ground, 0.1f));

            var frame = Child(house, "Roof", Vector3.zero, 0f);
            Roof(frame, wide, over * 2f, 0.5f, 0.6f, height, rise, wall, false, 3.9f, random, tiles, 0.22f);
            Chimney(frame, new Vector3(-7.6f, height + 1.2f, -3.4f), 3.4f);
            Chimney(frame, new Vector3(8.4f, height + 1.2f, -2.6f), 3.1f);

            var low = Child(house, "Front", new Vector3(0f, 0f, front), 0f);
            foreach (float x in new[] { -9.6f, -6.3f, 6.3f, 9.6f }) Window(low, x, 1.75f, 1.25f, 1.25f, paint, false);
            var high = Child(house, "Upper", new Vector3(0f, 0f, over), 0f);
            float panes = (ground + height) * 0.5f + 0.05f;
            foreach (float x in new[] { -10.8f, -7.7f, -4.6f, 4.6f, 7.7f, 10.8f }) Window(high, x, panes, 0.95f, 1.15f, paint, Mathf.Abs(x) < 9f);
            foreach (float side in new[] { -1f, 1f })
            {
                var flank = Child(house, side < 0f ? "Left" : "Right", new Vector3(side * (CasinoHw + jut), 0f, 0f), side * 90f);
                foreach (float x in new[] { -6f, -2f, 2f, 6f }) Window(flank, x, panes, 0.95f, 1.1f, paint, false);
                var foot = Child(house, "Flank Foot", new Vector3(side * (CasinoHw + skin), 0f, 0f), side * 90f);
                foreach (float x in new[] { -4.6f, 4.6f }) Window(foot, x, 1.75f, 1.1f, 1.1f, paint, false);
                // A dormer each side of the porch.
                const float reach = 4.2f, at = 4.4f, head = 8.55f, own = 1.8f;
                Tiled(house, wall, new Vector3(side * 7f, head - 0.75f, at), new Vector3(own, 1.5f, reach));
                Window(Child(house, "Dormer", new Vector3(side * 7f, 0f, at + reach * 0.5f), 0f), 0f, head - 0.6f, 0.75f, 0.8f, paint, false);
                Roof(Child(house, "Dormer Roof", new Vector3(side * 7f, 0f, at), 90f), reach, own, 0.25f, 0.25f, head, 0.75f, wall, true, 0f, random, tiles, 0.2f);
            }
            var back = Child(house, "Back", new Vector3(0f, 0f, -over), 180f);
            foreach (float x in new[] { -8.5f, -4f, 4f, 8.5f }) Window(back, x, panes, 0.95f, 1.1f, paint, false);

            // The porch: timber posts on stone feet, its own tiled gable, and the sign across the beam.
            const float deep = 2.3f, span = 6.8f, eave = 4.35f;
            float edge = over + deep;
            foreach (float x in new[] { -span * 0.5f + 0.3f, span * 0.5f - 0.3f })
            {
                Tiled(house, masonry, new Vector3(x, 0.5f, edge - 0.3f), new Vector3(0.7f, 1f, 0.7f));
                Tiled(house, ledge, new Vector3(x, 1.04f, edge - 0.3f), new Vector3(0.84f, 0.1f, 0.84f));
                Tiled(house, beam, new Vector3(x, (1.08f + eave) * 0.5f, edge - 0.3f), new Vector3(0.34f, eave - 1.08f, 0.34f));
                Tiled(house, beam, new Vector3(x, eave - 0.14f, (over + edge) * 0.5f), new Vector3(0.28f, 0.28f, deep));
                Rail(house, beam, new Vector3(x, eave - 1f, edge - 0.3f), new Vector3(x - Mathf.Sign(x) * 0.8f, eave - 0.2f, edge - 0.3f), 0.16f);
                Solid(house, "Porch Post", new Vector3(x, 1.2f, edge - 0.3f), new Vector3(0.7f, 2.4f, 0.7f));
                // A lantern hangs inside each post.
                float inner = x - Mathf.Sign(x) * 0.55f;
                Rod(house, iron, new Vector3(inner, 3.2f, edge - 0.3f), 0.03f, 0.5f, Quaternion.identity);
                Box(house, lampGlow, new Vector3(inner, 2.82f, edge - 0.3f), new Vector3(0.15f, 0.24f, 0.15f));
                foreach (float y in new[] { 2.68f, 2.97f }) Box(house, iron, new Vector3(inner, y, edge - 0.3f), new Vector3(0.22f, 0.04f, 0.22f));
            }
            Tiled(house, beam, new Vector3(0f, eave - 0.14f, edge - 0.3f), new Vector3(span, 0.28f, 0.3f));
            Roof(Child(house, "Porch Roof", new Vector3(0f, 0f, over + deep * 0.5f), 90f), deep, span, 0.35f, 0.4f, eave, 1.9f, darkBoards, true, 0f, random, tiles, 0.25f);
            SignBoard(house, CasinoName, CasinoLine, eave - 0.2f, edge - 0.12f, 5.6f, 0.86f);

            foreach (float x in new[] { -11f, -8f, 8.2f, 11.2f })
                Mound(house, new Vector3(x, 0f, front + 0.35f), new Vector3(1.5f, 0.4f + (float)random.NextDouble() * 0.25f, 0.6f));
            foreach (float x in new[] { -4.4f, 4.4f }) Barrel(house, new Vector3(x, 0f, front + 0.55f), 1f);
            Firewood(Child(house, "Yard", new Vector3(-CasinoHw - skin, 0f, 0f), -90f), 0f, 10);
        }

        /// <summary>Zirve: glass between concrete piers, slatted timber and a long sloping roof, a thin canopy at the door.</summary>
        static void ResortCasino(Transform house)
        {
            const float height = 6f, rise = 2.5f, skin = 0.14f;
            var random = new System.Random(911);
            float front = CasinoHd + skin, wide = (CasinoHw + skin) * 2f;
            Skin(house, slats, 0.5f, height, skin, true);
            Skin(house, concrete, 0f, 0.5f, skin + 0.05f, true);

            foreach (float s in new[] { -1f, 1f })
            {
                Tiled(house, concrete, new Vector3(s * (wide * 0.5f - 0.6f), height * 0.5f, front + 0.2f), new Vector3(1.2f, height, 0.5f));
                Tiled(house, concrete, new Vector3(s * 2.75f, height * 0.5f, front + 0.2f), new Vector3(0.8f, height, 0.5f));
                // Two storeys of glass on each side of the door.
                float from = 3.15f, to = wide * 0.5f - 1.2f, each = (to - from) / 4f;
                for (int i = 0; i < 4; i++)
                foreach (bool upper in new[] { false, true })
                {
                    float low = upper ? 3.35f : 0.5f, high = upper ? height - 0.35f : 3f;
                    Box(house, window, new Vector3(s * (from + (i + 0.5f) * each), (low + high) * 0.5f, front + 0.05f), new Vector3(each - 0.08f, high - low, 0.06f));
                }
                for (int i = 0; i <= 4; i++)
                    Box(house, metal, new Vector3(s * (from + i * each), height * 0.5f, front + 0.11f), new Vector3(0.09f, height - 0.5f, 0.14f));
                foreach (float y in new[] { 0.46f, 3.17f, height - 0.26f })
                    Tiled(house, metal, new Vector3(s * (from + to) * 0.5f, y, front + 0.11f), new Vector3(to - from, y > 3f && y < 4f ? 0.34f : 0.14f, 0.16f));

                var flank = Child(house, s < 0f ? "Left" : "Right", new Vector3(s * (CasinoHw + skin), 0f, 0f), s * 90f);
                Band(flank, -1f, 4.5f, 10f, 0.95f);
                for (float x = -CasinoHd + 0.5f; x < CasinoHd - 0.3f; x += 0.9f)
                    Tiled(flank, slats, new Vector3(x, 2.1f, 0.05f), new Vector3(0.09f, 3.1f, 0.1f));
            }
            Band(Child(house, "Back", new Vector3(0f, 0f, -front), 180f), 0f, 4.5f, 12f, 0.95f);
            ShedRoof(house, wide, front * 2f, height, rise, true, random);

            // The canopy on two steel posts, with the name standing on its edge.
            const float deep = 2.6f, span = 7f, top = 3.55f;
            float edge = front + 0.4f + deep;
            Tiled(house, metal, new Vector3(0f, top, front + 0.4f + deep * 0.5f), new Vector3(span, 0.22f, deep));
            Tiled(house, slats, new Vector3(0f, top - 0.13f, front + 0.4f + deep * 0.5f), new Vector3(span - 0.2f, 0.05f, deep - 0.2f));
            Box(house, snow, new Vector3(0f, top + 0.2f, front + 0.35f + deep * 0.5f), new Vector3(span - 0.15f, 0.2f, deep - 0.35f));
            foreach (float s in new[] { -1f, 1f })
            {
                float x = s * (span * 0.5f - 0.3f);
                Rod(house, metal, new Vector3(x, top * 0.5f, edge - 0.3f), 0.14f, top, Quaternion.identity);
                Solid(house, "Canopy Post", new Vector3(x, 1.2f, edge - 0.3f), new Vector3(0.3f, 2.4f, 0.3f));
                Box(house, lampGlow, new Vector3(s * 1.4f, top - 0.17f, front + 1.7f), new Vector3(1.4f, 0.03f, 0.07f));
                Tiled(house, concrete, new Vector3(s * 6.9f, 0.3f, front + 0.95f), new Vector3(4.4f, 0.6f, 0.6f));
                Solid(house, "Planter", new Vector3(s * 6.9f, 0.5f, front + 0.95f), new Vector3(4.4f, 1f, 0.6f));
                for (int i = 0; i < 4; i++) Fir(house, new Vector3(s * (5.3f + i * 1.07f), 0.58f, front + 0.95f), 0.7f + (i % 2) * 0.35f);
            }
            Box(house, metal, new Vector3(0f, top + 0.5f, edge - 0.07f), new Vector3(span, 1.02f, 0.14f));
            Box(house, make("CasinoGold", new Color(0.83f, 0.62f, 0.18f), 0.72f), new Vector3(0f, top - 0.04f, edge - 0.05f), new Vector3(span, 0.07f, 0.18f));
            Box(house, snow, new Vector3(0f, top + 1.04f, edge - 0.07f), new Vector3(span - 0.06f, 0.07f, 0.18f));
            SignBuilder.Text(house, CasinoName, new Vector3(0f, top + 0.64f, edge + 0.02f), 180f, 0.58f);
            SignBuilder.Text(house, CasinoLine, new Vector3(0f, top + 0.2f, edge + 0.02f), 180f, 0.27f);
            var back = Child(house, "Drifts", new Vector3(0f, 0f, -front), 180f);
            for (float x = -10f; x <= 10f; x += 2.5f)
                Mound(back, new Vector3(x, 0f, 0.56f), new Vector3(1.9f, 0.45f + (float)random.NextDouble() * 0.5f, 0.9f));
        }
    }
}
