using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Mountain.EditorTools
{
    /// <summary>What a bright sun does to a camera: glare and lens flare.</summary>
    static class SunBuilder
    {
        static LensFlareDataElementSRP Glow(Color tint, float intensity, float size, float position, float falloff = 1f) => new()
        {
            visible = true,
            flareType = SRPLensFlareType.Circle,
            blendMode = SRPLensFlareBlendMode.Additive,
            tint = tint,
            localIntensity = intensity,
            uniformScale = size,
            position = position,
            fallOff = falloff,
            edgeOffset = 0.9f,
            count = 1
        };

        static LensFlareDataElementSRP Ghost(Color tint, float intensity, float size, float position)
        {
            var ghost = Glow(tint, intensity, size, position, 0.35f);
            ghost.flareType = SRPLensFlareType.Polygon;
            ghost.sideCount = 7;
            ghost.edgeOffset = 0.12f;
            return ghost;
        }

        public static LensFlareComponentSRP Build(string folder, Light sun)
        {
            string path = $"{folder}/SunFlare.asset";
            AssetDatabase.DeleteAsset(path);
            var data = ScriptableObject.CreateInstance<LensFlareDataSRP>();
            data.elements = new[]
            {
                Glow(new Color(1f, 0.94f, 0.8f), 0.55f, 2.6f, 0f, 1f),      // glare round the disc
                Glow(new Color(1f, 0.8f, 0.55f), 0.16f, 8f, 0f, 1f),        // wide warm haze
                Ghost(new Color(0.55f, 0.75f, 1f), 0.09f, 0.5f, 0.55f),
                Ghost(new Color(1f, 0.7f, 0.45f), 0.07f, 0.9f, 0.9f),
                Ghost(new Color(0.65f, 1f, 0.8f), 0.05f, 0.3f, 1.25f),
                Ghost(new Color(0.75f, 0.6f, 1f), 0.05f, 1.5f, 1.65f)
            };
            AssetDatabase.CreateAsset(data, path);

            var flare = sun.gameObject.AddComponent<LensFlareComponentSRP>();
            flare.lensFlareData = data;
            flare.intensity = 1f;
            flare.scale = 1f;
            flare.useOcclusion = true;
            flare.occlusionRadius = 0.12f;
            return flare;
        }
    }
}
