using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Threading;
using NUnit.Framework;
using SnowboardAnywhere.Game.Packs.SelfUpdate;

namespace SnowboardAnywhere.Packs.Tests.SelfUpdate
{
    /// <summary>
    /// A game unzipped as Drew unzips one (a folder in a folder of the same name), its parts named as in a real release,
    /// with files of the player's own in it.
    /// </summary>
    sealed class FakeGame : IDisposable
    {
        public const string OldVersion = "0.4.4", NewVersion = "0.4.5", StandIn = "the helper";
        const string Notes = "SnowboardAnywhere_Data/my-notes.txt";

        public string Root { get; } = FakePack.TempDir();
        public string Install { get; }
        public UpdateFolder Folder { get; }
        public Dictionary<string, string> Players { get; } = new Dictionary<string, string>
        {
            ["flutter-big.bat"] = "mine", ["packs/vail/meta.json"] = "my pack", [Notes] = "my notes",
        };

        public FakeGame()
        {
            string name = Top(OldVersion);
            Install = Path.Combine(Root, "Downloads", name, name);
            Folder = new UpdateFolder(Install);
            WriteAll(Install, Release(OldVersion));
            WriteAll(Install, Players);
        }

        /// <summary>a process a test opened may still be closing</summary>
        public void Dispose()
        {
            for (int tries = 50; ; tries--)
            {
                try
                {
                    Directory.Delete(Root, true);
                    return;
                }
                catch (Exception e) when (tries > 0 && (e is IOException || e is UnauthorizedAccessException)) { Thread.Sleep(100); }
            }
        }

        public static string Top(string version) => $"SnowboardAnywhere-Unity-{version}-win";

        /// <summary>a release's files; the new one has a part the old one had not, and drops a file inside a folder</summary>
        public static Dictionary<string, string> Release(string version)
        {
            var files = new[]
            {
                "SnowboardAnywhere.exe", "UnityPlayer.dll", "D3D12/D3D12Core.dll", "MonoBleedingEdge/etc/mono.config", "README.txt",
                "SnowboardAnywhere_Data/level0", WindowsInstall.HelperFile,
                version == OldVersion ? "SnowboardAnywhere_Data/only-old" : "NewPart/a.dll",
            }.ToDictionary(f => f, f => $"{f} {version}");
            files[WindowsInstall.HelperFile] = StandIn;
            files[WindowsInstall.ListFile] = string.Join("\n", files.Keys.Append(WindowsInstall.ListFile)) + "\n";
            return files;
        }

        public static void WriteAll(string dir, Dictionary<string, string> files)
        {
            foreach (var (name, text) in files)
            {
                string path = Path.Combine(dir, name);
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                File.WriteAllText(path, text);
            }
        }

        /// <summary>the new version as a zip, with these files instead of its own when given</summary>
        public static byte[] Zip(Dictionary<string, string> files = null, string top = null, params string[] rawEntries)
        {
            using var bytes = new MemoryStream();
            using (var zip = new ZipArchive(bytes, ZipArchiveMode.Create, true))
            {
                foreach (var (name, text) in files ?? Release(NewVersion)) Add(zip, $"{top ?? Top(NewVersion)}/{name}", text);
                foreach (string name in rawEntries) Add(zip, name, "x");
            }
            return bytes.ToArray();
        }

        static void Add(ZipArchive zip, string name, string text)
        {
            using var writer = new StreamWriter(zip.CreateEntry(name).Open());
            writer.Write(text);
        }

        /// <summary>the new version unpacked and the helper beside it, as they are when the game quits</summary>
        public void Stage()
        {
            WriteAll(Folder.New, Release(NewVersion));
            File.WriteAllText(Path.Combine(Folder.New, Notes), Players[Notes]);
            File.WriteAllText(Folder.Helper, StandIn);
        }

        public string Exe => File.ReadAllText(Folder.InstalledExe);

        /// <summary>the version the exe is, with every file of that release beside it and all the player's as they were</summary>
        public void AssertWhole(string version, string when = "")
        {
            foreach (var (name, text) in Release(version).Concat(Players))
            {
                string path = Path.Combine(Install, name);
                Assert.That(File.Exists(path) ? File.ReadAllText(path) : null, Is.EqualTo(text), $"{name} {when}");
            }
        }
    }

    /// <summary>the disk steps, one of them cut off or refused</summary>
    sealed class FaultyFiles : SwapFiles
    {
        /// <summary>the process is gone: nothing after it runs, no handler either</summary>
        public sealed class PowerCut : Exception { }

        readonly Func<int, string, Exception> _fault;
        public int Steps { get; private set; }

        public FaultyFiles(Func<int, string, Exception> fault, int tries = 1) : base(new int[tries - 1]) { _fault = fault; }

        public static FaultyFiles CutAt(int step) => new FaultyFiles((n, to) => n == step ? new PowerCut() : null);

        protected override void Step(string to)
        {
            if (_fault(Steps++, to) is { } e) throw e;
        }
    }
}
