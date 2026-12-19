using System.Threading.Tasks;
using UnityEditor;
using UnityEngine;

namespace Mountain.EditorTools
{
    /// <summary>
    /// Works out, from the height of the land, where the mountains shade each other: for each
    /// spot, whether the sun at sunrise, by day and at sunset clears the ridges in its way, and
    /// how much of the sky the spot sees. Stored in one picture over the whole map.
    /// </summary>
    static class TerrainLightBaker
    {
        const int Wide = 1536;
        const float SunReach = 3000f, SkyReach = 700f;
        const int SkyDirections = 8;

        public static void Build(string folder)
        {
            var map = MountainShape.Map;
            float spanX = map.MaxX - map.MinX, spanZ = map.MaxZ - map.MinZ;
            int wide = Wide, deep = Mathf.Clamp(Mathf.RoundToInt(Wide * spanZ / spanX), 64, 2048);
            float cellX = spanX / wide, cellZ = spanZ / deep;

            // The land, one height per pixel.
            var heights = new float[wide * deep];
            Parallel.For(0, deep, z =>
            {
                for (int x = 0; x < wide; x++)
                    heights[z * wide + x] = MountainShape.Height(map.MinX + (x + 0.5f) * cellX, map.MinZ + (z + 0.5f) * cellZ);
            });

            float HeightAt(float px, float pz)
            {
                px = Mathf.Clamp(px, 0f, wide - 1.001f);
                pz = Mathf.Clamp(pz, 0f, deep - 1.001f);
                int x0 = (int)px, z0 = (int)pz;
                float tx = px - x0, tz = pz - z0;
                int i = z0 * wide + x0;
                return Mathf.Lerp(Mathf.Lerp(heights[i], heights[i + 1], tx), Mathf.Lerp(heights[i + wide], heights[i + wide + 1], tx), tz);
            }

            // Steepest angle up to the skyline along one compass direction, as a tangent.
            float Skyline(int x, int z, Vector2 direction, float reach)
            {
                float from = heights[z * wide + x] + 1.5f;
                float best = -10f;
                float cell = Mathf.Min(cellX, cellZ);
                for (float d = cell * 1.5f; d < reach; d *= 1.09f)
                {
                    float px = x + direction.x * d / cellX, pz = z + direction.y * d / cellZ;
                    float there;
                    if (px < 0f || pz < 0f || px > wide - 1 || pz > deep - 1)
                    {
                        // Past the map: the great ranges round it, which shade it at dawn and dusk.
                        there = VisualBuilder.FarHeight(map.MinX + (px + 0.5f) * cellX, map.MinZ + (pz + 0.5f) * cellZ);
                        if (there == float.MinValue) { if (d > 600f) break; continue; }
                    }
                    else there = HeightAt(px, pz);
                    best = Mathf.Max(best, (there - from) / d);
                }
                return best;
            }

            // The three suns, as the sky composes them on a clear day.
            var suns = new (Vector2 direction, float elevation)[3];
            var hours = new[] { TimeOfDay.Sunrise, TimeOfDay.Day, TimeOfDay.Sunset };
            for (int h = 0; h < 3; h++)
            {
                var s = SkyState.Compose(hours[h], Weather.Clear);
                var toSun = -(Quaternion.Euler(s.SunElevation, s.SunAzimuth, 0f) * Vector3.forward);
                suns[h] = (new Vector2(toSun.x, toSun.z).normalized, s.SunElevation);
            }
            var sky = new Vector2[SkyDirections];
            for (int k = 0; k < SkyDirections; k++)
            {
                float a = k * Mathf.PI * 2f / SkyDirections;
                sky[k] = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
            }

            var pixels = new Color32[wide * deep];
            Parallel.For(0, deep, z =>
            {
                for (int x = 0; x < wide; x++)
                {
                    var lit = new byte[3];
                    for (int h = 0; h < 3; h++)
                    {
                        float skyline = Mathf.Atan(Skyline(x, z, suns[h].direction, SunReach)) * Mathf.Rad2Deg;
                        // A soft edge, as the sun is a disc and the far ridges are blurred by air.
                        float clear = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(-1.2f, 1.8f, suns[h].elevation - skyline));
                        lit[h] = (byte)Mathf.RoundToInt(clear * 255f);
                    }
                    float seen = 0f;
                    foreach (var d in sky)
                    {
                        float angle = Mathf.Atan(Skyline(x, z, d, SkyReach));
                        seen += 1f - Mathf.Sin(Mathf.Max(0f, angle));
                    }
                    seen /= SkyDirections;
                    pixels[z * wide + x] = new Color32(lit[0], lit[1], lit[2], (byte)Mathf.RoundToInt(Mathf.Clamp01(seen) * 255f));
                }
            });

            var texture = new Texture2D(wide, deep, TextureFormat.RGBA32, true, true)
            {
                name = "TerrainLight", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear
            };
            texture.SetPixels32(pixels);
            texture.Apply(true, false);     // kept readable: the rider's own shade is read from it
            string path = $"{folder}/TerrainLight.asset";
            AssetDatabase.DeleteAsset(path);
            AssetDatabase.CreateAsset(texture, path);

            var holder = new GameObject("Terrain Shade").AddComponent<TerrainShade>();
            holder.map = texture;
            holder.rect = new Vector4(map.MinX, map.MinZ, 1f / spanX, 1f / spanZ);
        }
    }
}
