using UnityEditor;
using UnityEngine;

namespace Mountain.EditorTools
{
    /// <summary>How the recorded sounds are packed: short strokes ready in memory, long loops kept compressed.</summary>
    public class SoundImport : AssetPostprocessor
    {
        void OnPreprocessAudio()
        {
            if (!assetPath.StartsWith("Assets/Game/Audio/")) return;
            var importer = (AudioImporter)assetImporter;
            var file = new System.IO.FileInfo(assetPath);
            bool brief = file.Exists && file.Length < 400_000;
            var settings = importer.defaultSampleSettings;
            settings.loadType = brief ? AudioClipLoadType.DecompressOnLoad : AudioClipLoadType.CompressedInMemory;
            settings.compressionFormat = AudioCompressionFormat.Vorbis;
            settings.quality = 0.72f;
            settings.preloadAudioData = true;
            importer.defaultSampleSettings = settings;
        }
    }
}
