using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GameDatabase.DataModel;
using GameDatabase.Storage;
using GameDatabase.Model;
using UnityEngine;

namespace GameDatabase
{
    public partial class Database
    {
        private IDataStorage _storage;
        private DatabaseContent _content;
        private readonly IDataStorage _defaultStorage = new ResourceDatabaseStorage(DefaultPath);
		private readonly IJsonSerializer _jsonSerializer = new UnityJsonSerializer();
        private readonly List<ModInfo> _mods = new List<ModInfo>();
        private const string DefaultPath = "Database";

        public event Action<IDataStorage> DatabaseLoading;
        public event Action DatabaseLoaded;

        public IEnumerable<ModInfo> AvailableMods => _mods;

        public string Name => DatabaseSettings.ModName ?? Storage.Name;
        public string Id => Storage.Id;
        public bool IsEditable => Storage.IsEditable;

        public IEnumerable<Faction> FactionsWithEmpty => FactionList.Prepend(Faction.Empty);

        private IDataStorage Storage => _storage ?? _defaultStorage;

        public bool TryAddModFromFile(string path)
        {
            try
            {
                var mod = OpenModFileStorage(path);
				if (_mods.Any(item => item.Id.Equals(mod.Id, StringComparison.OrdinalIgnoreCase)))
					return true;

                _mods.Add(new ModInfo(mod.Name, mod.Id, path));
            }
            catch (Exception e)
            {
                GameDiagnostics.Trace.LogError("invalid mod file - " + path);
                Debug.LogException(e);
                return false;
            }

            return true;
        }

        public bool TryImportModFromFile(string path, out string error)
        {
            error = string.Empty;
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
            {
                error = "Mod file does not exist";
                return false;
            }

            try
            {
                var package = ModPackageExtractor.ReadPackage(path);
                var modsPath = GetModsPath();
                Directory.CreateDirectory(modsPath);
                var safeId = SanitizeFileName(string.IsNullOrWhiteSpace(package.Id)
                    ? Path.GetFileNameWithoutExtension(path)
                    : package.Id);
                if (string.IsNullOrWhiteSpace(safeId))
                    safeId = "ImportedMod";

                var importedPath = Path.Combine(modsPath, safeId);
                var temporaryPath = Path.Combine(modsPath, ".import-" + Guid.NewGuid().ToString("N"));
                var backupPath = Path.Combine(modsPath, ".backup-" + Guid.NewGuid().ToString("N"));
                var movedExisting = false;
                try
                {
                    ModPackageExtractor.ExtractPackage(package, temporaryPath);
                    var extracted = new FolderDatabaseStorage(temporaryPath);
                    if (!string.Equals(extracted.Id, package.Id, StringComparison.Ordinal))
                        throw new InvalidDataException("Extracted database identity does not match the DBE package");

                    if (Directory.Exists(importedPath))
                    {
                        Directory.Move(importedPath, backupPath);
                        movedExisting = true;
                    }
                    else if (File.Exists(importedPath))
                    {
                        File.Move(importedPath, backupPath);
                        movedExisting = true;
                    }

                    Directory.Move(temporaryPath, importedPath);
                    try
                    {
                        DeleteManagedPath(backupPath);
                    }
                    catch (Exception cleanupError)
                    {
                        Debug.LogWarning("Imported mod successfully, but its private backup could not be removed: " + cleanupError.Message);
                    }
                }
                catch
                {
                    DeleteManagedPath(temporaryPath);
                    if (movedExisting && !Directory.Exists(importedPath) && !File.Exists(importedPath))
                    {
                        if (Directory.Exists(backupPath))
                            Directory.Move(backupPath, importedPath);
                        else if (File.Exists(backupPath))
                            File.Move(backupPath, importedPath);
                    }
                    throw;
                }

                var imported = new FolderDatabaseStorage(importedPath);
                _mods.RemoveAll(item => item.Id.Equals(imported.Id, StringComparison.OrdinalIgnoreCase) ||
                    PathsEqualSafe(item.Path, importedPath));
                _mods.Add(new ModInfo(imported.Name, imported.Id, importedPath));
                return true;
            }
            catch (Exception e)
            {
                error = e.Message;
                Debug.LogException(e);
                return false;
            }
        }

        public bool TryDeleteMod(string id, out string error)
        {
            error = string.Empty;
            if (string.IsNullOrEmpty(id))
            {
                error = "The default database cannot be deleted";
                return false;
            }

            var index = _mods.FindIndex(item => item.Id.Equals(id, StringComparison.OrdinalIgnoreCase));
            if (index < 0)
            {
                error = "Mod " + id + " is not found";
                return false;
            }

            try
            {
                var path = _mods[index].Path;
                // Only delete copies managed by the game's Mods directory.
                // Legacy builds could register an arbitrary external source
                // path; removing that registration must not delete the user's
                // original mod package elsewhere on disk.
                if (IsManagedModPath(path))
                    DeleteManagedPath(path);

                _mods.RemoveAt(index);
                return true;
            }
            catch (Exception e)
            {
                error = e.Message;
                Debug.LogException(e);
                return false;
            }
        }

        public void LookForMods()
        {
            _mods.Clear();
            var path = GetModsPath();
            if (string.IsNullOrEmpty(path))
                return;
            try
            {
                Directory.CreateDirectory(path);
                var info = new DirectoryInfo(path);
                foreach (var fileInfo in info.GetFiles("*", SearchOption.TopDirectoryOnly))
                {
                    if (fileInfo.Name.StartsWith(".", StringComparison.Ordinal))
                        continue;

                    // Beta10.5 stored a managed DBE container here. Convert it
                    // once to the same private folder-database layout used by
                    // new imports, then remove only that managed copy.
                    if (TryImportModFromFile(fileInfo.FullName, out _))
                        DeleteManagedPath(fileInfo.FullName);
                    else
                        TryAddModFromFile(fileInfo.FullName);
                }

                foreach (var directoryInfo in info.GetDirectories("*", SearchOption.TopDirectoryOnly))
                {
                    if (directoryInfo.Name.StartsWith(".", StringComparison.Ordinal))
                        continue;
                    try
                    {
                        var mod = new FolderDatabaseStorage(directoryInfo.FullName);
						if (_mods.Any(item => item.Id.Equals(mod.Id, StringComparison.OrdinalIgnoreCase)))
							continue;

                        _mods.Add(new ModInfo(mod.Name, mod.Id, directoryInfo.FullName));
                    }
                    catch (Exception e)
                    {
                        GameDiagnostics.Trace.LogError("invalid database - " + directoryInfo.FullName);
                        Debug.LogException(e);
                    }
                }
            }
            catch (Exception e)
            {
                GameDiagnostics.Trace.LogError("Error loading mods - " + e.Message);
            }
        }

        private static string GetModsPath()
        {
#if UNITY_EDITOR
            if (!string.IsNullOrWhiteSpace(EditorModsPathOverride))
                return Path.GetFullPath(EditorModsPathOverride);
#endif
#if UNITY_ANDROID && !UNITY_EDITOR
            // Unity's persistentDataPath points at app-specific external
            // storage on Android. Use Context.filesDir instead so unpacked
            // JSON, images and audio live in the OS-protected internal sandbox.
            using (var unityPlayer = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
            using (var activity = unityPlayer.GetStatic<AndroidJavaObject>("currentActivity"))
            using (var filesDirectory = activity.Call<AndroidJavaObject>("getFilesDir"))
                return Path.Combine(filesDirectory.Call<string>("getAbsolutePath"), "Mods");
#else
            return Path.GetFullPath(Path.Combine(Application.persistentDataPath, "Mods"));
#endif
        }

#if UNITY_EDITOR
        public static string EditorModsPathOverride { get; set; }
#endif

        private static string SanitizeFileName(string value)
        {
            if (string.IsNullOrEmpty(value))
                return string.Empty;

            foreach (var character in Path.GetInvalidFileNameChars())
                value = value.Replace(character, '_');
            return value;
        }

        private static bool IsManagedModPath(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
                return false;

            var modsPath = GetModsPath();
            if (string.IsNullOrWhiteSpace(modsPath))
                return false;

            var root = Path.GetFullPath(modsPath)
                .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            var target = Path.GetFullPath(path)
                .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);

            if (string.Equals(root, target, StringComparison.OrdinalIgnoreCase))
                return false;

            var prefix = root + Path.DirectorySeparatorChar;
            return target.StartsWith(prefix, StringComparison.OrdinalIgnoreCase);
        }

        private static bool PathsEqualSafe(string first, string second)
        {
            if (string.IsNullOrWhiteSpace(first) || string.IsNullOrWhiteSpace(second))
                return false;
            return string.Equals(Path.GetFullPath(first).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar),
                Path.GetFullPath(second).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar),
                StringComparison.OrdinalIgnoreCase);
        }

        private static void DeleteManagedPath(string path)
        {
            if (!IsManagedModPath(path))
                throw new InvalidOperationException("Refusing to delete a path outside the private mod directory");
            if (Directory.Exists(path))
                Directory.Delete(path, true);
            else if (File.Exists(path))
                File.Delete(path);
        }

        public void LoadDefault()
        {
            try
            {
                Load();
            }
            catch (Exception e)
            {
                Debug.LogException(e);
            }
        }

        public bool TryLoad(string id, out string error)
        {
            try
            {
                Clear();
                error = string.Empty;

                if (string.IsNullOrEmpty(id))
                {
                    Load();
                    return true;
                }

                var index = _mods.FindIndex(item => item.Id.Equals(id, StringComparison.OrdinalIgnoreCase));
                if (index < 0)
                {
                    error = "Mod " + id + " is not found";
                    return false;
                }

                var path = _mods[index].Path;
                if (File.Exists(path))
                    Load(OpenModFileStorage(path));
                else if (Directory.Exists(path))
                    Load(new FolderDatabaseStorage(path));
                else
                    throw new FileNotFoundException(path);

                return true;
            }
            catch (Exception e)
            {
                GameDiagnostics.Trace.LogException(e);
                GameDiagnostics.Trace.LogError("Database.TryLoad() Error: " + e.Message);
                error = e.Message;
                return false;
            }
        }

        private void Load(IDataStorage storage = null)
        {
            Clear();
            _storage = null;

            DatabaseLoading?.Invoke(storage);

            _content = LoadContent(storage);

            if (_content.DatabaseSettings == null || !_content.DatabaseSettings.UnloadOriginalDatabase)
                LoadExtraContent(_content, _defaultStorage);

            Loader.Load(this, _content);
            
            _storage = storage;
            DatabaseLoaded?.Invoke();
        }

        private static IDataStorage OpenModFileStorage(string path)
        {
            try
            {
                return new ModPackageDatabaseStorage(path);
            }
            catch (Exception packageError)
            {
                try
                {
                    // Keep compatibility with legacy/plain database files.
                    return new FileDatabaseStorage(path);
                }
                catch (Exception legacyError)
                {
                    throw new InvalidDataException(
                        $"Unsupported mod package '{path}'.",
                        new AggregateException(packageError, legacyError));
                }
            }
        }

        private DatabaseContent LoadExtraContent(DatabaseContent content, IDataStorage storage)
        {
            if (storage == null)
                return content;

            if (storage.Version.Major == VersionMajor && storage.Version.Minor == VersionMinor)
            {
                content.LoadParent(storage);
                return content;
            }

            if (CanMigrate(storage.Version))
            {
                try
                {
                    var upgrader = new DatabaseMigration.DatabaseUpgrader(_jsonSerializer, storage);
                    upgrader.Upgrade(content);
                    return content;
                }
                catch (Exception e)
                {
                    LogForcedCompatibility(storage, "migration failed", e);
                }
            }
            else
            {
                LogForcedCompatibility(storage, "unsupported declared database version");
            }

            // Compatibility is intentionally not enforced. Unknown or future
            // database versions are parsed with the current schema and every
            // field the current game understands is retained.
            content.LoadParent(storage);
            return content;
        }

        private DatabaseContent LoadContent(IDataStorage storage)
        {
            if (storage == null)
                return new DatabaseContent(_jsonSerializer, null);

            if (storage.Version.Major == VersionMajor && storage.Version.Minor == VersionMinor)
                return new DatabaseContent(_jsonSerializer, storage);

            if (CanMigrate(storage.Version))
            {
                try
                {
                    var content = new DatabaseContent(_jsonSerializer, null);
                    var upgrader = new DatabaseMigration.DatabaseUpgrader(_jsonSerializer, storage);
                    upgrader.Upgrade(content);
                    return content;
                }
                catch (Exception e)
                {
                    LogForcedCompatibility(storage, "migration failed", e);
                }
            }
            else
            {
                LogForcedCompatibility(storage, "unsupported declared database version");
            }

            // Force-load incompatible mods as current-version content. The
            // serializers ignore fields unknown to this build, while storage
            // implementations skip individual entries they cannot deserialize.
            return new DatabaseContent(_jsonSerializer, storage);
        }

        private static bool CanMigrate(Storage.Version version)
        {
            // Version 0 is the legacy representation of 1.0. The generated
            // migration chain supports 1.0 through 1.6 and upgrades them to 1.7.
            if (version.Major == 0)
                return true;

            return version.Major == 1 &&
                   version.Minor >= 0 &&
                   version.Minor < VersionMinor;
        }

        private static void LogForcedCompatibility(
            IDataStorage storage,
            string reason,
            Exception exception = null)
        {
            var message =
                $"Forcing mod '{storage.Name}' ({storage.Id}) database " +
                $"version {storage.Version.Major}.{storage.Version.Minor} to load as " +
                $"{VersionMajor}.{VersionMinor}: {reason}.";

            if (exception == null)
                Debug.LogWarning(message);
            else
                Debug.LogWarning(message + Environment.NewLine + exception);
        }

        #region TODO: remove this after database editor can edit builds

        public void SaveShipBuild(ItemId<ShipBuild> id)
        {
            var serializedBuild = _content.GetShipBuild(id.Value);
            if (serializedBuild == null)
            {
                GameDiagnostics.Trace.LogError("SaveShipBuild: not found " + id);
                return;
            }

            var build = GetShipBuild(id);
            serializedBuild.Components = build.Components.Select(item => item.Serialize()).ToArray();
            Storage.UpdateItem(serializedBuild.FileName, _jsonSerializer.ToJson(serializedBuild));
        }

        public void SaveSatelliteBuild(ItemId<SatelliteBuild> id)
        {
            var serializedBuild = _content.GetSatelliteBuild(id.Value);
            if (serializedBuild == null)
            {
                GameDiagnostics.Trace.LogError("SaveSatelliteBuild: not found " + id);
                return;
            }

            var build = GetSatelliteBuild(id);
            serializedBuild.Components = build.Components.Select(item => item.Serialize()).ToArray();
            Storage.UpdateItem(serializedBuild.FileName, _jsonSerializer.ToJson(serializedBuild));
        }

#endregion
    }
}
