using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using NUnit.Framework;
using SnowboardAnywhere.Game.Packs.SelfUpdate;

namespace SnowboardAnywhere.Packs.Tests.SelfUpdate
{
    /// <summary>The helper as shipped, over a pretend game whose exe is a Windows tool that prints and exits.</summary>
    [Platform("Win")]
    public class UpdaterExeTests
    {
        static readonly string Tool = Path.Combine(Environment.SystemDirectory, "whoami.exe");
        FakeGame _game;

        static string Updater()
        {
            var bin = new DirectoryInfo(AppContext.BaseDirectory); // .../SnowboardAnywhere.Packs.Tests/bin/<configuration>/net8.0
            return Path.Combine(bin.Parent.Parent.Parent.Parent.FullName,
                "SnowboardAnywhere.Updater", "bin", bin.Parent.Name, "net462", "updater.exe");
        }

        [SetUp]
        public void Make()
        {
            _game = new FakeGame();
            _game.Stage();
            File.Copy(Tool, _game.Folder.InstalledExe, true);
            File.Copy(Updater(), _game.Folder.Helper, true);
        }

        [TearDown]
        public void Drop() => _game.Dispose();

        static void Run(string exe, params string[] args)
        {
            using var run = Process.Start(new ProcessStartInfo(exe, ProcessArgs.Join(args)) { UseShellExecute = false });
            Assert.That(run.WaitForExit(30000), Is.True);
            Assert.That(run.ExitCode, Is.EqualTo(0));
        }

        string Data => File.ReadAllText(Path.Combine(_game.Install, "SnowboardAnywhere_Data", "level0"));

        [Test]
        public void ItSwapsTheNewVersionIn()
        {
            File.Copy(Tool, _game.Folder.NewExe, true);
            using var gone = Process.Start(new ProcessStartInfo(Tool) { UseShellExecute = false, RedirectStandardOutput = true });
            gone.WaitForExit();
            Run(_game.Folder.Helper, "swap", gone.Id.ToString(), "0.4.5", "-packs", "a b");
            Assert.That(Data, Does.EndWith(FakeGame.NewVersion));
            Assert.That(File.ReadAllBytes(_game.Folder.InstalledExe), Is.EqualTo(File.ReadAllBytes(Tool)));
        }

        [Test]
        public void OpenedAsTheGameItPutsTheOldVersionBack()
        {
            Assert.Throws<FaultyFiles.PowerCut>(() => new InstallSwap(_game.Folder, FaultyFiles.CutAt(9)).Run());
            Assert.That(File.ReadAllBytes(_game.Folder.InstalledExe), Is.EqualTo(File.ReadAllBytes(Updater())), "the helper stands in");
            Run(_game.Folder.InstalledExe);
            var wait = Stopwatch.StartNew(); // the stand-in hands over to the helper and quits
            while (_game.Folder.Pending && wait.ElapsedMilliseconds < 30000) Thread.Sleep(100);
            Assert.That(File.ReadAllBytes(_game.Folder.InstalledExe), Is.EqualTo(File.ReadAllBytes(Tool)));
            Assert.That(Data, Does.EndWith(FakeGame.OldVersion));
        }
    }
}
