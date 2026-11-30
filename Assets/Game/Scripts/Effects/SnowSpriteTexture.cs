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

        static float SmoothStep(float a, float b, float x)
        {
            float t = Mathf.Clamp01((x - a) / (b - a));
            return t * t * (3f - 2f * t);
        }
    }
}
