using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;

namespace SnowboardAnywhere.Game.Packs.SelfUpdate
{
    /// <summary>
    /// A release unzipped on Windows. tools/release/package.mjs puts two files in it for this: the helper and the list of
    /// the release's own files. A file that is not on the list is the player's, and an update leaves it where it is.
    /// </summary>
    public sealed class WindowsInstall : GameInstall
    {
        public const string HelperFile = UpdateFolder.Data + "/update/updater.exe", ListFile = UpdateFolder.Data + "/update/files.txt";

        public override string Platform => "win";

        WindowsInstall(string dir) : base(dir) { }

        /// <summary>the release in <paramref name="dir"/>; null for a build made any other way, which has no list or helper</summary>
        public static WindowsInstall Find(string dir) =>
            new[] { UpdateFolder.Exe, HelperFile, ListFile }.All(f => File.Exists(Path.Combine(dir, f))) ? new WindowsInstall(dir) : null;

        public override void Unpack(string zip, string top, CancellationToken cancel)
        {
            ReleaseZip.Unzip(zip, Folder.New, cancel, top);
            CheckWhole();
            KeepPlayersFiles(cancel);
            new SwapFiles().Copy(Path.Combine(Folder.Install, HelperFile), Folder.Helper);
            Flush.Tree(Folder.New, cancel);
        }

        /// <summary>the unpacked files are the ones the release lists, no more and no fewer</summary>
        void CheckWhole()
        {
            string list = Path.Combine(Folder.New, ListFile);
            if (!File.Exists(list)) throw new InvalidDataException("the update has no list of its files");
            var listed = Listed(Folder.New);
            var found = new HashSet<string>(FilesUnder(Folder.New, ""), StringComparer.OrdinalIgnoreCase);
            foreach (string need in new[] { UpdateFolder.Exe, HelperFile })
                if (!listed.Contains(need)) throw new InvalidDataException($"the update has no {need}");
            listed.SymmetricExceptWith(found);
            string odd = listed.FirstOrDefault();
            if (odd != null) throw new InvalidDataException($"the update is not whole: {odd}");
        }

        /// <summary>
        /// The player's files inside the folders the new version replaces, copied to the same places in it. One on a name
        /// the new version needs stops the update.
        /// </summary>
        void KeepPlayersFiles(CancellationToken cancel)
        {
            var ours = Listed(Folder.Install);
            foreach (string part in Directory.GetFileSystemEntries(Folder.New).Select(Path.GetFileName))
            {
                string installed = Path.Combine(Folder.Install, part);
                if (UpdateFolder.IsLink(installed)) throw new IOException($"{part} is a link to another folder");
                var files = Directory.Exists(installed) ? FilesUnder(installed, part + "/")
                    : File.Exists(installed) ? new[] { part } : Enumerable.Empty<string>();
                foreach (string file in files.Where(f => !ours.Contains(f)))
                {
                    cancel.ThrowIfCancellationRequested();
                    string kept = Path.Combine(Folder.New, file);
                    if (UpdateFolder.Exists(kept)) throw new IOException($"your own file {file} is where the update needs one");
                    Directory.CreateDirectory(Path.GetDirectoryName(kept));
                    File.Copy(Path.Combine(Folder.Install, file), kept);
                    File.SetAttributes(kept, FileAttributes.Normal); // a read-only copy could not be flushed
                }
            }
        }

        static HashSet<string> Listed(string dir) => new HashSet<string>(
            File.ReadAllLines(Path.Combine(dir, ListFile)).Where(l => l.Length > 0), StringComparer.OrdinalIgnoreCase);

        /// <summary>every file under a folder, as the list names them (a/b.txt after <paramref name="prefix"/>); throws on a link</summary>
        static IEnumerable<string> FilesUnder(string dir, string prefix)
        {
            foreach (string path in Directory.GetFileSystemEntries(dir))
            {
                string name = prefix + Path.GetFileName(path);
                if (UpdateFolder.IsLink(path)) throw new IOException($"{name} is a link to another folder");
                if (!Directory.Exists(path)) yield return name;
                else foreach (string file in FilesUnder(path, name + "/")) yield return file;
            }
        }

        public override void Restart(string version, IEnumerable<string> args)
        {
            var words = new[] { "swap", Process.GetCurrentProcess().Id.ToString(), version }.Concat(args);
            using var helper = Process.Start(new ProcessStartInfo(Folder.Helper, ProcessArgs.Join(words)) { UseShellExecute = false });
        }
    }

    /// <summary>Unpacked files, written through to the disk: a power cut after the swap must not leave the new version empty.</summary>
    static class Flush
    {
        public static void Tree(string dir, CancellationToken cancel)
        {
            foreach (string file in Directory.GetFiles(dir, "*", SearchOption.AllDirectories))
            {
                cancel.ThrowIfCancellationRequested();
                using var open = new FileStream(file, FileMode.Open, FileAccess.ReadWrite);
                open.Flush(true);
            }
        }
    }
}
