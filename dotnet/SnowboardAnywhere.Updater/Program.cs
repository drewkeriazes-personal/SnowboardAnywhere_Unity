using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using SnowboardAnywhere.Game.Packs.SelfUpdate;

namespace SnowboardAnywhere.Updater
{
    /// <summary>
    /// Two jobs in one small program. As helper.exe in the update folder it waits for the game to quit, swaps the new
    /// version in (<c>swap</c>) or puts the old one back (<c>recover</c>), and opens the game. As SnowboardAnywhere.exe, where
    /// it stands only while a swap is not finished, it starts the helper to put the old version back.
    /// </summary>
    static class Program
    {
        const int ExitWaitMs = 60000, LockTries = 60, LockWaitMs = 500;
        const string Downloads = "https://github.com/drewkeriazes/releases";

        static int Main(string[] args)
        {
            string self = Process.GetCurrentProcess().MainModule.FileName, dir = Path.GetDirectoryName(self);
            try
            {
                if (string.Equals(Path.GetFileName(self), UpdateFolder.Exe, StringComparison.OrdinalIgnoreCase))
                    return StandIn(new UpdateFolder(dir), args);
                if (Path.GetFileName(dir) != UpdateFolder.Name || args.Length < 3) return 2;
                return Help(new UpdateFolder(Path.GetDirectoryName(dir)), args[0], int.Parse(args[1]), args[2], args.Skip(3));
            }
            catch (Exception e)
            {
                Say($"An update could not be finished: {e.Message}\n\nClose every copy of the game and open it again. If this comes back, "
                    + $"restart the PC, or download the game again: {Downloads}");
                return 1;
            }
        }

        static int StandIn(UpdateFolder folder, string[] args)
        {
            if (!File.Exists(folder.Helper))
                throw new FileNotFoundException($"the folder {UpdateFolder.Name} beside the game is gone");
            using (var held = folder.TryLock())
                if (held == null) return 0; // the swap is under way, and opens the game when it is done
            Start(folder.Helper, new[] { "recover", Process.GetCurrentProcess().Id.ToString(), "-" }.Concat(args));
            return 0;
        }

        static int Help(UpdateFolder folder, string job, int waitFor, string version, IEnumerable<string> args)
        {
            if (!Exited(waitFor)) return 1; // the game never quit: it is still the installed one, untouched
            string failed;
            using (Lock(folder))
            {
                var swap = new InstallSwap(folder);
                if (job == "swap") failed = swap.Run();
                else
                {
                    swap.PutBack();
                    failed = "the last try was cut off";
                }
            }
            Start(folder.InstalledExe, args.Concat(failed == null ? new[] { "-updated", version } : new[] { "-updateFailed", failed }));
            return 0;
        }

        static bool Exited(int id)
        {
            try
            {
                using (var process = Process.GetProcessById(id)) return process.WaitForExit(ExitWaitMs);
            }
            catch (ArgumentException) { return true; } // no such process
        }

        static FileStream Lock(UpdateFolder folder)
        {
            for (int i = 0; i < LockTries; i++)
            {
                if (folder.TryLock() is { } held) return held;
                Thread.Sleep(LockWaitMs);
            }
            throw new IOException("another copy of the game is updating");
        }

        static void Start(string file, IEnumerable<string> args)
        {
            using (Process.Start(new ProcessStartInfo(file, ProcessArgs.Join(args)) { UseShellExecute = false })) { }
        }

        static void Say(string text) => MessageBox(IntPtr.Zero, text, "SnowboardAnywhere", 0x10); // an error icon and OK

        [DllImport("user32.dll", EntryPoint = "MessageBoxW", CharSet = CharSet.Unicode)]
        static extern int MessageBox(IntPtr owner, string text, string caption, uint type);
    }
}
