using System.IO;
using NUnit.Framework;
using SnowboardAnywhere.Game.World;
using UnityEngine;
using Object = UnityEngine.Object;

namespace SnowboardAnywhere.Game.Terrain.EditorTests
{
    /// <summary>
    /// -notreelines (TS Pack.treeLines null): the terrain's ground, which the rider, the rocks and the shrubs ride, has no
    /// worn tree lines, so their moguls go with them; by default vail's baked lines are in (skipped without the pack).
    /// </summary>
    public sealed class TerrainTreeLinesOffTests
    {
        [TestCase(true)]
        [TestCase(false)]
        public void TheGroundHasTheTreeLinesUnlessTheyAreOff(bool treeLines)
        {
            string dir = Path.Combine(PackStream.DefaultPacksDir(), "vail");
            if (!File.Exists(Path.Combine(dir, "meta.json"))) Assert.Ignore($"no vail pack at {dir}");
            var terrain = new GameObject("terrain test").AddComponent<TerrainLod>();
            try
            {
                terrain.Init(null, treeLines);
                Assert.That(terrain.Moguls.Ground.treeLines != null, Is.EqualTo(treeLines), "the worn tree lines in the ground");
                Assert.That(terrain.Moguls.Local.treeLines != null, Is.EqualTo(treeLines), "and in each worker's ground");
            }
            finally { Object.DestroyImmediate(terrain.gameObject); }
        }
    }
}
