// Main-thread adapter for lazily loaded WAV files and packaged audio entries.
using System;
using System.IO;
using UnityEngine;

namespace GameDatabase.Model
{
    internal static class BoundaryWaveClip
    {
        // Unity wants frames per channel, not the number of interleaved values.
        internal static AudioClip Create(byte[] wav, int maxValues, bool allowSurround = false)
        {
            var decoded = BoundaryRiff.Decode(wav, maxValues, allowSurround);
            var clip = AudioClip.Create(string.Empty, decoded.Frames, decoded.Channels, decoded.Hertz, false);
            if (clip == null) throw new InvalidOperationException("Could not allocate AudioClip");
            try
            {
                if (!clip.SetData(decoded.Values, 0)) throw new InvalidDataException("AudioClip.SetData failed");
                return clip;
            }
            catch
            {
                UnityEngine.Object.Destroy(clip);
                throw;
            }
        }
    }
}

