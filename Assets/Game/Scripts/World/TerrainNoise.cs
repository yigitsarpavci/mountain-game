using UnityEngine;

namespace Mountain
{
    /// <summary>
    /// Deterministic alpine terrain noise and shaping primitives shared by the playable mountains,
    /// the heli-ski massif, and the surrounding distant ranges. Zero allocations so they stay safe
    /// inside hot height-query paths.
    /// </summary>
    public static class TerrainNoise
    {
        // Rotation matrix (cos 37 deg, sin 37 deg) breaks axis-aligned Perlin grid artifacts across octaves.
        const float RotC = 0.7986355f, RotS = 0.6018150f;

        /// <summary>Smooth 0..1 Hermite curve.</summary>
        public static float Smooth01(float t)
        {
            t = Mathf.Clamp01(t);
            return t * t * (3f - 2f * t);
        }

        /// <summary>Signed Perlin noise in roughly [-1, 1].</summary>
        public static float SNoise(float x, float z) => Mathf.PerlinNoise(x, z) * 2f - 1f;

        /// <summary>Rotated fractal Brownian motion in roughly [-1, 1].</summary>
        public static float Fbm(float x, float z, int octaves, float lacunarity = 2.04f, float gain = 0.5f)
        {
            float sum = 0f, amp = 0.5f, norm = 0f;
            for (int i = 0; i < octaves; i++)
            {
                sum += (Mathf.PerlinNoise(x, z) * 2f - 1f) * amp;
                norm += amp;
                float nx = (x * RotC - z * RotS) * lacunarity + 17.3f;
                float nz = (x * RotS + z * RotC) * lacunarity + 31.7f;
                x = nx;
                z = nz;
                amp *= gain;
            }
            return norm > 0f ? sum / norm : 0f;
        }

        /// <summary>
        /// Ridged multifractal noise in [0, 1]: folds each octave into sharp alpine crests and
        /// weights finer octaves by the height of coarser ones (so ridges carry sharp secondary
        /// arêtes while valleys stay broad and carved).
        /// </summary>
        public static float Ridged(float x, float z, int octaves, float sharpness = 2f, float lacunarity = 2.07f, float gain = 0.52f)
        {
            float sum = 0f, amp = 0.5f, norm = 0f, weight = 1f;
            for (int i = 0; i < octaves; i++)
            {
                float n = 1f - Mathf.Abs(Mathf.PerlinNoise(x, z) * 2f - 1f);
                n = sharpness == 2f ? n * n : Mathf.Pow(Mathf.Max(0f, n), sharpness);
                n *= weight;
                weight = Mathf.Clamp01(n * 2.0f);
                sum += n * amp;
                norm += amp;
                float nx = (x * RotC - z * RotS) * lacunarity + 13.7f;
                float nz = (x * RotS + z * RotC) * lacunarity + 29.1f;
                x = nx;
                z = nz;
                amp *= gain;
            }
            return norm > 0f ? Mathf.Clamp01(sum / norm) : 0f;
        }

        /// <summary>
        /// Domain-warped ridged multifractal in [0, 1]. Warping curves ridge lines and couloirs
        /// organically, avoiding straight grid-aligned crests.
        /// </summary>
        public static float WarpedRidged(float x, float z, float scale, int octaves, float warpStrength = 0.55f,
                                         float warpScale = 0.45f, float seed = 0f)
        {
            float sx = x * scale + seed * 11.3f;
            float sz = z * scale + seed * 23.7f;
            float wx = (Mathf.PerlinNoise(sx * warpScale + 5.1f, sz * warpScale + 9.4f) - 0.5f) * 2f * warpStrength;
            float wz = (Mathf.PerlinNoise(sx * warpScale + 61.7f, sz * warpScale + 2.8f) - 0.5f) * 2f * warpStrength;
            return Ridged(sx + wx, sz + wz, octaves);
        }

        /// <summary>
        /// Simple analytical erosion-like shaping: carves V/U-shaped gullies along the lower troughs
        /// of a ridged heightfield and broadens scree/valley floors while keeping upper peaks sharp.
        /// </summary>
        public static float ErosionShape(float ridge01, float gully01)
        {
            // Sharp peak summits (convex power) blended with widened glacial trough floors.
            float peak = ridge01 * ridge01 * (1.35f - 0.35f * ridge01);
            float carved = peak - (1f - ridge01) * gully01 * 0.28f;
            return Mathf.Max(0f, carved);
        }

        /// <summary>
        /// Terraced rock-band step function: creates subtle horizontal geological strata / cliff
        /// ledges on steep alpine faces without introducing vertical spikes.
        /// </summary>
        public static float StrataBand(float height, float x, float z, float spacing = 22f)
        {
            // Gentle geological dip & fold so strata bands tilt naturally across a mountain face.
            float dip = (x * 0.025f - z * 0.018f) + SNoise(x * 0.004f + 4.2f, z * 0.004f + 19.6f) * 9f;
            float phase = (height + dip) / spacing;
            float f = phase - Mathf.Floor(phase);
            // Smooth stepped shelf: steeper riser around f = 0.5, gentler ledge elsewhere.
            return Mathf.Sin(f * Mathf.PI * 2f) * 0.5f + Mathf.Sin(f * Mathf.PI * 4f) * 0.14f;
        }
    }
}
