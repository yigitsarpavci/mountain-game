using System.Collections.Generic;
using UnityEngine;

namespace Mountain
{
    /// <summary>
    /// The top sheets sold for skis and boards. Each is painted in code, in metres on the
    /// deck, so a ring stays round and a mountain keeps its shape on a narrow ski as on a
    /// wide board.
    /// </summary>
    public static class GearDesigns
    {
        public enum Pattern { Own, Speed, Sunset, Peaks, Prism, Contours, Flames, Walnut, Carbon, Splash, Wave, Aurora, Camo, Checks }

        public readonly struct Design
        {
            public readonly string name;
            public readonly int price;
            public readonly Pattern pattern;
            public readonly Color main, dark, light;
            public Design(string name, int price, Pattern pattern, Color main, Color dark, Color light)
            {
                this.name = name; this.price = price; this.pattern = pattern; this.main = main; this.dark = dark; this.light = light;
            }
        }

        static Color C(int rgb) => new(((rgb >> 16) & 255) / 255f, ((rgb >> 8) & 255) / 255f, (rgb & 255) / 255f);

        /// <summary>The first is the one the figure comes with.</summary>
        public static readonly Design[] All =
        {
            new("Klasik", 0, Pattern.Own, Color.white, Color.black, Color.white),
            new("Hız Şeridi", 0, Pattern.Speed, C(0x0d47a1), C(0x08101f), C(0xf4f7fb)),
            new("Gün Batımı", 150, Pattern.Sunset, C(0xff6a3d), C(0x2b1055), C(0xffd166)),
            new("Zirveler", 250, Pattern.Peaks, C(0x2f6f9f), C(0x0e2233), C(0xf2f7fa)),
            new("Prizma", 300, Pattern.Prism, C(0x16c2b4), C(0x14213d), C(0xfca311)),
            new("Eş Yükselti", 350, Pattern.Contours, C(0x1d2b24), C(0x0f1712), C(0x9fe870)),
            new("Alev", 450, Pattern.Flames, C(0xe63312), C(0x120807), C(0xffc300)),
            new("Ceviz", 500, Pattern.Walnut, C(0x8a5a33), C(0x4a2c17), C(0xd9b27c)),
            new("Karbon", 600, Pattern.Carbon, C(0x2a2d33), C(0x0b0c0e), C(0xe5383b)),
            new("Boya Sıçraması", 650, Pattern.Splash, C(0xf5f3ee), C(0x1b1b1e), C(0xff2e88)),
            new("Büyük Dalga", 800, Pattern.Wave, C(0x1b4965), C(0x0a1f33), C(0xeef4ed)),
            new("Kutup Işıkları", 1000, Pattern.Aurora, C(0x2ee59d), C(0x050a1f), C(0x8a5cf6)),
            new("Kar Kamuflajı", 1100, Pattern.Camo, C(0xb9c2cb), C(0x49525e), C(0xf4f6f8)),
            new("Altın Damalı", 1500, Pattern.Checks, C(0xd4a017), C(0x111114), C(0xfff1c1))
        };

        static readonly Dictionary<int, Texture2D> painted = new();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Forget() => painted.Clear();

        /// <summary>
        /// A design's sheet, laid out as the builder's own: base (to 0.1 across), steel (to 0.2),
        /// then the print, tail at the bottom and tip at the top. Null for the figure's own.
        /// </summary>
        public static Texture2D Sheet(int index, bool board)
        {
            if (index <= 0 || index >= All.Length) return null;
            int key = index * 2 + (board ? 1 : 0);
            if (painted.TryGetValue(key, out var known) && known) return known;
            const int w = 128, h = 1024;
            var texture = new Texture2D(w, h, TextureFormat.RGBA32, true) { name = $"{All[index].name} {(board ? "board" : "ski")}", wrapMode = TextureWrapMode.Clamp, anisoLevel = 8 };
            var pixels = new Color32[w * h];
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float u = (x + 0.5f) / w, v = (y + 0.5f) / h;
                Color c = u < 0.1f ? new Color(0.05f, 0.05f, 0.06f) : u < 0.2f ? new Color(0.62f, 0.64f, 0.67f)
                        : Colour(All[index], (u - 0.2f) / 0.8f, v, board);
                c.a = 1f;
                pixels[y * w + x] = c;
            }
            texture.SetPixels32(pixels);
            texture.Apply(true, true);
            painted[key] = texture;
            return texture;
        }

        static float Hash(int x, int y) => Rhythm.Hash(x, y);
        static float Noise(float x, float y) => Mathf.PerlinNoise(x + 17.3f, y + 5.9f);
        static float Soft(float edge, float width) => Mathf.Clamp01(0.5f + edge / width);

        /// <summary>The colour at a place on the print: across 0..1, along 0..1 from tail to tip.</summary>
        public static Color Colour(in Design d, float across, float along, bool board)
        {
            float width = board ? 0.28f : 0.12f, length = board ? 1.52f : 1.8f;
            float x = (across - 0.5f) * width, y = (along - 0.5f) * length;      // m from the middle
            float side = Mathf.Abs(across - 0.5f) * 2f;                           // 0 middle, 1 rim
            Color c = d.main;
            switch (d.pattern)
            {
                case Pattern.Speed:
                {
                    float slant = y - x * 1.6f;
                    c = Color.Lerp(d.dark, d.main, Soft(slant + 0.15f, 0.5f));
                    if (Mathf.Abs(slant - 0.3f) < 0.045f) c = d.light;
                    if (Mathf.Abs(slant - 0.4f) < 0.014f || Mathf.Abs(slant - 0.45f) < 0.007f) c = d.light;
                    if (Mathf.Abs(slant + 0.46f) < 0.03f) c = d.light;
                    break;
                }
                case Pattern.Sunset:
                {
                    c = along < 0.5f ? Color.Lerp(d.dark, d.main, along * 2f) : Color.Lerp(d.main, d.light, along * 2f - 1f);
                    float sun = new Vector2(x, y - 0.46f).magnitude, radius = width * 0.36f;
                    if (sun < radius && (y > 0.46f || Mathf.Repeat((y - 0.46f) * 70f, 1f) > 0.32f)) c = new Color(1f, 0.95f, 0.75f);
                    if (y < -0.36f && Mathf.Abs(x) > (-0.36f - y) * 0.02f && Mathf.Repeat(y * 24f, 1f) < 0.2f) c = Color.Lerp(c, d.main, 0.7f);
                    break;
                }
                case Pattern.Peaks:
                {
                    c = Color.Lerp(d.light, d.main, Soft(y - 0.25f, 0.9f));
                    // Three ranges, nearer ones darker, their summits toward the tip.
                    for (int range = 0; range < 3; range++)
                    {
                        float baseY = 0.34f - range * 0.34f;
                        float ridge = baseY + 0.17f - Mathf.Abs(Mathf.Repeat(x / (width * (0.75f - range * 0.1f)) + range * 0.37f, 1f) - 0.5f) * 0.34f
                                      + (Noise(x * 90f, range * 7f) - 0.5f) * 0.035f;
                        if (y > ridge) continue;
                        c = Color.Lerp(d.main, d.dark, 0.25f + range * 0.36f);
                        if (y > ridge - 0.045f - 0.025f * Noise(x * 140f, range)) c = d.light;      // snow on top
                    }
                    break;
                }
                case Pattern.Prism:
                {
                    float cell = board ? 0.13f : 0.09f;
                    float gx = x / cell, gy = y / cell;
                    int ix = Mathf.FloorToInt(gx), iy = Mathf.FloorToInt(gy);
                    bool upper = (gx - ix) + (gy - iy) > 1f;
                    float pick = Hash(ix * 2 + (upper ? 1 : 0), iy);
                    float reach = Mathf.InverseLerp(-0.35f, 0.55f, y + (pick - 0.5f) * 0.5f);
                    c = pick < 0.22f ? d.light : pick < 0.6f ? d.main : Color.Lerp(d.main, d.dark, 0.55f);
                    c = Color.Lerp(d.dark, c, reach);
                    break;
                }
                case Pattern.Contours:
                {
                    float height = Noise(x * 9f, y * 3.4f) * 0.75f + Noise(x * 21f, y * 9f) * 0.25f;
                    float level = height * 17f;
                    float near = Mathf.Abs(level - Mathf.Round(level));
                    c = Color.Lerp(d.dark, d.main, height);
                    if (near < 0.11f) c = Mathf.RoundToInt(level) % 5 == 0 ? d.light : Color.Lerp(d.main, d.light, 0.55f);
                    break;
                }
                case Pattern.Flames:
                {
                    // Tongues licking up from the tail toward the tip.
                    c = d.dark;
                    float lick = Noise(x * 38f, y * 3f) * 0.42f + Noise(x * 80f, y * 8f) * 0.16f;
                    float top = -0.46f + lick + (1f - side) * 0.3f + Mathf.Sin(x * 95f + Noise(0f, y * 5f) * 5f) * 0.09f;
                    if (y < top) c = Color.Lerp(d.main, new Color(0.45f, 0.02f, 0.02f), Soft(y - top + 0.1f, 0.2f));
                    if (y < top - 0.22f) c = Color.Lerp(d.light, d.main, Soft(y - top + 0.34f, 0.24f));
                    if (y < top - 0.5f) c = Color.Lerp(new Color(1f, 0.96f, 0.75f), d.light, Soft(y - top + 0.6f, 0.2f));
                    break;
                }
                case Pattern.Walnut:
                {
                    float wander = Noise(x * 14f, y * 2.2f) * 0.045f + Noise(x * 45f, y * 7f) * 0.008f;
                    float ring = Mathf.Repeat((x + wander) * 74f, 1f);
                    c = Color.Lerp(d.main, d.dark, Mathf.Pow(ring, 3f) * 0.9f + Noise(x * 300f, y * 25f) * 0.25f);
                    float knot = new Vector2(x * 3.2f - 0.03f, y + 0.5f).magnitude;
                    if (knot < 0.09f) c = Color.Lerp(d.dark, c, Mathf.Repeat(knot * 60f, 1f));
                    if (Mathf.Abs(y - 0.28f) < 0.008f || Mathf.Abs(y - 0.31f) < 0.003f) c = d.light;
                    if (side > 0.88f) c = d.light;                                      // a pale rim of ash
                    break;
                }
                case Pattern.Carbon:
                {
                    const float tow = 0.011f;
                    int ix = Mathf.FloorToInt((x + y) / tow), iy = Mathf.FloorToInt((x - y) / tow);
                    bool warp = ((ix + iy) & 1) == 0;
                    float shade = Mathf.Repeat((warp ? x + y : x - y) / tow, 1f);
                    c = Color.Lerp(d.dark, d.main, 0.25f + 0.75f * Mathf.Sin(shade * Mathf.PI) * (warp ? 1f : 0.55f));
                    if (Mathf.Abs(x - width * 0.18f) < width * 0.035f && y > -0.2f) c = d.light;
                    if (Mathf.Abs(x - width * 0.29f) < width * 0.012f && y > -0.05f) c = d.light;
                    break;
                }
                case Pattern.Splash:
                {
                    var inks = new[] { d.light, new Color(0.05f, 0.7f, 0.85f), new Color(1f, 0.78f, 0.05f), d.dark };
                    for (int i = 0; i < 26; i++)
                    {
                        float cx = (Hash(i, 1) - 0.5f) * width, cy = (Hash(i, 2) - 0.5f) * length * 0.95f;
                        float r = 0.012f + Hash(i, 3) * Hash(i, 3) * 0.055f;
                        float dx = x - cx, dy = y - cy, distance = Mathf.Sqrt(dx * dx + dy * dy);
                        float ragged = r * (1f + 0.55f * (Noise(Mathf.Atan2(dy, dx) * 3.5f, i * 3f) - 0.5f));
                        if (distance < ragged) c = inks[i % inks.Length];
                        // Drops flung out beside it.
                        for (int k = 0; k < 4; k++)
                        {
                            float angle = Hash(i, 10 + k) * 6.283f, off = r * (1.5f + Hash(i, 20 + k));
                            if (new Vector2(dx - Mathf.Cos(angle) * off, dy - Mathf.Sin(angle) * off).magnitude < r * 0.17f) c = inks[i % inks.Length];
                        }
                    }
                    break;
                }
                case Pattern.Wave:
                {
                    // Rows of curling crests, each overlapping the one beyond.
                    float r = width * 0.42f;
                    c = d.dark;
                    for (int row = Mathf.CeilToInt((y + r) / (r * 0.62f)); row >= Mathf.FloorToInt((y - r) / (r * 0.62f)); row--)
                    {
                        float cy = row * r * 0.62f, shift = (row & 1) * r;
                        float cx = Mathf.Round((x - shift) / (r * 2f)) * r * 2f + shift;
                        float distance = new Vector2(x - cx, y - cy).magnitude;
                        if (distance >= r) continue;
                        float band = Mathf.Repeat(distance / r * 4.2f, 1f);
                        c = band > 0.72f ? d.light : Color.Lerp(d.dark, d.main, 1f - distance / r * 0.5f);
                        break;
                    }
                    if (y > 0.52f) c = Color.Lerp(c, d.light, Soft(y - 0.66f, 0.25f));
                    break;
                }
                case Pattern.Aurora:
                {
                    c = d.dark;
                    for (int veil = 0; veil < 2; veil++)
                    {
                        float line = (veil == 0 ? -0.12f : 0.3f) + Mathf.Sin(x / width * 4.2f + veil * 2.4f) * 0.09f + (Noise(x * 16f, veil * 9f) - 0.5f) * 0.14f;
                        float above = y - line;
                        float glow = above > 0f ? Mathf.Exp(-above * 6.5f) : Mathf.Exp(above * 38f);
                        float rays = 0.65f + 0.35f * Noise(x * 190f, veil * 31f);
                        c = Color.Lerp(c, Color.Lerp(d.main, d.light, Mathf.Clamp01(above * 3.4f)), glow * rays);
                    }
                    int sx = Mathf.FloorToInt(x * 190f), sy = Mathf.FloorToInt(y * 190f);
                    if (Hash(sx, sy) > 0.982f) c = Color.Lerp(c, Color.white, 0.85f);
                    if (y < -0.58f + Noise(x * 70f, 3f) * 0.12f) c = new Color(0.01f, 0.015f, 0.03f);     // a black treeline
                    break;
                }
                case Pattern.Camo:
                {
                    // Blotches in hard-edged blocks, as a modern snow pattern is.
                    float px = Mathf.Floor(x / 0.012f) * 0.012f, py = Mathf.Floor(y / 0.012f) * 0.012f;
                    float a = Noise(px * 17f, py * 11f), b = Noise(px * 22f + 40f, py * 15f + 11f);
                    c = a > 0.58f ? d.dark : b > 0.52f ? d.light : d.main;
                    if (Mathf.Abs(y + 0.4f) < 0.012f) c = new Color(1f, 0.45f, 0.05f);
                    break;
                }
                case Pattern.Checks:
                {
                    float cell = width / 4f;
                    bool odd = ((Mathf.FloorToInt(x / cell) + Mathf.FloorToInt(y / cell)) & 1) != 0;
                    float fade = Mathf.InverseLerp(-0.05f, 0.42f, Mathf.Abs(y));
                    var gold = Color.Lerp(d.main, d.light, Mathf.Pow(Mathf.Clamp01(Mathf.Sin((x * 2f + y) * 7f)), 6f));
                    c = odd && Hash(Mathf.FloorToInt(x / cell), Mathf.FloorToInt(y / cell)) < fade ? gold : d.dark;
                    float ring = Mathf.Abs(new Vector2(x, y).magnitude - width * 0.3f);
                    if (ring < 0.005f) c = gold;
                    break;
                }
            }
            // A darker rim under the bevel frames every sheet.
            if (side > 0.9f && d.pattern != Pattern.Walnut) c = Color.Lerp(c, d.dark, 0.45f);
            return c * (0.97f + 0.03f * Hash(Mathf.FloorToInt(x * 900f), Mathf.FloorToInt(y * 900f)));
        }

        // ------------------------------------------------------------ owning and choosing

        static string Chosen(bool board) => board ? "mountain.gear.board" : "mountain.gear.ski";
        static string Bought(bool board) => Chosen(board) + ".owned";

        public static int Saved(bool board) => Mathf.Clamp(PlayerPrefs.GetInt(Chosen(board), 0), 0, All.Length - 1);

        public static bool Owns(int index, bool board) => All[index].price == 0 || (PlayerPrefs.GetInt(Bought(board), 0) & (1 << index)) != 0;

        /// <summary>
        /// Takes a design into use, paying for it the first time. False if it cannot be paid
        /// for: then nothing changes.
        /// </summary>
        public static bool Take(int index, bool board)
        {
            if (index < 0 || index >= All.Length) return false;
            if (!Owns(index, board))
            {
                if (!Wallet.Spend(All[index].price)) return false;
                PlayerPrefs.SetInt(Bought(board), PlayerPrefs.GetInt(Bought(board), 0) | (1 << index));
            }
            PlayerPrefs.SetInt(Chosen(board), index);
            PlayerPrefs.Save();
            return true;
        }
    }
}
