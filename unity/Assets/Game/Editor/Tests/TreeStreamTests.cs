using System;
using System.IO;
using System.Text.RegularExpressions;
using System.Threading;
using NUnit.Framework;
using SnowboardAnywhere.Game.Trees;
using SnowboardAnywhere.Pack;
using UnityEngine;
using UnityEngine.TestTools;
using SnowboardAnywhere.Game.World;

namespace SnowboardAnywhere.Game.EditorTests
{
    /// <summary>FEAT-433 (U-44 review): a cell whose build fails is logged once, not at every frame or try</summary>
    public sealed class TreeStreamTests
    {
        string dir;

        [SetUp]
        public void MakePack()
        {
            string synth = Environment.GetEnvironmentVariable("SBA_SYNTH_PACK") ?? Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "..", "packs", "synth"));
            if (!File.Exists(Path.Combine(synth, "meta.json"))) Assert.Ignore($"no synth pack at {synth} (set SBA_SYNTH_PACK)");
            // the synth meta alone: no stand PNGs, so every cell builds from its record files, and 0_0's is a partial record
            dir = Path.Combine(Path.GetTempPath(), "sba-treestream-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path.Combine(dir, "trees"));
            File.Copy(Path.Combine(synth, "meta.json"), Path.Combine(dir, "meta.json"));
            File.WriteAllBytes(Path.Combine(dir, "trees", "0_0.bin"), new byte[5]);
        }

        [TearDown]
        public void RemovePack() { if (dir != null && Directory.Exists(dir)) Directory.Delete(dir, true); }

        [Test]
        public void FailedCellIsLoggedOnce()
        {
            var pack = PackReader.Load(dir);
            var stream = new TreeStream(new TreeGenerator(pack, ShippedContract.Value, treeLines: false)) { Forest = 0 };
            var inst = pack.Meta.Instances;
            double x = inst.MinX + inst.CellSize / 2, y = inst.MinY + inst.CellSize / 2;
            LogAssert.Expect(LogType.Exception, new Regex("InvalidDataException"));
            for (int i = 0; i < 300; i++) { stream.Update(x, y, x, y); Thread.Sleep(5); } // past the second try
            Assert.IsFalse(stream.Cells.ContainsKey((0, 0)), "the bad cell is not in");
            Assert.That(stream.Cells.Count, Is.GreaterThan(0), "the other cells are in");
            LogAssert.NoUnexpectedReceived();
        }

        /// <summary>U-45: a cell asked for stems that has none (no stand image) is built once, not again every frame</summary>
        [Test]
        public void StemlessCellIsBuiltOnce()
        {
            var pack = PackReader.Load(dir);
            var stream = new TreeStream(new TreeGenerator(pack, ShippedContract.Value, treeLines: false)) { Forest = 1 };
            var inst = pack.Meta.Instances;
            double x = inst.MinX + inst.CellSize * 1.5, y = inst.MinY + inst.CellSize * 1.5;
            int ready = 0;
            stream.CellReady += _ => ready++;
            LogAssert.Expect(LogType.Exception, new Regex("InvalidDataException"));
            for (int i = 0; i < 100; i++) { stream.Update(x, y, x, y); Thread.Sleep(10); }
            Assert.That(stream.Cells.Count, Is.GreaterThan(0));
            Assert.AreEqual(stream.Cells.Count, ready, "one CellReady a cell");
        }
    }
}
