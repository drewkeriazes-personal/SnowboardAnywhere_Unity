using NUnit.Framework;
using SnowboardAnywhere.Game.UI;

namespace SnowboardAnywhere.InputTests
{
    /// <summary>The menus' spatial focus move: distance along plus twice across, the off-row penalty, the 1 px cut.</summary>
    public sealed class NavFocusTests
    {
        /// <summary>a 100 x 20 box centred at (x, y), y down</summary>
        static NavRect Box(float x, float y) => new NavRect(x, y, y - 10, y + 10);

        [Test]
        public void UpAndDownWeighAcrossTwice()
        {
            var from = Box(0, 0);
            // straight below at 50 scores 50; 30 below and 15 across scores 60
            var others = new[] { Box(0, 50), Box(15, 30) };
            Assert.AreEqual(0, NavFocus.Best(from, others, Intent.down));
            // 30 below and 5 across scores 40
            Assert.AreEqual(1, NavFocus.Best(from, new[] { Box(0, 50), Box(5, 30) }, Intent.down));
            Assert.AreEqual(-1, NavFocus.Best(from, others, Intent.up), "nothing above");
        }

        [Test]
        public void LeftAndRightKeepToTheRow()
        {
            var from = Box(0, 0);
            // the row's item far right scores 300; a near one a row down scores 50 + 2 * 30 + 400
            var others = new[] { Box(300, 0), Box(50, 30) };
            Assert.AreEqual(0, NavFocus.Best(from, others, Intent.right));
            // overlapping rows have no gap, so no penalty: 50 + 2 * 15 beats 300
            Assert.AreEqual(1, NavFocus.Best(from, new[] { Box(300, 0), Box(50, 15) }, Intent.right));
            Assert.AreEqual(-1, NavFocus.Best(from, others, Intent.left));
        }

        [Test]
        public void AnItemOnePixelOrLessAlongIsNotInThatDirection()
        {
            var from = Box(0, 0);
            Assert.AreEqual(-1, NavFocus.Best(from, new[] { Box(0, 1) }, Intent.down));
            Assert.AreEqual(0, NavFocus.Best(from, new[] { Box(0, 1.5f) }, Intent.down));
        }

        [Test]
        public void ATieKeepsTheFirst()
        {
            Assert.AreEqual(0, NavFocus.Best(Box(0, 0), new[] { Box(-10, 40), Box(10, 40) }, Intent.down));
        }

        [Test]
        public void NaNBoundsBeforeLayoutScoreAsMathfDid()
        {
            // Mathf.Max(NaN, b) is b, so a focused box with no top yet still finds the row gap of a box a row down (510)
            // and the row's far item (300) wins; Math.Max would make that gap NaN, drop the penalty and pick the near one (110)
            var from = new NavRect(0, 0, float.NaN, 10);
            Assert.AreEqual(1, NavFocus.Best(from, new[] { Box(50, 30), Box(300, 0) }, Intent.right));
            var unlaid = new NavRect(float.NaN, float.NaN, float.NaN, float.NaN);
            Assert.AreEqual(-1, NavFocus.Best(Box(0, 0), new[] { unlaid }, Intent.right), "a NaN centre is never along");
        }
    }
}
