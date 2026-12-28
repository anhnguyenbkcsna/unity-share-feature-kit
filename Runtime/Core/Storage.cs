using System;
using System.IO;

namespace ShareFeatureKit
{
    /// <summary>Where the save lives. Write another version of this to move saves to a server.</summary>
    public interface IKitStorage
    {
        /// <summary>The latest save, or null if there is none.</summary>
        string Load();

        /// <summary>The save before the latest one, or null if there is none.</summary>
        string LoadBackup();

        void Save(string data);

        /// <summary>Moves a damaged latest save aside, so that it is neither used nor lost.</summary>
        void SetAsideDamagedSave();
    }

    /// <summary>Turns the save into text and back. Deserialize must throw or return null on damaged text.</summary>
    public interface IKitSerializer
    {
        string Serialize(KitState state);
        KitState Deserialize(string data);
    }

    /// <summary>Saves to a file on the device and keeps the previous save as a backup.</summary>
    public sealed class FileStorage : IKitStorage
    {
        private readonly string _path;

        public FileStorage(string path)
        {
            if (string.IsNullOrEmpty(path)) throw new ArgumentException("A save file needs a path.", nameof(path));
            _path = path;
        }

        private string BackupPath => _path + ".bak";
        private string TempPath => _path + ".tmp";
        private string DamagedPath => _path + ".damaged";

        public string Load() => Read(_path);

        public string LoadBackup() => Read(BackupPath);

        public void Save(string data)
        {
            var folder = Path.GetDirectoryName(_path);
            if (!string.IsNullOrEmpty(folder)) Directory.CreateDirectory(folder);

            // Finish the new file first, so a crash at any point leaves a whole save or a whole backup.
            File.WriteAllText(TempPath, data);
            if (File.Exists(_path)) Replace(_path, BackupPath);
            File.Move(TempPath, _path);
        }

        public void SetAsideDamagedSave()
        {
            if (File.Exists(_path)) Replace(_path, DamagedPath);
        }

        private static string Read(string path) => File.Exists(path) ? File.ReadAllText(path) : null;

        private static void Replace(string from, string to)
        {
            if (File.Exists(to)) File.Delete(to);
            File.Move(from, to);
        }
    }
}
