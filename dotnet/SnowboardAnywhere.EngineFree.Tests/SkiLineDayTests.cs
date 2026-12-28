using NUnit.Framework;
using SnowboardAnywhere.Game.Riding;
using SnowboardAnywhere.Game.Sky;

namespace SnowboardAnywhere.EngineFree.Tests
{
    public class SkiLineDayTests
    {
        [TestCase(0, 0)]
        [TestCase(8.5, 0)]
        [TestCase(9.5, 1 - 5.5 * 5.5 / (6.5 * 6.5))]
        [TestCase(15, 1)]
        [TestCase(20, 1)]
        [TestCase(23.5, 0.5)]
        [TestCase(24, 0)]
        [TestCase(double.NaN, 0)]
        public void TheDayFillsUpFromFirstChair(double hour, double ridden) =>
            Assert.AreEqual((0, ridden), new SkiLineDay().At(hour, Cover.SunnySnow));

        [Test]
        public void AStormFillsInWhatWasRiddenAndLaterRidersStartAgain()
        {
            var day = new SkiLineDay();
            var (from, to) = day.At(12, Cover.Storm);
            Assert.AreEqual(from, to, "none in a storm");
            Assert.AreEqual((from, to), day.At(12, Cover.Off), "nor when it clears");
            Assert.AreEqual((from, 1.0), day.At(15, Cover.Off), "only the riders since");
        }

        [Test]
        public void AnotherDayIsAFreshStart()
        {
            var day = new SkiLineDay();
            day.At(14, Cover.Storm);
            Assert.AreEqual(0, day.At(10, Cover.Off).From);
        }
    }
}
