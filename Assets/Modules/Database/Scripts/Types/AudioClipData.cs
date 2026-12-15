using UnityEngine;

namespace GameDatabase.Model
{
    public interface IAudioClipData
    {
        public AudioClip AudioClip { get; }
    }

    public class AudioClipData : IAudioClipData
    {
        public static AudioClipData Empty = new();

        public AudioClip AudioClip { get; }

        public AudioClipData(byte[] data)
        {
            // At most 64 MiB of temporary float data for one lazy WAV. The limit
            // counts all channels; Ogg music follows its existing streaming path.
            const int maxValues = 16 * 1024 * 1024;
            try
            {
                AudioClip = BoundaryWaveClip.Create(data, maxValues, allowSurround: true);
            }
            catch (System.Exception e) when (e is System.IO.InvalidDataException ||
                e is System.ArgumentException || e is System.InvalidOperationException ||
                e is UnityException)
            {
                // Match the existing null-clip fallback and cache it in either loader.
                // A bad optional sound must not discard the rest of a mod.
                Debug.LogWarning("Skipping unsupported mod WAV: " + e.Message);
            }
        }

        private AudioClipData() { }
    }
}
