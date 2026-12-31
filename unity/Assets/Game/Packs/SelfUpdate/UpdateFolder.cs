using System;
using System.IO;
using System.Linq;

namespace SnowboardAnywhere.Game.Packs.SelfUpdate
{
    /// <summary>
    /// The one folder an update writes in, beside the game so a rename into place never crosses a drive: the download, the
    /// unpacked new version, what it displaces, and the helper. Plain System.IO only: the Windows helper compiles it too.
    /// </summary>
    public sealed class UpdateFolder
    {
        public const string Name = ".sba-update";
        /// <summary>the program a Windows player opens, and the folder Unity needs beside it</summary>
        public const string Exe = "SnowboardAnywhere.exe", Data = "SnowboardAnywhere_Data";
        const string LockName = "lock";

        /// <summary>the folder that holds the game</summary>
        public string Install { get; }
        public string Dir { get; }
        /// <summary>the new version's files, laid out as beside the game</summary>
        public string New => Path.Combine(Dir, "new");
        public string Old => Path.Combine(Dir, "old");
        public string Journal => Path.Combine(Dir, "swap.txt");
        public string Helper => Path.Combine(Dir, "helper.exe");
        /// <summary>the helper's copy that takes the exe's place; gone from here once it has</summary>
        public string StandIn => Path.Combine(Dir, "standin.exe");
        public string InstalledExe => Path.Combine(Install, Exe);
        public string NewExe => Path.Combine(New, Exe);
        public string OldExe => Path.Combine(Old, Exe);

        public UpdateFolder(string install)
        {
            Install = install;
            Dir = Path.Combine(install, Name);
        }

        /// <summary>
        /// A swap was cut off with the helper standing in for the exe, or with no exe at all. Asked of the installed exe, not
        /// of <see cref="New"/>: a virus scanner can take the unpacked exe, and a player can unzip a whole game over this one.
        /// </summary>
        public bool Pending => File.Exists(Journal) && (!File.Exists(InstalledExe) || HelperStandsIn());

        bool HelperStandsIn()
        {
            if (!File.Exists(Helper)) return File.Exists(NewExe);
            return new FileInfo(Helper).Length == new FileInfo(InstalledExe).Length
                && File.ReadAllBytes(Helper).SequenceEqual(File.ReadAllBytes(InstalledExe));
        }

        /// <summary>held by whoever is changing the folder; null while someone else has it. A crash lets go of it.</summary>
        public FileStream TryLock()
        {
            Directory.CreateDirectory(Dir);
            try { return new FileStream(Path.Combine(Dir, LockName), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None); }
            catch (IOException) { return null; }
        }

        /// <summary>
        /// Everything but <paramref name="keep"/> (a file's name) deleted, the lock held by the caller. Not while the old
        /// version's parts are still in <see cref="Old"/> waiting to be put back.
        /// </summary>
        public void Clear(string keep = null)
        {
            if (Pending && HoldsParts()) throw new IOException("the last update was cut off and is not put back yet");
            foreach (string path in Directory.GetFileSystemEntries(Dir))
            {
                string name = Path.GetFileName(path);
                if (name == LockName || name == keep) continue;
                Remove(path);
            }
        }

        /// <summary>a file or a folder deleted, read-only files of the player's too; a link goes, not what it points at</summary>
        public static void Remove(string path)
        {
            bool link = IsLink(path), dir = Directory.Exists(path);
            if (dir && !link)
                foreach (string inside in Directory.GetFileSystemEntries(path)) Remove(inside);
            if (!link) File.SetAttributes(path, FileAttributes.Normal);
            if (dir) Directory.Delete(path);
            else File.Delete(path);
        }

        bool HoldsParts()
        {
            if (!Directory.Exists(Old)) return false;
            foreach (string path in Directory.GetFileSystemEntries(Old))
                if (!string.Equals(Path.GetFileName(path), Exe, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        public static bool Exists(string path) => File.Exists(path) || Directory.Exists(path);

        /// <summary>a junction or a symlink: deleting or copying through one reaches files outside the game</summary>
        public static bool IsLink(string path) => Exists(path) && (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0;
    }
}
