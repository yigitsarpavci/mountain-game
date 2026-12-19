using UnityEngine;
using Look = Mountain.EditorTools.RoomMesh.Look;

namespace Mountain.EditorTools
{
    /// <summary>The things that stand in the rooms.</summary>
    public static partial class ShopInsides
    {
        static readonly Color oak = C(0.62f, 0.43f, 0.26f), walnut = C(0.34f, 0.2f, 0.12f), pine = C(0.78f, 0.6f, 0.4f), white = C(0.9f, 0.89f, 0.86f),
            steel = C(0.62f, 0.64f, 0.67f), dark = C(0.1f, 0.1f, 0.115f), brass = C(0.8f, 0.6f, 0.26f), leaf = C(0.2f, 0.42f, 0.18f), clay = C(0.66f, 0.36f, 0.24f), cream = C(0.9f, 0.82f, 0.68f);
        static readonly Color[] bright = { C(0.8f, 0.2f, 0.16f), C(0.16f, 0.36f, 0.62f), C(0.9f, 0.66f, 0.16f), C(0.2f, 0.5f, 0.36f), C(0.88f, 0.86f, 0.8f), C(0.46f, 0.22f, 0.5f), C(0.92f, 0.46f, 0.16f), C(0.14f, 0.16f, 0.22f), C(0.3f, 0.62f, 0.7f), C(0.84f, 0.46f, 0.52f) };
        static readonly Color warm = new(1f, 0.74f, 0.46f), soft = new(1f, 0.86f, 0.68f), cold = new(0.86f, 0.94f, 1f);

        static Color C(float r, float g, float b) => new(r, g, b, 0f);
        static Color Any() => bright[dice.Next(bright.Length)];
        static float R(float a, float b) => Mathf.Lerp(a, b, (float)dice.NextDouble());
        static float Back => -D * 0.5f;
        static float Side => W * 0.5f;

        static void Shell(Color floor, Look under, Color wall, Look paper, Color ceiling, Color waist = default, float high = 0f, Look panel = Look.Planks)
        {
            float w = W, d = D, h = H, b = -D * 0.5f, x = W * 0.5f;
            m.Sheet(new Vector3(-x, 0f, b), Vector3.right * w, Vector3.forward * d, floor, under, 0.3f);
            m.Sheet(new Vector3(x, h, b), Vector3.left * w, Vector3.forward * d, ceiling, Look.Plain, 0.5f);
            foreach (var (from, to, tint, look) in new[] { (0f, high, waist, panel), (high, h, wall, paper) })
            {
                if (to - from < 0.02f) continue;
                var up = Vector3.up * (to - from);
                m.Sheet(new Vector3(x, from, b), Vector3.left * w, up, tint, look, 0.35f);                   // the back wall
                m.Sheet(new Vector3(-x, from, b), Vector3.forward * d, up, tint, look, 0.35f);
                m.Sheet(new Vector3(x, from, -b), Vector3.back * d, up, tint, look, 0.35f);
                m.Sheet(new Vector3(-x, from, -b), Vector3.right * w, up, tint, look, 0.8f);                  // round the windows
            }
            if (high > 0f) { m.Box(0f, high, b + 0.02f, w, 0.05f, 0.05f, waist); foreach (float s in new[] { -1f, 1f }) m.Box(s * (x - 0.02f), high, 0f, 0.05f, 0.05f, d, waist); }
            m.Box(0f, 0.05f, b + 0.015f, w, 0.1f, 0.03f, C(wall.r * 0.5f, wall.g * 0.5f, wall.b * 0.5f));
        }

        static void Beams(Color c, int count) { for (int i = 0; i < count; i++) m.Box(0f, H - 0.09f, Back + D * (i + 0.5f) / count, W, 0.18f, 0.16f, c, Look.Planks); }

        /// <summary>A shaded lamp on a cord.</summary>
        static void Pendant(float x, float z, float y, Color shade, float power = 1.5f, Color? light = null, float size = 0.2f)
        {
            var glow = light ?? warm;
            m.Post(x, y + 0.16f, z, 0.008f, H - y - 0.16f, dark, Look.Plain, 5);
            m.Lathe(new Vector3(x, y, z), 14, shade, Look.Shiny, size, 0f, size * 0.82f, 0.07f, size * 0.3f, 0.17f, 0f, 0.2f);
            m.Lathe(new Vector3(x, y, z), 14, shade, Look.Plain, 0f, 0.19f, size * 0.78f, 0.07f, size * 0.98f, 0f);
            m.Ball(new Vector3(x, y + 0.035f, z), 0.055f, new Color(glow.r, glow.g * 0.95f, glow.b * 0.85f, 2.4f));
            m.Lamp(x, y - 0.05f, z, glow * power);
        }

        /// <summary>A flat panel of light in the ceiling.</summary>
        static void Panel(float x, float z, float w, float d, float power, Color light)
        {
            m.Box(x, H - 0.02f, z, w + 0.06f, 0.04f, d + 0.06f, C(0.7f, 0.7f, 0.7f));
            m.Box(x, H - 0.045f, z, w, 0.02f, d, new Color(light.r, light.g, light.b, 1.5f));
            m.Lamp(x, H - 0.12f, z, light * power);
        }

        static void Counter(float x, float z, float w, float d, float h, Color front, Look look, Color top, float yaw = 0f)
        {
            m.At(x, 0f, z, yaw);
            m.Box(0f, h * 0.5f - 0.02f, 0f, w, h - 0.04f, d, front, look);
            m.Box(0f, h, 0.02f, w + 0.08f, 0.055f, d + 0.1f, top, Look.Shiny);
            m.Box(0f, 0.05f, d * 0.5f + 0.005f, w, 0.1f, 0.012f, dark);
            for (float at = -w * 0.5f + 0.5f; at < w * 0.5f - 0.2f; at += 0.6f) m.Box(at, h * 0.5f, d * 0.5f + 0.008f, 0.025f, h * 0.72f, 0.016f, C(front.r * 0.6f, front.g * 0.6f, front.b * 0.6f));
            m.Home();
        }

        delegate void Put(float x, float y, float room);

        /// <summary>Shelves against a wall, each board filled by "put" (called with x, the board's height and the room over it).</summary>
        static void Shelves(float x, float z, float yaw, float w, float h, int boards, Color wood, float step, Put put, float deep = 0.34f, float foot = 0.12f, bool backed = true)
        {
            m.At(x, 0f, z, yaw);
            float gap = (h - foot) / boards;
            foreach (float s in new[] { -1f, 1f }) m.Box(s * (w * 0.5f - 0.015f), h * 0.5f, deep * 0.5f, 0.03f, h, deep, wood, Look.Planks);
            if (backed) m.Box(0f, h * 0.5f, 0.012f, w, h, 0.02f, C(wood.r * 0.62f, wood.g * 0.62f, wood.b * 0.62f), Look.Planks);
            for (int b = 0; b <= boards; b++)
            {
                float y = foot + b * gap;
                m.Box(0f, y, deep * 0.5f, w - 0.02f, 0.028f, deep, wood, Look.Planks);
                if (b == boards || put == null) continue;
                for (float at = -w * 0.5f + step * 0.5f + 0.05f; at <= w * 0.5f - step * 0.5f; at += step) put(at, y + 0.014f, gap - 0.05f);
            }
            m.Home();
        }

        // ----- what stands on shelves (z runs out from the wall; 0.17 is the middle of a board) -----
        static void Bottle(float x, float y, float z, Color glass, float h = 0.3f)
        {
            float r = h * 0.13f;
            m.Lathe(new Vector3(x, y, z), 9, glass, Look.Shiny, r, 0f, r, h * 0.55f, r * 0.36f, h * 0.74f, r * 0.34f, h, 0f, h);
            m.Lathe(new Vector3(x, y + h * 0.18f, z), 9, cream, Look.Plain, r * 1.04f, 0f, r * 1.04f, h * 0.26f);
        }
        static void Bottles(float x, float y, float room) => Bottle(x + R(-0.01f, 0.01f), y, 0.17f + R(-0.04f, 0.05f), dice.Next(4) switch { 0 => C(0.16f, 0.36f, 0.16f), 1 => C(0.5f, 0.24f, 0.06f), 2 => C(0.66f, 0.72f, 0.7f), _ => C(0.4f, 0.06f, 0.05f) }, Mathf.Min(room * 0.92f, R(0.25f, 0.34f)));
        static void Boxes(float x, float y, float room)
        {
            float w = R(0.09f, 0.15f), h = Mathf.Min(room * 0.9f, R(0.12f, 0.3f)); var c = Any();
            m.Box(x, y + h * 0.5f, 0.18f, w, h, 0.18f, c);
            m.Box(x, y + h * 0.6f, 0.273f, w * 0.8f, h * 0.35f, 0.006f, white);
        }
        static void Medicine(float x, float y, float room)
        {
            var c = dice.Next(5) switch { 0 => C(0.2f, 0.55f, 0.36f), 1 => C(0.2f, 0.44f, 0.7f), 2 => C(0.85f, 0.4f, 0.3f), _ => C(0.93f, 0.93f, 0.91f) };
            float h = Mathf.Min(room * 0.85f, R(0.09f, 0.19f));
            if (dice.Next(4) == 0) { m.Lathe(new Vector3(x, y, 0.2f), 9, c, Look.Shiny, 0.032f, 0f, 0.032f, h * 0.75f, 0.022f, h * 0.8f, 0.022f, h, 0f, h); return; }
            m.Box(x, y + h * 0.5f, 0.2f, 0.085f, h, 0.14f, c);
            m.Box(x, y + h * 0.7f, 0.273f, 0.085f, h * 0.22f, 0.006f, dice.Next(2) == 0 ? C(0.15f, 0.5f, 0.3f) : C(0.16f, 0.3f, 0.6f));
        }
        static void Books(float x, float y, float room)
        {
            for (int i = 0; i < 4; i++) { float h = Mathf.Min(room * 0.9f, R(0.19f, 0.28f)), w = R(0.025f, 0.045f); m.Box(x - 0.08f + i * 0.047f, y + h * 0.5f, 0.17f, w, h, 0.18f, Any()); }
        }
        static void Folded(float x, float y, float room)
        {
            int n = Mathf.Clamp((int)(room / 0.065f), 1, 5); var c = Any();
            for (int i = 0; i < n; i++) { if (dice.Next(3) == 0) c = Any(); m.Box(x + R(-0.01f, 0.01f), y + 0.03f + i * 0.06f, 0.19f, 0.3f, 0.052f, 0.28f, c, Look.Cloth); }
        }
        static void Loaves(float x, float y, float room)
        {
            var crust = C(R(0.66f, 0.8f), R(0.4f, 0.5f), R(0.16f, 0.24f));
            m.Ball(new Vector3(x, y + 0.06f, 0.2f), 0.1f, crust, 0.62f, 12);
            for (int i = -1; i <= 1; i++) m.Box(new Vector3(x + i * 0.05f, y + 0.117f - Mathf.Abs(i) * 0.008f, 0.2f), new Vector3(0.012f, 0.008f, 0.09f), cream);
        }
        static void Mugs(float x, float y, float room)
        {
            var c = Any();
            m.Lathe(new Vector3(x, y, 0.18f), 10, c, Look.Shiny, 0.036f, 0f, 0.042f, 0.09f, 0.036f, 0.09f, 0.03f, 0.02f);
            m.Bar(new Vector3(x + 0.04f, y + 0.07f, 0.18f), new Vector3(x + 0.062f, y + 0.045f, 0.18f), 0.007f, c); m.Bar(new Vector3(x + 0.062f, y + 0.045f, 0.18f), new Vector3(x + 0.04f, y + 0.02f, 0.18f), 0.007f, c);
        }
        static void Towels(float x, float y, float room)
        {
            var c = dice.Next(3) == 0 ? C(0.3f, 0.56f, 0.56f) : C(0.92f, 0.9f, 0.85f);
            for (int i = 0; i < Mathf.Max(1, (int)(room / 0.12f)); i++)
            {
                m.Bar(new Vector3(x, y + 0.055f + i * 0.108f, 0.05f), new Vector3(x, y + 0.055f + i * 0.108f, 0.31f), 0.052f, c, Look.Cloth);
                m.Lathe(new Vector3(x, y + 0.055f + i * 0.108f, 0.31f), 8, c, Look.Cloth, 0.05f, 0f, 0f, 0.001f);
            }
        }
        static void Crates(float x, float y, float room)
        {
            float h = Mathf.Min(room * 0.8f, 0.3f); var c = dice.Next(3) == 0 ? C(0.36f, 0.46f, 0.56f) : C(0.68f, 0.5f, 0.32f);
            m.Box(x, y + h * 0.5f, 0.2f, 0.4f, h, 0.32f, c);
            m.Box(x, y + h * 0.5f, 0.363f, 0.2f, h * 0.4f, 0.006f, white, Look.Print);
        }
        static void Helmets(float x, float y, float room)
        {
            var c = Any();
            m.Lathe(new Vector3(x, y, 0.19f), 14, c, Look.Shiny, 0.1f, 0f, 0.125f, 0.05f, 0.12f, 0.12f, 0.075f, 0.18f, 0f, 0.205f);
            m.Box(x, y + 0.085f, 0.3f, 0.17f, 0.07f, 0.04f, C(0.15f, 0.2f, 0.3f), Look.Shiny);
            m.Box(x, y + 0.085f, 0.19f, 0.256f, 0.03f, 0.15f, dark);
        }
        static void Boots(float x, float y, float room)
        {
            var c = Any();
            foreach (float s in new[] { -0.07f, 0.07f })
            {
                m.Box(x + s, y + 0.06f, 0.2f, 0.105f, 0.12f, 0.27f, c, Look.Shiny);
                m.Lathe(new Vector3(x + s, y + 0.1f, 0.14f), 9, c, Look.Shiny, 0.062f, 0f, 0.066f, 0.2f, 0.05f, 0.2f, 0.05f, 0.1f);
                for (int i = 0; i < 3; i++) m.Box(x + s, y + 0.1f + i * 0.065f, 0.2f + (i == 0 ? 0.06f : 0f), 0.11f, 0.014f, 0.05f, steel, Look.Shiny);
            }
        }
        static void Keepsakes(float x, float y, float room)
        {
            switch (dice.Next(5))
            {
                case 0:     // a snow globe
                    m.Lathe(new Vector3(x, y, 0.2f), 10, walnut, Look.Shiny, 0.06f, 0f, 0.052f, 0.04f, 0f, 0.041f);
                    m.Ball(new Vector3(x, y + 0.085f, 0.2f), 0.052f, C(0.7f, 0.84f, 0.92f)); break;
                case 1: Bear(x, y, 0.2f, 0.62f, dice.Next(2) == 0 ? C(0.5f, 0.32f, 0.18f) : white); break;
                case 2:     // a cow bell
                    m.Lathe(new Vector3(x, y, 0.2f), 10, brass, Look.Shiny, 0.065f, 0f, 0.05f, 0.08f, 0.02f, 0.1f, 0f, 0.1f);
                    m.Box(x, y + 0.13f, 0.2f, 0.03f, 0.07f, 0.012f, C(0.6f, 0.12f, 0.1f)); break;
                case 3: Mugs(x, y, room); break;
                default: // nested dolls
                    m.Lathe(new Vector3(x, y, 0.2f), 10, Any(), Look.Shiny, 0.035f, 0f, 0.045f, 0.04f, 0.03f, 0.1f, 0.028f, 0.115f);
                    m.Ball(new Vector3(x, y + 0.13f, 0.2f), 0.031f, C(0.9f, 0.7f, 0.55f)); break;
            }
        }
        static void Bear(float x, float y, float z, float s, Color fur)
        {
            m.Ball(new Vector3(x, y + 0.085f * s, z), 0.08f * s, fur, 1.1f); m.Ball(new Vector3(x, y + 0.205f * s, z), 0.062f * s, fur);
            foreach (float e in new[] { -1f, 1f })
            {
                m.Ball(new Vector3(x + e * 0.045f * s, y + 0.255f * s, z), 0.022f * s, fur, 1f, 7); m.Ball(new Vector3(x + e * 0.075f * s, y + 0.12f * s, z + 0.03f * s), 0.03f * s, fur, 1.3f, 7);
                m.Ball(new Vector3(x + e * 0.05f * s, y + 0.03f * s, z + 0.07f * s), 0.034f * s, fur, 1f, 7); m.Ball(new Vector3(x + e * 0.022f * s, y + 0.215f * s, z + 0.056f * s), 0.008f * s, dark, 1f, 5);
            }
            m.Ball(new Vector3(x, y + 0.193f * s, z + 0.056f * s), 0.024f * s, C(0.86f, 0.74f, 0.58f), 0.8f, 8);
        }

        // ----- furniture -----
        static void Table(float x, float z, float r, Color top, bool round = true, float h = 0.74f)
        {
            if (round) { m.Lathe(new Vector3(x, 0f, z), 20, top, Look.Planks, r, h - 0.04f, r, h, 0f, h); m.Post(x, 0f, z, 0.035f, h - 0.04f, dark); m.Lathe(new Vector3(x, 0f, z), 14, dark, Look.Plain, r * 0.55f, 0f, r * 0.5f, 0.03f, 0.03f, 0.05f); return; }
            m.Box(x, h - 0.025f, z, r * 2f, 0.05f, 0.8f, top, Look.Planks);
            foreach (float a in new[] { -1f, 1f }) foreach (float b in new[] { -1f, 1f }) m.Box(x + a * (r - 0.06f), h * 0.5f - 0.025f, z + b * 0.33f, 0.07f, h - 0.05f, 0.07f, top, Look.Planks);
        }

        static void Chair(float x, float z, float yaw, Color wood, Color? seat = null, float h = 0.45f)
        {
            m.At(x, 0f, z, yaw);
            m.Box(0f, h, 0f, 0.42f, 0.045f, 0.42f, seat ?? wood, seat.HasValue ? Look.Cloth : Look.Planks);
            foreach (float a in new[] { -0.18f, 0.18f }) { m.Box(a, h * 0.5f, 0.18f, 0.035f, h, 0.035f, wood); m.Box(a, h * 0.5f + 0.22f, -0.19f, 0.035f, h + 0.44f, 0.035f, wood); }
            foreach (float y in new[] { h + 0.22f, h + 0.39f }) m.Box(0f, y, -0.19f, 0.36f, 0.085f, 0.022f, wood, Look.Planks);
            m.Home();
        }

        static void Stool(float x, float z, Color seat, float h = 0.76f)
        {
            m.Lathe(new Vector3(x, 0f, z), 12, seat, Look.Cloth, 0.17f, h - 0.07f, 0.185f, h - 0.03f, 0.15f, h, 0f, h + 0.005f);
            m.Post(x, 0f, z, 0.025f, h - 0.06f, steel, Look.Shiny, 8); m.Lathe(new Vector3(x, 0f, z), 12, steel, Look.Shiny, 0.2f, 0f, 0.19f, 0.02f, 0.03f, 0.035f);
            m.Lathe(new Vector3(x, 0.26f, z), 12, steel, Look.Shiny, 0.14f, 0f, 0.15f, 0.012f, 0.14f, 0.024f);
        }

        static void Sofa(float x, float z, float yaw, float w, Color c)
        {
            m.At(x, 0f, z, yaw);
            m.Box(0f, 0.22f, 0f, w, 0.26f, 0.8f, c, Look.Cloth); m.Box(0f, 0.58f, -0.32f, w, 0.5f, 0.2f, c, Look.Cloth);
            foreach (float s in new[] { -1f, 1f }) m.Box(s * (w * 0.5f + 0.08f), 0.36f, 0f, 0.17f, 0.5f, 0.82f, c, Look.Cloth);
            int n = Mathf.Max(1, Mathf.RoundToInt(w / 0.7f));
            for (int i = 0; i < n; i++)
            {
                float at = (i + 0.5f) * w / n - w * 0.5f; var tone = C(c.r * 1.12f, c.g * 1.12f, c.b * 1.12f);
                m.Box(at, 0.42f, 0.05f, w / n - 0.03f, 0.14f, 0.66f, tone, Look.Cloth); m.Box(at, 0.68f, -0.17f, w / n - 0.05f, 0.36f, 0.13f, tone, Look.Cloth);
            }
            m.Ball(new Vector3(w * 0.3f, 0.62f, -0.04f), 0.17f, Any(), 0.9f);
            m.Home();
        }

        static void Plant(float x, float z, float h = 1.3f)
        {
            m.Lathe(new Vector3(x, 0f, z), 12, clay, Look.Plain, 0.12f, 0f, 0.17f, 0.28f, 0.15f, 0.28f, 0.14f, 0.24f, 0f, 0.24f);
            for (int i = 0; i < 16; i++)
            {
                float a = i * 2.4f, tall = h * R(0.6f, 1f), lean = R(0.12f, 0.42f);
                Vector3 foot = new(x, 0.24f, z), bend = new(x + Mathf.Sin(a) * lean * 0.45f, 0.24f + (tall - 0.24f) * 0.72f, z + Mathf.Cos(a) * lean * 0.45f), tip = new(x + Mathf.Sin(a) * lean, tall, z + Mathf.Cos(a) * lean);
                var c = C(leaf.r * R(0.7f, 1.2f), leaf.g * R(0.75f, 1.15f), leaf.b);
                m.Bar(foot, bend, 0.007f, c);
                var turn = Quaternion.LookRotation(tip - bend);
                m.At(bend, turn, new Vector3(1f, 0.16f, 1f)); m.Ball(new Vector3(0f, 0f, 0.13f), 0.075f, c, 1f, 6); m.Home();
            }
        }

        static void Picture(float x, float y, float w, float h, Color a, Color b, Color frame, Look look = Look.Plain, float z = 0f)
        {
            float at = Back + 0.03f + z;
            m.Box(x, y, at, w + 0.07f, h + 0.07f, 0.03f, frame);
            m.Box(x, y, at + 0.018f, w, h, 0.006f, a, look);
            if (look != Look.Plain) return;
            // Mountains under a sky.
            m.Cut(new Vector3(x, y, at + 0.024f), 0.002f, 0f, b, Look.Plain, -w * 0.49f, -h * 0.48f, -w * 0.3f, h * 0.02f, -w * 0.16f, -h * 0.1f, w * 0.06f, h * 0.3f, w * 0.26f, -h * 0.02f, w * 0.34f, h * 0.06f, w * 0.49f, -h * 0.2f, w * 0.49f, -h * 0.48f);
        }

        static void Board(float x, float y, float w, float h, Color face, float z = 0f, float yaw = 0f, float px = 0f, float pz = 0f)
        {
            // A written board: the print runs from its left edge.
            if (yaw != 0f) m.At(px, 0f, pz, yaw);
            float at = yaw != 0f ? 0.03f : Back + 0.04f + z;
            m.Box(x, y, at, w + 0.08f, h + 0.08f, 0.03f, oak);
            m.Sheet(new Vector3(x + w * 0.5f, y - h * 0.5f, at + 0.02f), Vector3.left * w, Vector3.up * h, face, Look.Plain, 0.5f);
            for (float c = -w * 0.5f + 0.06f; c < w * 0.5f - 0.2f; c += Mathf.Max(0.55f, w / Mathf.Max(1f, Mathf.Round(w / 0.75f))))
                m.Sheet(new Vector3(x - c, y - h * 0.5f + 0.05f, at + 0.024f), Vector3.left * Mathf.Min(0.62f, w - 0.1f), Vector3.up * (h - 0.1f), face, Look.Print, 0.6f, R(0f, 9f));
            m.Home();
        }

        /// <summary>A coat or a jumper on a hanger, seen from the front; x, y: the hook.</summary>
        static void Garment(float x, float y, float z, float yaw, Color c, bool coat)
        {
            float l = coat ? 0.78f : 0.6f;
            m.At(x, y, z, yaw);
            m.Cut(Vector3.zero, coat ? 0.045f : 0.025f, coat ? 0.05f : 0.03f, c, Look.Cloth, -0.08f, -0.05f, -0.2f, -0.1f, -0.33f, -0.46f, -0.29f, -0.62f, -0.21f, -0.6f, -0.2f, -0.34f, -0.22f, -l, 0.22f, -l, 0.2f, -0.34f, 0.21f, -0.6f, 0.29f, -0.62f, 0.33f, -0.46f, 0.2f, -0.1f, 0.08f, -0.05f);
            if (coat) { m.Box(0f, -0.45f, 0.1f, 0.014f, 0.62f, 0.01f, steel); m.Lathe(new Vector3(0f, -0.09f, 0.01f), 10, c, Look.Cloth, 0.1f, 0f, 0.085f, 0.09f, 0.06f, 0.1f); m.Box(0f, -0.3f, 0.085f, 0.36f, 0.05f, 0.04f, C(c.r * 0.5f, c.g * 0.5f, c.b * 0.5f), Look.Cloth); }
            m.Bar(new Vector3(0f, -0.05f, 0f), new Vector3(0f, 0.02f, 0f), 0.005f, steel);
            m.Home();
        }

        static void Rail(float x, float z, float w, float yaw, bool coats, float h = 1.5f)
        {
            m.At(x, 0f, z, yaw);
            foreach (float s in new[] { -1f, 1f }) { m.Post(s * w * 0.5f, 0f, 0f, 0.016f, h, steel, Look.Shiny, 7); m.Box(s * w * 0.5f, 0.02f, 0f, 0.05f, 0.04f, 0.5f, steel, Look.Shiny); }
            m.Bar(new Vector3(-w * 0.5f, h, 0f), new Vector3(w * 0.5f, h, 0f), 0.014f, steel, Look.Shiny);
            m.Home();
            var turn = Quaternion.Euler(0f, yaw, 0f);
            for (float at = -w * 0.5f + 0.12f; at < w * 0.5f - 0.06f; at += coats ? 0.16f : 0.11f)
            {
                var p = new Vector3(x, 0f, z) + turn * new Vector3(at, 0f, 0f);
                Garment(p.x, h - 0.02f, p.z, yaw + 72f, Any(), coats);
            }
        }

        static void Screen(float x, float y, float z, float w, float h, Color c, bool print = true, float yaw = 0f)
        {
            m.At(x, y, z, yaw);
            m.Box(0f, 0f, 0f, w + 0.04f, h + 0.04f, 0.04f, dark, Look.Shiny);
            m.Sheet(new Vector3(w * 0.5f, -h * 0.5f, 0.022f), Vector3.left * w, Vector3.up * h, new Color(c.r, c.g, c.b, 1.1f), print ? Look.Print : Look.Plain, 0.5f);
            m.Home();
        }

        static void Desk(float x, float z, float yaw, float w, Color wood)
        {
            Counter(x, z, w, 0.65f, 0.74f, wood, Look.Planks, C(wood.r * 1.15f, wood.g * 1.15f, wood.b * 1.15f), yaw);
            var t = Quaternion.Euler(0f, yaw, 0f); var p = new Vector3(x, 0f, z) + t * new Vector3(-w * 0.22f, 0f, -0.1f);
            m.Post(p.x, 0.76f, p.z, 0.02f, 0.14f, dark); Screen(p.x, 1.05f, p.z, 0.5f, 0.3f, C(0.3f, 0.55f, 0.8f), true, yaw + 180f);
            var q = new Vector3(x, 0f, z) + t * new Vector3(w * 0.25f, 0f, 0f);
            for (int i = 0; i < 3; i++) m.Box(q.x, 0.785f + i * 0.02f, q.z, 0.22f, 0.018f, 0.3f, i == 1 ? C(0.4f, 0.6f, 0.8f) : white);
        }

        static void Bed(float x, float z, float yaw, float w, Color cover, float y = 0f, bool head = true)
        {
            m.At(x, y, z, yaw);
            m.Box(0f, 0.2f, 0f, w + 0.06f, 0.22f, 2.02f, oak, Look.Planks);
            m.Box(0f, 0.38f, 0f, w, 0.18f, 1.96f, white, Look.Cloth);
            m.Box(0f, 0.475f, 0.22f, w + 0.05f, 0.09f, 1.5f, cover, Look.Cloth); m.Box(0f, 0.52f, -0.42f, w + 0.05f, 0.05f, 0.28f, white, Look.Cloth);
            int n = w > 1.2f ? 2 : 1;
            for (int i = 0; i < n; i++) { float at = n == 1 ? 0f : (i - 0.5f) * w * 0.5f; m.At(new Vector3(x, y, z) + Quaternion.Euler(0f, yaw, 0f) * new Vector3(at, 0.54f, -0.76f), Quaternion.Euler(0f, yaw, 0f), new Vector3(1f, 0.34f, 0.62f)); m.Ball(Vector3.zero, w / n * 0.42f, white); }
            m.At(x, y, z, yaw);
            if (head) m.Box(0f, 0.62f, -1.03f, w + 0.14f, 0.85f, 0.07f, walnut, Look.Planks);
            m.Home();
        }

        static void SkiPair(float x, float z, float yaw, Color c, float lean = 9f, float h = 1.72f, float y = 0.02f)
        {
            foreach (float s in new[] { -0.055f, 0.055f })
            {
                m.At(new Vector3(x, y, z) + Quaternion.Euler(0f, yaw, 0f) * new Vector3(s, 0f, 0f), Quaternion.Euler(0f, yaw, 0f) * Quaternion.Euler(-lean, 0f, 0f), Vector3.one);
                m.Cut(Vector3.zero, 0.007f, 0.002f, c, Look.Shiny, -0.045f, 0.02f, -0.034f, h * 0.45f, -0.048f, h * 0.9f, -0.025f, h * 0.985f, 0f, h, 0.025f, h * 0.985f, 0.048f, h * 0.9f, 0.034f, h * 0.45f, 0.045f, 0.02f);
                m.Box(0f, h * 0.7f, 0.011f, 0.05f, h * 0.16f, 0.004f, c.r + c.g + c.b > 1.5f ? dark : white);
                m.Box(0f, h * 0.43f, 0.035f, 0.06f, 0.06f, 0.06f, dark); m.Box(0f, h * 0.28f, 0.04f, 0.065f, 0.1f, 0.07f, dark);
            }
            m.Home();
        }

        static void SnowBoard(float x, float z, float yaw, Color c, float lean = 9f, float y = 0.02f)
        {
            m.At(new Vector3(x, y, z), Quaternion.Euler(0f, yaw, 0f) * Quaternion.Euler(-lean, 0f, 0f), Vector3.one);
            m.Cut(Vector3.zero, 0.007f, 0.002f, c, Look.Shiny, -0.07f, 0.02f, -0.135f, 0.14f, -0.12f, 0.77f, -0.135f, 1.4f, -0.07f, 1.52f, 0f, 1.55f, 0.07f, 1.52f, 0.135f, 1.4f, 0.12f, 0.77f, 0.135f, 0.14f, 0.07f, 0.02f, 0f, 0f);
            m.Cut(new Vector3(0f, 0f, 0.011f), 0.002f, 0f, Any(), Look.Plain, -0.11f, 0.9f, 0.02f, 1.35f, 0.1f, 1.1f, -0.02f, 0.6f);
            foreach (float b in new[] { 0.5f, 1.02f }) { m.Box(0f, b, 0.03f, 0.2f, 0.1f, 0.05f, dark); m.Box(0f, b + 0.07f, 0.09f, 0.17f, 0.03f, 0.14f, dark); }
            m.Home();
        }

        static void Fireplace(float x, float z, float yaw, Color stone)
        {
            m.At(x, 0f, z, yaw);
            foreach (float s in new[] { -0.62f, 0.62f }) m.Box(s, 0.6f, 0.2f, 0.3f, 1.2f, 0.4f, stone, Look.Stone);
            m.Box(0f, 1.05f, 0.2f, 1.0f, 0.32f, 0.4f, stone, Look.Stone); m.Box(0f, 1.26f, 0.22f, 1.75f, 0.09f, 0.5f, walnut, Look.Planks);
            m.Box(0f, (H + 1.3f) * 0.5f, 0.15f, 1.1f, H - 1.3f, 0.3f, stone, Look.Stone); m.Box(0f, 0.45f, 0.02f, 0.94f, 0.9f, 0.03f, C(0.05f, 0.04f, 0.04f));
            Flames(0f, 0.06f, 0.18f, 0.3f);
            m.Lamp(0f, 0.5f, 0.5f, new Color(1f, 0.45f, 0.14f) * 1.2f);
            m.Home();
        }

        static void Flames(float x, float y, float z, float s)
        {
            foreach (float a in new[] { -0.5f, 0.5f }) m.Bar(new Vector3(x - s, y + 0.03f, z + a * 0.1f), new Vector3(x + s, y + 0.07f, z - a * 0.1f), 0.04f, walnut);
            for (int i = 0; i < 7; i++)
            {
                float at = (i - 3) * s * 0.27f, h = s * (1.5f - Mathf.Abs(i - 3) * 0.28f) * R(0.8f, 1.15f);
                m.Lathe(new Vector3(x + at, y + 0.05f, z + R(-0.04f, 0.05f)), 7, new Color(1f, i % 2 == 0 ? 0.5f : 0.68f, 0.14f, 2.6f), Look.Plain, s * 0.07f, 0f, s * 0.14f, h * 0.25f, s * 0.06f, h * 0.65f, 0f, h);
            }
        }

        static void Rug(float x, float z, float w, float d, Color a, Color b) { m.Box(x, 0.008f, z, w, 0.016f, d, a, Look.Cloth); m.Box(x, 0.018f, z, w - 0.3f, 0.006f, d - 0.3f, b, Look.Cloth); m.Box(x, 0.023f, z, w - 0.5f, 0.006f, d - 0.5f, a, Look.Cloth); }

        static void Standing(float x, float z, float yaw, int look) => people.Add((new Vector3(x, 0f, z), yaw, look, 0));
        /// <summary>Seated with the feet here, facing the given way.</summary>
        static void Seated(float x, float z, float yaw, int look) => people.Add((new Vector3(x, 0f, z), yaw, look, 1));
    }
}
