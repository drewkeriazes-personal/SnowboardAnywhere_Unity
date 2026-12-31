using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using NUnit.Framework;
using SnowboardAnywhere.Game.Packs.SelfUpdate;

namespace SnowboardAnywhere.Packs.Tests.SelfUpdate
{
    /// <summary>Unpacking an update: only a whole release goes in, and the player's files inside the game come along.</summary>
    public class WindowsInstallTests
    {
        FakeGame _game;

        [SetUp]
        public void Make() => _game = new FakeGame();

        [TearDown]
        public void Drop() => _game.Dispose();

        void Unpack(byte[] zip)
        {
            Directory.CreateDirectory(_game.Folder.Dir);
            string file = Path.Combine(_game.Folder.Dir, "new.zip");
            File.WriteAllBytes(file, zip);
            WindowsInstall.Find(_game.Install).Unpack(file, FakeGame.Top(FakeGame.NewVersion), CancellationToken.None);
        }

        void Refused<T>(byte[] zip, string why) where T : Exception
        {
            Assert.That(Assert.Throws<T>(() => Unpack(zip)).Message, Does.Contain(why));
            _game.AssertWhole(FakeGame.OldVersion);
            Assert.That(File.Exists(Path.Combine(_game.Root, "escape.txt")), Is.False);
        }

        [Test]
        public void AReleaseUnpacksWithThePlayersFilesAndSwapsIn()
        {
            Unpack(FakeGame.Zip());
            Assert.That(File.ReadAllText(Path.Combine(_game.Folder.New, "SnowboardAnywhere_Data", "my-notes.txt")), Is.EqualTo("my notes"));
            Assert.That(File.Exists(Path.Combine(_game.Folder.New, "SnowboardAnywhere_Data", "only-old")), Is.False,
                "the old release's own file");
            Assert.That(File.Exists(Path.Combine(_game.Folder.New, "flutter-big.bat")), Is.False, "beside the game: never touched");
            Assert.That(new InstallSwap(_game.Folder).Run(), Is.Null);
            _game.AssertWhole(FakeGame.NewVersion);
        }

        [Test]
        public void AReadOnlyFileOfThePlayersComesAlong()
        {
            string notes = Path.Combine(_game.Install, "SnowboardAnywhere_Data", "my-notes.txt");
            File.SetAttributes(notes, FileAttributes.ReadOnly);
            Unpack(FakeGame.Zip());
            Assert.That(new InstallSwap(_game.Folder).Run(), Is.Null);
            _game.AssertWhole(FakeGame.NewVersion);
            UpdateRun.Tidy(_game.Folder, tries: 1);
            Assert.That(Directory.Exists(_game.Folder.Dir), Is.False, "the old copy is read-only and goes too");
        }

        [Test]
        public void ABuildMadeAnyOtherWayIsNoInstall()
        {
            File.Delete(Path.Combine(_game.Install, WindowsInstall.ListFile));
            Assert.That(WindowsInstall.Find(_game.Install), Is.Null);
        }

        [TestCase("../../../../../../escape.txt")]
        [TestCase("SnowboardAnywhere-Unity-0.4.5-win/../../../../../../escape.txt")]
        [TestCase("SnowboardAnywhere-Unity-0.4.5-win//escape.txt")]
        [TestCase("SnowboardAnywhere-Unity-0.4.5-win/..\\escape.txt")]
        [TestCase("SnowboardAnywhere-Unity-0.4.5-win/../n\u200dew/escape.txt")]
        [TestCase("another-folder/escape.txt")]
        public void AnEntryOutsideTheFolderIsRefused(string entry) =>
            Refused<InvalidDataException>(FakeGame.Zip(null, null, entry), "unsafe path");

        [Test]
        public void AZipOfAnotherVersionIsRefused() =>
            Refused<InvalidDataException>(FakeGame.Zip(top: FakeGame.Top("0.4.6")), "unsafe path");

        [Test]
        public void AMissingFileIsRefused()
        {
            var files = FakeGame.Release(FakeGame.NewVersion);
            files.Remove("UnityPlayer.dll");
            Refused<InvalidDataException>(FakeGame.Zip(files), "not whole: UnityPlayer.dll");
        }

        [Test]
        public void AFileNotOnTheListIsRefused() =>
            Refused<InvalidDataException>(FakeGame.Zip(null, null, FakeGame.Top(FakeGame.NewVersion) + "/extra.dll"),
                "not whole: extra.dll");

        [TestCase("NewPart/a.dll")]
        [TestCase("NewPart")]
        public void ThePlayersOwnFileOnANameTheUpdateNeedsStopsIt(string name)
        {
            _game.Players[name] = "mine too";
            FakeGame.WriteAll(_game.Install, new Dictionary<string, string> { [name] = "mine too" });
            Refused<IOException>(FakeGame.Zip(), $"your own file {name}");
        }

        [Test]
        public void ALinkInTheGameStopsIt()
        {
            string outside = Directory.CreateDirectory(Path.Combine(_game.Root, "outside")).FullName;
            File.WriteAllText(Path.Combine(outside, "a.txt"), "far away");
            try { Directory.CreateSymbolicLink(Path.Combine(_game.Install, "SnowboardAnywhere_Data", "linked"), outside); }
            catch (IOException) { Assert.Ignore("this Windows account may not make symlinks"); }
            Refused<IOException>(FakeGame.Zip(), "is a link");
            Assert.That(File.ReadAllText(Path.Combine(outside, "a.txt")), Is.EqualTo("far away"));
        }
    }
}
