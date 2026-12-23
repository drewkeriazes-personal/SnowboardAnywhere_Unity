using System;
using NUnit.Framework;
using SnowboardAnywhere.Sim;
using UnityEngine;
using B = SnowboardAnywhere.Game.RiderBody.RiderRig.B;
using Object = UnityEngine.Object;

namespace SnowboardAnywhere.Game.RiderBody.Tests
{
    /// <summary>
    /// A nose or tail slide as drawn: the board moves along itself until the rail is under the loaded end, with the hips still
    /// over the rail. A boardslide, a press in line and Arcade leave the board centred on it.
    /// </summary>
    public sealed class RailSlideDrawnTests
    {
        [Test]
        public void TheRailIsUnderTheLoadedEnd([Values(1, -1)] int end, [Values] bool sw)
        {
            var (board, hips) = Drawn(GrindStyle.Boardslide, end, sw);
            Assert.That(board, Is.EqualTo(-end * 0.4f).Within(0.08f), "the board's middle, out past the rail");
            Assert.That(hips, Is.EqualTo(0).Within(0.2f), "his weight over the rail");
        }

        [TestCase(GrindStyle.Boardslide, 0, JumpMode.Real)]
        [TestCase(GrindStyle.FiftyFifty, 1, JumpMode.Real)]
        [TestCase(GrindStyle.Boardslide, 1, JumpMode.Arcade)]
        public void OtherwiseTheBoardStaysCentred(GrindStyle style, int end, JumpMode mode) =>
            Assert.That(Drawn(style, end, false, mode).board, Is.EqualTo(0).Within(0.08f));

        /// <summary>how far the board's middle and the hips are drawn from the rail toward the sim's nose (m), after a second of it</summary>
        static (float board, float hips) Drawn(GrindStyle style, int end, bool sw, JumpMode mode = JumpMode.Real)
        {
            var root = new GameObject("rail slide");
            try
            {
                var view = new RiderView(root.transform);
                var r = new Rider(new PlaneGround(0), null) { JumpMode = mode };
                r.Reset(0, 0, 0);
                r.Switch = sw; r.Vy = 7;
                r.Rail.Jib = JibShape.Build(JibType.Rail, JibProfile.Flat, 8, 0, 0, 0, 5, 0);
                r.Rail.Style = style;
                if (style == GrindStyle.Boardslide) { r.BrakeAmt = r.BrakeSide = 1; r.BoardYaw = Math.PI / 2; }
                r.Pressing = end != 0; r.PressDir = r.Lean = r.LeanTarget = end;
                for (int i = 0; i < 60; i++) view.Update(r, 1 / 60f, false, false);
                var nose = view.Group.forward * (sw ? -1 : 1);
                float Along(Transform t) => Vector3.Dot(t.position - view.Group.position, nose);
                var at = (Along(view.Rig.board), Along(view.Rig[B.Hips]));
                view.Destroy();
                return at;
            }
            finally { Object.DestroyImmediate(root); }
        }
    }
}
