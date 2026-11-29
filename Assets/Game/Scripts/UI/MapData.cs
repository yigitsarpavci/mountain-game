using UnityEngine;

namespace Mountain
{
    /// <summary>Draws the piste map from the mountain's shape. North (+z) is up.</summary>
    public static class MapData
    {
        /// <summary>Metres from the centre to the edge of the resort map.</summary>
        public static float Extent => MountainShape.HalfSize - 70f;
        public static float MinX => -Extent;
        public static float MaxX => Extent + MountainShape.Map.EastExtra;
        public static float MinZ => -Extent;
        public static float MaxZ => Extent;
        public static float Aspect => (MaxX - MinX) / (MaxZ - MinZ);

        public static Color RunColour(Grade grade) => grade switch
        {
            Grade.Blue => new Color(0.12f, 0.38f, 0.95f),
            Grade.Red => new Color(0.9f, 0.13f, 0.12f),
            Grade.Black => new Color(0.08f, 0.08f, 0.1f),
            Grade.Park => new Color(1f, 0.5f, 0.05f),
            _ => new Color(0.45f, 0.62f, 0.95f)
        };

        /// <summary>World position to map position, 0..1 from the bottom left.</summary>
        public static Vector2 ToMap(Vector3 world) =>
            new(Mathf.InverseLerp(MinX, MaxX, world.x), Mathf.InverseLerp(MinZ, MaxZ, world.z));

        public static Color[] Paint(int size) => Paint(size, size);

        public static Color[] Paint(int width, int height)
        {
            var pixels = new Color[width * height];
            var heights = new float[(width + 1) * (height + 1)];
            float stepX = (MaxX - MinX) / width, stepZ = (MaxZ - MinZ) / height;
            for (int y = 0; y <= height; y++)
            for (int x = 0; x <= width; x++)
                heights[y * (width + 1) + x] = MountainShape.Height(MinX + x * stepX, MinZ + y * stepZ);

            float lowest = float.MaxValue, highest = float.MinValue;
            foreach (float h in heights) { lowest = Mathf.Min(lowest, h); highest = Mathf.Max(highest, h); }

            for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
            {
                float wx = MinX + x * stepX, wz = MinZ + y * stepZ;
                int i = y * (width + 1) + x;
                // Hill shading, lit from the north-west.
                var normal = new Vector3((heights[i] - heights[i + 1]) / stepX, 1f, (heights[i] - heights[i + width + 1]) / stepZ).normalized;
                float light = Mathf.Clamp01(Vector3.Dot(normal, new Vector3(-0.55f, 0.7f, 0.45f).normalized));
                float high = Mathf.InverseLerp(lowest, highest, heights[i]);
                var colour = Color.Lerp(new Color(0.62f, 0.7f, 0.82f), Color.white, high) * Mathf.Lerp(0.62f, 1.08f, light);

                int piste = MountainShape.PisteAt(wx, wz, out float onPiste);
                if (onPiste < 0.05f && MountainShape.Map.Treeline(wx, wz) && MountainShape.LiftCorridor(wx, wz) < 0.05f
                    && Mathf.PerlinNoise(wx * 0.016f + 5.1f, wz * 0.016f + 9.4f) > 0.5f)
                    colour = Color.Lerp(colour, new Color(0.2f, 0.38f, 0.28f), 0.4f);       // forest
                if (piste >= 0 && onPiste > 0.55f)
                    colour = Color.Lerp(colour, RunColour(MountainShape.Pistes[piste].Grade), 0.6f);

                foreach (var lift in MountainShape.Lifts)
                {
                    var ab = lift.Top - lift.Bottom;
                    float length = ab.magnitude;
                    var u = ab / length;
                    float ax = wx - lift.Bottom.x, az = wz - lift.Bottom.y;
                    float forward = ax * u.x + az * u.y;
                    if (forward > 0f && forward < length && Mathf.Abs(ax * u.y - az * u.x) < 4f && forward % 24f < 17f)
                        colour = new Color(0.18f, 0.12f, 0.06f);        // dashed lift line
                }
                if ((new Vector2(wx, wz) - MountainShape.Map.Village).sqrMagnitude < 40f * 40f)
                    colour = Color.Lerp(colour, new Color(0.75f, 0.5f, 0.3f), 0.8f);
                colour.a = 1f;
                pixels[y * width + x] = colour;
            }
            return pixels;
        }
    }
}
