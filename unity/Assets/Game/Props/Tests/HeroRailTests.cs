using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Game.World.Built;
using SnowboardAnywhere.Sim;
using UnityEngine;

namespace SnowboardAnywhere.Game.Props.Tests
{
    /// <summary>-heroes: the park's first flat bar in real materials, every other rail and box as it was</summary>
    public sealed class HeroRailTests
    {
        [TestCase(false, 0)]
        [TestCase(true, 1)]
        public void OneFlatBarIsDressed(bool heroes, int dressed)
        {
            JibShape Rail(double x, RailTop top) => JibShape.Build(JibType.Rail, JibProfile.Down, 11, x, 0, 0, 14, 0, 0, top);
            var jibs = new ParkJibs(new[] { Rail(0, RailTop.Round), Rail(5, RailTop.FlatBar), Rail(10, RailTop.FlatBar) }, heroes);
            try
            {
                var all = jibs.root.GetComponentsInChildren<MeshRenderer>();
                int built = all.Count(r => r.sharedMaterial == BuiltLook.Material);
                Assert.AreEqual(dressed * BuiltDetail.Levels, built);
                Assert.AreEqual(3 - dressed, all.Length - built);
                Assert.AreEqual(dressed, jibs.root.GetComponentsInChildren<LODGroup>().Length);
            }
            finally { Object.DestroyImmediate(jibs.root); }
        }
    }
}
