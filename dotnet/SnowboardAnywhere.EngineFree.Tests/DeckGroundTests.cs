using NUnit.Framework;
using SnowboardAnywhere.Game.Roads;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.EngineFree.Tests
{
    /// <summary>The ride stands on the bridge decks' ground, so what the terrain under it says must come through.</summary>
    public sealed class DeckGroundTests
    {
        [Test]
        public void TheBuiltSnowComesThroughTheDecks()
        {
            var pack = PackReader.Load(Repo.PackDir("synth"));
            var ground = new DemGround(pack) { edits = new TerrainEdits() };
            Assert.That(new DeckGround(ground, new BridgeDecks()).Built, Is.SameAs(ground.edits), "else no ramp knows it is one");
        }

        [Test]
        public void TheAfternoonsBumpsComeThroughTheDecks() =>
            Assert.That(new DeckGround(new Bumpy(), new BridgeDecks()).SoftBumps(3, 4), Is.EqualTo(0.7), "else the ride never feels them");

        sealed class Bumpy : IGround, ISoftBumpGround
        {
            public double SoftBumps(double x, double y) => 0.7;
            public double groundHeight(double x, double y, double z = double.NaN) => 0;
            public double[] groundNormal(double x, double y, double[] o = null, double z = double.NaN) => new double[] { 0, 0, 1 };
            public double mogulAmp(double x, double y, bool render, double[] line) => 0;
            public double wornAt(double x, double y) => 0;
            public double[] maskSample(double x, double y, double[] o) => o;
            public double[] exposureAt(double x, double y, double[] o) => o;
            public int coarseFallbacks => 0;
            public bool physicsSampling { get; set; }
        }
    }
}
