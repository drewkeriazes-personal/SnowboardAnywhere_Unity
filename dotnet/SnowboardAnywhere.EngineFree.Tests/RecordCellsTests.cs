using System;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Pack;

namespace SnowboardAnywhere.EngineFree.Tests
{
    /// <summary>RecordCells without Unity: a broken cell file reads as empty and is reported; an unlisted cell is never read.</summary>
    public sealed class RecordCellsTests
    {
        string _pack;

        [SetUp] public void Make() => _pack = Repo.TempPack();

        [TearDown] public void Clean() { if (_pack != null) Directory.Delete(_pack, true); }

        [Test]
        public void ABrokenFileIsEmptyAndLogged()
        {
            Directory.CreateDirectory(Path.Combine(_pack, "rocks"));
            File.WriteAllBytes(Path.Combine(_pack, "rocks", "0_0.bin"), new byte[5]);
            var log = new List<string>();
            var cells = new RecordCells(PackReader.Load(_pack), "rocks", null, m => { lock (log) log.Add(m); });
            var c = cells.Want(0, 0);
            Repo.Until(() => c.Records != null, () => { }, "the cell's read");
            Assert.IsEmpty(c.Records);
            lock (log) Assert.That(log, Has.Count.EqualTo(1).And.Some.StartsWith("rocks/0_0.bin: "));
        }

        [Test]
        public void AnUnlistedCellIsEmptyWithNoRead()
        {
            var cells = new RecordCells(PackReader.Load(_pack), "rocks", new[] { "1_0" }, _ => { });
            Assert.IsEmpty(cells.Want(0, 0).Records, "empty at once, before any worker could run");
        }

        [Test]
        public void NeedsALogSink() =>
            Assert.Throws<ArgumentNullException>(() => new RecordCells(PackReader.Load(_pack), "rocks", null, null));
    }
}
