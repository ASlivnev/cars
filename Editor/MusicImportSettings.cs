using UnityEditor;
using UnityEngine;

// Музыка (папки .../Music/) - длинные треки: стримим с диска и жмём в Vorbis, а не распаковываем
// целиком в память при загрузке, как Unity делает со звуками по умолчанию.
class MusicImportSettings : AssetPostprocessor
{
    void OnPreprocessAudio()
    {
        if(!assetPath.Contains("/Music/")) return;

        var importer = (AudioImporter)assetImporter;
        AudioImporterSampleSettings settings = importer.defaultSampleSettings;
        settings.loadType = AudioClipLoadType.Streaming;
        settings.compressionFormat = AudioCompressionFormat.Vorbis;
        settings.quality = 0.7f;
        importer.defaultSampleSettings = settings;
        importer.loadInBackground = true;
    }
}
