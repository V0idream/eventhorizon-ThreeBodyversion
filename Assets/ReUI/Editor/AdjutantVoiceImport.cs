using UnityEditor;
using UnityEngine;

namespace ReUI.Editor
{
    public sealed class AdjutantVoiceImport : AssetPostprocessor
    {
        private void OnPreprocessAudio()
        {
            if (!assetPath.StartsWith("Assets/Resources/UI/Adjutant/Voice/")) return;
            var importer = (AudioImporter)assetImporter;
            importer.forceToMono = true; importer.loadInBackground = false;
            var settings = importer.defaultSampleSettings;
            settings.loadType = AudioClipLoadType.DecompressOnLoad;
            settings.compressionFormat = AudioCompressionFormat.Vorbis;
            settings.quality = .75f;
            settings.sampleRateSetting = AudioSampleRateSetting.PreserveSampleRate;
            importer.defaultSampleSettings = settings;
        }
    }
}
