using System.IO;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Game.Packs.SelfUpdate;

namespace SnowboardAnywhere.Packs.Tests.SelfUpdate
{
    /// <summary>The swap: whatever cuts it off or holds a file, the exe the player opens is a whole game or the helper.</summary>
    public class InstallSwapTests
    {
        FakeGame _game;

        [SetUp]
        public void Make()
        {
            _game = new FakeGame();
            _game.Stage();
        }

        [TearDown]
        public void Drop() => _game.Dispose();

        static int StepsOfASwap()
        {
            using var game = new FakeGame();
            game.Stage();
            var files = FaultyFiles.CutAt(-1);
            Assert.That(new InstallSwap(game.Folder, files).Run(), Is.Null);
            return files.Steps;
        }

        [Test]
        public void TheNewVersionGoesInAndThePlayersFilesStay()
        {
            Assert.That(new InstallSwap(_game.Folder).Run(), Is.Null);
            _game.AssertWhole(FakeGame.NewVersion);
            Assert.That(File.Exists(Path.Combine(_game.Install, "SnowboardAnywhere_Data", "only-old")), Is.False);
            Assert.That(File.Exists(_game.Folder.Journal), Is.False);
        }

        /// <summary>the exe never stands alone: old with all its parts, new with all its parts, or the helper</summary>
        [Test]
        public void ACutAfterAnyStepLeavesAGameThatStarts()
        {
            int steps = StepsOfASwap(), helperUp = 0;
            Assert.That(steps, Is.GreaterThan(15));
            for (int cut = 0; cut < steps; cut++)
            {
                using var game = new FakeGame();
                game.Stage();
                Assert.Throws<FaultyFiles.PowerCut>(() => new InstallSwap(game.Folder, FaultyFiles.CutAt(cut)).Run());
                string when = $"after a cut before step {cut}";
                if (game.Exe == FakeGame.StandIn) helperUp++;
                else game.AssertWhole(game.Exe.EndsWith(FakeGame.NewVersion) ? FakeGame.NewVersion : FakeGame.OldVersion, when);

                bool wasIn = game.Exe.EndsWith(FakeGame.NewVersion);
                new InstallSwap(game.Folder).PutBack();
                game.AssertWhole(wasIn ? FakeGame.NewVersion : FakeGame.OldVersion, when + " and the recovery");
                Assert.That(game.Folder.Pending, Is.False, when);
            }
            Assert.That(helperUp, Is.GreaterThan(5), "the helper stood in while the parts moved");
        }

        [Test]
        public void ARecoveryCutAnywhereFinishesTheNextTime()
        {
            int steps = StepsOfASwap();
            for (int cut = 3; cut < steps; cut++)
                for (int again = 0; again < steps; again++)
                {
                    using var game = new FakeGame();
                    game.Stage();
                    Assert.Throws<FaultyFiles.PowerCut>(() => new InstallSwap(game.Folder, FaultyFiles.CutAt(cut)).Run());
                    if (!game.Folder.Pending) continue;
                    try { new InstallSwap(game.Folder, FaultyFiles.CutAt(again)).PutBack(); }
                    catch (FaultyFiles.PowerCut) { }
                    string when = $"cut before step {cut}, its recovery before step {again}";
                    if (game.Exe != FakeGame.StandIn) game.AssertWhole(FakeGame.OldVersion, when);
                    new InstallSwap(game.Folder).PutBack();
                    game.AssertWhole(FakeGame.OldVersion, when);
                }
        }

        [Test]
        public void AHeldFileIsTriedAgain()
        {
            int refused = 0;
            var files = new FaultyFiles((n, to) =>
                to.EndsWith("SnowboardAnywhere_Data") && refused++ < 2 ? new IOException("held") : null, tries: 3);
            Assert.That(new InstallSwap(_game.Folder, files).Run(), Is.Null);
            _game.AssertWhole(FakeGame.NewVersion);
        }

        [TestCase("D3D12")]
        [TestCase("NewPart")]
        [TestCase("SnowboardAnywhere_Data")]
        [TestCase("UnityPlayer.dll")]
        [TestCase("SnowboardAnywhere.exe")]
        public void AFileHeldForGoodPutsTheOldVersionBack(string part)
        {
            // refused on its way in only: the way back is free
            bool back = false;
            string into = Path.Combine(_game.Install, part);
            var files = new FaultyFiles((n, to) => !back && to == into && (back = true) ? new IOException("held") : null);
            Assert.That(new InstallSwap(_game.Folder, files).Run(), Is.EqualTo("held"));
            _game.AssertWhole(FakeGame.OldVersion);
            Assert.That(_game.Folder.Pending, Is.False);
        }

        [Test]
        public void ASecondRunningGameChangesNothing()
        {
            // its exe can't be replaced, on the way in or back
            var files = new FaultyFiles((n, to) => to == _game.Folder.InstalledExe ? new IOException("in use") : null);
            Assert.That(new InstallSwap(_game.Folder, files).Run(), Is.EqualTo("in use"));
            _game.AssertWhole(FakeGame.OldVersion);
        }

        [Test]
        public void WhenThePutBackIsHeldTooTheHelperStaysToTryAgain()
        {
            string data = Path.Combine(_game.Install, "SnowboardAnywhere_Data");
            var files = new FaultyFiles((n, to) => to == data ? new IOException("held") : null);
            Assert.Throws<IOException>(() => new InstallSwap(_game.Folder, files).Run());
            Assert.That(_game.Exe, Is.EqualTo(FakeGame.StandIn));
            new InstallSwap(_game.Folder).PutBack();
            _game.AssertWhole(FakeGame.OldVersion);
        }

        [Test]
        public void AHeldJournalAfterTheLastStepIsNoFailure()
        {
            var files = new FaultyFiles((n, to) =>
                to == _game.Folder.Journal && !File.Exists(_game.Folder.NewExe) ? new IOException("held") : null);
            Assert.That(new InstallSwap(_game.Folder, files).Run(), Is.Null);
            _game.AssertWhole(FakeGame.NewVersion);
            UpdateRun.Tidy(_game.Folder, tries: 1);
            Assert.That(Directory.Exists(_game.Folder.Dir), Is.False);
        }

        [Test]
        public void AFullDiskChangesNothing()
        {
            var files = new FaultyFiles((n, to) =>
                to == _game.Folder.StandIn ? new IOException("There is not enough space on the disk.") : null);
            Assert.That(new InstallSwap(_game.Folder, files).Run(), Does.Contain("space"));
            _game.AssertWhole(FakeGame.OldVersion);
        }

        [Test]
        public void ASwapWithNothingUnpackedSaysSo()
        {
            Directory.Delete(_game.Folder.New, true);
            Assert.That(new InstallSwap(_game.Folder).Run(), Does.Contain("gone"));
            _game.AssertWhole(FakeGame.OldVersion);
        }

        /// <summary>a virus scanner can take the unpacked exe while the parts move</summary>
        [Test]
        public void ANewExeThatVanishesPutsTheOldVersionBack()
        {
            var files = new FaultyFiles((n, to) =>
            {
                if (to == Path.Combine(_game.Install, "UnityPlayer.dll")) File.Delete(_game.Folder.NewExe);
                return null;
            });
            Assert.That(new InstallSwap(_game.Folder, files).Run(), Is.Not.Null);
            _game.AssertWhole(FakeGame.OldVersion);
            Assert.That(_game.Folder.Pending, Is.False);
        }

        /// <summary>with both exes gone it must fail out loud: the helper opens whatever the exe is, and that is the helper</summary>
        [Test]
        public void WithNoExeToPutBackItThrowsEveryTime()
        {
            Assert.Throws<FaultyFiles.PowerCut>(() => new InstallSwap(_game.Folder, FaultyFiles.CutAt(9)).Run());
            File.Delete(_game.Folder.NewExe);
            File.Delete(_game.Folder.OldExe);
            for (int i = 0; i < 2; i++) Assert.Throws<FileNotFoundException>(() => new InstallSwap(_game.Folder).PutBack());
            Assert.That(_game.Folder.Pending, Is.True);
        }

        [Test]
        public void AGameUnzippedOverACutOffSwapCanUpdateAgain()
        {
            Assert.Throws<FaultyFiles.PowerCut>(() => new InstallSwap(_game.Folder, FaultyFiles.CutAt(StepsOfASwap() - 3)).Run());
            FakeGame.WriteAll(_game.Install, FakeGame.Release(FakeGame.OldVersion));
            UpdateRun.Tidy(_game.Folder, tries: 1);
            Assert.That(Directory.Exists(_game.Folder.Dir), Is.False);
        }

        [Test]
        public void TheFolderIsNotClearedWhileItHoldsTheOldParts()
        {
            int lastMove = StepsOfASwap() - 3;
            Assert.Throws<FaultyFiles.PowerCut>(() => new InstallSwap(_game.Folder, FaultyFiles.CutAt(lastMove)).Run());
            UpdateRun.Tidy(_game.Folder, tries: 1);
            Assert.That(Directory.GetFileSystemEntries(_game.Folder.Old).Select(Path.GetFileName), Does.Contain("SnowboardAnywhere_Data"));
            new InstallSwap(_game.Folder).PutBack();
            _game.AssertWhole(FakeGame.OldVersion);
        }
    }
}
