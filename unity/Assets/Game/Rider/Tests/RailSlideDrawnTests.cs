using System;
using NUnit.Framework;
using SnowboardAnywhere.Game.World;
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
            var (board, hips, _) = Drawn(GrindStyle.Boardslide, end, sw);
            Assert.That(board, Is.EqualTo(-end * 0.4f).Within(0.08f), "the board's middle, out past the rail");
            Assert.That(hips, Is.EqualTo(0).Within(0.2f), "his weight over the rail");
        }

        [TestCase(GrindStyle.Boardslide, 0, JumpMode.Real)]
        [TestCase(GrindStyle.FiftyFifty, 1, JumpMode.Real)]
        [TestCase(GrindStyle.Boardslide, 1, JumpMode.Arcade)]
        public void OtherwiseTheBoardStaysCentred(GrindStyle style, int end, JumpMode mode) =>
            Assert.That(Drawn(style, end, false, mode).board, Is.EqualTo(0).Within(0.08f));

        /// <summary>all but a slide on a rail, whose loaded end hangs past the steel</summary>
        [TestCase(GrindStyle.FiftyFifty, JibType.Rail)]
        [TestCase(GrindStyle.FiftyFifty, JibType.Box)]
        [TestCase(GrindStyle.Boardslide, JibType.Box)]
        public void TheLoadedEndLiesOnTheJib(GrindStyle style, JibType type)
        {
            foreach (int end in new[] { 1, -1 })
                foreach (bool sw in new[] { false, true })
                    Assert.That(Drawn(style, end, sw, JumpMode.Real, type).tip, Is.EqualTo(0).Within(0.005f), $"end {end}, switch {sw}");
        }

        /// <summary>
        /// swung across in 0.2 s on rails of every heading: drawn square by then, the knees giving a little as it stops, and
        /// the chest turned to the travel whichever way rounding tips the 90 degrees
        /// </summary>
        [Test]
        public void TheBoardIsDrawnWhereTheSteelHoldsIt()
        {
            float chestLeast = float.PositiveInfinity, chestMost = float.NegativeInfinity;
            for (int deg = 0; deg < 360; deg += 15)
            {
                double way = deg * Math.PI / 180;
                var root = new GameObject("rail swing");
                var view = new RiderView(root.transform);
                try
                {
                    var r = new Rider(new PlaneGround(0), null);
                    r.Reset(0, 0, way);
                    r.Vx = 7 * Math.Sin(way); r.Vy = 7 * Math.Cos(way); r.Speed = 7;
                    r.Rail.Jib = JibShape.Build(JibType.Rail, JibProfile.Flat, 8, 0, 0, way, 5, 0);
                    r.Rail.Asked = true; r.BrakeSide = 1;
                    float low = 0;
                    for (int i = -30; i < 60; i++)
                    {
                        r.BrakeAmt = Math.Max(0, Math.Min(1, i / 12.0));
                        r.BoardYaw = way + Math.PI / 2 * r.BrakeAmt;
                        view.Update(r, 1 / 60f, false, false);
                        low = Mathf.Min(low, view.KneeDip);
                        if (i != 15) continue;
                        var board = WorldFrame.Dir(new[] { Math.Sin(r.BoardYaw), Math.Cos(r.BoardYaw), 0.0 });
                        Assert.That(Vector3.Angle(view.Group.forward, board), Is.LessThan(4), $"{deg} deg: drawn, 0.05 s after it stopped");
                        Assert.That(low, Is.LessThan(-0.005f), "the knees give");
                    }
                    Assert.That(low, Is.GreaterThan(-0.08f), "only a little");
                    chestLeast = Mathf.Min(chestLeast, view.BlendedPose.torso.y);
                    chestMost = Mathf.Max(chestMost, view.BlendedPose.torso.y);
                }
                finally { view.Destroy(); Object.DestroyImmediate(root); }
            }
            Assert.That(chestMost - chestLeast, Is.LessThan(0.1f), "the chest turned as far on every heading (rad)");
        }

        /// <summary>
        /// after a second of it, how far the board's middle and the hips are drawn from the rail toward the sim's nose, and
        /// how far the loaded tip is over the jib's top (m)
        /// </summary>
        static (float board, float hips, float tip) Drawn(GrindStyle style, int end, bool sw, JumpMode mode = JumpMode.Real,
            JibType type = JibType.Rail)
        {
            var root = new GameObject("rail slide");
            try
            {
                var view = new RiderView(root.transform);
                var r = new Rider(new PlaneGround(0), null) { JumpMode = mode };
                r.Reset(0, 0, 0);
                r.Switch = sw; r.Vy = 7;
                r.Rail.Jib = JibShape.Build(type, JibProfile.Flat, 8, 0, 0, 0, 5, 0);
                r.Rail.Style = style;
                if (style == GrindStyle.Boardslide) { r.BrakeAmt = r.BrakeSide = 1; r.BoardYaw = Math.PI / 2; }
                r.Pressing = end != 0; r.PressDir = r.Lean = r.LeanTarget = end;
                for (int i = 0; i < 60; i++) view.Update(r, 1 / 60f, false, false);
                var nose = view.Group.forward * (sw ? -1 : 1);
                float Along(Transform t) => Vector3.Dot(t.position - view.Group.position, nose);
                var at = (Along(view.Rig.board), Along(view.Rig[B.Hips]),
                    view.Group.InverseTransformPoint(view.Rig.board.TransformPoint(0, 0, (sw ? -end : end) * RiderRig.BOARD_HALF)).y);
                view.Destroy();
                return at;
            }
            finally { Object.DestroyImmediate(root); }
        }
    }
}
