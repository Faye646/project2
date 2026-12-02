using UnityEditor;
using UnityEngine;

namespace BianHe.EditorTools
{
    /// <summary>
    /// How the game's sound comes in (Resources/Audio, made by Unity/Tools/make_audio.py from the user's files): the
    /// music compressed (Vorbis, which loops without a gap) and decoded as it plays; the effects, short, decoded once
    /// when loaded, mono, so they start the instant they are asked for.
    /// </summary>
    public class AudioImport : AssetPostprocessor
    {
        // (raised when these settings change, so that what was imported before is imported again with them)
        public override uint GetVersion() => 2;

        void OnPreprocessAudio()
        {
            string path = assetPath.Replace('\\', '/');
            if (!path.Contains("/Resources/Audio/")) return;
            var importer = (AudioImporter)assetImporter;
            var s = importer.defaultSampleSettings;
            if (path.Contains("/Audio/Music/"))
            {
                s.loadType = AudioClipLoadType.CompressedInMemory;
                s.compressionFormat = AudioCompressionFormat.Vorbis;
                s.quality = 1f;   // (the files are already a second generation of the user's mp3s: no more loss than need be)
                importer.forceToMono = false;
            }
            else
            {
                s.loadType = AudioClipLoadType.DecompressOnLoad;
                s.compressionFormat = AudioCompressionFormat.PCM;
                importer.forceToMono = true;
            }
            s.preloadAudioData = true;
            s.sampleRateSetting = AudioSampleRateSetting.PreserveSampleRate;
            importer.defaultSampleSettings = s;
            importer.loadInBackground = false;
        }
    }
}
