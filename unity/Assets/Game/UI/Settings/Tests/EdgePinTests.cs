using NUnit.Framework;
using UnityEngine;

namespace SnowboardAnywhere.Game.UI.Tests
{
    /// <summary>Where a HUD mark for a world point goes (the finish arrow's and the ghost marker's maths, TS TrialHud).</summary>
    public sealed class EdgePinTests
    {
        static readonly Vector2 Size = new Vector2(1000, 600);

        [Test]
        public void OnScreenInsideTheMargins()
        {
            Assert.True(EdgePin.OnScreen(new Vector3(0.5f, 0.5f, 10)), "the middle");
            Assert.True(EdgePin.OnScreen(new Vector3(0.95f, 0.5f, 10)), "inside 92 % of the width");
            Assert.False(EdgePin.OnScreen(new Vector3(0.97f, 0.5f, 10)), "past it");
            Assert.False(EdgePin.OnScreen(new Vector3(0.5f, 0.96f, 10)), "past 90 % of the height");
            Assert.False(EdgePin.OnScreen(new Vector3(0.5f, 0.5f, -10)), "behind the camera");
        }

        [Test]
        public void PinsToTheEdgeTowardThePoint()
        {
            var right = EdgePin.Pin(new Vector3(3, 0.5f, 10), Size, out float a);
            Assert.AreEqual(0.94f * Size.x, right.x, 1e-3, "right, at 88 % out");
            Assert.AreEqual(Size.y / 2, right.y, 1e-3);
            Assert.AreEqual(Mathf.PI / 2, a, 1e-5, "pointing right");
            var up = EdgePin.Pin(new Vector3(0.5f, 5, 10), Size, out a);
            Assert.AreEqual(0.075f * Size.y, up.y, 1e-3, "up, at 85 % out (panel y down)");
            Assert.AreEqual(0, a, 1e-5, "pointing up");
            var behind = EdgePin.Pin(new Vector3(0.9f, 0.5f, -10), Size, out a);
            Assert.Less(behind.x, Size.x / 2, "behind and to the right reads as to the left: mirrored");
            Assert.AreEqual(-Mathf.PI / 2, a, 1e-5);
            var centre = EdgePin.Pin(new Vector3(0.5f, 0.5f, -10), Size, out _);
            Assert.False(float.IsNaN(centre.x) || float.IsNaN(centre.y), "straight behind stays finite");
        }
    }
}
