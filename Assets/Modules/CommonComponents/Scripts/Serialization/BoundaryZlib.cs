// One RFC 1950 member per save, fleet or database body. The system codec handles
// only RFC 1951; the envelope must stay interoperable with earlier game builds.
using System;
using System.IO;
using System.IO.Compression;

namespace CommonComponents.Serialization
{
    public static class BoundaryZlib
    {
        // Same ceiling as an unpacked, public-format mod. Check while reading,
        // not only after allocating the entire decompressed package.
        private const int DefaultLimit = 512 * 1024 * 1024;

        public static byte[] CompressBuffer(byte[] data)
        {
            if (data == null) throw new ArgumentNullException(nameof(data));
            if (data.Length > DefaultLimit) throw new InvalidDataException("Data exceeds the uncompressed size limit");
            using var output = new MemoryStream();
            output.WriteByte(0x78);
            output.WriteByte(0x9c); // DEFLATE, 32 KiB window, no dictionary, FCHECK
            if (data.Length == 0)
            {
                // Some Mono versions write no bytes if there was no Write call.
                output.WriteByte(3);
                output.WriteByte(0);
            }
            else
            {
                using var encoder = new DeflateStream(output, CompressionMode.Compress, leaveOpen: true);
                encoder.Write(data, 0, data.Length);
            }
            var sum = UpdateAdler(1, data, 0, data.Length);
            for (var shift = 24; shift >= 0; shift -= 8)
                output.WriteByte((byte)((sum >> shift) & 255));
            return output.ToArray();
        }

        public static byte[] UncompressBuffer(byte[] data, int maxBytes = DefaultLimit)
        {
            if (data == null) throw new ArgumentNullException(nameof(data));
            if (maxBytes < 0) throw new ArgumentOutOfRangeException(nameof(maxBytes));
            // The previous buffer writer represented an empty input by zero
            // bytes. Retain this one legacy case, but always write a full member.
            if (data.Length == 0) return Array.Empty<byte>();
            using var source = new MemoryStream(data, false);
            using var decoded = OpenRead(source, data.Length, maxBytes);
            using var output = new MemoryStream();
            decoded.CopyTo(output, 32768);
            return output.ToArray();
        }

        // Only the enclosing file knows the member's byte count. Neither
        // Position nor Seek is required on the non-seekable database wrapper.
        // The returned reader owns the source. Disposing after a header preview
        // intentionally does not decode the rest; full reads check the trailer.
        public static Stream OpenRead(Stream source, int memberBytes, int maxBytes = DefaultLimit)
        {
            if (source == null) throw new ArgumentNullException(nameof(source));
            if (maxBytes < 0) throw new ArgumentOutOfRangeException(nameof(maxBytes));
            try
            {
                if (memberBytes < 8) throw new InvalidDataException("Incomplete zlib member");
                int cmf = ReadRequired(source), flags = ReadRequired(source);
                if ((cmf & 15) != 8 || (cmf >> 4) > 7 || (flags & 32) != 0 ||
                    ((cmf << 8) + flags) % 31 != 0)
                    throw new InvalidDataException("Invalid or unsupported zlib header");
                return new Reader(source, memberBytes - 6, maxBytes);
            }
            catch
            {
                source.Dispose();
                throw;
            }
        }

        private static int ReadRequired(Stream stream)
        {
            var b = stream.ReadByte();
            if (b < 0) throw new InvalidDataException("Unexpected end of zlib member");
            return b;
        }

        private static uint UpdateAdler(uint current, byte[] data, int offset, int count)
        {
            uint low = current & 0xffffu, high = current >> 16;
            while (count > 0)
            {
                // Both sums stay in UInt32 for 4096 bytes between reductions.
                int block = Math.Min(count, 4096);
                count -= block;
                int end = offset + block;
                while (offset < end) { low += data[offset++]; high += low; }
                low %= 65521;
                high %= 65521;
            }
            return (high << 16) | low;
        }

        private abstract class ForwardReader : Stream
        {
            public override bool CanRead => true;
            public override bool CanSeek => false;
            public override bool CanWrite => false;
            public override long Length => throw new NotSupportedException();
            public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
            public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
            public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
            public override void SetLength(long value) => throw new NotSupportedException();
            public override void Flush() { }
        }

        // Keep the trailer outside DeflateStream, and send the final compressed
        // byte separately so an early end cannot silently consume trailing data.
        private sealed class Payload : ForwardReader
        {
            private readonly Stream _source;
            internal bool AtOutputBoundary { get; set; }
            private bool _lookAhead;
            internal int Remaining { get; private set; }

            internal Payload(Stream source, int count)
            {
                _source = source;
                Remaining = count;
            }

            public override int Read(byte[] buffer, int offset, int count)
            {
                if (count == 0) return 0;
                if (Remaining == 0)
                {
                    // Mono sometimes asks for look-ahead when the end-of-block
                    // code is already in the bit buffer at an output boundary.
                    if (!AtOutputBoundary || _lookAhead) throw new InvalidDataException("Incomplete DEFLATE body");
                    _lookAhead = true;
                    buffer[offset] = 255;
                    return 1;
                }
                int size = Math.Min(count, Remaining > 1 ? Remaining - 1 : 1);
                int read = _source.Read(buffer, offset, size);
                if (read <= 0) throw new InvalidDataException("Truncated DEFLATE body");
                Remaining -= read;
                return read;
            }
        }

        private sealed class Reader : ForwardReader
        {
            private readonly Stream _source;
            private readonly Payload _payload;
            private readonly DeflateStream _inflater;
            private readonly byte[] _one = new byte[1];
            private int _available;
            private uint _adler = 1;
            private bool _done, _disposed;

            internal Reader(Stream source, int compressedBytes, int limit)
            {
                _source = source;
                _available = limit;
                _payload = new Payload(source, compressedBytes);
                _inflater = new DeflateStream(_payload, CompressionMode.Decompress);
            }

            public override int ReadByte() => Read(_one, 0, 1) == 1 ? _one[0] : -1;

            public override int Read(byte[] buffer, int offset, int count)
            {
                if (_disposed) throw new ObjectDisposedException(nameof(Reader));
                if (buffer == null) throw new ArgumentNullException(nameof(buffer));
                if (offset < 0 || count < 0 || offset > buffer.Length - count)
                    throw new ArgumentOutOfRangeException(nameof(offset));

                // The database's historical ReadString/ReadInt32 expect a full
                // field in one call even if the underlying stream short-reads.
                int total = 0;
                while (!_done && total < count)
                {
                    int need = count - total;
                    if (need > _available) need = _available + 1;
                    _payload.AtOutputBoundary = _payload.Remaining == 0;
                    int got = _inflater.Read(buffer, offset + total, need);
                    if (got == 0)
                    {
                        if (_payload.Remaining != 0) throw new InvalidDataException("Trailing data in zlib body");
                        uint expected = 0;
                        for (int i = 0; i < 4; ++i)
                            expected = (expected << 8) | (uint)ReadRequired(_source);
                        if (_adler != expected) throw new InvalidDataException("Invalid zlib Adler-32");
                        _done = true;
                        break;
                    }
                    if (got > _available) throw new InvalidDataException("Unpacked data exceeds the size limit");
                    _available -= got;
                    _adler = UpdateAdler(_adler, buffer, offset + total, got);
                    total += got;
                }
                return total;
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing && !_disposed)
                {
                    _disposed = true;
                    try { _inflater.Dispose(); }
                    finally { _source.Dispose(); }
                }
                base.Dispose(disposing);
            }
        }
    }
}
