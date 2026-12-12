using UnityEngine;

namespace Mountain
{
    /// <summary>
    /// How thickly wooded a spot of the mountain is, 0 (open snow) to 1 (the heart of a wood).
    /// The world builder plants trees by it and the map paints its forests by it, so the two agree.
    ///
    /// A single smooth noise used to decide this, and its blobs repeated across the whole map at
    /// one size: regular bare patches between regular woods. Real mountain forest follows the
    /// ground: thick in the hollows and gullies where snow and water collect, thin on ridges and
    /// steep faces, breaking up into scattered trees toward the treeline. So this mixes a warped,
    /// several-scale noise (no grid repeats) with how hollow the ground is, its steepness and how
    /// near the treeline it lies.
    /// </summary>
    public static class ForestCover
    {
        /// <summary>A several-scale noise round 0.5, warped and turned at each scale so it never lines up.</summary>
        public static float Patchiness(float x, float z)
        {
            // Bend the coordinates first: the woods' edges wander instead of following noise cells.
            float wx = x + 90f * (Mathf.PerlinNoise(x * 0.0019f + 31.7f, z * 0.0019f + 7.3f) - 0.5f);
            float wz = z + 90f * (Mathf.PerlinNoise(x * 0.0019f + 2.9f, z * 0.0019f + 51.1f) - 0.5f);
            float sum = 0f, weight = 0f, amp = 1f, freq = 0.0031f;
            float c = Mathf.Cos(0.65f), s = Mathf.Sin(0.65f);
            for (int k = 0; k < 4; k++)
            {
                sum += amp * Mathf.PerlinNoise(wx * freq + 17.3f * k + 3.1f, wz * freq + 41.9f * k + 8.7f);
                weight += amp;
                (wx, wz) = (wx * c - wz * s, wx * s + wz * c);
                amp *= 0.52f;
                freq *= 2.07f;
            }
            return sum / weight;
        }

        /// <param name="up">The y of the ground's normal (1 flat).</param>
        /// <param name="hollow">How far the ground lies below its surroundings, m (negative on a ridge).</param>
        /// <param name="treeline">The share of the ground round about that is below the treeline, 0..1.</param>
        public static float Density(float x, float z, float up, float hollow, float treeline)
        {
            if (treeline <= 0f || up < 0.72f) return 0f;
            float n = Patchiness(x, z);
            n += Mathf.Clamp(hollow, -14f, 14f) * 0.009f;       // gullies wooded, ridges bare
            n -= (1f - treeline) * 0.2f;                         // thinning out toward the treeline
            float d = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.42f, 0.62f, n));
            d *= Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.72f, 0.86f, up));   // steep faces hold few trees
            return d * Mathf.Lerp(0.55f, 1f, treeline);
        }

        /// <summary>The density from the mountain itself (heights and treeline sampled round the spot).</summary>
        public static float At(float x, float z)
        {
            var map = MountainShape.Map;
            if (!map.Treeline(x, z)) return 0f;
            float h = MountainShape.Height(x, z), around = 0f, below = 0f;
            for (int k = 0; k < 6; k++)
            {
                float a = k * Mathf.PI / 3f + 0.4f;
                float px = x + Mathf.Cos(a) * 32f, pz = z + Mathf.Sin(a) * 32f;
                around += MountainShape.Height(px, pz);
                if (map.Treeline(x + Mathf.Cos(a) * 55f, z + Mathf.Sin(a) * 55f)) below++;
            }
            return Density(x, z, MountainShape.Normal(x, z).y, around / 6f - h, below / 6f);
        }
    }
}
