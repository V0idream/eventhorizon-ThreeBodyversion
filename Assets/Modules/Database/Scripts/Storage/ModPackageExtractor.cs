using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using CommonComponents.Serialization;

namespace GameDatabase.Storage
{
    internal enum ModPackageEntryType : byte
    {
        None = 0,
        Data = 1,
        Image = 2,
        Localization = 3,
        WaveAudio = 4,
        OggAudio = 5,
    }

    internal sealed class ModPackageEntry
    {
        public ModPackageEntry(ModPackageEntryType type, string key, string text, byte[] data)
        {
            Type = type;
            Key = key;
            Text = text;
            Data = data;
        }

        public ModPackageEntryType Type { get; }
        public string Key { get; }
        public string Text { get; }
        public byte[] Data { get; }
    }

    internal sealed class ModPackageData
    {
        public ModPackageData(string name, string id, Version version, List<ModPackageEntry> entries)
        {
            Name = name;
            Id = id;
            Version = version;
            Entries = entries;
        }

        public string Name { get; }
        public string Id { get; }
        public Version Version { get; }
        public IReadOnlyList<ModPackageEntry> Entries { get; }
    }

    internal static class ModPackageExtractor
    {
        private const uint Header = 0xDA7ABA5E;
        private const uint AuthenticatedHeader = 0xDADABA5E;
        private const int FormatVersion = 1;
        private const int MaxPackageSize = 256 * 1024 * 1024;
        private const int MaxUnpackedSize = 512 * 1024 * 1024;
        private const int MaxEntryCount = 100000;

        public static ModPackageData ReadPackage(string packagePath)
        {
            var fileInfo = new FileInfo(packagePath);
            if (!fileInfo.Exists)
                throw new FileNotFoundException("Mod package was not found", packagePath);
            if (fileInfo.Length > MaxPackageSize)
                throw new InvalidDataException("Mod package is larger than 256 MB");

            var package = File.ReadAllBytes(packagePath);
            if (package.Length >= 4 && BitConverter.ToUInt32(package, 0) == AuthenticatedHeader)
                throw new InvalidDataException(
                    "This DBE uses the authenticated encrypted format and requires the official commercial security module. " +
                    "This build supports the public Event Horizon Editor v1.10.4 DBE format.");
            if (package.Length < 6 || BitConverter.ToUInt32(package, 0) != Header)
                throw new InvalidDataException("Unsupported mod package header");

            var compressedSize = package.Length - 5;
            if (compressedSize <= 0)
                throw new InvalidDataException("Empty mod package");

            var compressed = new byte[compressedSize];
            uint w = 0x12345678u ^ (uint)compressedSize;
            uint z = 0x87654321u ^ (uint)compressedSize;
            byte checksum = 0;

            for (var i = 0; i < compressedSize; ++i)
            {
                var value = (byte)(package[i + 4] ^ (byte)NextRandom(ref w, ref z));
                compressed[i] = value;
                unchecked { checksum += value; }
            }

            var storedChecksum = (byte)(package[package.Length - 1] ^ (byte)NextRandom(ref w, ref z));
            if (checksum != storedChecksum)
                throw new InvalidDataException("Mod package checksum mismatch");

            var raw = BoundaryZlib.UncompressBuffer(compressed, MaxUnpackedSize);
            using var stream = new MemoryStream(raw, false);
            using var reader = new BinaryReader(stream, Encoding.UTF8, true);

            var formatVersion = reader.ReadInt32();
            if (formatVersion != FormatVersion)
                throw new InvalidDataException("Unsupported mod package format: " + formatVersion);

            var name = ReadString(reader);
            var id = ReadString(reader);
            var major = reader.ReadInt32();
            var minor = reader.ReadInt32();
            var entries = new List<ModPackageEntry>();

            while (stream.Position < stream.Length)
            {
                var type = (ModPackageEntryType)reader.ReadByte();
                if (type == ModPackageEntryType.None)
                    break;
                if (entries.Count >= MaxEntryCount)
                    throw new InvalidDataException("Mod package contains too many entries");

                switch (type)
                {
                    case ModPackageEntryType.Data:
                        entries.Add(new ModPackageEntry(type, string.Empty, ReadString(reader), null));
                        break;
                    case ModPackageEntryType.Image:
                        entries.Add(new ModPackageEntry(type, ReadString(reader), null, ReadBytes(reader)));
                        break;
                    case ModPackageEntryType.Localization:
                        entries.Add(new ModPackageEntry(type, ReadString(reader), ReadString(reader), null));
                        break;
                    case ModPackageEntryType.WaveAudio:
                    case ModPackageEntryType.OggAudio:
                        entries.Add(new ModPackageEntry(type, ReadString(reader), null, ReadBytes(reader)));
                        break;
                    default:
                        throw new InvalidDataException("Unknown mod file type: " + (byte)type);
                }
            }

            return new ModPackageData(name, id, new Version(major, minor), entries);
        }

        public static void ExtractPackage(ModPackageData package, string destinationPath)
        {
            if (package == null)
                throw new ArgumentNullException(nameof(package));
            if (string.IsNullOrWhiteSpace(destinationPath))
                throw new ArgumentException("Destination path is empty", nameof(destinationPath));

            Directory.CreateDirectory(destinationPath);
            File.WriteAllText(Path.Combine(destinationPath, "id"),
                CleanMetadataLine(package.Name) + Environment.NewLine + CleanMetadataLine(package.Id),
                new UTF8Encoding(false));

            var dataIndex = 0;
            foreach (var entry in package.Entries)
            {
                switch (entry.Type)
                {
                    case ModPackageEntryType.Data:
                        WriteText(destinationPath, "Data", $"{dataIndex++:D6}.json", entry.Text);
                        break;
                    case ModPackageEntryType.Image:
                        WriteBytes(destinationPath, "Images", SafeAssetName(entry.Key, "image.png"), entry.Data);
                        break;
                    case ModPackageEntryType.Localization:
                        WriteText(destinationPath, "Localization", SafeAssetName(entry.Key, "language") + ".xml", entry.Text);
                        break;
                    case ModPackageEntryType.WaveAudio:
                        WriteBytes(destinationPath, "Audio", SafeAssetName(entry.Key, "audio") + ".wav", entry.Data);
                        break;
                    case ModPackageEntryType.OggAudio:
                        WriteBytes(destinationPath, "Audio", SafeAssetName(entry.Key, "audio") + ".ogg", entry.Data);
                        break;
                    default:
                        throw new InvalidDataException("Unsupported mod entry type: " + entry.Type);
                }
            }

            if (dataIndex == 0)
                throw new InvalidDataException("Mod package contains no database entries");
        }

        private static void WriteText(string root, string folder, string filename, string content)
        {
            var path = CreateUniquePath(root, folder, filename);
            File.WriteAllText(path, content ?? string.Empty, new UTF8Encoding(false));
        }

        private static void WriteBytes(string root, string folder, string filename, byte[] content)
        {
            var path = CreateUniquePath(root, folder, filename);
            File.WriteAllBytes(path, content ?? Array.Empty<byte>());
        }

        private static string CreateUniquePath(string root, string folder, string filename)
        {
            var directory = Path.Combine(root, folder);
            Directory.CreateDirectory(directory);
            var path = Path.Combine(directory, filename);
            if (!File.Exists(path))
                return path;

            var name = Path.GetFileNameWithoutExtension(filename);
            var extension = Path.GetExtension(filename);
            for (var index = 2; ; ++index)
            {
                path = Path.Combine(directory, name + "_" + index + extension);
                if (!File.Exists(path))
                    return path;
            }
        }

        private static string SafeAssetName(string value, string fallback)
        {
            var name = Path.GetFileName(value ?? string.Empty);
            if (string.IsNullOrWhiteSpace(name) || name == "." || name == "..")
                name = fallback;
            foreach (var character in Path.GetInvalidFileNameChars())
                name = name.Replace(character, '_');
            return name;
        }

        private static string CleanMetadataLine(string value)
        {
            return (value ?? string.Empty).Replace('\r', ' ').Replace('\n', ' ').Trim();
        }

        private static string ReadString(BinaryReader reader)
        {
            return Encoding.UTF8.GetString(ReadBytes(reader));
        }

        private static byte[] ReadBytes(BinaryReader reader)
        {
            var length = reader.ReadInt32();
            if (length < 0 || length > reader.BaseStream.Length - reader.BaseStream.Position)
                throw new InvalidDataException("Invalid mod entry length");

            var bytes = reader.ReadBytes(length);
            if (bytes.Length != length)
                throw new EndOfStreamException();
            return bytes;
        }

        private static uint NextRandom(ref uint w, ref uint z)
        {
            z = 36969 * (z & 65535) + (z >> 16);
            w = 18000 * (w & 65535) + (w >> 16);
            return (z << 16) + w;
        }
    }
}
