using UnityEngine;

namespace Mountain
{
    /// <summary>
    /// Procedurally generated soft round snow sprites for spray droplets, snow chunks and
    /// billowing powder clouds. Pure math helpers are exposed for unit tests and Editor reuse.
    /// </summary>
    public static class SnowSpriteTexture
    {
        static Texture2D puff, grain;

        /// <summary>Shared soft billowing powder-cloud sprite, generated once on demand.</summary>
        public static Texture2D Puff => puff ? puff : puff = CreatePuff(64);

        /// <summary>Shared tighter soft round snow-grain sprite, generated once on demand.</summary>
        public static Texture2D Grain => grain ? grain : grain = CreateGrain(64);

        /// <summary>
        /// Soft organic cloud-puff alpha at normalised sprite coordinates nx, ny in [-1, 1].
        /// Strictly reaches 0 before the quad border (r >= 0.96) so billboards never show seams.
        /// </summary>
        public static float PuffAlpha(float nx, float ny)
        {
            float r = Mathf.Sqrt(nx * nx + ny * ny);
            if (r >= 0.96f) return 0f;
            float angle = Mathf.Atan2(ny, nx);
            // Gentle multi-lobe organic edge so overlapping puffs billow instead of looking like discs.
            float wobble = 0.08f * Mathf.Sin(angle * 3f + 0.7f)
                         + 0.05f * Mathf.Cos(angle * 5f - 1.3f)
                         + 0.03f * Mathf.Sin(angle * 7f + 2.1f);
            float effR = Mathf.Clamp01(r / Mathf.Max(0.4f, 0.94f + wobble));
            float core = Mathf.Exp(-effR * effR * 3.1f);
            float rim = 1f - SmoothStep(0.55f, 0.98f, effR);
            return Mathf.Clamp01(core * rim);
        }

        /// <summary>
        /// Crisp yet soft round snow-droplet alpha at normalised coordinates nx, ny in [-1, 1].
        /// Denser core than <see cref="PuffAlpha"/> for fast edge spray and snow chunks.
        /// </summary>
        public static float GrainAlpha(float nx, float ny)
        {
            float r = Mathf.Sqrt(nx * nx + ny * ny);
            if (r >= 0.94f) return 0f;
            float angle = Mathf.Atan2(ny, nx);
            float wobble = 0.045f * Mathf.Sin(angle * 4f + 1.1f) + 0.03f * Mathf.Cos(angle * 3f - 0.5f);
            float effR = Mathf.Clamp01(r / Mathf.Max(0.4f, 0.90f + wobble));
            float body = Mathf.Exp(-effR * effR * 4.2f);
            float rim = 1f - SmoothStep(0.62f, 0.96f, effR);
            return Mathf.Clamp01(Mathf.Pow(body, 0.65f) * rim);
        }

        /// <summary>
        /// Subtle 3D top-to-bottom puff shading in [0.72, 1.0]. Gives soft volume on both the
        /// custom SnowParticle shader and any unlit particle fallback.
        /// </summary>
        public static float PuffShade(float nx, float ny)
        {
            float r2 = Mathf.Clamp01(nx * nx + ny * ny);
            float nz = Mathf.Sqrt(Mathf.Max(0f, 1f - r2));
            // Soft upper-front illumination bias (ny > 0 is top of sprite).
            float lit = Mathf.Clamp01(0.52f + ny * 0.34f + nz * 0.24f - nx * 0.08f);
            return Mathf.Lerp(0.72f, 1f, lit);
        }

        public static Texture2D CreatePuff(int size = 64) => Build("SnowPuff", size, PuffAlpha);

        public static Texture2D CreateGrain(int size = 64) => Build("SnowGrain", size, GrainAlpha);

        static Texture2D Build(string name, int size, System.Func<float, float, float> alphaFn)
        {
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, true)
            {
                name = name,
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };
            var pixels = new Color[size * size];
            float invHalf = 2f / size;
            for (int y = 0; y < size; y++)
            {
                float ny = (y + 0.5f) * invHalf - 1f;
                for (int x = 0; x < size; x++)
                {
                    float nx = (x + 0.5f) * invHalf - 1f;
                    float a = alphaFn(nx, ny);
                    float s = PuffShade(nx, ny);
                    pixels[y * size + x] = new Color(s, s, s, a);
                }
            }
            texture.SetPixels(pixels);
            texture.Apply(true, false);
            return texture;
        }

        static Texture2D flakes;

        /// <summary>
        /// 2x2 sheet of falling-snow shapes: soft round grain, six-armed dendrite star,
        /// hexagonal plate with stubby arms, and a loose clump of wet flakes.
        /// </summary>
        public static Texture2D FlakeAtlas => flakes ? flakes : flakes = CreateFlakeAtlas(128);

        public static Texture2D CreateFlakeAtlas(int size = 128)
        {
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, true)
            {
                name = "SnowFlakeAtlas", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear
            };
            int cell = size / 2;
            var pixels = new Color[size * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                int frame = (x / cell) + 2 * (1 - y / cell);    // texture sheet frames run top-left first
                float nx = ((x % cell) + 0.5f) / cell * 2f - 1f;
                float ny = ((y % cell) + 0.5f) / cell * 2f - 1f;
                float a = FlakeAlpha(frame, nx, ny);
                float s = Mathf.Lerp(0.86f, 1f, Mathf.Clamp01(0.6f + ny * 0.4f));
                pixels[y * size + x] = new Color(s, s, s, a);
            }
            texture.SetPixels(pixels);
            texture.Apply(true, false);
            return texture;
        }

        public static float FlakeAlpha(int frame, float nx, float ny)
        {
            float r = Mathf.Sqrt(nx * nx + ny * ny);
            float ang = Mathf.Atan2(ny, nx);
            switch (frame)
            {
                case 0:     // soft grain with a bright core
                    return Mathf.Clamp01(1f - SmoothStep(0.25f, 0.8f, r)) * 0.9f + (r < 0.25f ? 0.1f : 0f);
                case 1:     // dendrite: six arms with side branches
                {
                    float arm = Arms(ang, r, 0.07f) * (1f - SmoothStep(0.78f, 0.95f, r));
                    float branch = 0f;
                    for (int k = 0; k < 6; k++)
                    {
                        float aa = k * Mathf.PI / 3f;
                        var along = new Vector2(Mathf.Cos(aa), Mathf.Sin(aa));
                        float d = nx * along.x + ny * along.y;
                        if (d < 0.25f || d > 0.75f) continue;
                        float bp = Mathf.Repeat(d, 0.22f);
                        float side = Mathf.Abs(-nx * along.y + ny * along.x);
                        // Branches leave the arm at 60 degrees, shrinking toward the tip.
                        float want = bp * 1.6f;
                        float hit = 1f - SmoothStep(0.025f, 0.055f, Mathf.Abs(side - want));
                        if (side < 0.32f * (1.05f - d)) branch = Mathf.Max(branch, hit);
                    }
                    return Mathf.Clamp01(Mathf.Max(arm, branch) + (r < 0.12f ? 1f : 0f));
                }
                case 2:     // hexagonal plate with stubby arms
                {
                    float hex = HexDistance(nx, ny);
                    float plate = 1f - SmoothStep(0.36f, 0.42f, hex);
                    float ring = 1f - SmoothStep(0.02f, 0.05f, Mathf.Abs(hex - 0.24f));
                    float arms = Arms(ang, r, 0.1f) * (1f - SmoothStep(0.62f, 0.72f, r));
                    return Mathf.Clamp01(plate * (0.7f + 0.3f * ring) + arms * 0.9f);
                }
                default:    // clump: a few overlapping blobs, like wet flakes stuck together
                {
                    float c = 0f;
                    c = Mathf.Max(c, Blob(nx, ny, -0.2f, 0.12f, 0.42f));
                    c = Mathf.Max(c, Blob(nx, ny, 0.25f, 0.2f, 0.34f));
                    c = Mathf.Max(c, Blob(nx, ny, 0.05f, -0.28f, 0.38f));
                    c = Mathf.Max(c, Blob(nx, ny, -0.35f, -0.25f, 0.22f));
                    return c * 0.92f;
                }
            }
        }

        static float Arms(float ang, float r, float width)
        {
            // Distance from the nearest arm line, measured across it.
            float across = Mathf.Abs(Mathf.Sin(Mathf.Repeat(ang + Mathf.PI / 6f, Mathf.PI / 3f) - Mathf.PI / 6f)) * r;
            return 1f - SmoothStep(width * 0.6f, width, across);
        }

        static float HexDistance(float x, float y)
        {
            x = Mathf.Abs(x); y = Mathf.Abs(y);
            return Mathf.Max(x * 0.866f + y * 0.5f, y);
        }

        static float Blob(float x, float y, float cx, float cy, float rad)
        {
            float d = Mathf.Sqrt((x - cx) * (x - cx) + (y - cy) * (y - cy)) / rad;
            return 1f - SmoothStep(0.55f, 1f, d);
        }

        static float SmoothStep(float a, float b, float x)
        {
            float t = Mathf.Clamp01((x - a) / (b - a));
            return t * t * (3f - 2f * t);
        }
    }
}
