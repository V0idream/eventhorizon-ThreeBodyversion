using System;
using System.IO;

namespace GameDatabase.Storage
{
    public sealed class ModPackageDatabaseStorage : IDataStorage
    {
        private readonly ModPackageData _package;

        public ModPackageDatabaseStorage(string filename)
        {
            _package = ModPackageExtractor.ReadPackage(filename);
            Name = _package.Name;
            Id = _package.Id;
            Version = _package.Version;
        }

        public string Name { get; }
        public string Id { get; }
        public Version Version { get; }
        public bool IsEditable => false;

        public void UpdateItem(string id, string content)
        {
            throw new InvalidOperationException("ModPackageDatabaseStorage.UpdateItem is not supported");
        }

        public void LoadContent(IContentLoader loader)
        {
            var itemCount = 0;
            foreach (var entry in _package.Entries)
            {
                switch (entry.Type)
                {
                    case ModPackageEntryType.Data:
                        try
                        {
                            loader.LoadJson(string.Empty, entry.Text);
                            itemCount++;
                        }
                        catch (Exception e)
                        {
                            UnityEngine.Debug.LogException(e);
                        }
                        break;
                    case ModPackageEntryType.Image:
                        loader.LoadImage(entry.Key, new LazyImageDataLoader(entry.Data));
                        break;
                    case ModPackageEntryType.Localization:
                        loader.LoadLocalization(entry.Key, entry.Text);
                        break;
                    case ModPackageEntryType.WaveAudio:
                        loader.LoadAudioClip(entry.Key, new LazyAudioDataLoader(entry.Data, LazyAudioDataLoader.Format.Wav));
                        break;
                    case ModPackageEntryType.OggAudio:
                        loader.LoadAudioClip(entry.Key, new LazyAudioDataLoader(entry.Data, LazyAudioDataLoader.Format.Ogg));
                        break;
                }
            }

            if (itemCount == 0)
                throw new FileNotFoundException("Invalid database - ", Name);
        }
    }
}
