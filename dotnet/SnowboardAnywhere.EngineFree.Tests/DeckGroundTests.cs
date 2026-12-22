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
    }
}
