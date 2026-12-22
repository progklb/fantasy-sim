using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Keepsake
{
    /// <summary>A save in a <see cref="SaveStore"/>.</summary>
    public sealed class SaveSlot
    {
        public string Name { get; }
        public string Path { get; }
        /// <summary>Its header, or null if the file is damaged.</summary>
        public SaveInfo? Info { get; }
        public long Bytes { get; }
        internal SaveSlot(string name, string path, SaveInfo? info, long bytes) { Name = name; Path = path; Info = info; Bytes = bytes; }
    }

    /// <summary>
    /// A folder of named saves. A save is written beside the old one and only then takes its place, so a crash or a full disk
    /// never costs more than the save being made. The one before it is kept as a backup.
    /// </summary>
    public sealed class SaveStore
    {
        private const string Extension = ".save", Backup = ".bak", Unfinished = ".tmp";
        public string Folder { get; }
        public string Game { get; }

        public SaveStore(string folder, string game) { Folder = folder; Game = game; }

        /// <summary>The usual place for a game's saves on this computer.</summary>
        public static SaveStore ForGame(string game)
            => new SaveStore(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolderOption.Create), game, "saves"), game);

        /// <summary>Every save, newest first.</summary>
        public IReadOnlyList<SaveSlot> List()
        {
            if (!Directory.Exists(Folder)) return Array.Empty<SaveSlot>();
            return Directory.GetFiles(Folder, "*" + Extension).Select(Describe).OrderByDescending(s => s.Info?.SavedAt ?? DateTime.MinValue).ToList();
        }

        private SaveSlot Describe(string path)
        {
            SaveInfo? info = null;
            try { using var f = File.OpenRead(path); info = SaveFile.ReadInfo(f, Game); }
            catch (SaveException) { }
            return new SaveSlot(Path.GetFileNameWithoutExtension(path), path, info, new FileInfo(path).Length);
        }

        public bool Exists(string name) => File.Exists(PathOf(name)) || File.Exists(PathOf(name) + Backup);

        /// <summary>Writes a save, replacing any with the same name.</summary>
        public SaveSlot Save(string name, SaveInfo info, Action<Stream> contents)
        {
            string path = PathOf(name), unfinished = path + Unfinished;
            Directory.CreateDirectory(Folder);
            info.Game = Game;
            try
            {
                using (var f = new FileStream(unfinished, FileMode.Create, FileAccess.Write))
                {
                    SaveFile.Write(f, info, contents);
                    f.Flush(flushToDisk: true);
                }
                if (File.Exists(path)) File.Replace(unfinished, path, path + Backup);
                else File.Move(unfinished, path);
            }
            finally
            {
                if (File.Exists(unfinished)) File.Delete(unfinished);
            }
            return new SaveSlot(name, path, info, new FileInfo(path).Length);
        }

        /// <summary>
        /// Loads a save. If it is damaged or missing, the backup is used instead. <paramref name="contents"/> may be called a
        /// second time then, so it should build something new rather than change what is there.
        /// </summary>
        public SaveInfo Load(string name, Action<SaveInfo, Stream> contents) => Load(name, contents, out _);

        public SaveInfo Load(string name, Action<SaveInfo, Stream> contents, out bool fromBackup)
        {
            string path = PathOf(name);
            fromBackup = false;
            if (!Exists(name)) throw new SaveException($"There is no save called \"{name}\".");
            try
            {
                if (File.Exists(path)) return LoadFrom(path, contents);
            }
            catch (SaveException) when (File.Exists(path + Backup)) { }
            fromBackup = true;
            return LoadFrom(path + Backup, contents);
        }

        private SaveInfo LoadFrom(string path, Action<SaveInfo, Stream> contents)
        {
            using var f = File.OpenRead(path);
            return SaveFile.Read(f, contents, Game);
        }

        /// <summary>Deletes a save and its backup.</summary>
        public void Delete(string name)
        {
            File.Delete(PathOf(name));
            File.Delete(PathOf(name) + Backup);
        }

        private string PathOf(string name)
        {
            // The same names are refused everywhere, so a save folder can move between computers.
            if (string.IsNullOrWhiteSpace(name) || name.Length > 80 || name.Trim() != name || name.StartsWith(".") || name.EndsWith(".")
                || name.Any(c => c < 32 || "<>:\"/\\|?*".IndexOf(c) >= 0))
                throw new SaveException($"\"{name}\" cannot be used as the name of a save.");
            return Path.Combine(Folder, name + Extension);
        }
    }
}
