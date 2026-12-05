using UnityEngine;

namespace Mountain
{
    /// <summary>
    /// The two patterns the snow shader is made of, drawn in code when the game starts (nothing
    /// heavy to keep in the project): soft wind drifts, and loose snow lying grain by grain.
    /// Each holds height (R), its slope along u and v (G, B) and a brightness per grain (A).
    /// </summary>
    public static class SnowTextures
    {
        public const int DriftSize = 512, GrainSize = 1024;
        static readonly int DriftId = Shader.PropertyToID("_SnowDriftMap"), GrainId = Shader.PropertyToID("_SnowGrainMap");

        static Texture2D drift, grain;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        public static void Provide()
        {
            if (!drift) drift = Pack("Snow Drifts", Drifts(DriftSize), null, DriftSize, 22f, 4);
            if (!grain)
            {
                var height = Grains(GrainSize, out var shade);
                grain = Pack("Snow Grains", height, shade, GrainSize, 9f, 8);
            }
            Shader.SetGlobalTexture(DriftId, drift);
            Shader.SetGlobalTexture(GrainId, grain);
        }

        /// <summary>Smooth noise that wraps round, so the patterns tile without a seam.</summary>
        static void AddNoise(float[] into, int size, int cells, float amount, System.Random random)
        {
            var lattice = new float[cells * cells];
            for (int i = 0; i < lattice.Length; i++) lattice[i] = (float)random.NextDouble();
            for (int y = 0; y < size; y++)
            {
                float fy = y * (float)cells / size;
                int y0 = (int)fy, y1 = (y0 + 1) % cells;
                float ty = fy - y0;
                ty = ty * ty * (3f - 2f * ty);
                for (int x = 0; x < size; x++)
                {
                    float fx = x * (float)cells / size;
                    int x0 = (int)fx, x1 = (x0 + 1) % cells;
                    float tx = fx - x0;
                    tx = tx * tx * (3f - 2f * tx);
                    float low = lattice[y0 * cells + x0] + (lattice[y0 * cells + x1] - lattice[y0 * cells + x0]) * tx;
                    float high = lattice[y1 * cells + x0] + (lattice[y1 * cells + x1] - lattice[y1 * cells + x0]) * tx;
                    into[y * size + x] += (low + (high - low) * ty) * amount;
                }
            }
        }

        public static float[] Drifts(int size)
        {
            var random = new System.Random(11);
            var height = new float[size * size];
            AddNoise(height, size, 4, 0.46f, random);
            AddNoise(height, size, 9, 0.30f, random);
            AddNoise(height, size, 19, 0.16f, random);
            AddNoise(height, size, 43, 0.08f, random);
            return height;
        }

        public static float[] Grains(int size, out float[] shade)
        {
            var random = new System.Random(29);
            var height = new float[size * size];
            shade = new float[size * size];
            for (int i = 0; i < shade.Length; i++) shade[i] = 0.5f;
            AddNoise(height, size, 7, 0.14f, random);
            AddNoise(height, size, 31, 0.09f, random);
            // Crumbs lie on crumbs: fine crystals everywhere, granules over them, a few clods on top.
            Scatter(height, shade, size, 190, 0.92f, 0.55f, 0.95f, 0.13f, random);
            Scatter(height, shade, size, 72, 0.72f, 0.40f, 0.82f, 0.27f, random);
            Scatter(height, shade, size, 26, 0.24f, 0.28f, 0.66f, 0.42f, random);
            return height;
        }

        /// <summary>One size of grain: at most one in each cell, lumpy and rounded.</summary>
        static void Scatter(float[] height, float[] shade, int size, int cells, float chance,
                            float smallest, float largest, float tall, System.Random random)
        {
            var layer = new float[size * size];
            float cell = size / (float)cells;
            for (int cy = 0; cy < cells; cy++)
            for (int cx = 0; cx < cells; cx++)
            {
                if (random.NextDouble() > chance) continue;
                float x = (cx + (float)random.NextDouble()) * cell, y = (cy + (float)random.NextDouble()) * cell;
                float radius = Mathf.Lerp(smallest, largest, (float)random.NextDouble()) * cell;
                float bright = (float)random.NextDouble(), rise = tall * (0.55f + 0.45f * (float)random.NextDouble());
                float turn = (float)random.NextDouble() * Mathf.PI * 2f;
                float squash = 0.7f + 0.6f * (float)random.NextDouble();
                float cos = Mathf.Cos(turn), sin = Mathf.Sin(turn);
                float phase = (float)random.NextDouble() * 6.28f;
                int reach = Mathf.CeilToInt(radius * 1.5f);
                for (int j = -reach; j <= reach; j++)
                for (int i = -reach; i <= reach; i++)
                {
                    float dx = (int)x + i + 0.5f - x, dy = (int)y + j + 0.5f - y;
                    float u = (dx * cos + dy * sin) * squash, v = (-dx * sin + dy * cos) / squash;
                    float away = Mathf.Sqrt(u * u + v * v) / radius;
                    if (away >= 1.3f) continue;
                    away *= 1f + 0.22f * Mathf.Sin(Mathf.Atan2(v, u) * 3f + phase);       // no two round
                    if (away >= 1f) continue;
                    int at = (((int)y + j + size) % size) * size + ((int)x + i + size) % size;
                    float dome = rise * Mathf.Sqrt(1f - away * away);
                    if (dome <= layer[at]) continue;
                    layer[at] = dome;
                    shade[at] = bright;
                }
            }
            for (int i = 0; i < height.Length; i++) height[i] += layer[i];
        }

        static Texture2D Pack(string name, float[] height, float[] shade, int size, float steep, int aniso)
        {
            float low = float.MaxValue, high = float.MinValue;
            foreach (float h in height) { low = Mathf.Min(low, h); high = Mathf.Max(high, h); }
            float span = Mathf.Max(1e-4f, high - low);
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                int at = y * size + x;
                float du = (height[y * size + (x + 1) % size] - height[y * size + (x + size - 1) % size]) * 0.5f;
                float dv = (height[(y + 1) % size * size + x] - height[(y + size - 1) % size * size + x]) * 0.5f;
                pixels[at] = new Color32(Byte((height[at] - low) / span), Byte(0.5f + du * steep), Byte(0.5f + dv * steep),
                                         Byte(shade != null ? shade[at] : (height[at] - low) / span));
            }
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, true, true)
            {
                name = name, wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear,
                anisoLevel = aniso, hideFlags = HideFlags.HideAndDontSave
            };
            texture.SetPixels32(pixels);
            texture.Apply(true, true);
            return texture;
        }

        static byte Byte(float value) => (byte)(Mathf.Clamp01(value) * 255f + 0.5f);
    }
}
