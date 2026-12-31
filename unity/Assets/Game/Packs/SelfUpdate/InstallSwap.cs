using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace SnowboardAnywhere.Game.Packs.SelfUpdate
{
    /// <summary>
    /// Puts the unpacked new version in place of the installed one on Windows, after the game has quit. The game starts only
    /// with all its parts beside the exe, and no call renames them all at once. So the helper stands in as the exe while the
    /// parts move, and the real exe comes back last: whenever this is cut off, the file the player opens is the old game,
    /// the new game, or the helper, which puts the old one back. Only names the new version has are touched.
    /// </summary>
    public sealed class InstallSwap
    {
        const string Swapped = "swap ", Added = "add ";
        readonly UpdateFolder _folder;
        readonly SwapFiles _files;

        public InstallSwap(UpdateFolder folder, SwapFiles files = null)
        {
            _folder = folder;
            _files = files ?? new SwapFiles();
        }

        /// <summary>
        /// Null when the new version is in, else why not, with the old one back in place. Throws when the old one could not
        /// be put back either: the helper is then still the exe, and opening it tries again.
        /// </summary>
        public string Run()
        {
            PutBack();
            if (!File.Exists(_folder.NewExe)) return "the unpacked update is gone";
            try
            {
                Swap();
                return null;
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                PutBack();
                return e.Message;
            }
        }

        void Swap()
        {
            if (Directory.Exists(_folder.Old)) UpdateFolder.Remove(_folder.Old);
            Directory.CreateDirectory(_folder.Old);
            _files.Copy(_folder.InstalledExe, _folder.OldExe);
            _files.Copy(_folder.Helper, _folder.StandIn);
            var names = Directory.GetFileSystemEntries(_folder.New).Select(Path.GetFileName)
                .Where(n => !string.Equals(n, UpdateFolder.Exe, StringComparison.OrdinalIgnoreCase))
                .OrderBy(n => n, StringComparer.Ordinal).ToList();
            _files.Write(_folder.Journal, string.Join("\n", names.Select(n => (UpdateFolder.Exists(Installed(n)) ? Swapped : Added) + n)));

            _files.Replace(_folder.StandIn, _folder.InstalledExe);
            foreach (string name in names)
            {
                if (UpdateFolder.Exists(Installed(name))) _files.Move(Installed(name), Old(name));
                _files.Move(New(name), Installed(name));
            }
            _files.Replace(_folder.NewExe, _folder.InstalledExe);
            // in for good: a journal that can't be deleted now goes with the folder
            try { _files.Delete(_folder.Journal); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }

        /// <summary>
        /// The old version back after a swap that was cut off; nothing to do otherwise. It can itself be cut off anywhere
        /// and run again.
        /// </summary>
        public void PutBack()
        {
            if (!_folder.Pending) return;
            foreach (string line in ((IEnumerable<string>)File.ReadAllLines(_folder.Journal)).Reverse())
            {
                bool added = line.StartsWith(Added, StringComparison.Ordinal);
                string name = line.Substring((added ? Added : Swapped).Length);
                bool displaced = !added && UpdateFolder.Exists(Old(name));
                if ((displaced || added) && UpdateFolder.Exists(Installed(name)) && !UpdateFolder.Exists(New(name)))
                    _files.Move(Installed(name), New(name));
                if (displaced) _files.Move(Old(name), Installed(name));
            }
            // the stand-in never got in when it is still here: the exe is the old one, maybe held by a second running game
            if (!File.Exists(_folder.StandIn) || !File.Exists(_folder.InstalledExe))
            {
                // the journal stays: without it the helper would open itself as the game, again and again
                if (!File.Exists(_folder.OldExe)) throw new FileNotFoundException("the old version's program is gone");
                _files.Replace(_folder.OldExe, _folder.InstalledExe);
            }
            _files.Delete(_folder.Journal);
        }

        string Installed(string name) => Path.Combine(_folder.Install, name);
        string New(string name) => Path.Combine(_folder.New, name);
        string Old(string name) => Path.Combine(_folder.Old, name);
    }
}
