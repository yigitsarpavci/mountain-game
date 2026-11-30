using UnityEngine;

namespace Mountain
{
    /// <summary>The wind as it blows just now, for everything that hangs or flaps.</summary>
    public static class Breeze
    {
        /// <summary>Direction and speed, m/s. Set by the weather every frame.</summary>
        public static Vector3 Wind;

        /// <summary>
        /// How strong the wind is at a moment, as a multiple of the weather's speed: a slow
        /// rise and fall, with a harder puff now and then.
        /// </summary>
        public static float Gust(float time)
        {
            float swell = 0.7f + 0.6f * Mathf.PerlinNoise(time * 0.45f, 8.8f);
            float puff = Mathf.Max(0f, Mathf.PerlinNoise(time * 0.19f, 31.4f) - 0.62f) * 1.5f;
            return swell + puff;
        }

        /// <summary>
        /// How a chair or cabin hangs from its grip, in degrees: x tips it along the line, z
        /// across it. Each swings at its own pace; the side wind leans them all over.
        /// </summary>
        /// <param name="across">Wind blowing across the line, m/s (positive = to the right).</param>
        /// <param name="windSpeed">The whole wind, m/s.</param>
        public static Vector2 Swing(float time, int carrier, float across, float windSpeed, float heavy)
        {
            float own = Rhythm.Hash(carrier, 7), phase = own * Mathf.PI * 2f;
            // A pendulum of about four metres goes to and fro in four seconds.
            float rate = 1.55f * (0.94f + 0.12f * Rhythm.Hash(carrier, 17));
            float amount = (0.35f + Mathf.Min(windSpeed, 18f) * 0.13f)
                           * (0.25f + 1.5f * Mathf.PerlinNoise(time * 0.13f, own * 40f)) / heavy;
            float roll = Mathf.Clamp(across * 0.3f / heavy, -4f, 4f) + Mathf.Sin(time * rate + phase) * amount;
            float pitch = Mathf.Sin(time * rate * 1.13f + phase * 2.3f) * amount * 0.4f;
            return new Vector2(pitch, roll);
        }
    }
}
