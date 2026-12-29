using System.Linq;
using Newtonsoft.Json;
using NUnit.Framework;
using SnowboardAnywhere.Game.UI.Map;
using SnowboardAnywhere.Pack;

namespace SnowboardAnywhere.Map.Tests
{
    /// <summary>The line the mountain view draws a lift along (DropZones.Lifts), from hand-built pack features.</summary>
    public sealed class LiftLineTests
    {
        static readonly LiftTowerRule Rule = JsonConvert.DeserializeObject<LiftTowerRule>(
            "{\"spacing\":140,\"gondolaHeight\":14,\"chairHeight\":11,\"gondolaTypes\":[\"gondola\"]}");

        static readonly double[] Low = { 0, 0, 1000 }, High = { 1000, 2000, 1500 };
        static readonly double[][] Towers = { new[] { 0.0, 1000, 1200, 14 }, new[] { 1000.0, 1000, 1300, 14 } };

        static MapLift Built(double[] a, double[] b, params double[][] towers)
        {
            var f = new Features();
            f.Lifts.Add(new LiftFeature { Name = "Lift", Type = "gondola", Stations = new[] { a, b }, Towers = towers });
            return DropZones.Lifts(f, Rule).Single();
        }

        /// <summary>the pack may list a lift's stations and towers from either end</summary>
        [TestCase(true)]
        [TestCase(false)]
        public void TheLineRunsFromTheBottomUpThroughItsBends(bool bottomFirst)
        {
            var l = bottomFirst ? Built(Low, High, Towers) : Built(High, Low, Towers.Reverse().ToArray());
            Assert.AreEqual(4, l.line.Length, "two bends between the two ends");
            CollectionAssert.AreEqual(new[] { 0.0, 8 }, l.line[0].Take(2), "the loading point, 8 m up its own leg");
            CollectionAssert.AreEqual(Towers[0], l.line[1]);
            CollectionAssert.AreEqual(Towers[1], l.line[2]);
            CollectionAssert.AreEqual(new[] { 1000.0, 1992 }, l.line[3].Take(2), "the unloading point");
            Assert.That(l.line.Select(p => p[2]), Is.Ordered, "rising all the way");
            Assert.Greater(l.line[0][2], 1000, "its ends have their heights");
        }

        [Test]
        public void AStraightLiftsLineIsItsTwoEnds()
        {
            var l = Built(Low, High, new[] { 505.0, 1000, 1240, 14 });
            Assert.AreEqual(2, l.line.Length);
            Assert.AreSame(l.bottom, l.line[0]);
            Assert.AreSame(l.top, l.line[1]);
        }
    }
}
