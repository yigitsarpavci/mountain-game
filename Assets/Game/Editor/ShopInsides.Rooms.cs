using UnityEngine;
using Look = Mountain.EditorTools.RoomMesh.Look;

namespace Mountain.EditorTools
{
    /// <summary>The rooms themselves: what each house of the village has inside, by the name over its door.</summary>
    public static partial class ShopInsides
    {
        static void Furnish(string shop)
        {
            switch (shop)
            {
                case "KAR KAFE": Cafe(); break;
                case "KAYA SPOR": case "DORUK SPOR": SportShop(); break;
                case "OCAKBAŞI": Tavern(); break;
                case "APRÈS LOUNGE": Lounge(); break;
                case "BAR FLAMİNGO": case "CLUB FLAMİNGO": Karaoke(); break;
                case "KIVILCIM": Clothes(); break;
                case "DAĞ ECZANESİ": Pharmacy(); break;
                case "TAŞKÖY KUAFÖR": Barber(); break;
                case "HEDİYELİK EŞYA": Souvenirs(); break;
                case "BÖREK FIRINI": Bakery(); break;
                case "MASAJ & SPA": Spa(); break;
                case "KAYIP EŞYA OFİSİ": LostProperty(); break;
                case "OTEL TAŞKÖY": case "TAŞ HAN": case "OTEL ZİRVE": Lobby(); break;
                case "KAYAK OKULU": SkiSchool(); break;
                case "UYKUCU PANDA HOSTEL": Hostel(); break;
                case "KUTUP PİZZA": Pizzeria(); break;
                case "SKİPASS GİŞESİ": Tickets(); break;
                case "TERMAL HAMAM": Hammam(); break;
                case "DAĞ KURTARMA": Rescue(); break;
                default: Debug.LogWarning($"Nothing furnished for {shop}"); Living(0f, W); break;
            }
        }

        /// <summary>Upper floors: bedrooms in the places one sleeps in, flats and offices over the shops, stores under the roofs.</summary>
        static void Upstairs(string shop, int floor)
        {
            if (shop.EndsWith("~")) { Loft(); return; }
            bool sleeps = shop.Contains("OTEL") || shop == "TAŞ HAN" || shop.Contains("HOSTEL");
            var paper = new[] { C(0.8f, 0.72f, 0.58f), C(0.56f, 0.66f, 0.68f), C(0.76f, 0.58f, 0.48f), C(0.66f, 0.7f, 0.56f), C(0.84f, 0.8f, 0.72f) }[(shop.Length + floor * 2) % 5];
            Shell(oak, Look.Planks, paper, dice.Next(2) == 0 ? Look.Stripes : Look.Plain, white, C(0.5f, 0.36f, 0.24f), 0.9f);
            int rooms = Mathf.Max(2, Mathf.RoundToInt(W / 4.6f));
            float each = W / rooms;
            for (int i = 1; i < rooms; i++) m.Box(-Side + i * each, H * 0.5f, 0f, 0.1f, H, D, paper, Look.Plain);
            for (int i = 0; i < rooms; i++)
            {
                float x = -Side + (i + 0.5f) * each;
                if (shop.Contains("HOSTEL")) Dorm(x, each);
                else if (sleeps) HotelRoom(x, each, i);
                else if (shop is "DAĞ KURTARMA" or "SKİPASS GİŞESİ" or "KAYIP EŞYA OFİSİ" or "KAYAK OKULU" or "DAĞ ECZANESİ") { if (i % 2 == 0) Study(x, each); else Living(x, each); }
                else if (shop is "MASAJ & SPA" or "TERMAL HAMAM") Treatment(x, each);
                else switch ((i + shop.Length) % 3) { case 0: Living(x, each); break; case 1: Bedroom(x, each); break; default: Kitchen(x, each); break; }
            }
        }

        // ------------------------------------------------------------------ the ground floors

        static void Cafe()
        {
            Shell(C(0.5f, 0.34f, 0.22f), Look.Planks, C(0.86f, 0.74f, 0.56f), Look.Plain, cream, C(0.3f, 0.38f, 0.36f), 1.05f);
            Beams(walnut, 3);
            // The counter with the cake case and the machine, shelves of cups and jars behind it.
            Counter(-W * 0.12f, Back + 1.5f, W * 0.52f, 0.6f, 1.05f, C(0.24f, 0.36f, 0.35f), Look.Planks, oak);
            Coffee(-W * 0.27f, 1.08f, Back + 1.5f); CakeCase(W * 0.04f, 1.08f, Back + 1.55f, 1.3f);
            for (int i = 0; i < 2; i++) Shelves(-W * 0.25f + i * W * 0.24f, Back, 0f, W * 0.2f, 2.2f, 3, oak, 0.14f, i == 0 ? Mugs : Bottles, 0.3f, 1.15f, false);
            Board(W * 0.16f, 1.8f, 1.2f, 0.9f, C(0.1f, 0.12f, 0.11f));
            Standing(-W * 0.05f, Back + 0.8f, 0f, 3);
            float[] spots = { -0.36f, -0.14f, 0.18f, 0.37f };
            for (int i = 0; i < 4; i++)
            {
                float x = W * spots[i], z = D * 0.5f - (i % 2 == 0 ? 1.5f : 2.0f);
                Table(x, z, 0.38f, oak);
                Chair(x - 0.62f, z, 90f, walnut, C(0.6f, 0.2f, 0.16f)); Chair(x + 0.62f, z, -90f, walnut, C(0.6f, 0.2f, 0.16f));
                m.At(x + 0.1f, 0f, z - 0.25f); Mugs(0f, 0.74f, 1f); m.At(x - 0.14f, 0f, z - 0.1f); Mugs(0f, 0.74f, 1f); m.Home();
                Plate(x - 0.05f, 0.745f, z + 0.2f, C(0.5f, 0.28f, 0.14f));
                Pendant(x, z, Mathf.Min(1.9f, H - 0.6f), C(0.72f, 0.3f, 0.18f), 1.3f);
            }
            Seated(W * 0.18f + 0.62f, D * 0.5f - 1.5f, -90f, 8); Seated(W * -0.36f - 0.62f, D * 0.5f - 1.5f, 90f, 13);
            Plant(Side - 0.4f, Back + 0.45f); Picture(W * 0.36f, 1.7f, 0.9f, 0.6f, C(0.6f, 0.76f, 0.86f), C(0.86f, 0.9f, 0.95f), oak);
            Pendant(-W * 0.2f, Back + 1.5f, Mathf.Min(2.0f, H - 0.5f), dark); Pendant(W * 0.06f, Back + 1.5f, Mathf.Min(2.0f, H - 0.5f), dark);
        }

        static void SportShop()
        {
            Shell(C(0.42f, 0.43f, 0.45f), Look.Planks, C(0.86f, 0.87f, 0.88f), Look.Plain, C(0.3f, 0.31f, 0.33f), C(0.66f, 0.5f, 0.34f), H * 0.42f);
            // A wall of skis and boards, lit from above.
            for (float x = -Side + 0.4f; x < W * 0.12f; x += 0.29f) SkiPair(x, Back + 0.36f, 0f, Any(), 8f, R(1.62f, 1.84f), 0.12f);
            for (float x = W * 0.16f; x < Side - 0.25f; x += 0.4f) SnowBoard(x, Back + 0.36f, 0f, Any(), 9f, 0.12f);
            m.Box(0f, 0.06f, Back + 0.3f, W - 0.1f, 0.12f, 0.5f, dark);
            Shelves(-Side, 0f, 90f, D * 0.62f, 2.1f, 4, C(0.8f, 0.8f, 0.8f), 0.36f, Helmets, 0.38f);
            Shelves(Side, 0f, -90f, D * 0.62f, 2.0f, 4, C(0.8f, 0.8f, 0.8f), 0.36f, Boots, 0.38f);
            Rail(-W * 0.24f, D * 0.5f - 1.7f, 1.7f, 0f, true); Rail(W * 0.22f, D * 0.5f - 1.7f, 1.7f, 0f, true);
            Dummy(-W * 0.4f, D * 0.5f - 0.8f, 10f, C(0.9f, 0.46f, 0.1f), C(0.12f, 0.14f, 0.2f)); Dummy(W * 0.41f, D * 0.5f - 0.8f, -14f, C(0.14f, 0.4f, 0.6f), C(0.2f, 0.2f, 0.2f));
            Counter(0f, -0.2f, 1.9f, 0.6f, 0.95f, C(0.2f, 0.22f, 0.26f), Look.Planks, pine); Screen(0.45f, 1.18f, -0.25f, 0.42f, 0.28f, C(0.3f, 0.5f, 0.8f), true, 180f);
            Standing(-0.1f, -0.95f, 0f, 6); Standing(W * 0.1f, 1.0f, 150f, 11);
            for (int i = 0; i < 3; i++) { Panel((i - 1) * W * 0.3f, Back + 1.1f, 1.8f, 0.12f, 1.7f, cold); Panel((i - 1) * W * 0.3f, D * 0.22f, 1.8f, 0.12f, 1.5f, cold); }
        }

        static void Tavern()
        {
            // A tavern: whitewash over dark wood, long tables, woven cloths, barrels and a fire.
            Shell(C(0.44f, 0.3f, 0.2f), Look.Planks, C(0.86f, 0.78f, 0.64f), Look.Plain, C(0.36f, 0.24f, 0.15f), walnut, 1.1f);
            Beams(walnut, 5);
            Fireplace(-Side, -0.4f, 90f, C(0.5f, 0.46f, 0.42f));
            BarBack(W * 0.2f, W * 0.46f, walnut);
            Counter(W * 0.2f, Back + 1.5f, W * 0.48f, 0.55f, 1.08f, walnut, Look.Planks, oak); Taps(W * 0.12f, 1.11f, Back + 1.5f);
            for (int i = 0; i < 4; i++) Stool(W * (0.04f + i * 0.11f), Back + 2.15f, C(0.5f, 0.14f, 0.1f));
            foreach (float s in new[] { -1f, 1f })
            {
                float x = s * W * 0.24f, z = D * 0.5f - 1.35f;
                Table(x, z, 1.05f, oak, false);
                m.Box(x, 0.755f, z, 1.5f, 0.012f, 0.46f, C(0.66f, 0.1f, 0.08f), Look.Stripes);
                foreach (float e in new[] { -0.75f, 0.75f }) { m.Box(x, 0.44f, z + e * 0.92f, 2f, 0.05f, 0.28f, oak, Look.Planks); foreach (float f in new[] { -0.8f, 0.8f }) m.Box(x + f, 0.21f, z + e * 0.92f, 0.07f, 0.42f, 0.24f, oak, Look.Planks); }
                Beer(x - 0.4f, 0.76f, z - 0.15f); Beer(x + 0.35f, 0.76f, z + 0.1f); Plate(x, 0.765f, z, C(0.76f, 0.52f, 0.24f), 0.15f);
                Pendant(x, z, Mathf.Min(1.85f, H - 0.45f), C(0.5f, 0.3f, 0.12f), 1.6f);
            }
            Seated(-W * 0.24f + 0.4f, D * 0.5f - 2.04f, 0f, 4); Seated(-W * 0.24f - 0.45f, D * 0.5f - 2.04f, 0f, 9); Standing(W * 0.22f, Back + 0.85f, 0f, 2);
            foreach (float x in new[] { -W * 0.12f, -W * 0.2f }) Cask(x, Back + 0.45f);
            for (int i = 0; i < 6; i++) m.Lathe(new Vector3(-W * 0.2f + i * 0.2f, H - 0.62f, Back + 0.9f), 8, i % 2 == 0 ? C(0.7f, 0.12f, 0.06f) : cream, Look.Plain, 0.01f, 0f, 0.055f, 0.1f, 0.045f, 0.24f, 0.008f, 0.34f, 0.004f, 0.45f);   // peppers and garlic on strings
            Pendant(W * 0.2f, Back + 1.5f, Mathf.Min(1.95f, H - 0.4f), brass, 1.2f);
        }

        static void Lounge()
        {
            Shell(C(0.3f, 0.2f, 0.14f), Look.Planks, C(0.3f, 0.34f, 0.36f), Look.Plain, C(0.16f, 0.15f, 0.15f), C(0.5f, 0.33f, 0.2f), H * 0.6f);
            BarBack(W * 0.16f, W * 0.56f, C(0.16f, 0.13f, 0.12f), true);
            Counter(W * 0.16f, Back + 1.6f, W * 0.56f, 0.6f, 1.08f, C(0.14f, 0.2f, 0.22f), Look.Planks, C(0.5f, 0.42f, 0.34f)); Taps(W * 0.1f, 1.11f, Back + 1.6f);
            for (int i = 0; i < 6; i++) Stool(W * (-0.08f + i * 0.095f), Back + 2.3f, C(0.6f, 0.36f, 0.16f));
            Fireplace(-Side, -0.8f, 90f, C(0.26f, 0.26f, 0.28f));
            foreach (float s in new[] { -1f, 1f })
            {
                float x = s * W * 0.27f;
                Rug(x, D * 0.5f - 1.7f, 3f, 2.3f, C(0.5f, 0.16f, 0.12f), C(0.8f, 0.7f, 0.5f));
                Sofa(x, D * 0.5f - 2.5f, 0f, 2f, s < 0f ? C(0.44f, 0.24f, 0.14f) : C(0.2f, 0.34f, 0.34f));
                Table(x, D * 0.5f - 1.4f, 0.48f, walnut, true, 0.42f); Beer(x - 0.15f, 0.42f, D * 0.5f - 1.4f); Glass(x + 0.14f, 0.42f, D * 0.5f - 1.3f, C(0.8f, 0.4f, 0.1f));
                Armchair(x + s * 1.35f, D * 0.5f - 1.3f, -s * 110f, C(0.62f, 0.5f, 0.36f));
                Pendant(x, D * 0.5f - 1.5f, 2.3f, brass, 2.2f, warm, 0.34f);
            }
            Seated(-W * 0.27f + 0.4f, D * 0.5f - 2.2f, 0f, 5); Seated(-W * 0.27f - 0.4f, D * 0.5f - 2.2f, 10f, 12); Standing(W * 0.14f, Back + 0.9f, 0f, 7);
            for (int i = 0; i < 4; i++) Pendant(W * (-0.06f + i * 0.145f), Back + 1.6f, 2.1f, dark, 1.1f, warm, 0.13f);
            SkiPair(-W * 0.3f, Back + 0.12f, 0f, C(0.6f, 0.4f, 0.2f), 2f, 1.9f, 0.9f); Plant(-Side + 0.45f, Back + 0.45f, 1.7f); Plant(Side - 0.45f, D * 0.5f - 0.5f, 1.4f);
        }

        static void Karaoke()
        {
            Shell(C(0.13f, 0.1f, 0.13f), Look.Tiles, C(0.3f, 0.12f, 0.3f), Look.Plain, C(0.07f, 0.06f, 0.08f), C(0.12f, 0.08f, 0.13f), 0.9f);
            // The stage against the back wall: curtain, lyrics on a screen, two microphones, drums, speakers and coloured lamps.
            float sw = W * 0.56f, sx = -W * 0.16f;
            m.Box(sx, 0.18f, Back + 1.1f, sw, 0.36f, 2.2f, C(0.2f, 0.14f, 0.1f), Look.Planks);
            m.Box(sx, 0.36f, Back + 2.2f, sw, 0.04f, 0.05f, new Color(1f, 0.25f, 0.6f, 1.8f));
            for (float x = sx - sw * 0.5f; x < sx + sw * 0.5f; x += 0.2f) m.Post(x + 0.1f, 0.36f, Back + 0.14f, 0.11f, H - 0.4f, C(0.5f, 0.05f, 0.1f), Look.Cloth, 8);
            Screen(sx, Mathf.Min(1.75f, H - 0.65f), Back + 0.32f, 1.9f, 0.9f, C(0.12f, 0.16f, 0.5f));
            foreach (float x in new[] { sx - 0.45f, sx + 0.55f }) { m.Post(x, 0.36f, Back + 1.6f, 0.014f, 1.25f, steel, Look.Shiny, 6); m.Lathe(new Vector3(x, 0.36f, Back + 1.6f), 10, dark, Look.Plain, 0.15f, 0f, 0.14f, 0.03f, 0f, 0.035f); m.Ball(new Vector3(x, 1.65f, Back + 1.62f), 0.042f, dark, 1.2f); }
            Drums(sx + sw * 0.32f, 0.36f, Back + 0.95f);
            foreach (float s in new[] { -1f, 1f }) Speaker(sx + s * (sw * 0.5f - 0.28f), 0.36f, Back + 1.8f);
            var lamps = new[] { new Color(1f, 0.16f, 0.5f), new Color(0.2f, 0.5f, 1f), new Color(0.7f, 0.2f, 1f), new Color(1f, 0.6f, 0.15f) };
            for (int i = 0; i < 4; i++)
            {
                float x = sx + (i - 1.5f) * sw * 0.26f;
                m.Lathe(new Vector3(x, H - 0.34f, Back + 2.3f), 9, dark, Look.Shiny, 0.1f, 0f, 0.1f, 0.2f, 0.04f, 0.28f);
                m.Ball(new Vector3(x, H - 0.35f, Back + 2.3f), 0.075f, new Color(lamps[i].r, lamps[i].g, lamps[i].b, 3f)); m.Lamp(x, H - 0.5f, Back + 2.2f, lamps[i] * 2.4f);
            }
            m.Ball(new Vector3(W * 0.1f, H - 0.5f, 0.4f), 0.22f, C(0.8f, 0.82f, 0.9f)); m.Post(W * 0.1f, H - 0.3f, 0.4f, 0.01f, 0.3f, dark);
            // The bar down the right wall, a flamingo in pink neon over it.
            Shelves(Side, -0.3f, -90f, D * 0.5f, Mathf.Min(2.3f, H - 0.2f), 3, C(0.2f, 0.12f, 0.2f), 0.12f, Bottles, 0.28f, 1.05f);
            Counter(Side - 1.35f, -0.3f, D * 0.5f, 0.5f, 1.08f, C(0.3f, 0.1f, 0.24f), Look.Planks, C(0.1f, 0.1f, 0.12f), -90f);
            for (int i = 0; i < 3; i++) Stool(Side - 2f, -1.2f + i * 0.85f, C(0.9f, 0.3f, 0.5f));
            Flamingo(W * 0.33f, Mathf.Min(1.7f, H - 0.9f), Back + 0.06f); m.Lamp(W * 0.33f, 1.7f, Back + 0.7f, new Color(1f, 0.2f, 0.5f) * 1.1f); m.Lamp(Side - 1.2f, H - 0.4f, -0.3f, new Color(1f, 0.5f, 0.6f) * 1.2f);
            foreach (float x in new[] { -W * 0.34f, W * 0.1f }) { Table(x, D * 0.5f - 1.2f, 0.36f, dark, true, 1.02f); Beer(x, 1.02f, D * 0.5f - 1.2f); Glass(x + 0.15f, 1.02f, D * 0.5f - 1.1f, C(0.9f, 0.2f, 0.4f)); }
            Standing(sx - 0.45f, Back + 1.35f, 0f, 10); people[people.Count - 1] = (new Vector3(sx - 0.45f, 0.36f, Back + 1.3f), 6f, 10, 0);
            Standing(-W * 0.34f + 0.6f, D * 0.5f - 1.4f, 195f, 1); Standing(W * 0.1f - 0.5f, D * 0.5f - 1.5f, 200f, 14); Standing(Side - 0.75f, -0.4f, -90f, 3);
        }

        static void Clothes()
        {
            Shell(pine, Look.Planks, C(0.8f, 0.72f, 0.62f), Look.Plain, white, C(0.5f, 0.16f, 0.14f), 0.95f);
            for (int i = 0; i < 2; i++) Shelves((i - 0.5f) * W * 0.46f, Back, 0f, W * 0.42f, 2.15f, 5, oak, 0.36f, Folded, 0.4f);
            Rail(-Side + 0.55f, 0.1f, D * 0.5f, 90f, false, 1.55f); Rail(Side - 0.55f, 0.1f, D * 0.5f, 90f, true, 1.6f);
            m.Box(0f, 0.42f, 0.3f, 2f, 0.84f, 0.95f, oak, Look.Planks);
            for (int i = 0; i < 4; i++) { m.At(-0.72f + i * 0.48f, 0f, 0.12f); Folded(0f, 0.84f, 0.3f); Folded(0f, 0.84f, 0.2f); }
            m.Home();
            for (int i = 0; i < 5; i++) Sock(-0.8f + i * 0.4f, 1.0f, 0.66f, Any());
            Dummy(-W * 0.34f, D * 0.5f - 0.85f, 12f, C(0.74f, 0.22f, 0.16f), C(0.3f, 0.26f, 0.22f)); Dummy(W * 0.34f, D * 0.5f - 0.85f, -12f, C(0.86f, 0.8f, 0.68f), C(0.2f, 0.28f, 0.4f));
            // Balls of wool in a basket, scarves on the wall.
            for (int i = 0; i < 9; i++) m.Ball(new Vector3(1.6f + (i % 3) * 0.16f, 0.32f + (i / 3) * 0.05f, 1.6f + (i / 3) * 0.15f), 0.085f, Any());
            m.Lathe(new Vector3(1.76f, 0f, 1.75f), 14, C(0.6f, 0.44f, 0.26f), Look.Stripes, 0.22f, 0f, 0.32f, 0.3f, 0.29f, 0.3f, 0.2f, 0.06f);
            Standing(-0.9f, -0.9f, 20f, 9); Standing(W * 0.2f, 1.2f, -120f, 4);
            foreach (float x in new[] { -W * 0.28f, 0f, W * 0.28f }) Pendant(x, 0.3f, Mathf.Min(2.1f, H - 0.35f), C(0.16f, 0.16f, 0.18f), 2f, soft, 0.24f);
        }

        static void Pharmacy()
        {
            Shell(C(0.82f, 0.84f, 0.84f), Look.Tiles, C(0.92f, 0.94f, 0.93f), Look.Plain, white, C(0.3f, 0.6f, 0.44f), 0.12f, Look.Plain);
            for (int i = 0; i < 3; i++) Shelves((i - 1) * W * 0.29f, Back, 0f, W * 0.28f, 2.2f, 6, white, 0.11f, Medicine, 0.32f);
            Shelves(-Side, 0.1f, 90f, D * 0.56f, 2f, 5, white, 0.11f, Medicine, 0.32f); Shelves(Side, 0.1f, -90f, D * 0.56f, 2f, 5, white, 0.14f, Boxes, 0.32f);
            Counter(0f, Back + 1.7f, W * 0.5f, 0.6f, 1f, white, Look.Plain, C(0.36f, 0.66f, 0.5f)); Screen(-0.7f, 1.25f, Back + 1.6f, 0.4f, 0.28f, C(0.6f, 0.8f, 0.9f), true, 180f);
            Cross(0f, 0.56f, Back + 2.03f, 0.2f, new Color(0.1f, 0.85f, 0.4f, 1.6f)); Cross(0f, H - 0.26f, Back + 0.4f, 0.17f, new Color(0.1f, 0.85f, 0.4f, 2f));
            // Sun creams by the window, scales, a chair to wait on.
            m.Box(W * 0.3f, 0.5f, D * 0.5f - 1.1f, 0.9f, 1f, 0.4f, white); for (int i = 0; i < 6; i++) { m.Lathe(new Vector3(W * 0.3f - 0.36f + i * 0.14f, 1f, D * 0.5f - 1f), 9, i % 2 == 0 ? C(0.95f, 0.62f, 0.12f) : C(0.2f, 0.5f, 0.75f), Look.Shiny, 0.035f, 0f, 0.03f, 0.15f, 0.02f, 0.15f, 0.02f, 0.18f, 0f, 0.18f); }
            Chair(-W * 0.3f, D * 0.5f - 1.2f, 150f, steel, C(0.3f, 0.6f, 0.46f)); Standing(0.2f, Back + 0.95f, 0f, 15); Standing(0.3f, Back + 2.6f, 180f, 6);
            foreach (float x in new[] { -W * 0.25f, W * 0.25f }) foreach (float z in new[] { -D * 0.18f, D * 0.2f }) Panel(x, z, 1.1f, 0.5f, 1.5f, cold);
        }

        static void Barber()
        {
            Shell(C(0.2f, 0.2f, 0.22f), Look.Check, C(0.66f, 0.74f, 0.7f), Look.Plain, white, C(0.28f, 0.2f, 0.15f), 1f);
            for (int i = 0; i < 3; i++)
            {
                float x = (i - 1) * W * 0.28f;
                m.Box(x, 0.86f, Back + 0.24f, W * 0.22f, 0.06f, 0.44f, walnut, Look.Planks); m.Box(x, 0.42f, Back + 0.2f, W * 0.2f, 0.8f, 0.36f, C(0.2f, 0.16f, 0.13f), Look.Planks);
                // A mirror in a lit frame.
                m.Box(x, 1.55f, Back + 0.03f, 0.98f, 1.16f, 0.04f, brass, Look.Shiny); m.Box(x, 1.55f, Back + 0.055f, 0.86f, 1.04f, 0.012f, C(0.56f, 0.64f, 0.68f), Look.Shiny);
                for (int b = 0; b < 5; b++) foreach (float s in new[] { -0.46f, 0.46f }) m.Ball(new Vector3(x + s, 1.13f + b * 0.21f, Back + 0.08f), 0.028f, new Color(1f, 0.84f, 0.6f, 2f), 1f, 7);
                m.Lamp(x, 1.9f, Back + 0.5f, soft * 0.9f);
                for (int b = 0; b < 4; b++) { m.At(x - 0.3f + b * 0.17f, 0f, Back); Bottle(0f, 0.89f, 0.24f, Any(), 0.18f); } m.Home();
                // The chair: a pillar, a deep seat, a back with a head rest, arms, a foot plate.
                m.At(x, 0f, Back + 1.35f, 180f);
                m.Lathe(Vector3.zero, 14, steel, Look.Shiny, 0.28f, 0f, 0.26f, 0.05f, 0.07f, 0.08f, 0.07f, 0.4f);
                m.Box(0f, 0.48f, 0f, 0.56f, 0.14f, 0.54f, C(0.5f, 0.1f, 0.08f), Look.Shiny); m.Box(0f, 0.84f, -0.26f, 0.5f, 0.62f, 0.11f, C(0.5f, 0.1f, 0.08f), Look.Shiny); m.Box(0f, 1.25f, -0.27f, 0.26f, 0.15f, 0.09f, C(0.5f, 0.1f, 0.08f), Look.Shiny);
                foreach (float s in new[] { -0.32f, 0.32f }) { m.Box(s, 0.72f, 0f, 0.07f, 0.05f, 0.46f, dark); m.Box(s, 0.6f, 0.1f, 0.03f, 0.22f, 0.04f, steel, Look.Shiny); }
                m.Box(0f, 0.2f, 0.46f, 0.36f, 0.03f, 0.2f, steel, Look.Shiny); m.Home();
            }
            people.Add((new Vector3(0f, 0.06f, Back + 1.2f), 180f, 2, 1)); Standing(0.5f, Back + 1.9f, 205f, 13);
            // Those waiting sit under pictures by the window; the striped pole turns in the corner.
            for (int i = 0; i < 3; i++) Chair(Side - 0.5f, -0.2f + i * 0.62f, -90f, walnut, C(0.2f, 0.36f, 0.36f));
            for (int i = 0; i < 8; i++) m.Post(-Side + 0.3f, 1f + i * 0.1f, D * 0.5f - 0.5f, 0.07f, 0.1f, i % 3 == 0 ? C(0.8f, 0.1f, 0.1f) : i % 3 == 1 ? white : C(0.1f, 0.2f, 0.6f), Look.Shiny);
            Panel(-W * 0.22f, 0.6f, 1f, 0.3f, 1.8f, soft); Panel(W * 0.22f, 0.6f, 1f, 0.3f, 1.8f, soft);
        }

        static void Souvenirs()
        {
            Shell(oak, Look.Planks, C(0.84f, 0.74f, 0.54f), Look.Plain, cream, C(0.46f, 0.3f, 0.18f), 0.5f);
            for (int i = 0; i < 2; i++) Shelves((i - 0.5f) * W * 0.46f, Back, 0f, W * 0.43f, 2.2f, 5, pine, 0.2f, Keepsakes, 0.36f);
            Shelves(-Side, 0f, 90f, D * 0.6f, 2f, 4, pine, 0.2f, Keepsakes, 0.36f); Shelves(Side, -0.3f, -90f, D * 0.5f, 2f, 4, pine, 0.16f, Mugs, 0.32f);
            // Bears on a stepped stand, a carousel of postcards, woven rugs on the wall.
            for (int s = 0; s < 3; s++) { m.Box(-W * 0.18f, 0.2f + s * 0.2f, 0.9f - s * 0.32f, 1.7f, 0.4f + s * 0.4f, 0.32f, pine, Look.Planks); for (int b = 0; b < 5; b++) Bear(-W * 0.18f - 0.66f + b * 0.33f, 0.4f + s * 0.4f, 0.9f - s * 0.32f, 0.95f, b % 2 == 0 ? C(0.5f, 0.32f, 0.18f) : C(0.8f, 0.7f, 0.56f)); }
            m.Post(W * 0.16f, 0f, 1.3f, 0.02f, 1.75f, steel, Look.Shiny, 7);
            for (int r = 0; r < 5; r++) for (int a = 0; a < 6; a++) { m.At(new Vector3(W * 0.16f, 0.65f + r * 0.23f, 1.3f), Quaternion.Euler(0f, a * 60f, 0f), Vector3.one); m.Box(0f, 0f, 0.2f, 0.15f, 0.2f, 0.01f, Any()); m.Box(0f, -0.04f, 0.207f, 0.13f, 0.07f, 0.004f, white); }
            m.Home(); Counter(W * 0.28f, Back + 1.6f, 1.6f, 0.55f, 0.95f, C(0.6f, 0.2f, 0.14f), Look.Planks, pine);
            Standing(W * 0.28f, Back + 0.95f, 0f, 5); Standing(-W * 0.02f, 1.3f, 230f, 12);
            foreach (float x in new[] { -W * 0.26f, 0f, W * 0.27f }) Pendant(x, 0.2f, Mathf.Min(2.05f, H - 0.35f), C(0.6f, 0.16f, 0.1f), 2f, warm, 0.22f);
        }

        static void Bakery()
        {
            Shell(C(0.66f, 0.5f, 0.38f), Look.Tiles, C(0.9f, 0.82f, 0.68f), Look.Plain, white, white, 1.2f, Look.Tiles);
            // The oven's arch in the back wall, trays and loaves beside it, the case of pastries in front.
            Oven(-W * 0.26f, C(0.6f, 0.34f, 0.24f));
            Shelves(W * 0.16f, Back, 0f, W * 0.44f, 2.1f, 4, oak, 0.25f, Loaves, 0.4f, 0.6f);
            CakeCaseLong(0.2f, Back + 2f, W * 0.62f);
            for (int i = 0; i < 2; i++) { m.Lathe(new Vector3(Side - 0.5f, 0f, 0.4f + i * 0.75f), 14, C(0.64f, 0.48f, 0.28f), Look.Stripes, 0.2f, 0f, 0.28f, 0.5f, 0.25f, 0.5f, 0.18f, 0.1f); for (int b = 0; b < 8; b++) m.Bar(new Vector3(Side - 0.5f + R(-0.1f, 0.1f), 0.15f, 0.4f + i * 0.75f + R(-0.1f, 0.1f)), new Vector3(Side - 0.5f + R(-0.22f, 0.22f), R(0.85f, 1f), 0.4f + i * 0.75f + R(-0.2f, 0.2f)), 0.035f, C(0.78f, 0.5f, 0.22f)); }
            foreach (float z in new[] { 0.2f }) { Table(-W * 0.3f, D * 0.5f - 1.3f + z, 0.36f, oak, true, 1.02f); Plate(-W * 0.3f, 1.025f, D * 0.5f - 1.1f, C(0.84f, 0.6f, 0.26f)); }
            Board(W * 0.16f, 2.35f > H - 0.2f ? H - 0.3f : 2.35f, 1.9f, 0.36f, C(0.12f, 0.1f, 0.09f));
            Standing(0.4f, Back + 1.2f, 0f, 8); Standing(-0.5f, Back + 3f, 180f, 1);
            foreach (float x in new[] { -W * 0.2f, W * 0.06f, W * 0.3f }) Pendant(x, Back + 2f, Mathf.Min(2f, H - 0.4f), C(0.9f, 0.86f, 0.76f), 1.7f, warm, 0.2f);
            m.Lamp(0f, H - 0.4f, D * 0.3f, warm * 1.2f);
        }

        static void Spa()
        {
            Shell(C(0.56f, 0.44f, 0.32f), Look.Planks, C(0.76f, 0.8f, 0.72f), Look.Plain, cream, C(0.62f, 0.46f, 0.3f), H * 0.5f);
            // Reception on the right with rolled towels, two couches behind a slatted screen on the left.
            Counter(W * 0.26f, Back + 1.5f, 2f, 0.6f, 1.02f, C(0.5f, 0.36f, 0.24f), Look.Planks, white); Shelves(W * 0.26f, Back, 0f, 2.2f, 2f, 4, oak, 0.14f, Towels, 0.36f, 0.6f);
            for (int i = 0; i < 2; i++)
            {
                float x = -W * 0.33f + i * W * 0.25f;
                m.Box(x, 0.62f, -0.6f, 0.72f, 0.16f, 1.9f, white, Look.Cloth); m.Box(x, 0.71f, -0.1f, 0.76f, 0.04f, 0.9f, C(0.3f, 0.54f, 0.52f), Look.Cloth);
                foreach (float a in new[] { -0.28f, 0.28f }) foreach (float b in new[] { -1.35f, 0.15f }) m.Box(x + a, 0.27f, b, 0.06f, 0.54f, 0.06f, oak);
                m.Ball(new Vector3(x, 0.74f, -1.4f), 0.14f, white, 0.5f);
                for (int s = 0; s < 4; s++) m.Ball(new Vector3(x - 0.02f, 0.75f, -0.75f + s * 0.17f), 0.05f - s * 0.005f, C(0.16f, 0.16f, 0.17f), 0.45f, 8);
                Pendant(x, -0.6f, Mathf.Min(2.1f, H - 0.35f), cream, 1.5f, warm, 0.3f);
            }
            for (float x = -0.4f; x < 0.3f; x += 0.12f) m.Box(x + W * 0.02f, H * 0.5f, -0.5f, 0.045f, H, 0.06f, oak, Look.Planks);
            for (int i = 0; i < 5; i++) { float x = W * 0.2f + i * 0.22f; m.Post(x, 1.05f, Back + 1.6f, 0.03f, 0.08f + (i % 3) * 0.04f, cream); m.Lathe(new Vector3(x, 1.13f + (i % 3) * 0.04f, Back + 1.6f), 6, new Color(1f, 0.66f, 0.25f, 2.6f), Look.Plain, 0.004f, 0f, 0.013f, 0.02f, 0f, 0.055f); }
            Plant(-Side + 0.45f, Back + 0.5f, 1.8f); Plant(Side - 0.45f, D * 0.5f - 0.7f, 1.6f); Plant(-W * 0.1f, D * 0.5f - 0.6f, 1.2f);
            Armchair(W * 0.2f, D * 0.5f - 1.4f, 170f, C(0.7f, 0.66f, 0.54f)); Armchair(W * 0.36f, D * 0.5f - 1.5f, 200f, C(0.7f, 0.66f, 0.54f));
            Standing(W * 0.28f, Back + 0.8f, 0f, 11); m.Lamp(W * 0.26f, H - 0.4f, 0f, warm * 2f); m.Lamp(-W * 0.2f, H - 0.4f, D * 0.28f, warm * 1.3f);
        }

        static void LostProperty()
        {
            Shell(C(0.5f, 0.46f, 0.38f), Look.Planks, C(0.74f, 0.7f, 0.56f), Look.Plain, white, C(0.36f, 0.42f, 0.36f), 1f);
            // Everything people leave on a mountain: shelves of labelled boxes, odd gloves, single skis, a heap of hats.
            Shelves(-W * 0.2f, Back, 0f, W * 0.54f, 2.2f, 4, C(0.5f, 0.52f, 0.54f), 0.46f, Crates, 0.42f);
            Shelves(-Side, 0f, 90f, D * 0.55f, 2f, 4, C(0.5f, 0.52f, 0.54f), 0.36f, (x, y, r) => { switch (dice.Next(4)) { case 0: Helmets(x, y, r); break; case 1: Boots(x, y, r); break; case 2: Bear(x, y, 0.2f, 1.1f, C(0.5f, 0.34f, 0.2f)); break; default: Crates(x, y, r); break; } }, 0.4f);
            for (int i = 0; i < 6; i++) if (i % 3 == 2) SnowBoard(W * 0.14f + i * 0.28f, Back + 0.35f, 0f, Any(), 9f); else SkiPair(W * 0.14f + i * 0.28f, Back + 0.35f, i * 4f - 8f, Any(), R(6f, 12f), R(1.5f, 1.8f));
            Rail(Side - 0.5f, 0.1f, 2.2f, 90f, true); Umbrellas(W * 0.3f, D * 0.5f - 0.7f);
            Counter(-0.2f, 0.2f, W * 0.5f, 0.6f, 1f, C(0.4f, 0.28f, 0.18f), Look.Planks, oak);
            m.Box(-1.2f, 1.1f, 0.2f, 0.5f, 0.2f, 0.35f, C(0.66f, 0.5f, 0.32f)); for (int i = 0; i < 7; i++) m.Ball(new Vector3(-1.36f + (i % 4) * 0.11f, 1.22f, 0.1f + (i / 4) * 0.15f), 0.08f, Any(), 0.7f, 8);
            m.Box(0.4f, 1.04f, 0.25f, 0.3f, 0.03f, 0.4f, white, Look.Print); m.Lathe(new Vector3(0.9f, 1.02f, 0.3f), 12, brass, Look.Shiny, 0.07f, 0f, 0.055f, 0.04f, 0.012f, 0.06f, 0.012f, 0.08f, 0f, 0.08f);
            Board(W * 0.02f, 2.5f > H - 0.2f ? H - 0.24f : 2.5f, 1.6f, 0.3f, cream); Standing(0.1f, -0.5f, 0f, 14);
            foreach (float x in new[] { -W * 0.25f, W * 0.2f }) Panel(x, 0.2f, 1.3f, 0.3f, 2.6f, soft);
        }

        static void Lobby()
        {
            bool grand = W > 20f;
            Shell(C(0.56f, 0.46f, 0.36f), Look.Tiles, C(0.78f, 0.68f, 0.52f), Look.Plain, cream, walnut, H * 0.45f);
            Counter(0f, Back + 1.9f, Mathf.Min(W * 0.36f, 6f), 0.7f, 1.1f, walnut, Look.Planks, C(0.2f, 0.19f, 0.19f));
            // Keys on their hooks, clocks, a bell, two behind the desk.
            m.Box(0f, 1.65f, Back + 0.04f, 2.4f, 0.95f, 0.06f, walnut, Look.Planks);
            for (int r = 0; r < 4; r++) for (int k = 0; k < 12; k++) { m.Box(-1.05f + k * 0.19f, 1.32f + r * 0.22f, Back + 0.1f, 0.15f, 0.17f, 0.07f, C(0.16f, 0.1f, 0.07f)); if (dice.Next(3) > 0) m.Box(-1.05f + k * 0.19f, 1.3f + r * 0.22f, Back + 0.145f, 0.035f, 0.1f, 0.015f, brass, Look.Shiny); }
            foreach (float x in new[] { -1.8f, 1.8f }) Clock(x, Mathf.Min(1.95f, H - 0.4f), Back + 0.05f);
            m.Lathe(new Vector3(0.8f, 1.13f, Back + 2f), 12, brass, Look.Shiny, 0.07f, 0f, 0.055f, 0.045f, 0f, 0.07f); Screen(-0.8f, 1.35f, Back + 1.8f, 0.42f, 0.28f, C(0.4f, 0.6f, 0.8f), true, 180f);
            Standing(-0.35f, Back + 1.1f, 0f, 2); Standing(0.5f, Back + 2.8f, 180f, 9);
            foreach (float s in new[] { -1f, 1f })
            {
                float x = s * W * 0.3f;
                Rug(x, 0.3f, Mathf.Min(W * 0.3f, 5f), 2.8f, C(0.46f, 0.1f, 0.1f), C(0.78f, 0.62f, 0.36f));
                Sofa(x, -0.6f, 0f, 2.1f, s < 0f ? C(0.28f, 0.36f, 0.3f) : C(0.5f, 0.3f, 0.2f)); Table(x, 0.4f, 0.5f, walnut, true, 0.42f);
                m.Box(x, 0.445f, 0.4f, 0.3f, 0.02f, 0.22f, white, Look.Print); Armchair(x - 1.45f, 0.6f, 110f, C(0.6f, 0.46f, 0.3f)); Armchair(x + 1.45f, 0.6f, -110f, C(0.6f, 0.46f, 0.3f));
                Pendant(x, 0.2f, Mathf.Min(2.35f, H - 0.4f), cream, 2.8f, warm, 0.42f); Plant(s * (Side - 0.5f), D * 0.5f - 0.7f, 1.8f); Plant(s * (Side - 0.5f), Back + 0.6f, 1.6f);
                FloorLamp(x + s * 1.4f, -0.9f);
                if (grand) { Fireplace(s * Side, 0f, -s * 90f, C(0.42f, 0.4f, 0.38f)); Sofa(s * W * 0.44f - s * 1.2f, 2.6f, 180f, 1.8f, C(0.3f, 0.3f, 0.36f)); Picture(s * W * 0.3f, 1.9f, 2.2f, 1.1f, C(0.56f, 0.72f, 0.84f), C(0.9f, 0.93f, 0.97f), brass); }
                else Picture(s * W * 0.32f, 1.75f, 1.3f, 0.75f, C(0.56f, 0.72f, 0.84f), C(0.9f, 0.93f, 0.97f), brass);
            }
            Seated(-W * 0.3f + 0.4f, -0.3f, 0f, 7);
            for (int i = 0; i < 5; i++) Suitcase(1.8f + (i % 3) * 0.5f, Back + 2.9f + (i / 3) * 0.45f, i * 17f, Any());
            // A brass luggage trolley, and the lamps over the desk.
            for (int i = -1; i <= 1; i++) Pendant(i * 1.3f, Back + 1.9f, Mathf.Min(2.1f, H - 0.4f), brass, 1.5f, warm, 0.16f);
            if (grand) for (int i = 0; i < 3; i++) { m.Lamp((i - 1) * W * 0.26f, H - 0.3f, D * 0.25f, warm * 2.6f); Chandelier((i - 1) * W * 0.26f, H - 0.6f, D * 0.25f); } else m.Lamp(0f, H - 0.35f, D * 0.2f, warm * 1.6f);
        }

        static void SkiSchool()
        {
            Shell(pine, Look.Planks, C(0.74f, 0.82f, 0.88f), Look.Plain, white, C(0.16f, 0.36f, 0.6f), 1.1f);
            // The plan of the runs, rows of little skis and red bibs, benches to put one's boots on.
            m.Box(-W * 0.12f, 1.75f, Back + 0.03f, 2.5f, 1.2f, 0.04f, walnut); m.Box(-W * 0.12f, 1.75f, Back + 0.055f, 2.38f, 1.08f, 0.012f, C(0.64f, 0.8f, 0.92f));
            m.Cut(new Vector3(-W * 0.12f, 1.75f, Back + 0.066f), 0.003f, 0f, white, Look.Plain, -1.15f, -0.5f, -0.75f, 0.05f, -0.5f, -0.1f, -0.05f, 0.46f, 0.35f, 0.02f, 0.6f, 0.2f, 1.15f, -0.4f, 1.15f, -0.5f);
            foreach (var (a, b, c) in new[] { (new Vector2(-0.05f, 0.4f), new Vector2(-0.45f, -0.45f), C(0.1f, 0.3f, 0.8f)), (new Vector2(0f, 0.4f), new Vector2(0.2f, -0.45f), C(0.8f, 0.1f, 0.1f)), (new Vector2(0.58f, 0.15f), new Vector2(0.75f, -0.45f), C(0.1f, 0.1f, 0.1f)), (new Vector2(-0.75f, 0f), new Vector2(-0.9f, -0.45f), C(0.1f, 0.5f, 0.2f)) })
            { var bend = (a + b) * 0.5f + new Vector2(0.12f, 0f); var at = new Vector3(-W * 0.12f, 1.75f, Back + 0.075f); m.Bar(at + (Vector3)a, at + (Vector3)bend, 0.012f, c); m.Bar(at + (Vector3)bend, at + (Vector3)b, 0.012f, c); }
            for (float x = W * 0.16f; x < Side - 0.2f; x += 0.24f) SkiPair(x, Back + 0.3f, 0f, Any(), 8f, R(0.95f, 1.35f));
            for (int i = 0; i < 9; i++) Bib(-Side + 0.05f, 1.5f, -D * 0.3f + i * 0.42f, i + 1);
            Shelves(Side, 0.2f, -90f, D * 0.5f, 1.9f, 4, pine, 0.36f, Helmets, 0.38f);
            foreach (float x in new[] { -W * 0.2f, W * 0.2f }) { m.Box(x, 0.4f, 0.7f, 1.9f, 0.06f, 0.36f, pine, Look.Planks); foreach (float s in new[] { -0.8f, 0.8f }) m.Box(x + s, 0.19f, 0.7f, 0.07f, 0.38f, 0.3f, pine, Look.Planks); m.At(x - 0.5f, 0f, 1f); Boots(0f, 0f, 1f); m.At(x + 0.3f, 0f, 1.05f, 20f); Boots(0f, 0f, 1f); m.Home(); }
            Counter(-W * 0.14f, Back + 1.6f, 2.2f, 0.55f, 0.98f, C(0.16f, 0.36f, 0.6f), Look.Planks, pine); Standing(-W * 0.2f, Back + 0.9f, 0f, 3); Seated(W * 0.2f + 0.2f, 0.75f, 0f, 10); Standing(-W * 0.3f, 1.6f, 160f, 16);
            // Cones and a chequered flag for the little ones' course.
            for (int i = 0; i < 3; i++) m.Lathe(new Vector3(W * 0.36f, i * 0.07f, D * 0.5f - 0.7f), 10, C(0.95f, 0.42f, 0.08f), Look.Plain, 0.15f, 0f, 0.12f, 0.02f, 0.025f, 0.38f, 0f, 0.38f);
            foreach (float x in new[] { -W * 0.25f, W * 0.2f }) Panel(x, 0.1f, 1.4f, 0.3f, 2.8f, soft);
        }

        static void Hostel()
        {
            Shell(C(0.6f, 0.48f, 0.34f), Look.Planks, C(0.56f, 0.7f, 0.6f), Look.Plain, white, C(0.86f, 0.8f, 0.66f), 1f);
            Counter(W * 0.26f, Back + 1.5f, 2.1f, 0.6f, 1.05f, C(0.22f, 0.46f, 0.4f), Look.Planks, pine); Shelves(W * 0.26f, Back, 0f, 1.9f, 2f, 4, pine, 0.2f, Books, 0.28f, 0.9f);
            Panda(W * 0.26f - 0.75f, 1.08f, Back + 1.55f, 1.3f); Panda(-W * 0.06f, 0f, D * 0.5f - 0.8f, 3.6f);
            // Beanbags on a rug round the board games, rucksacks in pigeonholes, a guitar, a map stuck with pins.
            Rug(-W * 0.22f, 0.6f, 3.3f, 2.8f, C(0.84f, 0.56f, 0.2f), C(0.2f, 0.44f, 0.46f));
            for (int i = 0; i < 4; i++) { float a = i * 1.5f + 0.4f; var c = Any(); var p = new Vector3(-W * 0.22f + Mathf.Sin(a) * 1.2f, 0.22f, 0.6f + Mathf.Cos(a) * 1f); m.Ball(p, 0.42f, c, 0.62f, 14); m.Ball(p + new Vector3(Mathf.Sin(a) * 0.15f, 0.22f, Mathf.Cos(a) * 0.15f), 0.26f, c, 0.8f, 12); }
            Table(-W * 0.22f, 0.6f, 0.45f, pine, true, 0.36f); m.Box(-W * 0.22f, 0.375f, 0.6f, 0.4f, 0.02f, 0.4f, oak, Look.Check);
            Shelves(-Side, -0.6f, 90f, 2.2f, 1.9f, 3, pine, 0.5f, (x, y, r) => { var c = Any(); m.Box(x, y + 0.2f, 0.22f, 0.3f, 0.4f, 0.2f, c, Look.Cloth); m.Ball(new Vector3(x, y + 0.4f, 0.2f), 0.14f, c, 0.6f); m.Box(x, y + 0.15f, 0.34f, 0.22f, 0.2f, 0.06f, C(c.r * 0.7f, c.g * 0.7f, c.b * 0.7f), Look.Cloth); }, 0.42f);
            Picture(-W * 0.2f, 1.7f, 1.7f, 0.95f, C(0.5f, 0.7f, 0.82f), C(0.5f, 0.64f, 0.36f), pine); for (int i = 0; i < 12; i++) m.Ball(new Vector3(-W * 0.2f + R(-0.75f, 0.75f), 1.7f + R(-0.4f, 0.4f), Back + 0.065f), 0.018f, C(0.9f, 0.1f, 0.1f), 1f, 6);
            Standing(W * 0.28f, Back + 0.85f, 0f, 12); Seated(-W * 0.22f - 0.95f, 0.2f, 70f, 4);
            // Strings of little lamps from wall to wall.
            for (int i = 0; i <= 16; i++) { float t = i / 16f, y = H - 0.25f - Mathf.Sin(t * Mathf.PI * 3f) * Mathf.Sin(t * Mathf.PI * 3f) * 0.22f; m.Ball(new Vector3(Mathf.Lerp(-Side, Side, t), y, 0.9f), 0.032f, new Color(1f, 0.78f, 0.42f, 2.4f), 1.2f, 7); }
            foreach (float x in new[] { -W * 0.25f, W * 0.1f, W * 0.3f }) Pendant(x, 0f, Mathf.Min(2.1f, H - 0.4f), C(0.9f, 0.7f, 0.3f), 1.9f, warm, 0.26f);
        }

        static void Pizzeria()
        {
            Shell(C(0.56f, 0.26f, 0.18f), Look.Tiles, C(0.88f, 0.78f, 0.6f), Look.Plain, cream, C(0.24f, 0.4f, 0.26f), 1f);
            Beams(walnut, 3);
            Oven(-W * 0.24f, C(0.64f, 0.3f, 0.2f), true);
            Counter(W * 0.16f, Back + 1.6f, W * 0.44f, 0.65f, 1f, white, Look.Tiles, C(0.7f, 0.7f, 0.68f));
            for (int i = 0; i < 3; i++) Pizza(W * 0.16f - 1f + i * 0.85f, 1.035f, Back + 1.65f, 0.19f);
            for (int i = 0; i < 7; i++) m.Box(W * 0.36f, 1.05f + i * 0.042f, Back + 0.4f, 0.4f, 0.038f, 0.4f, C(0.72f, 0.54f, 0.34f)); m.Box(W * 0.36f, 0.5f, Back + 0.35f, 0.8f, 1f, 0.6f, steel, Look.Shiny);
            Board(W * 0.14f, Mathf.Min(1.95f, H - 0.4f), 2.2f, 0.7f, C(0.1f, 0.11f, 0.1f));
            for (int i = 0; i < 4; i++)
            {
                float x = W * (-0.37f + i * 0.247f), z = D * 0.5f - 1.35f;
                Table(x, z, 0.46f, oak, false); m.Box(x, 0.755f, z, 0.94f, 0.01f, 0.84f, C(0.74f, 0.1f, 0.08f), Look.Check);
                Chair(x, z - 0.75f, 0f, walnut); Chair(x, z + 0.72f, 180f, walnut);
                if (i % 2 == 0) { Pizza(x, 0.765f, z, 0.17f); Glass(x + 0.3f, 0.76f, z - 0.2f, C(0.6f, 0.1f, 0.1f)); } else { m.At(x, 0f, z - 0.17f); Bottle(0f, 0.76f, 0.17f, C(0.16f, 0.34f, 0.14f), 0.26f); m.Home(); }
                Pendant(x, z, Mathf.Min(1.85f, H - 0.4f), C(0.16f, 0.36f, 0.2f), 1.5f);
            }
            Seated(W * -0.37f, D * 0.5f - 2.1f, 0f, 13); Seated(W * 0.124f, D * 0.5f - 2.1f, 0f, 6); Standing(W * 0.12f, Back + 0.9f, 0f, 7);
            m.Lamp(W * 0.16f, H - 0.4f, Back + 1.6f, warm * 2f); m.Lamp(-W * 0.2f, H - 0.4f, -0.4f, warm);
        }

        static void Tickets()
        {
            Shell(C(0.46f, 0.48f, 0.5f), Look.Tiles, C(0.84f, 0.86f, 0.88f), Look.Plain, white, C(0.2f, 0.4f, 0.62f), 1f, Look.Plain);
            // Three desks behind glass; prices and the state of the runs on lit screens over them; ropes to queue between.
            for (int i = 0; i < 3; i++)
            {
                float x = (i - 1) * W * 0.28f;
                Counter(x, Back + 1.9f, W * 0.25f, 0.6f, 1.05f, C(0.2f, 0.4f, 0.62f), Look.Plain, pine); Screen(x - 0.4f, 1.28f, Back + 1.75f, 0.36f, 0.26f, C(0.5f, 0.7f, 0.9f), true, 180f);
                m.Box(x + 0.45f, 1.12f, Back + 1.9f, 0.16f, 0.14f, 0.16f, dark); Standing(x + 0.1f, Back + 1.15f, 0f, 3 + i * 5);
                Screen(x, Mathf.Min(2.3f, H - 0.35f), Back + 1.95f, W * 0.22f, 0.45f, i == 1 ? C(0.1f, 0.4f, 0.22f) : C(0.08f, 0.2f, 0.42f));
                foreach (float s in new[] { -0.5f, 0.5f }) m.Box(x + s * W * 0.255f, 1.5f, Back + 1.95f, 0.04f, 0.9f, 0.3f, steel, Look.Shiny);
            }
            Picture(0f, 1.6f, W * 0.6f, 0.9f, C(0.5f, 0.72f, 0.88f), white, steel);
            for (int i = 0; i < 4; i++)
            {
                float x = (i - 1.5f) * W * 0.19f;
                foreach (float z in new[] { 0.2f, 1.6f }) { m.Post(x, 0f, z, 0.025f, 0.92f, steel, Look.Shiny, 8); m.Lathe(new Vector3(x, 0f, z), 12, steel, Look.Shiny, 0.16f, 0f, 0.15f, 0.02f, 0.03f, 0.04f); m.Ball(new Vector3(x, 0.95f, z), 0.04f, steel, 1f, 8); }
                m.Bar(new Vector3(x, 0.86f, 0.2f), new Vector3(x, 0.72f, 0.9f), 0.018f, C(0.7f, 0.1f, 0.1f), Look.Cloth); m.Bar(new Vector3(x, 0.72f, 0.9f), new Vector3(x, 0.86f, 1.6f), 0.018f, C(0.7f, 0.1f, 0.1f), Look.Cloth);
            }
            Standing(0.2f, Back + 2.75f, 180f, 1); Standing(-0.1f, 0.6f, 180f, 10); Standing(W * 0.28f, Back + 2.8f, 185f, 14);
            Shelves(Side, 0.6f, -90f, 1.5f, 1.7f, 4, steel, 0.22f, (x, y, r) => m.Box(x, y + 0.12f, 0.16f, 0.17f, 0.24f, 0.03f, Any()), 0.2f, 0.5f);
            for (int i = 0; i < 2; i++) { Panel((i - 0.5f) * W * 0.5f, 0.7f, 1.6f, 0.3f, 2.4f, cold); Panel((i - 0.5f) * W * 0.5f, Back + 1.2f, 1.6f, 0.3f, 1.4f, cold); }
        }

        static void Hammam()
        {
            Shell(C(0.62f, 0.68f, 0.68f), Look.Tiles, C(0.82f, 0.8f, 0.74f), Look.Plain, C(0.76f, 0.76f, 0.72f), C(0.2f, 0.46f, 0.52f), 1.5f, Look.Tiles);
            // The heated stone in the middle, basins with brass taps round it, columns, the cedar cabin of the sauna at one side.
            m.Lathe(new Vector3(0f, 0f, 0f), 8, C(0.84f, 0.82f, 0.78f), Look.Tiles, 1.45f, 0f, 1.45f, 0.44f, 1.52f, 0.46f, 1.52f, 0.52f, 0f, 0.525f);
            foreach (float a in new[] { -0.35f, 0.5f }) { m.Bar(new Vector3(a - 0.2f, 0.58f, 0.35f), new Vector3(a + 0.2f, 0.58f, 0.35f), 0.06f, white, Look.Cloth); m.Box(a, 0.535f, 0f, 0.5f, 0.02f, 0.5f, C(0.66f, 0.16f, 0.14f), Look.Stripes); }
            foreach (float x in new[] { -W * 0.22f, W * 0.22f }) foreach (float z in new[] { -D * 0.24f, D * 0.24f }) m.Lathe(new Vector3(x, 0f, z), 12, C(0.86f, 0.84f, 0.8f), Look.Plain, 0.24f, 0f, 0.24f, 0.14f, 0.15f, 0.24f, 0.14f, H - 0.4f, 0.26f, H - 0.16f, 0.26f, H);
            for (int i = 0; i < 5; i++)
            {
                float x = -W * 0.4f + i * W * 0.15f;
                m.Lathe(new Vector3(x, 0.35f, Back + 0.3f), 12, white, Look.Shiny, 0.12f, 0f, 0.28f, 0.22f, 0.3f, 0.3f, 0.25f, 0.3f, 0.18f, 0.14f, 0f, 0.12f); m.Box(x, 0.18f, Back + 0.2f, 0.2f, 0.36f, 0.3f, white);
                m.Bar(new Vector3(x, 1.0f, Back), new Vector3(x, 1.0f, Back + 0.2f), 0.02f, brass, Look.Shiny); m.Bar(new Vector3(x, 1.0f, Back + 0.2f), new Vector3(x, 0.9f, Back + 0.22f), 0.016f, brass, Look.Shiny);
                m.Lathe(new Vector3(x + 0.45f, 0f, Back + 0.5f), 10, C(0.72f, 0.44f, 0.2f), Look.Shiny, 0.06f, 0f, 0.13f, 0.07f, 0.12f, 0.08f, 0f, 0.03f);
            }
            m.Box(W * 0.37f, H * 0.5f, -0.4f, W * 0.2f, H, D * 0.5f, C(0.7f, 0.46f, 0.26f), Look.Planks); m.Box(W * 0.37f, 1f, -0.4f + D * 0.25f + 0.01f, 0.8f, 1.95f, 0.03f, new Color(0.9f, 0.5f, 0.2f, 0.5f));
            for (int i = 0; i < 3; i++) { float x = -Side + 0.04f, z = -1f + i * 1.1f; m.Bar(new Vector3(x, 1.7f, z), new Vector3(x + 0.08f, 1.7f, z), 0.015f, brass); m.Box(x + 0.08f, 1.3f, z, 0.07f, 0.8f, 0.36f, i == 1 ? C(0.66f, 0.16f, 0.14f) : white, Look.Cloth); }
            for (int i = 0; i < 3; i++) { float x = (i - 1) * W * 0.24f; m.Ball(new Vector3(x, H - 0.45f, 0.2f), 0.13f, new Color(1f, 0.7f, 0.36f, 1.7f), 1.2f); m.Post(x, H - 0.3f, 0.2f, 0.01f, 0.3f, brass); m.Lamp(x, H - 0.7f, 0.2f, warm * 2.3f); }
            m.Lamp(-W * 0.2f, H - 0.4f, Back + 1f, new Color(0.6f, 0.9f, 1f) * 1.1f); m.Lamp(0f, H - 0.4f, D * 0.32f, warm * 1.4f); Plant(-Side + 0.45f, D * 0.5f - 0.6f, 1.4f);
        }

        static void Rescue()
        {
            Shell(C(0.4f, 0.41f, 0.42f), Look.Tiles, C(0.86f, 0.84f, 0.8f), Look.Plain, white, C(0.7f, 0.13f, 0.1f), 1f, Look.Plain);
            // The big map, the radio desk, red coats and helmets on their hooks, ropes, stretcher sledges and a first-aid case.
            m.Box(-W * 0.14f, 1.7f, Back + 0.03f, 2.3f, 1.15f, 0.03f, steel); m.Box(-W * 0.14f, 1.7f, Back + 0.05f, 2.2f, 1.05f, 0.01f, C(0.8f, 0.84f, 0.74f));
            for (int i = 0; i < 6; i++) { float r = 0.48f - i * 0.075f; var at = new Vector3(-W * 0.14f + 0.12f - i * 0.02f, 1.68f + i * 0.015f, Back + 0.058f); for (int k = 0; k < 14; k++) { Vector3 P(int q) { float a = q * Mathf.PI / 7f; float w = 1f + 0.22f * Mathf.Sin(a * 3f + i * 0.5f); return at + new Vector3(Mathf.Cos(a) * r * 1.7f * w, Mathf.Sin(a) * r * w * 0.9f, 0f); } m.Bar(P(k), P(k + 1), 0.005f, C(0.5f, 0.34f, 0.2f)); } }
            for (int i = 0; i < 5; i++) m.Ball(new Vector3(-W * 0.14f + R(-0.9f, 0.9f), 1.7f + R(-0.4f, 0.4f), Back + 0.075f), 0.025f, i % 2 == 0 ? C(0.9f, 0.08f, 0.06f) : C(0.1f, 0.3f, 0.8f), 1f, 7);
            Desk(-W * 0.14f, Back + 1.6f, 180f, 2.2f, C(0.5f, 0.5f, 0.5f)); m.Box(-W * 0.14f + 0.2f, 0.9f, Back + 1.6f, 0.5f, 0.28f, 0.3f, dark); for (int i = 0; i < 4; i++) m.Ball(new Vector3(-W * 0.14f + 0.05f + i * 0.1f, 0.92f, Back + 1.44f), 0.018f, new Color(0.2f, 1f, 0.4f, 2f), 1f, 6);
            Chair(-W * 0.2f, Back + 0.95f, 0f, dark, C(0.2f, 0.2f, 0.22f)); Seated(-W * 0.2f, Back + 0.95f, 0f, 5);
            m.Box(-Side + 0.05f, 1.72f, 0.1f, 0.06f, 0.1f, D * 0.6f, oak, Look.Planks);
            for (int i = 0; i < 6; i++) { float z = -D * 0.24f + i * D * 0.1f; Garment(-Side + 0.17f, 1.68f, z, 90f, C(0.8f, 0.1f, 0.06f), true); m.At(-Side, 0f, z, 90f); m.Lathe(new Vector3(0f, 1.8f, 0.16f), 12, i % 2 == 0 ? white : C(0.9f, 0.3f, 0.05f), Look.Shiny, 0.12f, 0f, 0.13f, 0.06f, 0.08f, 0.16f, 0f, 0.18f); m.Home(); }
            for (int i = 0; i < 4; i++) { m.At(Side, 0f, -D * 0.28f + i * 0.5f, -90f); for (int k = 0; k < 10; k++) { float a = k * 0.6283f, b = a + 0.6283f; for (int c = 0; c < 2; c++) m.Bar(new Vector3(Mathf.Sin(a) * 0.15f, 1.6f + Mathf.Cos(a) * 0.23f, 0.06f + c * 0.05f), new Vector3(Mathf.Sin(b) * 0.15f, 1.6f + Mathf.Cos(b) * 0.23f, 0.06f + c * 0.05f), 0.024f, i % 2 == 0 ? C(0.9f, 0.5f, 0.1f) : C(0.2f, 0.5f, 0.8f), Look.Cloth); } m.Home(); }
            // A rescue sledge on the floor, another leaning on the wall.
            m.At(W * 0.16f, 0f, 0.9f, 74f); m.Cut(new Vector3(0f, 0.3f, 0f), 0.28f, 0.02f, C(0.94f, 0.4f, 0.05f), Look.Shiny, -1f, -0.12f, -1.1f, 0.12f, 0.9f, 0.1f, 1.15f, 0.2f, 0.95f, -0.12f); m.Box(-0.1f, 0.46f, 0f, 1.6f, 0.1f, 0.44f, C(0.8f, 0.1f, 0.08f), Look.Cloth); for (int i = 0; i < 3; i++) m.Box(-0.6f + i * 0.5f, 0.5f, 0f, 0.06f, 0.06f, 0.5f, dark); m.Home();
            m.Box(W * 0.3f, 0.5f, Back + 0.35f, 1.4f, 1f, 0.5f, steel, Look.Shiny); m.Box(W * 0.3f - 0.2f, 1.17f, Back + 0.4f, 0.5f, 0.32f, 0.22f, white); Cross(W * 0.3f - 0.2f, 1.17f, Back + 0.515f, 0.1f, C(0.85f, 0.08f, 0.06f)); Cross(W * 0.3f, 1.95f > H - 0.3f ? H - 0.35f : 1.95f, Back + 0.06f, 0.22f, C(0.85f, 0.08f, 0.06f));
            Standing(W * 0.06f, -0.3f, 150f, 0); foreach (float x in new[] { -W * 0.25f, W * 0.22f }) Panel(x, 0f, 1.5f, 0.3f, 2.9f, cold);
        }

        // ------------------------------------------------------------------ the rooms upstairs; x: middle, w: width

        static void Living(float x, float w)
        {
            Rug(x, 0.3f, w * 0.6f, 2.2f, Any(), cream); Sofa(x, Back + 0.75f, 0f, Mathf.Min(1.9f, w * 0.5f), Any()); Table(x, 0.1f, 0.4f, oak, true, 0.42f); Picture(x, 1.6f, 1f, 0.6f, C(0.6f, 0.74f, 0.84f), C(0.86f, 0.88f, 0.9f), oak);
            Shelves(x - w * 0.5f + 0.06f, 0f, 90f, 1.5f, Mathf.Min(2f, H - 0.2f), 5, oak, 0.2f, Books, 0.28f); FloorLamp(x + w * 0.34f, Back + 0.6f); Plant(x + w * 0.36f, D * 0.5f - 0.7f, 1.2f);
            if (dice.Next(2) == 0) Seated(x + 0.3f, Back + 1.05f, 0f, dice.Next(16)); else Standing(x + w * 0.2f, 0.9f, dice.Next(360), dice.Next(16));
            Pendant(x, 0.2f, Mathf.Min(2f, H - 0.35f), Any(), 1.9f, warm, 0.28f);
        }

        static void Bedroom(float x, float w)
        {
            Bed(x - w * 0.08f, Back + 1.1f, 0f, Mathf.Min(1.5f, w * 0.42f), Any()); m.Box(x + w * 0.34f, Mathf.Min(1f, H * 0.45f), Back + 0.35f, w * 0.24f, Mathf.Min(2f, H * 0.9f), 0.6f, pine, Look.Planks); m.Box(x + w * 0.34f, 1f, Back + 0.66f, 0.02f, 1.6f, 0.01f, dark);
            Night(x - w * 0.08f + Mathf.Min(1.5f, w * 0.42f) * 0.5f + 0.3f, Back + 0.3f); Picture(x - w * 0.08f, 1.65f, 0.8f, 0.5f, cream, C(0.5f, 0.6f, 0.5f), oak); Rug(x, 0.9f, w * 0.5f, 1.4f, Any(), cream); Pendant(x, 0.2f, Mathf.Min(2.05f, H - 0.35f), cream, 1.5f, warm, 0.3f);
        }

        static void Kitchen(float x, float w)
        {
            Counter(x, Back + 0.32f, w * 0.8f, 0.6f, 0.92f, C(0.36f, 0.5f, 0.5f), Look.Planks, oak); m.Box(x, Mathf.Min(1.85f, H - 0.4f), Back + 0.18f, w * 0.74f, 0.6f, 0.34f, C(0.36f, 0.5f, 0.5f), Look.Planks);
            m.Box(x + w * 0.2f, 0.955f, Back + 0.34f, 0.56f, 0.02f, 0.48f, dark, Look.Shiny); m.Lathe(new Vector3(x + w * 0.2f - 0.12f, 0.965f, Back + 0.3f), 12, C(0.7f, 0.2f, 0.1f), Look.Shiny, 0.11f, 0f, 0.12f, 0.14f, 0.1f, 0.16f, 0f, 0.175f);
            m.At(x - w * 0.2f, 0f, Back + 0.1f); Bottle(0f, 0.95f, 0.2f, C(0.2f, 0.4f, 0.16f)); m.Home(); Table(x, 0.9f, 0.5f, pine); Chair(x - 0.72f, 0.9f, 90f, pine); Chair(x + 0.72f, 0.9f, -90f, pine); m.Lathe(new Vector3(x, 0.74f, 0.9f), 12, cream, Look.Shiny, 0.08f, 0f, 0.17f, 0.08f, 0.15f, 0.08f, 0f, 0.03f); for (int i = 0; i < 4; i++) m.Ball(new Vector3(x + R(-0.07f, 0.07f), 0.83f, 0.9f + R(-0.07f, 0.07f)), 0.045f, i % 2 == 0 ? C(0.8f, 0.16f, 0.08f) : C(0.9f, 0.6f, 0.1f), 1f, 8);
            Standing(x - w * 0.12f, Back + 1.05f, 170f, dice.Next(16)); Pendant(x, 0.9f, Mathf.Min(1.85f, H - 0.35f), Any(), 1.8f, warm, 0.24f);
        }

        static void Study(float x, float w)
        {
            Desk(x, 0f, 180f, Mathf.Min(1.7f, w * 0.5f), oak); Chair(x, -0.6f, 0f, dark, C(0.2f, 0.22f, 0.26f)); Shelves(x, Back, 0f, w * 0.7f, Mathf.Min(2.1f, H - 0.15f), 5, pine, 0.2f, Books, 0.3f);
            Seated(x, -0.6f, 0f, dice.Next(16)); Plant(x + w * 0.36f, D * 0.5f - 0.7f, 1.1f); Panel(x, 0.1f, 1.1f, 0.3f, 2f, soft);
        }

        static void Treatment(float x, float w)
        {
            m.Box(x, 0.62f, -0.2f, 0.74f, 0.16f, 1.9f, white, Look.Cloth); m.Box(x, 0.28f, -0.2f, 0.5f, 0.56f, 1.5f, oak, Look.Planks); m.Box(x, 0.71f, 0.25f, 0.78f, 0.04f, 0.8f, C(0.3f, 0.54f, 0.52f), Look.Cloth);
            Shelves(x, Back, 0f, w * 0.5f, 1.8f, 4, oak, 0.14f, Towels, 0.34f); Plant(x - w * 0.36f, Back + 0.5f, 1.5f); Pendant(x, -0.2f, Mathf.Min(2.1f, H - 0.35f), cream, 2f, warm, 0.3f);
        }

        static void HotelRoom(float x, float w, int n)
        {
            var cover = n % 2 == 0 ? C(0.5f, 0.14f, 0.12f) : C(0.16f, 0.3f, 0.42f);
            Bed(x - w * 0.1f, Back + 1.12f, 0f, Mathf.Min(1.7f, w * 0.42f), cover);
            foreach (float s in new[] { -1f, 1f }) Night(x - w * 0.1f + s * (Mathf.Min(1.7f, w * 0.42f) * 0.5f + 0.3f), Back + 0.3f);
            Picture(x - w * 0.1f, Mathf.Min(1.75f, H - 0.4f), 1f, 0.45f, C(0.6f, 0.75f, 0.86f), white, brass); Armchair(x + w * 0.28f, D * 0.5f - 1.3f, 200f, C(0.6f, 0.5f, 0.36f)); FloorLamp(x + w * 0.4f, 0.9f);
            m.Box(x + w * 0.38f, 1f, Back + 0.35f, w * 0.16f, 2f, 0.6f, walnut, Look.Planks); Suitcase(x + w * 0.2f, 0.2f, 20f, Any()); if (n % 3 == 1) Standing(x + w * 0.1f, 0.9f, dice.Next(360), dice.Next(16));
        }

        static void Dorm(float x, float w)
        {
            foreach (float s in new[] { -1f, 1f })
            {
                float at = x + s * (w * 0.5f - 0.62f);
                foreach (float y in new[] { 0f, 1.05f }) if (y + 0.9f < H) Bed(at, Back + 1.15f, 0f, 0.86f, Any(), y, false);
                foreach (float a in new[] { -0.47f, 0.47f }) foreach (float z in new[] { 0.1f, 2.2f }) m.Box(at + a, Mathf.Min(0.85f, H * 0.45f), Back + z, 0.06f, Mathf.Min(1.7f, H * 0.9f), 0.06f, pine, Look.Planks);
                for (int r = 0; r < 5; r++) m.Box(at - s * 0.47f, 0.25f + r * 0.28f, Back + 1.95f, 0.03f, 0.03f, 0.4f, pine);
            }
            Table(x, 1.2f, 0.36f, pine); Suitcase(x + 0.3f, 0.2f, 40f, Any()); if (dice.Next(2) == 0) Standing(x, 0.1f, dice.Next(360), dice.Next(16)); Pendant(x, 0.5f, Mathf.Min(2.05f, H - 0.35f), Any(), 1.9f, warm, 0.22f);
        }

        static void Loft()
        {
            Shell(pine, Look.Planks, C(0.66f, 0.5f, 0.34f), Look.Planks, C(0.5f, 0.36f, 0.24f)); Beams(walnut, 6);
            Shelves(0f, Back, 0f, W * 0.7f, H - 0.15f, 3, pine, 0.46f, Crates, 0.42f);
            for (int i = 0; i < 4; i++) { float x = (i - 1.5f) * W * 0.22f; if (i % 2 == 0) Suitcase(x, 1f, i * 30f, Any()); else Cask(x, 0.6f); }
            foreach (float x in new[] { -W * 0.28f, 0f, W * 0.28f }) Pendant(x, 1f, H - 0.45f, dark, 1.2f, warm, 0.16f);
        }
    }
}
