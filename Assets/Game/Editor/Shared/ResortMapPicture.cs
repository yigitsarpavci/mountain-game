using System.IO;
using UnityEditor;
using UnityEngine;

namespace Mountain.EditorTools
{
    /// <summary>
    /// Draws the piste map's picture ahead of time. At a size that stays sharp close up it takes seconds
    /// to draw, which nobody should wait for on pressing M. Made again with every build of the map.
    /// </summary>
    public static class ResortMapPicture
    {
        public const string Path = "Assets/Game/UI/Resources/" + MapView.PictureName + ".png";
        const int Height = 1800;

        [MenuItem("Mountain/Draw Piste Map")]
        public static void Draw()
        {
            int width = Mathf.RoundToInt(Height * MapData.Aspect);
            var picture = new Texture2D(width, Height, TextureFormat.RGB24, false);
            picture.SetPixels32(MapData.Paint32(width, Height, MapCatalog.Build().LiftTowerWorldPoints));
            File.WriteAllBytes(Path, picture.EncodeToPNG());
            Object.DestroyImmediate(picture);
            AssetDatabase.ImportAsset(Path, ImportAssetOptions.ForceSynchronousImport);
            if (AssetImporter.GetAtPath(Path) is not TextureImporter importer) return;
            importer.npotScale = TextureImporterNPOTScale.None;
            importer.maxTextureSize = 4096;
            importer.mipmapEnabled = true;
            importer.filterMode = FilterMode.Trilinear;
            importer.anisoLevel = 4;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.alphaSource = TextureImporterAlphaSource.None;
            importer.textureCompression = TextureImporterCompression.CompressedHQ;
            importer.SaveAndReimport();
        }
    }
}
