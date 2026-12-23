using System;
using NUnit.Framework;
using SnowboardAnywhere.Game.UI;
using SnowboardAnywhere.Sim;
using SnowboardAnywhere.Sim.Tests;
using static SnowboardAnywhere.Sim.Tests.Plane;

namespace SnowboardAnywhere.Hud.Tests
{
    /// <summary>The one balance meter over his head: which balance it has, and that it is there, whole, whenever there is one.</summary>
    public class BalanceMeterTests
    {
        const double Frame = 1 / 60.0;
        static BalanceReading Press(double at, double end = 1) => new BalanceReading(false, at, end);
        static BalanceReading Rail(double at, double slams = 0, double hard = BalanceReading.Usual) =>
            new BalanceReading(true, at, slams, hard);

        static BalanceMeterState After(params (double Seconds, BalanceReading Now)[] spells)
        {
            var m = new BalanceMeterState();
            foreach (var (seconds, now) in spells)
                for (double t = 0; t < seconds; t += Frame) m.Update(Frame, now);
            return m;
        }

        public enum Way { Press, Butter, HalfButter, AcrossButter, RoundButter, Air, AirPressed, AirSwitch }

        /// <summary>
        /// he rides or drops onto a rail each way there is, and goes off its end: on every frame with a balance the meter is up, and
        /// it neither blinks nor jumps as one balance gives over to the other
        /// </summary>
        [Test]
        public void TheMeterIsThereEveryWayOntoARail([Values] Way way, [Values(-1, 1)] int end, [Values] JibType type)
        {
            const double y = 18;
            var ground = ParkPlane.Falling(15);
            var jib = JibShape.Build(type, JibProfile.Down, 10, 0, y, 0, 15, -Math.Tan(15 * D) * y);
            ground.Edits = new TerrainEdits();
            ground.Edits.Add(jib);
            var h = new SwingHands(9, SnowTriggers.Dig, ground: ground);
            var r = h.R;
            r.Jibs = new[] { jib };
            bool air = way >= Way.Air, pressed = way != Way.Air && way != Way.AirSwitch;
            if (way == Way.AirSwitch) { r.TurnRound(); r.Heading = r.TravelYaw = 0; r.BoardYaw = 0; }
            if (air)
            {
                r.X = 0.1; r.Y = y + 2;
                r.Z = jib.TopAt(2, out _) + 0.5;
                r.OnGround = false;
            }
            double swing = way switch
            {
                Way.Butter => 1.6, Way.HalfButter => 1.4, Way.AcrossButter => 1.2, Way.RoundButter => 0.8, _ => 99,
            };

            var m = new BalanceMeterState();
            bool grind = false, butter = false, up = false;
            int step = 0, blinks = 0;
            double marker = 0, level = 0, most = 0, turned = 0;
            h.Ride(3.5, s =>
            {
                s.Press(pressed && s.T > 0.4 - (air ? 1 : 0) ? end : 0);
                s.R2 = s.T > swing ? 1 : 0;
                butter |= r.Triggers.Buttering && !r.Grinding;
                grind |= r.Grinding;
                if (step++ % 2 != 0) return; // two sim steps a frame
                var now = BalanceReading.Of(r);
                if (r.Grinding || r.Pressing) Assert.That(now.On, $"{s.T:F2}: a balance and no meter");
                m.Update(Frame, now);
                if (now.On) Assert.That(m.Visible);
                if (up && !m.Visible && r.Grinding) blinks++;
                if (up && m.Visible)
                {
                    most = Math.Max(most, Math.Abs(m.Marker - marker));
                    turned = Math.Max(turned, Math.Abs(m.Level - level));
                }
                up = m.Visible; marker = m.Marker; level = m.Level;
            });
            Assert.That((grind, butter), Is.EqualTo((true, swing < 99)), "he got on, the way he meant to");
            Assert.That(blinks, Is.Zero);
            Assert.That(most, Is.LessThan(0.25), "the marker goes over, it does not jump");
            Assert.That(turned, Is.LessThan(0.1), "and the track turns");
        }

        [Test]
        public void APressAndALoadedJumpAreEndToEnd([Values] bool loading, [Values(-1, 1)] int end)
        {
            var r = new SwingHands(9, SnowTriggers.Dig).R;
            Assert.False(BalanceReading.Of(r).On, "nothing to hold");
            r.Pressing = true; r.Loading = loading; r.PressDir = end; r.PressBalance = 0.4;
            var b = BalanceReading.Of(r);
            Assert.That((b.On, b.Across, b.At, b.Slams), Is.EqualTo((true, false, 0.4, (double)end)));
        }

        [Test]
        public void ArcadesRailHasOnlyThePress()
        {
            var r = new SwingHands(9, SnowTriggers.Dig).R;
            r.JumpMode = JumpMode.Arcade;
            r.Rail.Jib = JibShape.Build(JibType.Rail, JibProfile.Down, 10, 0, 18, 0, 15, 0);
            Assert.That((r.Grinding, BalanceReading.Of(r).On), Is.EqualTo((true, false)), "its grind gives no cues");
            r.Pressing = true; r.PressDir = -1; r.PressBalance = 0.4;
            var b = BalanceReading.Of(r);
            Assert.That((b.Across, b.At, b.Slams), Is.EqualTo((false, 0.4, -1.0)));
        }

        [Test]
        public void ItStaysUpThroughAGapAndGoesAfterIt()
        {
            Assert.True(After((0.2, Press(0.4)), (0.1, default)).Visible, "let go at the lock");
            var m = After((0.2, Press(0.4)), (0.5, default));
            Assert.That((m.Visible, m.Marker), Is.EqualTo((false, 0.4)), "it fades where the balance was lost");
            m.Update(Frame, Rail(-0.5));
            Assert.That((m.Visible, m.Marker, m.Level), Is.EqualTo((true, -0.5, 1.0)), "a new one starts where it is");
        }

        [Test]
        public void ItsEndsComeSoonerTheHarderItIsAndTheOneThatSlamsIsMarked()
        {
            var m = After((0.5, Rail(0.5)));
            Assert.That((m.Tipping, m.Slams), Is.EqualTo((false, 0)));
            double safe = m.Safe;
            m.Update(Frame, Rail(0.5, -1, 1));
            Assert.That((m.Tipping, m.Slams), Is.EqualTo((true, -1)));
            Assert.That((safe, m.Safe), Is.EqualTo((0.6, 0.3)).Within(1e-9));
            Assert.That(After((0.1, Rail(-3))).Marker, Is.EqualTo(-BalanceMeterState.Clamp), "a runaway stops just past the end");
        }

        [Test]
        public void ItFollowsHisHeadAndStaysOnScreen()
        {
            var m = After((0.1, Press(0)));
            m.Place(Frame, 900, 500, 120, 120, 1920, 1080);
            Assert.That((m.X, m.Y), Is.EqualTo((900.0, 500.0)), "over his head at once as it comes up");
            m.Place(Frame, 940, 500, 120, 120, 1920, 1080);
            Assert.That(m.X, Is.InRange(905, 935), "it eases after a shake");
            for (int i = 0; i < 60; i++) m.Place(Frame, 2500, 20, 120, 120, 1920, 1080);
            Assert.That((m.X, m.Y), Is.EqualTo((1860.0, 120.0)).Within(0.01), "all of it in the panel");
            m.Place(Frame, double.NaN, double.NaN, 120, 120, double.NaN, double.NaN);
            Assert.That(m.X, Is.EqualTo(1860).Within(0.01), "no layout yet: it stays");
        }
    }
}
