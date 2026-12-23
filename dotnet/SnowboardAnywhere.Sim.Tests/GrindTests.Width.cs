using System;
using System.Linq;
using NUnit.Framework;
using static SnowboardAnywhere.Sim.Tests.Plane;

namespace SnowboardAnywhere.Sim.Tests
{
    /// <summary>Wide and narrow boxes, and the makes of rail: their sizes, and what the width does to the grind in Realistic.</summary>
    public partial class GrindTests
    {
        static JibShape Sized(JibType type, double width, RailTop top = RailTop.Round, JibProfile profile = JibProfile.Flat, double length = 12)
            => JibShape.Build(type, profile, length, 0, 20, 0, Hill, -Math.Tan(Hill * D) * 20, width, top);

        /// <summary>dropped onto `j` `t` m right of its middle, 1 m along, with nothing held after</summary>
        static Run On(JibShape j, double t, JumpMode mode = JumpMode.Real, double turn = 0) =>
            Drop(j, 1, t, v: 7, turn: turn, mode: mode, press: PressMode.On);

        [TestCase(0.0)]
        [TestCase(-1.0)]
        [TestCase(double.NaN)]
        [TestCase(double.PositiveInfinity)]
        [TestCase(100.0)]
        [TestCase(0.01)]
        public void AWidthThatIsNoneIsTheTypesOwn(double width)
        {
            foreach (var (type, half, stand) in new[] { (JibType.Rail, 0.04, 0.55), (JibType.Box, 0.225, 0.4) })
            {
                var j = Sized(type, width);
                Assert.That((j.HalfTop, j.Stand, j.FlatHalf, j.Calm), Is.EqualTo((half, stand, 0.0, 1.0)), type.ToString());
            }
        }

        [Test]
        public void EachMakeOfRailHasItsUsualWidthAndABoxHasNone()
        {
            Assert.That(Sized(JibType.Rail, 0, RailTop.FlatBar).HalfTop, Is.EqualTo(0.05));
            Assert.That(Sized(JibType.Rail, 0, RailTop.Double).HalfTop, Is.EqualTo(0.1));
            Assert.That(Sized(JibType.Rail, 0, RailTop.Tube).HalfTop, Is.EqualTo(0.2));
            Assert.That(Sized(JibType.Rail, 0.6, RailTop.Tube).Stand, Is.LessThan(0.6), "a tube lies in the snow");
            Assert.That((Sized(JibType.Box, 0, RailTop.Tube).Top, Sized(JibType.Box, 0, RailTop.Tube).HalfTop), Is.EqualTo((RailTop.Round, 0.225)));
        }

        [Test]
        public void OnAWideBoxHeStaysWhereHeLands([Values(-0.3, 0.3)] double t)
        {
            var wide = On(Sized(JibType.Box, 1.2), t);
            Assert.That(wide.R.Rail.Balance, Is.EqualTo(0).Within(0.05), "on the flat top he starts square");
            Ride(wide, 0.5, Save());
            Assert.That(wide.R.X, Is.EqualTo(t).Within(0.02));
            var plain = On(Sized(JibType.Box, 0), t);
            Ride(plain, 0.5, Save());
            Assert.That(plain.R.X, Is.EqualTo(0).Within(0.02), "the usual box draws him to its middle");
        }

        [Test]
        public void AWideBoxHoldsHimLongerThanANarrowOneOrARail()
        {
            double Lasts(JibShape j)
            {
                var run = On(j, 0);
                Ride(run, 20, until: _ => run.Ends.Count > 0);
                return run.Ends.Single().How == GrindExit.Side ? run.Ends[0].Time : double.PositiveInfinity;
            }
            double rail = Lasts(Sized(JibType.Rail, 0, length: 60)), narrow = Lasts(Sized(JibType.Box, 0.3, length: 60)),
                butter = Lasts(Sized(JibType.Box, 0.7, length: 60)), floor = Lasts(Sized(JibType.Box, 1.2, length: 60));
            TestContext.Out.WriteLine($"hands off he lasts {rail:F2} s on a rail, {narrow:F2} narrow box, {butter:F2} butter box, {floor:F2} dance floor");
            Assert.That(narrow, Is.EqualTo(rail).Within(0.25));
            Assert.That(butter, Is.GreaterThan(1.2 * rail));
            Assert.That(floor, Is.GreaterThan(1.3 * butter));
        }

        [Test]
        public void LosingItOnAWideBoxTakesHimToItsEdgeFirst([Values(-1.0, 1)] double side)
        {
            var j = Sized(JibType.Box, 1.2, length: 60);
            var run = On(j, 0);
            double before = double.NaN;
            Ride(run, 20, r => { if (r.Grinding) before = r.X; return new Input { Steer = side }; }, _ => run.Ends.Count > 0);
            Assert.That(run.Ends.Single().How, Is.EqualTo(GrindExit.Side));
            Assert.That(before * side, Is.EqualTo(j.HalfTop).Within(0.03), "no drop through the plastic");
        }

        [Test]
        public void ABoardslideLiesFlatOnAWideBox()
        {
            double Tip(double width)
            {
                var run = On(Sized(JibType.Box, width), 0, turn: 80);
                run.R.Rail.Balance = 0.4;
                Ride(run, 0.01);
                return Math.Abs(run.R.BrakePsi) / Math.Abs(run.R.Rail.Balance);
            }
            Assert.That(Tip(1.2), Is.EqualTo(Tip(0) * 0.45 / 1.2).Within(1e-3));
        }

        [Test]
        public void ArcadeKeepsOneFeelForEveryWidth()
        {
            var wide = On(Sized(JibType.Box, 1.2), 0.3, JumpMode.Arcade);
            Assert.That(Grind.Haste(wide.R), Is.EqualTo(1));
            Ride(wide, 0.5, Save());
            Assert.That(wide.R.X, Is.EqualTo(0).Within(0.02));
        }

        [Test]
        public void RidingIntoTheSideOfAWideBoxHitsItsEdge()
        {
            var j = Sized(JibType.Box, 1.2);
            j.Point(6, -1.6, out double x, out double y);
            var run = Start(j, x, y, Math.PI / 2, 6, PressMode.On);
            run.R.Z = run.Ground.groundHeight(x, y);
            Ride(run, 2, until: _ => run.Falls.Count > 0);
            Assert.That(run.Falls.Single(), Is.EqualTo(FallReason.Rail));
            Assert.That(run.R.X, Is.EqualTo(-j.HalfTop).Within(0.15));
        }

        [Test]
        public void AnUpPartClimbsAndHeRidesOverIt([Values(JibProfile.UpDown, JibProfile.UpFlatDown)] JibProfile profile)
        {
            var j = Sized(JibType.Rail, 0, RailTop.Tube, profile, 9);
            j.TopAt(1, out double up);
            j.TopAt(j.PlanLength - 1, out double down);
            Assert.That((Math.Atan(up) / D, down), Is.EqualTo((JibShape.UpDeg, -Math.Tan(Hill * D))).Within(1e-9));
            var run = Hopped(j, Save2(), v: 9);
            Assert.That(run.Ends.Single().How, Is.EqualTo(GrindExit.End));
        }

        static Func<Rider, double, Input> Save2() { var save = Save(); return (r, _) => save(r); }
    }
}
