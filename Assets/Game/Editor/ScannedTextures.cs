using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace Mountain.EditorTools
{
    /// <summary>
    /// Lays the scanned Poly Haven texture sets (CC0, see Textures/Scanned/LICENSE.md) onto
    /// materials by what they are made of. The shaders take them as a detail around the
    /// material's own colour and gloss, so the builders' colours and runtime dyes still rule.
    /// </summary>
    public static class ScannedTextures
    {
        const string Root = "Assets/Game/Textures/Scanned";
        const string Keyword = "_SCANNED";

        struct Set
        {
            public Texture2D albedo, normal, rough;
            public Vector4 albedoMean;      // linear
            public float roughMean;
        }

        static readonly Dictionary<string, Set> loaded = new();
        static float[] toLinear;

        /// <summary>Which scanned set a material takes, by its name, and how big one tile of it is (m); null for none.</summary>
        public static (string set, float tile, float strength)? KindFor(string materialName)
        {
            string n = materialName.ToLowerInvariant();
            bool Has(params string[] parts)
            {
                foreach (var part in parts)
                    if (n.Contains(part)) return true;
                return false;
            }

            if (Has("bark")) return ("pine_bark", 1.2f, 1f);
            if (Has("roof", "shingle")) return ("roof_slates_02", 2f, 1f);
            // "Stone" on its own is the scattered rocks and boulders (WorldBuilder.BuildRocks).
            if (n == "stone" || Has("rock", "boulder", "cliff")) return ("rock_face", 4f, 1f);
            if (Has("stone", "footing")) return ("rustic_stone_wall", 2.5f, 1f);
            if (Has("wood", "plank", "beam", "timber", "boards")) return ("weathered_planks", 2f, 1f);
            if (Has("steel", "metal") || n.EndsWith("iron")) return ("metal_plate", 1.5f, 0.7f);
            if (Has("render", "plaster") || n.EndsWith("wall")) return ("grey_plaster", 3f, 0.85f);
            return null;
        }

        /// <summary>
        /// Gives a Mountain/Surface material the scanned set its name calls for. Returns whether
        /// it got one; any other material, or one no set fits, is left as it is.
        /// </summary>
        public static bool Apply(Material material)
        {
            if (!material || !material.shader || material.shader.name != "Mountain/Surface") return false;
            var kind = KindFor(material.name);
            if (kind == null) return false;
            return Put(material, kind.Value.set, kind.Value.tile, kind.Value.strength);
        }

        /// <summary>Gives the Mountain/Snow material the scanned snow (an extra near octave, desktop only).</summary>
        public static bool ApplySnow(Material material)
        {
            if (!material || !material.shader || material.shader.name != "Mountain/Snow") return false;
            return Put(material, "snow_02", 2.5f, 1f);
        }

        static bool Put(Material material, string setName, float tile, float strength)
        {
            if (!TryLoad(setName, out var set)) return false;
            material.SetTexture("_ScanAlbedo", set.albedo);
            material.SetTexture("_ScanNormal", set.normal);
            material.SetTexture("_ScanRough", set.rough);
            material.SetFloat("_ScanScale", tile);
            material.SetFloat("_ScanStrength", strength);
            // A vector, not a colour: colours are turned to linear on the way to the shader, and
            // this one is linear already.
            material.SetVector("_ScanAlbedoMean", set.albedoMean);
            material.SetFloat("_ScanRoughMean", set.roughMean);
            material.SetFloat("_Scanned", 1f);
            material.EnableKeyword(Keyword);
            EditorUtility.SetDirty(material);
            return true;
        }

        static bool TryLoad(string setName, out Set set)
        {
            if (loaded.TryGetValue(setName, out set) && set.albedo && set.normal && set.rough) return true;
            string folder = $"{Root}/{setName}/{setName}";
            string albedoPath = folder + "_albedo.jpg", normalPath = folder + "_normal.jpg", roughPath = folder + "_rough.jpg";
            Import(albedoPath, TextureImporterType.Default, true);
            Import(normalPath, TextureImporterType.NormalMap, false);
            Import(roughPath, TextureImporterType.Default, false);
            set = new Set
            {
                albedo = AssetDatabase.LoadAssetAtPath<Texture2D>(albedoPath),
                normal = AssetDatabase.LoadAssetAtPath<Texture2D>(normalPath),
                rough = AssetDatabase.LoadAssetAtPath<Texture2D>(roughPath)
            };
            if (!set.albedo || !set.normal || !set.rough)
            {
                Debug.LogWarning($"Scanned set {setName} is incomplete under {Root}: left off.");
                return false;
            }
            var albedo = Mean(albedoPath, true);
            set.albedoMean = new Vector4(albedo.x, albedo.y, albedo.z, 1f);
            set.roughMean = Mean(roughPath, false).x;
            loaded[setName] = set;
            return true;
        }

        /// <summary>Import settings for a scanned map: repeating, mipmapped, 1K, normal-quality compression.</summary>
        static void Import(string path, TextureImporterType type, bool colour)
        {
            if (AssetImporter.GetAtPath(path) is not TextureImporter importer) return;
            bool changed = false;
            if (importer.textureType != type) { importer.textureType = type; changed = true; }
            bool srgb = type == TextureImporterType.Default && colour;
            if (importer.sRGBTexture != srgb) { importer.sRGBTexture = srgb; changed = true; }
            if (!importer.mipmapEnabled) { importer.mipmapEnabled = true; changed = true; }
            if (importer.anisoLevel != 4) { importer.anisoLevel = 4; changed = true; }
            if (importer.maxTextureSize != 1024) { importer.maxTextureSize = 1024; changed = true; }
            if (importer.textureCompression != TextureImporterCompression.Compressed)
            {
                importer.textureCompression = TextureImporterCompression.Compressed;
                changed = true;
            }
            if (importer.wrapMode != TextureWrapMode.Repeat) { importer.wrapMode = TextureWrapMode.Repeat; changed = true; }
            if (importer.filterMode != FilterMode.Trilinear) { importer.filterMode = FilterMode.Trilinear; changed = true; }
            if (changed) importer.SaveAndReimport();
        }

        /// <summary>
        /// The average of an image straight from its file (the imported texture is not readable),
        /// in linear values: what the shader sees after the sRGB read, for colour maps.
        /// </summary>
        static Vector3 Mean(string path, bool srgb)
        {
            if (toLinear == null)
            {
                toLinear = new float[256];
                for (int i = 0; i < 256; i++) toLinear[i] = Mathf.GammaToLinearSpace(i / 255f);
            }
            var image = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            try
            {
                if (!File.Exists(path) || !image.LoadImage(File.ReadAllBytes(path))) return new Vector3(0.5f, 0.5f, 0.5f);
                var pixels = image.GetPixels32();
                double r = 0, g = 0, b = 0;
                long count = 0;
                for (int i = 0; i < pixels.Length; i += 3)      // every third pixel is plenty
                {
                    var p = pixels[i];
                    if (srgb) { r += toLinear[p.r]; g += toLinear[p.g]; b += toLinear[p.b]; }
                    else { r += p.r / 255.0; g += p.g / 255.0; b += p.b / 255.0; }
                    count++;
                }
                if (count == 0) return new Vector3(0.5f, 0.5f, 0.5f);
                return new Vector3((float)(r / count), (float)(g / count), (float)(b / count));
            }
            finally
            {
                Object.DestroyImmediate(image);
            }
        }
    }
}
