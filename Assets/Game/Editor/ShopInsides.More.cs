using UnityEngine;
using Look = Mountain.EditorTools.RoomMesh.Look;

namespace Mountain.EditorTools
{
    /// <summary>The smaller things of the shops' trades.</summary>
    public static partial class ShopInsides
    {
        static void Plate(float x, float y, float z, Color food, float r = 0.11f) { m.Lathe(new Vector3(x, y, z), 14, white, Look.Shiny, r * 0.6f, 0f, r, 0.014f, r * 0.96f, 0.016f, 0f, 0.008f); m.Ball(new Vector3(x, y + 0.02f, z), r * 0.55f, food, 0.5f, 9); }
        static void Glass(float x, float y, float z, Color drink) { m.Lathe(new Vector3(x, y, z), 10, drink, Look.Shiny, 0.028f, 0f, 0.034f, 0.09f, 0f, 0.09f); m.Lathe(new Vector3(x, y, z), 10, C(0.8f, 0.84f, 0.86f), Look.Shiny, 0.034f, 0.09f, 0.036f, 0.12f, 0.033f, 0.12f); }
        static void Beer(float x, float y, float z)
        {
            m.Lathe(new Vector3(x, y, z), 10, C(0.86f, 0.52f, 0.08f), Look.Shiny, 0.042f, 0f, 0.044f, 0.13f); m.Lathe(new Vector3(x, y, z), 10, white, Look.Plain, 0.045f, 0.13f, 0.046f, 0.155f, 0f, 0.165f);
            m.Bar(new Vector3(x + 0.045f, y + 0.12f, z), new Vector3(x + 0.08f, y + 0.1f, z), 0.008f, C(0.8f, 0.84f, 0.86f)); m.Bar(new Vector3(x + 0.08f, y + 0.1f, z), new Vector3(x + 0.08f, y + 0.05f, z), 0.008f, C(0.8f, 0.84f, 0.86f)); m.Bar(new Vector3(x + 0.08f, y + 0.05f, z), new Vector3(x + 0.045f, y + 0.03f, z), 0.008f, C(0.8f, 0.84f, 0.86f));
        }
        static void Taps(float x, float y, float z)
        {
            for (int i = 0; i < 3; i++) { float at = x + i * 0.16f; m.Post(at, y, z, 0.028f, 0.3f, brass, Look.Shiny, 8); m.Bar(new Vector3(at, y + 0.24f, z), new Vector3(at, y + 0.22f, z + 0.1f), 0.012f, brass, Look.Shiny); m.Bar(new Vector3(at, y + 0.3f, z), new Vector3(at, y + 0.44f, z + 0.02f), 0.018f, i == 1 ? C(0.7f, 0.1f, 0.08f) : dark, Look.Shiny); }
        }
        static void BarBack(float x, float w, Color wood, bool lit = false)
        {
            float top = Mathf.Min(2.35f, H - 0.15f);
            m.Box(x, 0.46f, Back + 0.22f, w, 0.92f, 0.44f, wood, Look.Planks); m.Box(x, 0.94f, Back + 0.24f, w, 0.04f, 0.5f, oak, Look.Planks);
            m.Box(x, (top + 1f) * 0.5f, Back + 0.02f, w * 0.96f, top - 1f, 0.02f, C(0.34f, 0.38f, 0.4f), Look.Shiny);      // a mirror doubles the bottles
            Shelves(x, Back + 0.02f, 0f, w, top, 3, wood, 0.115f, Bottles, 0.28f, 0.98f, false);
            if (lit) for (int i = 0; i < 3; i++) m.Box(x, 0.965f + i * (top - 0.98f) / 3f, Back + 0.31f, w * 0.96f, 0.012f, 0.014f, new Color(1f, 0.62f, 0.26f, 2f));
            for (int i = 0; i < 2; i++) m.Lamp(x + (i - 0.5f) * w * 0.5f, top - 0.1f, Back + 0.75f, warm * 0.9f);
        }
        static void Cask(float x, float z)
        {
            m.Lathe(new Vector3(x, 0f, z), 14, C(0.46f, 0.3f, 0.16f), Look.Stripes, 0.24f, 0f, 0.31f, 0.28f, 0.32f, 0.42f, 0.31f, 0.56f, 0.24f, 0.84f, 0.22f, 0.82f, 0f, 0.82f);
            foreach (float y in new[] { 0.12f, 0.3f, 0.54f, 0.72f }) { float r = y is < 0.2f or > 0.6f ? 0.283f : 0.318f; m.Lathe(new Vector3(x, y, z), 14, C(0.2f, 0.2f, 0.21f), Look.Shiny, r, -0.02f, r + 0.004f, 0f, r, 0.02f); }
        }
        static void Coffee(float x, float y, float z)
        {
            m.Box(x, y + 0.08f, z, 0.75f, 0.14f, 0.42f, steel, Look.Shiny); m.Box(x, y + 0.36f, z - 0.06f, 0.75f, 0.22f, 0.36f, C(0.7f, 0.14f, 0.1f), Look.Shiny); m.Box(x, y + 0.22f, z - 0.18f, 0.7f, 0.2f, 0.06f, steel, Look.Shiny);
            foreach (float a in new[] { -0.2f, 0.2f }) { m.Post(x + a, y + 0.18f, z + 0.06f, 0.035f, 0.08f, steel, Look.Shiny); m.Bar(new Vector3(x + a, y + 0.2f, z + 0.06f), new Vector3(x + a, y + 0.19f, z + 0.22f), 0.014f, dark); }
            for (int i = 0; i < 5; i++) m.Lathe(new Vector3(x - 0.28f + i * 0.14f, y + 0.47f, z - 0.05f), 9, white, Look.Shiny, 0.03f, 0f, 0.042f, 0.06f, 0.036f, 0.06f, 0f, 0.02f);
            m.Lathe(new Vector3(x + 0.56f, y, z), 10, dark, Look.Shiny, 0.09f, 0f, 0.08f, 0.26f, 0.04f, 0.28f, 0.1f, 0.46f, 0f, 0.47f);
        }
        static void CakeCase(float x, float y, float z, float w)
        {
            m.Box(x, y + 0.03f, z, w, 0.06f, 0.5f, walnut); m.Box(x, y + 0.48f, z - 0.05f, w, 0.025f, 0.4f, walnut); foreach (float s in new[] { -0.5f, 0.5f }) foreach (float d in new[] { -0.22f, 0.22f }) m.Box(x + s * (w - 0.03f), y + 0.25f, z + d * 0.9f, 0.02f, 0.46f, 0.02f, brass, Look.Shiny);
            m.Box(x, y + 0.27f, z - 0.05f, w - 0.06f, 0.012f, 0.32f, C(0.8f, 0.84f, 0.86f));
            for (int s = 0; s < 2; s++) for (float a = -w * 0.5f + 0.16f; a < w * 0.5f - 0.08f; a += 0.26f) Cake(x + a, y + (s == 0 ? 0.06f : 0.28f), z + (s == 0 ? 0.06f : -0.03f), dice.Next(4));
            m.Lamp(x, y + 0.44f, z + 0.18f, warm * 0.35f);
        }
        static void Cake(float x, float y, float z, int kind)
        {
            m.Lathe(new Vector3(x, y, z), 12, white, Look.Shiny, 0.1f, 0f, 0.11f, 0.008f, 0f, 0.009f);
            switch (kind)
            {
                case 0: m.Lathe(new Vector3(x, y + 0.01f, z), 14, C(0.26f, 0.13f, 0.07f), Look.Shiny, 0.088f, 0f, 0.088f, 0.07f, 0.08f, 0.08f, 0f, 0.082f); for (int i = 0; i < 6; i++) m.Ball(new Vector3(x + Mathf.Sin(i * 1.047f) * 0.06f, y + 0.1f, z + Mathf.Cos(i * 1.047f) * 0.06f), 0.013f, C(0.8f, 0.06f, 0.06f), 1f, 6); break;
                case 1: m.Lathe(new Vector3(x, y + 0.01f, z), 14, C(0.94f, 0.88f, 0.78f), Look.Plain, 0.085f, 0f, 0.085f, 0.08f, 0f, 0.085f); m.Lathe(new Vector3(x, y + 0.035f, z), 14, C(0.8f, 0.16f, 0.2f), Look.Plain, 0.0865f, 0f, 0.0865f, 0.018f); break;
                case 2: for (int i = 0; i < 4; i++) { float a = i * 1.57f; m.Bar(new Vector3(x + Mathf.Sin(a) * 0.06f - 0.03f, y + 0.035f, z + Mathf.Cos(a) * 0.05f), new Vector3(x + Mathf.Sin(a) * 0.06f + 0.03f, y + 0.035f, z + Mathf.Cos(a) * 0.05f), 0.024f, C(0.78f, 0.48f, 0.18f)); } break;
                default: for (int i = 0; i < 5; i++) { float a = i * 1.256f; m.Lathe(new Vector3(x + Mathf.Sin(a) * 0.058f, y + 0.008f, z + Mathf.Cos(a) * 0.058f), 8, Any(), Look.Plain, 0.02f, 0f, 0.026f, 0.03f, 0.03f, 0.036f, 0.018f, 0.055f, 0f, 0.065f); } break;
            }
        }
        static void CakeCaseLong(float x, float z, float w)
        {
            m.Box(x, 0.42f, z, w, 0.84f, 0.66f, C(0.5f, 0.32f, 0.2f), Look.Planks); m.Box(x, 1.3f, z - 0.08f, w + 0.06f, 0.035f, 0.5f, oak, Look.Planks);
            for (float a = -w * 0.5f; a <= w * 0.5f + 0.01f; a += w / Mathf.Round(w / 1.1f)) m.Box(x + a, 1.07f, z + 0.24f, 0.022f, 0.44f, 0.022f, brass, Look.Shiny);
            m.Box(x, 1.08f, z - 0.04f, w - 0.05f, 0.012f, 0.4f, C(0.82f, 0.84f, 0.84f));
            for (float a = -w * 0.5f + 0.24f; a < w * 0.5f - 0.1f; a += 0.44f)
            {
                // Coiled pastries on round trays, its pastry in rings, and buns beside it.
                foreach (float y in new[] { 0.85f, 1.09f })
                {
                    if (dice.Next(3) == 0) { Cake(x + a, y, z, dice.Next(4)); continue; }
                    m.Lathe(new Vector3(x + a, y, z), 16, C(0.3f, 0.3f, 0.3f), Look.Shiny, 0.17f, 0f, 0.18f, 0.02f, 0f, 0.008f);
                    for (int r = 0; r < 4; r++) m.Lathe(new Vector3(x + a, y + 0.012f, z), 14, C(0.84f - r * 0.03f, 0.56f, 0.22f), Look.Plain, 0.162f - r * 0.042f, 0f, 0.156f - r * 0.042f, 0.034f, 0.14f - r * 0.042f, 0.042f, 0.124f - r * 0.042f, 0.034f, 0.12f - r * 0.04f, 0.015f);
                }
            }
            for (int i = 0; i < 2; i++) m.Lamp(x + (i - 0.5f) * w * 0.5f, 1.24f, z + 0.2f, warm * 0.4f);
        }
        static void Oven(float x, Color brick, bool dome = false)
        {
            if (dome)
            {
                m.Box(x, 0.5f, Back + 0.85f, 2.1f, 1f, 1.7f, brick, Look.Stone);
                m.Lathe(new Vector3(x, 1f, Back + 0.85f), 18, C(0.8f, 0.66f, 0.5f), Look.Plain, 1f, 0f, 0.98f, 0.35f, 0.8f, 0.72f, 0.45f, 0.95f, 0f, 1.04f); m.Post(x, 1.9f, Back + 0.6f, 0.16f, Mathf.Max(0.1f, H - 1.9f), C(0.3f, 0.3f, 0.32f), Look.Shiny);
                m.Cut(new Vector3(x, 1f, Back + 1.8f), 0.07f, 0f, brick, Look.Stone, -0.52f, 0f, -0.52f, 0.36f, -0.34f, 0.62f, 0f, 0.72f, 0.34f, 0.62f, 0.52f, 0.36f, 0.52f, 0f);
                m.Cut(new Vector3(x, 1.02f, Back + 1.875f), 0.004f, 0f, new Color(0.5f, 0.16f, 0.04f, 0.7f), Look.Plain, -0.38f, 0f, -0.38f, 0.28f, -0.22f, 0.47f, 0f, 0.54f, 0.22f, 0.47f, 0.38f, 0.28f, 0.38f, 0f);
                Flames(x, 1.02f, Back + 1.9f, 0.16f); m.Lamp(x, 1.3f, Back + 2.2f, new Color(1f, 0.42f, 0.12f) * 1.1f); return;
            }
            m.Box(x, H * 0.5f, Back + 0.35f, 2.2f, H, 0.7f, brick, Look.Stone);
            m.Cut(new Vector3(x, 0.95f, Back + 0.71f), 0.02f, 0f, C(0.3f, 0.26f, 0.24f), Look.Stone, -0.66f, 0f, -0.66f, 0.34f, -0.42f, 0.6f, 0f, 0.7f, 0.42f, 0.6f, 0.66f, 0.34f, 0.66f, 0f);
            m.Cut(new Vector3(x, 0.98f, Back + 0.735f), 0.003f, 0f, new Color(0.72f, 0.22f, 0.05f, 0.9f), Look.Plain, -0.5f, 0f, -0.5f, 0.27f, -0.3f, 0.48f, 0f, 0.55f, 0.3f, 0.48f, 0.5f, 0.27f, 0.5f, 0f);
            for (int i = 0; i < 4; i++) m.Ball(new Vector3(x - 0.33f + i * 0.22f, 1.02f, Back + 0.76f), 0.08f, C(0.6f, 0.34f, 0.12f), 0.6f, 9);
            m.Lamp(x, 1.25f, Back + 1.2f, new Color(1f, 0.46f, 0.15f) * 1.1f); m.Bar(new Vector3(x + 1.0f, 0.1f, Back + 0.8f), new Vector3(x + 0.95f, 1.9f, Back + 0.74f), 0.016f, pine);
        }
        static void Pizza(float x, float y, float z, float r)
        {
            m.Lathe(new Vector3(x, y, z), 18, C(0.8f, 0.56f, 0.28f), Look.Plain, r * 0.95f, 0f, r, 0.015f, r * 0.94f, 0.026f, r * 0.86f, 0.014f); m.Lathe(new Vector3(x, y + 0.012f, z), 18, C(0.86f, 0.5f, 0.16f), Look.Plain, r * 0.88f, 0f, 0f, 0.004f);
            for (int i = 0; i < 11; i++) { float a = i * 2.4f, d = r * 0.8f * Mathf.Sqrt((i + 0.5f) / 11f); m.Lathe(new Vector3(x + Mathf.Sin(a) * d, y + 0.014f, z + Mathf.Cos(a) * d), 8, i % 4 == 3 ? leaf : C(0.7f, 0.12f, 0.06f), Look.Plain, r * 0.12f, 0f, r * 0.11f, 0.006f, 0f, 0.007f); }
        }
        static void Cross(float x, float y, float z, float s, Color c) { m.Box(new Vector3(x, y, z), new Vector3(s * 2f, s * 0.64f, 0.02f), c); m.Box(new Vector3(x, y, z), new Vector3(s * 0.64f, s * 2f, 0.022f), c); }
        static void Clock(float x, float y, float z)
        {
            m.Cut(new Vector3(x, y, z), 0.02f, 0f, brass, Look.Shiny, Ring(0.2f)); m.Cut(new Vector3(x, y, z + 0.021f), 0.002f, 0f, white, Look.Plain, Ring(0.175f));
            m.Bar(new Vector3(x, y, z + 0.03f), new Vector3(x - 0.07f, y + 0.07f, z + 0.03f), 0.007f, dark); m.Bar(new Vector3(x, y, z + 0.03f), new Vector3(x + 0.03f, y + 0.14f, z + 0.03f), 0.005f, dark);
        }
        static float[] Ring(float r) { var xy = new float[32]; for (int i = 0; i < 16; i++) { float a = i * Mathf.PI / 8f; xy[i * 2] = Mathf.Sin(a) * r; xy[i * 2 + 1] = Mathf.Cos(a) * r; } return xy; }
        static void Armchair(float x, float z, float yaw, Color c)
        {
            m.At(x, 0f, z, yaw); m.Box(0f, 0.24f, 0f, 0.62f, 0.26f, 0.66f, c, Look.Cloth); m.Box(0f, 0.41f, 0.04f, 0.56f, 0.13f, 0.58f, C(c.r * 1.12f, c.g * 1.12f, c.b * 1.12f), Look.Cloth);
            m.Cut(new Vector3(0f, 0.36f, -0.3f), 0.07f, 0.04f, c, Look.Cloth, -0.34f, 0f, -0.36f, 0.42f, -0.22f, 0.6f, 0.22f, 0.6f, 0.36f, 0.42f, 0.34f, 0f);
            foreach (float s in new[] { -0.37f, 0.37f }) m.Box(s, 0.4f, 0f, 0.13f, 0.44f, 0.66f, c, Look.Cloth); foreach (float a in new[] { -0.3f, 0.3f }) foreach (float b in new[] { -0.28f, 0.28f }) m.Post(a, 0f, b, 0.025f, 0.12f, walnut, Look.Plain, 6); m.Home();
        }
        static void FloorLamp(float x, float z) { m.Lathe(new Vector3(x, 0f, z), 12, dark, Look.Shiny, 0.15f, 0f, 0.14f, 0.025f, 0.015f, 0.04f, 0.015f, 1.45f); m.Lathe(new Vector3(x, 1.42f, z), 14, new Color(1f, 0.78f, 0.5f, 1.1f), Look.Plain, 0.2f, 0f, 0.13f, 0.28f); m.Lamp(x, 1.62f, z + 0.25f, warm * 1.2f); }
        static void Night(float x, float z) { m.Box(x, 0.28f, z, 0.4f, 0.5f, 0.36f, oak, Look.Planks); m.Lathe(new Vector3(x, 0.53f, z), 10, brass, Look.Shiny, 0.06f, 0f, 0.015f, 0.04f, 0.015f, 0.2f); m.Lathe(new Vector3(x, 0.7f, z), 12, new Color(1f, 0.76f, 0.46f, 1.3f), Look.Plain, 0.12f, 0f, 0.075f, 0.16f); m.Lamp(x, 0.9f, z + 0.2f, warm * 0.8f); }
        static void Suitcase(float x, float z, float yaw, Color c)
        {
            m.At(x, 0f, z, yaw); m.Box(0f, 0.36f, 0f, 0.42f, 0.6f, 0.22f, c, Look.Shiny); foreach (float y in new[] { 0.2f, 0.36f, 0.52f }) m.Box(0f, y, 0.112f, 0.38f, 0.02f, 0.008f, C(c.r * 0.6f, c.g * 0.6f, c.b * 0.6f));
            foreach (float s in new[] { -0.17f, 0.17f }) m.Ball(new Vector3(s, 0.03f, 0f), 0.03f, dark, 1f, 6); foreach (float s in new[] { -0.09f, 0.09f }) m.Bar(new Vector3(s, 0.66f, -0.06f), new Vector3(s, 0.95f, -0.06f), 0.007f, steel); m.Box(0f, 0.96f, -0.06f, 0.22f, 0.025f, 0.03f, dark); m.Home();
        }
        static void Chandelier(float x, float y, float z) { m.Post(x, y, z, 0.012f, H - y, brass); m.Lathe(new Vector3(x, y, z), 18, brass, Look.Shiny, 0.44f, 0f, 0.46f, 0.02f, 0.44f, 0.04f); for (int i = 0; i < 10; i++) { float a = i * 0.6283f; m.Bar(new Vector3(x, y + 0.2f, z), new Vector3(x + Mathf.Sin(a) * 0.45f, y + 0.03f, z + Mathf.Cos(a) * 0.45f), 0.006f, brass); m.Ball(new Vector3(x + Mathf.Sin(a) * 0.45f, y + 0.08f, z + Mathf.Cos(a) * 0.45f), 0.034f, new Color(1f, 0.82f, 0.55f, 2.4f), 1.5f, 7); } }
        static void Umbrellas(float x, float z) { m.Lathe(new Vector3(x, 0f, z), 12, brass, Look.Shiny, 0.16f, 0f, 0.17f, 0.5f, 0.15f, 0.5f, 0.14f, 0.05f); for (int i = 0; i < 4; i++) { var a = new Vector3(x + R(-0.05f, 0.05f), 0.1f, z + R(-0.05f, 0.05f)); var b = a + new Vector3(R(-0.14f, 0.14f), 0.72f, R(-0.14f, 0.14f)); m.Bar(a, b, 0.032f, Any(), Look.Cloth); m.Bar(b, b + (b - a).normalized * 0.14f, 0.012f, walnut); } }
        static void Sock(float x, float y, float z, Color c) => m.Cut(new Vector3(x, y, z), 0.02f, 0.015f, c, Look.Stripes, -0.05f, 0f, -0.05f, -0.2f, -0.03f, -0.28f, 0.12f, -0.28f, 0.15f, -0.22f, 0.05f, -0.17f, 0.05f, 0f);
        static void Bib(float x, float y, float z, int n)
        {
            m.At(x, y, z, 90f); m.Cut(Vector3.zero, 0.012f, 0.01f, n % 2 == 0 ? C(0.9f, 0.12f, 0.08f) : C(0.95f, 0.6f, 0.05f), Look.Cloth, -0.1f, 0f, -0.17f, -0.12f, -0.16f, -0.5f, 0.16f, -0.5f, 0.17f, -0.12f, 0.1f, 0f, 0.05f, -0.07f, -0.05f, -0.07f); m.Box(0f, -0.28f, 0.026f, 0.18f, 0.17f, 0.006f, white);
            m.Box(n % 3 * 0.02f - 0.02f, -0.28f, 0.031f, 0.03f, 0.13f, 0.004f, dark); m.Box(0f, 0.02f, 0f, 0.05f, 0.04f, 0.05f, steel); m.Home();
        }
        static void Dummy(float x, float z, float yaw, Color coat, Color trousers)
        {
            // A headless figure on a stand, in a coat and trousers: lathed limbs flattened front to back.
            var turn = Quaternion.Euler(0f, yaw, 0f); var at = new Vector3(x, 0f, z);
            m.Home(); m.Lathe(at, 16, dark, Look.Shiny, 0.24f, 0f, 0.23f, 0.025f, 0f, 0.03f);
            foreach (float s in new[] { -0.1f, 0.1f }) { m.At(at + turn * new Vector3(s, 0.04f, 0f), turn, Vector3.one); m.Lathe(Vector3.zero, 10, trousers, Look.Cloth, 0.1f, 0f, 0.095f, 0.1f, 0.085f, 0.45f, 0.11f, 0.85f, 0.1f, 0.95f); }
            m.At(at, turn, new Vector3(1f, 1f, 0.66f)); m.Lathe(new Vector3(0f, 0.8f, 0f), 14, coat, Look.Cloth, 0.2f, 0f, 0.225f, 0.05f, 0.21f, 0.22f, 0.24f, 0.45f, 0.22f, 0.6f, 0.11f, 0.68f, 0.09f, 0.76f, 0f, 0.77f);
            foreach (float s in new[] { -1f, 1f }) { m.Bar(new Vector3(s * 0.21f, 1.38f, 0f), new Vector3(s * 0.33f, 1.1f, 0.02f), 0.07f, coat, Look.Cloth); m.Bar(new Vector3(s * 0.33f, 1.12f, 0.02f), new Vector3(s * 0.31f, 0.86f, 0.14f), 0.062f, coat, Look.Cloth); }
            m.Box(0f, 1.15f, 0.25f, 0.015f, 0.6f, 0.02f, steel); m.Home();
        }
        static void Speaker(float x, float y, float z) { m.Box(x, y + 0.45f, z, 0.42f, 0.9f, 0.36f, dark); foreach (var (h, r) in new[] { (0.28f, 0.15f), (0.66f, 0.09f) }) { m.Cut(new Vector3(x, y + h, z + 0.182f), 0.004f, 0f, C(0.3f, 0.3f, 0.32f), Look.Plain, Ring(r)); m.Cut(new Vector3(x, y + h, z + 0.188f), 0.004f, 0f, C(0.04f, 0.04f, 0.045f), Look.Plain, Ring(r * 0.82f)); } }
        static void Drums(float x, float y, float z)
        {
            m.At(new Vector3(x, y + 0.3f, z), Quaternion.Euler(90f, 0f, 0f), Vector3.one); m.Lathe(new Vector3(0f, -0.2f, 0f), 18, C(0.7f, 0.1f, 0.14f), Look.Shiny, 0f, 0f, 0.3f, 0.001f, 0.3f, 0.4f, 0f, 0.401f); m.Lathe(new Vector3(0f, 0.202f, 0f), 18, white, Look.Plain, 0.27f, 0f, 0f, 0.002f); m.Home();
            foreach (var (a, b, h, r) in new[] { (-0.36f, 0.02f, 0.5f, 0.17f), (0.16f, -0.1f, 0.68f, 0.15f), (-0.14f, -0.12f, 0.7f, 0.14f), (0.46f, 0f, 0.42f, 0.2f) }) m.Lathe(new Vector3(x + a, y + h, z + b), 14, C(0.7f, 0.1f, 0.14f), Look.Shiny, r, 0f, r, 0.18f, r * 0.96f, 0.185f, 0f, 0.186f);
            foreach (var (a, h) in new[] { (-0.55f, 0.95f), (0.5f, 1.05f) }) { m.Post(x + a, y, z - 0.1f, 0.012f, h, steel); m.Lathe(new Vector3(x + a, y + h, z - 0.1f), 16, brass, Look.Shiny, 0f, -0.001f, 0.2f, 0f, 0.05f, 0.02f, 0f, 0.035f); }
        }
        static void Flamingo(float x, float y, float z)
        {
            var pink = new Color(1f, 0.16f, 0.5f, 2.6f); var blue = new Color(0.2f, 0.7f, 1f, 2.2f);
            void Line(Color c, params float[] p) { for (int i = 0; i + 3 < p.Length; i += 2) m.Bar(new Vector3(x + p[i], y + p[i + 1], z), new Vector3(x + p[i + 2], y + p[i + 3], z), 0.013f, c); }
            Line(pink, -0.3f, 0.02f, -0.18f, 0.16f, 0.02f, 0.17f, 0.14f, 0.07f, 0.06f, -0.06f, -0.12f, -0.08f, -0.3f, 0.02f); Line(pink, 0.14f, 0.07f, 0.24f, 0.18f, 0.2f, 0.34f, 0.12f, 0.46f, 0.16f, 0.58f, 0.27f, 0.6f, 0.33f, 0.52f, 0.3f, 0.43f);
            Line(pink, -0.04f, -0.08f, -0.04f, -0.34f, -0.02f, -0.6f, 0.06f, -0.6f); Line(pink, 0.02f, -0.07f, 0.14f, -0.26f, -0.02f, -0.32f); Line(blue, -0.4f, -0.62f, -0.2f, -0.58f, 0f, -0.63f, 0.2f, -0.58f, 0.4f, -0.62f);
        }
        static void Panda(float x, float y, float z, float s)
        {
            var black = C(0.07f, 0.07f, 0.08f);
            m.Ball(new Vector3(x, y + 0.1f * s, z), 0.1f * s, white, 1f, 14); m.Ball(new Vector3(x, y + 0.25f * s, z), 0.082f * s, white, 0.9f, 14);
            foreach (float e in new[] { -1f, 1f }) { m.Ball(new Vector3(x + e * 0.06f * s, y + 0.315f * s, z), 0.028f * s, black, 1f, 9); m.Ball(new Vector3(x + e * 0.033f * s, y + 0.262f * s, z + 0.066f * s), 0.02f * s, black, 1.2f, 8); m.Ball(new Vector3(x + e * 0.092f * s, y + 0.14f * s, z + 0.03f * s), 0.036f * s, black, 1.5f, 9); m.Ball(new Vector3(x + e * 0.065f * s, y + 0.035f * s, z + 0.085f * s), 0.042f * s, black, 1f, 9); m.Bar(new Vector3(x + e * 0.045f * s, y + 0.262f * s, z + 0.087f * s), new Vector3(x + e * 0.022f * s, y + 0.258f * s, z + 0.088f * s), 0.0035f * s, white); }
            m.Ball(new Vector3(x, y + 0.235f * s, z + 0.08f * s), 0.013f * s, black, 0.8f, 7);
        }
    }
}
