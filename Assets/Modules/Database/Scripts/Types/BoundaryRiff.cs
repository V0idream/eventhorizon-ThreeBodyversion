// Independent little-endian RIFF/WAVE reader for lazily loaded mod audio.
using System;
using System.IO;
using System.Runtime.InteropServices;

namespace GameDatabase.Model
{
    internal static class BoundaryRiff
    {
        [StructLayout(LayoutKind.Explicit)]
        private struct FloatBits
        {
            [FieldOffset(0)] internal uint Bits;
            [FieldOffset(0)] internal float Value;
        }

        internal sealed class Pcm
        {
            internal readonly int Channels, Hertz, Frames;
            internal readonly float[] Values;
            internal Pcm(int channels, int hertz, float[] interleaved)
            {
                Channels = channels;
                Hertz = hertz;
                Frames = interleaved.Length / channels;
                Values = interleaved;
            }
        }

        private static int U16(byte[] src, int at)
        {
            return src[at] | (src[at + 1] << 8);
        }

        private static uint U32(byte[] src, int at)
        {
            return (uint)U16(src, at) | ((uint)U16(src, at + 2) << 16);
        }

        private static bool HasTag(byte[] src, int at, string tag)
        {
            for (int j = 0; j < 4; ++j)
                if (src[at+j] != tag[j]) return false;
            return true;
        }

        private static void Require(bool ok, string message)
        {
            if (!ok) throw new InvalidDataException(message);
        }

        // maxValues is an explicit host budget, counting all channels together.
        internal static Pcm Decode(byte[] src, int maxValues, bool allowSurround = false)
        {
            if (src == null) throw new ArgumentNullException(nameof(src));
            if (maxValues < 1) throw new ArgumentOutOfRangeException(nameof(maxValues));
            Require(src.Length >= 12 && HasTag(src, 0, "RIFF") && HasTag(src, 8, "WAVE"), "RIFF/WAVE expected");
            Require(U32(src, 4) == (uint)(src.Length-8), "Unexpected RIFF size");
            int fmt = -1, fmtLength = 0, offset = -1, size = 0;
            for (int at = 12; at < src.Length; )
            {
                Require(src.Length-at >= 8, "Incomplete RIFF chunk header");
                uint length = U32(src, at+4);
                int start = at+8;
                Require(length <= (uint)(src.Length-start), "Incomplete RIFF chunk");
                if (HasTag(src, at, "fmt "))
                {
                    Require(fmt < 0 && length >= 16, "Missing or ambiguous sample format");
                    fmt = start;
                    fmtLength = (int)length;
                }
                else if (HasTag(src, at, "data"))
                {
                    Require(offset < 0 && length > 0, "Empty or split sample data");
                    offset = start;
                    size = (int)length;
                }
                at = start + (int)length;
                // Accept a missing final pad on the very last odd-size chunk, e.g. Python wave.
                if ((length & 1) != 0 && at < src.Length) ++at;
            }
            Require(fmt >= 0 && offset >= 0, "Format and data required");
            int tag = U16(src, fmt);
            int channels = U16(src, fmt+2);
            uint hz = U32(src, fmt+4);
            int bits = U16(src, fmt+14);
            Require((channels == 1 || channels == 2 || (allowSurround && tag == 1 && channels >= 3 && channels <= 8)) &&
                    hz > 0 && hz <= 384000, "Unsupported channel count or rate");
            Require(fmtLength == 16 || (fmtLength >= 18 && U16(src, fmt+16) <= fmtLength-18), "Format extension length");
            if (tag == 0xfffe)
            {
                Require(fmtLength >= 40 && U16(src, fmt+16) >= 22, "Short extensible format");
                uint mask = U32(src, fmt+20);
                Require(mask == 0 || (channels == 2 ? mask == 3 : mask == 1 || mask == 4), "Unconfirmed channel map");
                Require(U16(src, fmt+18) == bits, "Reduced valid bits not enabled");
                Require(U16(src, fmt+26) == 0 && U32(src, fmt+28) == 0x00100000u &&
                        U32(src, fmt+32) == 0xaa000080u && U32(src, fmt+36) == 0x719b3800u,
                        "Unrecognized WAVE subformat");
                tag = U16(src, fmt+24);
            }
            Require((tag == 1 && (bits == 8 || bits == 16 || bits == 24 || bits == 32)) ||
                    (tag == 3 && bits == 32), "Unsupported WAV encoding");
            int width = bits/8, stride = width*channels;
            Require(U16(src, fmt+12) == stride && U32(src, fmt+8) == (ulong)hz*(uint)stride,
                    "Inconsistent byte rate or frame width");
            Require(size % stride == 0 && size/width <= maxValues, "Partial frame or sample limit");

            float[] values = new float[size/width];
            for (int i = 0, p = offset; i < values.Length; ++i, p += width)
            {
                if (tag == 3)
                {
                    float value = new FloatBits { Bits = U32(src,p) }.Value;
                    Require(!float.IsNaN(value) && !float.IsInfinity(value), "Non-finite sample");
                    values[i] = value < -1f ? -1f : (value > 1f ? 1f : value);
                }
                else if (width == 1) values[i] = (src[p] - 128) / 128f;
                else if (width == 2) values[i] = unchecked((short)U16(src,p)) / 32768f;
                else if (width == 3)
                {
                    int sample = U16(src,p) | (src[p+2] << 16);
                    if (sample >= 0x800000) sample -= 0x1000000;
                    values[i] = sample / 8388608f;
                }
                else values[i] = unchecked((int)U32(src,p)) / 2147483648f;
            }
            return new Pcm(channels, (int)hz, values);
        }
    }
}

