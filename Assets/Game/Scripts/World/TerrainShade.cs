using UnityEngine;

namespace Mountain
{
    /// <summary>
    /// The shade the mountains throw on each other, baked when the map is built: for each
    /// spot, how much of the sunrise, day and sunset sun gets past the ridges, and how much
    /// of the sky it sees. Hands the map to the snow shaders and answers for the rider.
    /// </summary>
    public class TerrainShade : MonoBehaviour
    {
        public Texture2D map;
        public Vector4 rect;        // corner (x, z), one over size

        static TerrainShade active;
        static readonly int MapId = Shader.PropertyToID("_TerrainLight"), RectId = Shader.PropertyToID("_TerrainLightRect");

        void OnEnable()
        {
            active = this;
            Shader.SetGlobalTexture(MapId, map);
            Shader.SetGlobalVector(RectId, map ? rect : Vector4.zero);
        }

        void OnDisable()
        {
            if (active != this) return;
            active = null;
            Shader.SetGlobalVector(RectId, Vector4.zero);
        }

        /// <summary>How much of the sun reaches a spot past the ridges, 0..1, for an hour mix.</summary>
        public static float SunAt(Vector3 at, Vector4 hour)
        {
            if (!active || !active.map || !active.map.isReadable) return 1f;
            var r = active.rect;
            var c = active.map.GetPixelBilinear((at.x - r.x) * r.z, (at.z - r.y) * r.w);
            float total = hour.x + hour.y + hour.z + hour.w;
            return (c.r * hour.x + c.g * hour.y + c.b * hour.z + hour.w) / Mathf.Max(total, 1e-3f);
        }
    }
}
