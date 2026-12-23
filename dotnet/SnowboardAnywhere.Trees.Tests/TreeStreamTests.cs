using System.IO;
using NUnit.Framework;
using SnowboardAnywhere.EngineFree.Tests;
using SnowboardAnywhere.Game.Trees;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Trees.Tests
{
    /// <summary>The tree cells stream round the nearer of the focus and the look-ahead point (TS Vegetation.update)</summary>
    public sealed class TreeStreamTests
    {
        TreeStream _stream;
        string _temp;
        PackReader _pack;
        double _x, _y, _farX, _farY;

        [SetUp]
        public void Open() => Open(Repo.PackDir("synth"));

        [TearDown]
        public void RemoveTemp()
        {
            if (_temp != null) Directory.Delete(_temp, true);
            _temp = null;
        }

        void Open(string dir)
        {
            var pack = _pack = PackReader.Load(dir);
            var contract = PackContract.Load(TestContext.CurrentContext.TestDirectory);
            // a 10 m reach and no hysteresis: a cell is in only with a point inside it, so each point's cell is told apart
            _stream = new TreeStream(new TreeGenerator(pack, contract, treeLines: false)) { Forest = 0, Reach = 10, StemHyst = 0 };
            var inst = pack.Meta.Instances;
            double cs = inst.CellSize;
            (_x, _y) = (inst.MinX + cs / 2, inst.MinY + cs / 2);
            (_farX, _farY) = (inst.MinX + (inst.CellsX - 0.5) * cs, inst.MinY + (inst.CellsY - 0.5) * cs);
        }

        /// <summary>updates until the builds this asks for are handed over</summary>
        void Settle(double x, double y, double aheadX, double aheadY)
        {
            _stream.Update(x, y, aheadX, aheadY);
            Repo.Until(() => _stream.Building == 0, () => _stream.Update(x, y, aheadX, aheadY), "the tree builds");
            _stream.Update(x, y, aheadX, aheadY);
        }

        [Test]
        public void WithTheAheadPointOnTheFocusOnlyTheFocusCellIsIn()
        {
            Settle(_x, _y, _x, _y);
            CollectionAssert.AreEquivalent(new[] { (0, 0) }, _stream.Cells.Keys);
        }

        [Test]
        public void TheAheadPointBringsInItsCellAndLeavingDropsIt()
        {
            Settle(_x, _y, _farX, _farY);
            CollectionAssert.AreEquivalent(new[] { (0, 0), (3, 3) }, _stream.Cells.Keys, "the focus's cell and the point's");
            Settle(_x, _y, _x, _y);
            CollectionAssert.AreEquivalent(new[] { (0, 0) }, _stream.Cells.Keys, "dropped once out of reach of both");
        }

        [Test]
        public void ANewBurialBuildsTheHeldCellsAgainAndTheSameOneLeavesThem()
        {
            Settle(_x, _y, _x, _y);
            var bare = _stream.Cells[(0, 0)];
            Settle(_x, _y, _x, _y);
            Assert.AreSame(bare, _stream.Cells[(0, 0)], "nothing changed: the cell stays");
            var feb = new TreeBurial(_pack, Snowpack.snowpackState(2, SnowDay.mid, 0));
            _stream.Generator.Burial = feb;
            Settle(_x, _y, _x, _y);
            var sunk = _stream.Cells[(0, 0)];
            Assert.AreNotSame(bare, sunk, "built again");
            Assert.AreSame(feb, sunk.Burial);
            Settle(_x, _y, _x, _y);
            Assert.AreSame(sunk, _stream.Cells[(0, 0)], "and then left alone");
        }

        /// <summary>a stream on a pack whose cell (0, 0) has a partial record, its first build failed; the bad file</summary>
        string OpenBroken()
        {
            _temp = Repo.TempPack();
            string bad = Path.Combine(_temp, "trees", "0_0.bin");
            Directory.CreateDirectory(Path.GetDirectoryName(bad));
            File.WriteAllBytes(bad, new byte[5]);
            Open(_temp);
            Settle(_x, _y, _x, _y);
            Assert.IsEmpty(_stream.Cells, "the build failed");
            return bad;
        }

        /// <summary>more updates than a try waits for, and its build handed over</summary>
        void PastATry()
        {
            for (int i = 0; i < 130; i++) _stream.Update(_x, _y, _x, _y);
            Settle(_x, _y, _x, _y);
        }

        [Test]
        public void AFailedCellIsTriedAgainAfterAWait()
        {
            File.Delete(OpenBroken());
            for (int i = 0; i < 20; i++) Settle(_x, _y, _x, _y);
            Assert.IsEmpty(_stream.Cells, "not at once");
            PastATry();
            CollectionAssert.AreEquivalent(new[] { (0, 0) }, _stream.Cells.Keys);
        }

        [Test]
        public void ACellThatKeepsFailingIsLeftAlone()
        {
            string bad = OpenBroken();
            for (int i = 0; i < 4; i++) PastATry();
            File.Delete(bad);
            for (int i = 0; i < 2; i++) PastATry();
            Assert.IsEmpty(_stream.Cells, "given up on");
            _stream.Forest = 1; // stems wanted: another build
            Settle(_x, _y, _x, _y);
            CollectionAssert.AreEquivalent(new[] { (0, 0) }, _stream.Cells.Keys, "tried at the new density");
        }
    }
}
