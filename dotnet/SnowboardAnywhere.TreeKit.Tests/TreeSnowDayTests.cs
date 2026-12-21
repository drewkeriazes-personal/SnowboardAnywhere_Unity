using NUnit.Framework;
using SnowboardAnywhere.Game.Trees.Kit;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.TreeKit.Tests
{
    /// <summary>
    /// The day's snow on the trees (<see cref="TreeSnowDay.OfDay"/>) against TS trees/snow.ts treeSnowState, run in Node
    /// on these inputs (new snow, Snow conditions, month, hour, clear sky): load, melt and ghost share.
    /// </summary>
    public class TreeSnowDayTests
    {
        [TestCase(0, SnowDay.mid, 2, 9, 1, 0.35, 0, 1, TestName = "a mid-winter morning")]
        [TestCase(1, SnowDay.fresh, 2, 9, 1, 1, 0, 1, TestName = "after a storm")]
        [TestCase(0, SnowDay.spring, 3, 9, 1, 0.0912, 0, 0, TestName = "a spring morning: no ghosts")]
        [TestCase(0, SnowDay.mid, 2, 14, 0.7, 0.35, 0.2752469135802469, 1, TestName = "the sun side melts by mid-afternoon")]
        [TestCase(0, SnowDay.spring, 4, 16, 1, 0.08039999999999999, 0.9, 0, TestName = "a clear spring afternoon")]
        [TestCase(0.3, SnowDay.mid, 12, 18, 0.9, 0.60785, 0.240975, 0.31640624999999983, TestName = "December evening, new snow")]
        [TestCase(0, SnowDay.fresh, 7, 12, 1, 0.22000000000000003, 0.05185185185185185, 0, TestName = "summer")]
        [TestCase(0.5, SnowDay.spring, 11, 13, 0.4, 0.76848, 0.1049382716049383, 0, TestName = "November spring snow")]
        [TestCase(0, SnowDay.mid, 1, 17.5, 0.1, 0.35, 0.042890625, 1, TestName = "overcast January dusk")]
        public void MatchesTs(double newSnow, SnowDay day, int month, double hour, double clear, double load, double melt, double ghost)
        {
            var s = TreeSnowDay.OfDay(newSnow, day, month, hour, clear);
            Assert.AreEqual(load, s.Load, 1e-12, "load (TS's, which never sheds: the decay is TreeShedTests')");
            Assert.AreEqual(melt, s.Melt, 1e-12, "melt");
            Assert.AreEqual(ghost, s.Ghost, 1e-12, "ghost");
        }

        [Test]
        public void AMonthOutOfRangeIsSummer() => Assert.AreEqual(0, TreeSnowDay.OfDay(0, SnowDay.mid, 13, 9, 1).Ghost);
    }
}
