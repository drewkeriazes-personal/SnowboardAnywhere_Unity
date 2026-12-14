using NUnit.Framework;
using SnowboardAnywhere.Game.UI.Map;

namespace SnowboardAnywhere.Map.Tests
{
    public sealed class LabelBoxesTests
    {
        [Test]
        public void TouchingBoxesAreFreeOverlappingAreNot()
        {
            var boxes = new LabelBoxes();
            boxes.Add(new LabelBox(0, 0, 10, 10));
            Assert.True(boxes.Free(new LabelBox(10, 0, 5, 5)), "touching on the right edge");
            Assert.True(boxes.Free(new LabelBox(0, 10, 5, 5)), "touching on the bottom edge");
            Assert.False(boxes.Free(new LabelBox(9.5f, 9.5f, 5, 5)), "half a pixel in");
            Assert.False(boxes.Free(new LabelBox(2, 2, 1, 1)), "inside");
            boxes.Clear();
            Assert.True(boxes.Free(new LabelBox(2, 2, 1, 1)), "cleared for the next frame");
        }

        [Test]
        public void WidthIsHalfTheSizeAndABitPerCharacter() => Assert.AreEqual(10 * 12 * 0.52f, LabelBoxes.Width("0123456789", 12));
    }
}
