using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;

namespace SnowboardAnywhere.Game.Packs.SelfUpdate
{
    /// <summary>
    /// The app on a Mac. It is one bundle, and macOS can exchange two of them in one step while the old one runs, so there
    /// is no helper and no moment without an app. Files the game downloads itself carry no quarantine mark, so the new
    /// version opens without asking again.
    /// </summary>
    public sealed class MacInstall : GameInstall
    {
        const uint RenameSwap = 2;
        const int ToolTimeoutMs = 120000;
        const string AppName = "SnowboardAnywhere.app";

        readonly string _app;
        string Unpacked => Path.Combine(Folder.New, AppName);

        public override string Platform => "mac";

        MacInstall(string app) : base(Path.GetDirectoryName(app)) { _app = app; }

        /// <summary>the app whose Contents folder the player runs from (Application.dataPath); null when it is not an app</summary>
        public static MacInstall Find(string contents)
        {
            string app = Path.GetDirectoryName(contents);
            return app != null && app.EndsWith(".app", StringComparison.Ordinal) ? new MacInstall(app) : null;
        }

        // an app still carrying its download mark runs from a hidden read-only copy, which an update can't change
        public override string Refusal => _app.Contains("/AppTranslocation/")
            ? "macOS is running a hidden copy of the app; clear its download block once (PLAY.md, Mac, step 3)" : base.Refusal;

        public override void Unpack(string zip, string top, CancellationToken cancel)
        {
            // ditto keeps the exec bits, which .NET's unzip drops; it unpacks only a zip whose every entry passed first
            string raw = Path.Combine(Folder.Dir, "raw");
            using (var z = ZipFile.OpenRead(zip))
                foreach (var entry in z.Entries) ReleaseZip.Target(Path.GetFullPath(raw), entry, top);
            Tool("/usr/bin/ditto", "-x", "-k", zip, raw);
            cancel.ThrowIfCancellationRequested();
            Directory.CreateDirectory(Folder.New);
            Directory.Move(Path.Combine(raw, top, AppName), Unpacked);
            Tool("/usr/bin/xattr", "-dr", "com.apple.quarantine", Unpacked);
            Tool("/usr/bin/codesign", "--verify", "--deep", "--strict", Unpacked);
            Flush.Tree(Unpacked, cancel);
        }

        public override void Restart(string version, IEnumerable<string> args)
        {
            if (RenameExchange(Unpacked, _app, RenameSwap) != 0)
                throw new IOException($"macOS did not let the new app in (error {Marshal.GetLastWin32Error()})");
            const string wait = "while kill -0 \"$1\" 2>/dev/null; do sleep 0.2; done; shift; exec /usr/bin/open -n \"$@\"";
            var words = new[] { "-c", wait, "sh", Process.GetCurrentProcess().Id.ToString(), _app, "--args" }
                .Concat(args).Concat(new[] { "-updated", version });
            try
            {
                using var opener = Process.Start(new ProcessStartInfo("/bin/sh", ProcessArgs.Join(words)) { UseShellExecute = false });
            }
            catch
            {
                RenameExchange(Unpacked, _app, RenameSwap); // this game plays on, so it needs its own files back
                throw;
            }
        }

        static void Tool(string file, params string[] words)
        {
            using var run = Process.Start(new ProcessStartInfo(file, ProcessArgs.Join(words)) { UseShellExecute = false });
            if (!run.WaitForExit(ToolTimeoutMs))
            {
                run.Kill();
                throw new TimeoutException($"{Path.GetFileName(file)} did not finish");
            }
            if (run.ExitCode != 0) throw new IOException($"{Path.GetFileName(file)} failed on the new app (exit code {run.ExitCode})");
        }

        [DllImport("libSystem.dylib", EntryPoint = "renamex_np", SetLastError = true)]
        static extern int RenameExchange(string from, string to, uint flags);
    }
}
