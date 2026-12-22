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
        PackReader _pack;
        double _x, _y, _farX, _farY;

        [SetUp]
        public void Open()
        {
            var pack = _pack = PackReader.Load(Repo.PackDir("synth"));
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
    }
}
