using System.Threading.Tasks;
using NUnit.Framework;
using SnowboardAnywhere.Game.Terrain;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Terrain.Tests
{
    /// <summary>
    /// The mogul shape travels with the terrain: each <see cref="TerrainMoguls"/> builds its bumps, on the main thread and
    /// on every worker, with the shape it was made with, and two terrains on one pack keep theirs apart. On the synth
    /// pack's mogul field on the moguls-synth trace's line; ignored without packs/synth (SBA_PACKS).
    /// </summary>
    public sealed class TerrainMogulShapeTests
    {
        const double X = 305;

        [Test]
        public void EachTerrainBuildsItsOwnShapeOnEveryThread()
        {
            var pack = PackReader.Load(Terrains.PackDir("synth"));
            pack.LoadAllTiles();
            var ported = new TerrainMoguls(pack, true, MogulShape.Ported);
            var plain = new TerrainMoguls(pack);
            // the first point up the moguls-synth trace's line (from its start, heading north) with a real field
            double y = -400;
            for (var line = new double[1]; y < 400 && ported.Ground.mogulAmp(X, y, false, line) < 0.3; y += 2) { }
            Assert.AreSame(MogulShape.Default, plain.Shape, "no shape: the default");
            Assert.AreSame(MogulShape.Ported, ported.Ground.mogulShape);

            double wantPorted = Bump(ported.Ground, y, MogulShape.Ported), wantDefault = Bump(ported.Ground, y, MogulShape.Default);
            Assert.AreNotEqual(wantPorted, wantDefault, "a point where the two shapes differ");
            Assert.AreEqual(wantPorted, ported.Ground.bumpAt(X, y), "the sim's ground");
            Assert.AreEqual(wantDefault, plain.Ground.bumpAt(X, y));

            double trench = ported.Ground.trenchAt(X, y);
            // one worker, both terrains in turn: each gets a ground of its own shape, not the other one's
            var (p1, d1, p2) = Task.Run(() => (ported.Delta(X, y, 1), plain.Delta(X, y, 1), ported.Delta(X, y, 1))).Result;
            Assert.AreEqual(trench + wantPorted, p1, "a worker's ground for the ported terrain");
            Assert.AreEqual(trench + wantDefault, d1, "the same worker's for the default one");
            Assert.AreEqual(p1, p2, "and back");
        }

        /// <summary>the bump <paramref name="g"/>'s season puts at (X, y), on a field of <paramref name="shape"/></summary>
        static double Bump(DemGround g, double y, MogulShape shape)
        {
            var line = new double[1];
            double amp = g.mogulAmp(X, y, false, line);
            Assert.Greater(amp, 0.005, "a mogul field on the trace's line");
            var f = g.fallAt(X, y, new double[2]);
            return Moguls.mogulHeight(shape, X, y, amp, f[0], f[1], g.mogulCreep, line[0]);
        }
    }
}
