using System.Collections.Concurrent;
using NUnit.Framework;

namespace SnowboardAnywhere.Terrain.Tests
{
    /// <summary>
    /// -notreelines (TS Pack.treeLines null): the terrain's ground, which the rider, the rocks and the shrubs ride, has no
    /// worn tree lines, so their moguls go with them; by default the pack's baked lines are in. Synth and vail both bake
    /// them (ignored without the pack).
    /// </summary>
    public sealed class TerrainTreeLinesOffTests
    {
        [TestCase("synth", true)]
        [TestCase("synth", false)]
        [TestCase("vail", true)]
        [TestCase("vail", false)]
        public void TheGroundHasTheTreeLinesUnlessTheyAreOff(string slug, bool treeLines)
        {
            var host = new TestHost();
            var t = Terrains.Open(Terrains.PackDir(slug), host, new ConcurrentQueue<string>(), treeLines);
            try
            {
                Assert.That(t.Moguls.Ground.treeLines != null, Is.EqualTo(treeLines), "the worn tree lines in the ground");
                Assert.That(t.Moguls.Local.treeLines != null, Is.EqualTo(treeLines), "and in each worker's ground");
            }
            finally { t.Close(); }
        }
    }
}
