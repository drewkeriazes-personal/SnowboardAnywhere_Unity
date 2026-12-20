using NUnit.Framework;
using SnowboardAnywhere.EngineFree.Tests;
using SnowboardAnywhere.Game.Trees;
using SnowboardAnywhere.Pack;

namespace SnowboardAnywhere.Trees.Tests
{
    /// <summary>The tree cells stream round the nearer of the focus and the look-ahead point (TS Vegetation.update)</summary>
    public sealed class TreeStreamTests
    {
        TreeStream _stream;
        double _x, _y, _farX, _farY;

        [SetUp]
        public void Open()
        {
            var pack = PackReader.Load(Repo.PackDir("synth"));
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
    }
}
