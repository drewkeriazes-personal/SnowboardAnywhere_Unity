using System;
using System.Collections.Generic;
using NUnit.Framework;
using SnowboardAnywhere.Game.RiderBody;
using SnowboardAnywhere.Sim;
using SimRider = SnowboardAnywhere.Sim.Rider;

namespace SnowboardAnywhere.Rider.Tests
{
    /// <summary>
    /// The skating boot against the shipped sim: at one spot on the snow through each push, on the board through a glide, and
    /// never a jump between, whenever he lets go. Drawn as the game draws it, at the screen's own frame rate.
    /// </summary>
    public class SkateStrideTests
    {
        const double Front = 0.3, Binding = 0.6;

        sealed class Run
        {
            public readonly SimRider R;
            public readonly SkateStride S = new SkateStride();
            public readonly Input In = new Input();
            public BoardPlane Board;
            public double Dt, Turned;

            public Run(double speed = 0, double fps = 60, double deg = 0)
            {
                var g = new PlaneGround(deg);
                R = new SimRider(g, null) { SkateTune = SkateTune.Real, JumpMode = JumpMode.Real };
                R.Surface.Groomed = 1;
                R.Reset(0, 0, 0);
                R.Vy = R.Speed = speed;
                Dt = 1 / fps;
            }

            public Run Frames(double seconds, Action<Run> each = null)
            {
                for (int n = (int)Math.Round(seconds / Dt); n > 0; n--)
                {
                    double was = R.Heading;
                    R.Update(Dt, In);
                    Turned += Math.Abs(R.Heading - was);
                    R.ApplyRenderPose();
                    Draw(Dt);
                    R.RestoreSimPose();
                    each?.Invoke(this);
                }
                return this;
            }

            public void Draw(double dt)
            {
                double s = Math.Sin(R.Heading), c = Math.Cos(R.Heading);
                Board = new BoardPlane(R.X + s * Front, R.Y + c * Front, -s, -c, -c, s);
                if (R.SkateFoot > 0) S.Step(R, Board, Binding, dt); else S.Reset();
            }

            public Run Ahead(bool on = true) { In.Ahead = on ? 1 : 0; return this; }

            /// <summary>where the boot is drawn, from its place on the board (pack)</summary>
            public (double x, double y) OnMap => Board.ToPack(S.At.Back, S.At.Heel);
        }

        static double Far((double x, double y) a, (double x, double y) b) => Geom2D.Length(a.x - b.x, a.y - b.y);

        /// <summary>every push of a ride: how long the boot was down (s), and how far the board ran past it (m)</summary>
        static List<(double time, double ran)> Pushes(Run r, double seconds, double steer = 0)
        {
            var pushes = new List<(double, double)>();
            (double x, double y) spot = default;
            double time = 0, from = 0;
            r.In.Skate = true;
            r.Frames(seconds, q =>
            {
                q.In.Steer = steer * Math.Sin(q.R.SkateT * 2);
                if (q.S.Landed) { spot = q.OnMap; time = 0; from = q.S.At.Back; }
                else if (q.S.Planted)
                {
                    time += q.Dt;
                    Assert.That(Far(q.OnMap, spot), Is.LessThan(0.001), "the planted boot stays where it came down");
                    Assert.That(Far((q.S.X, q.S.Y), spot), Is.LessThan(0.001));
                    Assert.That(q.S.At.Heel, Is.InRange(0.17, 0.5), "behind the heel edge, clear of it");
                }
                else if (time > 0) { pushes.Add((time, q.S.At.Back - from)); time = 0; }
            });
            return pushes;
        }

        [Test]
        public void APlantedBootStaysAtItsSpotOnTheSnow([Values(1.0, 2.5, 4, 5.5)] double speed, [Values(30.0, 60, 144)] double fps,
            [Values(0.0, 1)] double steer)
        {
            var r = new Run(speed, fps);
            var pushes = Pushes(r, 6, steer);
            if (steer > 0) Assert.That(r.Turned, Is.GreaterThan(0.5), "he turns as he pushes");
            Assert.That(pushes.Count, Is.GreaterThan(4));
            foreach (var (_, ran) in pushes)
                Assert.That(ran, Is.LessThan(SkateStride.StrokeBack - SkateStride.PlantBack + 0.05), "within the leg's reach");
        }

        /// <summary>slow, the push is long; fast, a quick dab, as the leg is no longer</summary>
        [Test]
        public void TheFasterHeGoesTheShorterTheBootIsDown()
        {
            double Down(double v)
            {
                var r = new Run(0, 240);
                r.Ahead();
                r.R.SkateTune = SkateTune.Parse($"top={v},again={v - 0.3},low={v - 0.4}", JumpMode.Real);
                double time = 0, last = 0;
                r.Frames(8, q => { if (q.S.Planted) time += q.Dt; else if (time > 0) { last = time; time = 0; } });
                return last;
            }
            double slow = Down(1.2), mid = Down(2.5), fast = Down(5);
            TestContext.WriteLine($"down {slow:F2} s, {mid:F2} s, {fast:F2} s");
            Assert.That(slow, Is.GreaterThan(mid + 0.05));
            Assert.That(mid, Is.GreaterThan(fast + 0.05));
        }

        [Test]
        public void GlidingTheBootRestsOnTheBoardAgainstTheBinding([Values(30.0, 60, 144)] double fps)
        {
            var r = new Run(0, fps).Ahead();
            int rested = 0;
            double held = 0;
            r.Frames(12, q =>
            {
                held = q.R.SkateGliding ? held + q.Dt : 0;
                if (held < 0.5) return;
                rested++;
                var at = q.S.At;
                Assert.That((at.Back, at.Heel, at.Lift, q.S.OnBoard), Is.EqualTo((Binding - 0.19, 0.0, 0.0, 1.0))
                    .Using<double>((a, b) => Math.Abs(a - b) < 0.02));
            });
            Assert.That(rested, Is.GreaterThan(10), "he glided");
        }

        /// <summary>the boot against the board from one frame to the next, no faster than a leg swings</summary>
        static void NeverJumps(Run r, double seconds, string when)
        {
            var was = r.S.At;
            bool had = r.R.SkateFoot > 0;
            r.Frames(seconds, q =>
            {
                bool has = q.R.SkateFoot > 0;
                var at = q.S.At;
                if (has && had)
                {
                    double moved = Math.Sqrt((at.Back - was.Back) * (at.Back - was.Back) + (at.Heel - was.Heel) * (at.Heel - was.Heel)
                        + (at.Lift - was.Lift) * (at.Lift - was.Lift));
                    Assert.That(moved, Is.LessThan((q.R.Speed + 6) * q.Dt), when);
                    Assert.That(Math.Abs(Math.IEEERemainder(at.Turn - was.Turn, 2 * Math.PI)), Is.LessThan(20 * q.Dt), when);
                }
                (was, had) = (at, has);
            });
        }

        [Test]
        public void LettingGoAtAnyMomentTheBootGoesInWithoutAJump([Values(60.0, 144)] double fps, [Values] bool again)
        {
            for (double at = 0.05; at < 2.6; at += 0.05)
            {
                var r = new Run(2, fps).Ahead().Frames(at);
                string when = $"let go at {at:F2} s, {r.R.Skate}";
                r.Ahead(false);
                NeverJumps(r, again ? 0.25 : 0.7, when);
                if (again) { r.Ahead(); NeverJumps(r, 1.5, when + " and asked again"); }
                else Assert.That((r.R.Skate, r.S.Free), Is.EqualTo((SkateState.None, 0.0)), when);
            }
        }

        [Test]
        public void ThroughPushesAndGlidesTheBootNeverJumps([Values(30.0, 60, 144)] double fps, [Values(-3.0, -1, 0)] double deg)
        {
            var r = new Run(1, fps, deg).Ahead();
            NeverJumps(r, 15, "skating on his own");
            Assert.That(r.R.SkateFoot, Is.EqualTo(1));
        }

        /// <summary>a hitch: the leg lets go at its reach however far the board got</summary>
        [Test]
        public void ASlowFrameDoesNotDragTheLegOut()
        {
            var r = new Run(5, 60);
            r.In.Skate = true;
            r.Frames(1);
            r.Dt = 0.25;
            r.Frames(3, q => Assert.That(q.S.At.Back, Is.InRange(-0.8, SkateStride.StrokeBack + 0.01)));
        }

        [Test]
        public void SlidingBackTheBootLetsGo()
        {
            var r = new Run(0, 60);
            r.In.Skate = true;
            r.Frames(1);
            while (!r.S.Planted) r.Frames(r.Dt);
            var (x, y) = r.OnMap;
            for (int i = 0; i < 30 && r.S.Planted; i++) { r.R.Y -= 0.05; r.Draw(r.Dt); }
            Assert.That(r.S.Planted, Is.False);
            Assert.That(r.S.At.Back, Is.InRange(-0.25, 0.1));
        }

        /// <summary>he comes round to ride the other way: every board axis along it turns over and the boot stays where it is</summary>
        [Test]
        public void ComingRoundTheBootStaysWhereItIs([Values(0.05, 0.3, 0.5)] double into)
        {
            var r = new Run(2, 144);
            r.In.Skate = true;
            r.Frames(2);
            while (!r.S.Landed) r.Frames(r.Dt);
            r.Frames(into);
            var was = r.OnMap;
            double way = r.S.Heading;
            double s = Math.Sin(r.R.Heading), c = Math.Cos(r.R.Heading);
            var turned = new BoardPlane(r.R.X + s * Front, r.R.Y + c * Front, s, c, -c, s);
            r.S.Step(r.R, turned, -Binding, 1 / 144.0);
            Assert.That(Far(turned.ToPack(r.S.At.Back, r.S.At.Heel), was), Is.LessThan(0.08));
            Assert.That(Math.Abs(Math.IEEERemainder(r.S.Heading - way, 2 * Math.PI)), Is.LessThan(0.2));
        }

        [Test]
        public void AFrozenFrameAndAResetLeaveNothingBehind()
        {
            var r = new Run(2, 60);
            r.In.Skate = true;
            r.Frames(1.2);
            for (int i = 0; i < 5; i++) r.Draw(0);
            Assert.That(double.IsNaN(r.S.X + r.S.Y + r.S.Heading + r.S.At.Back + r.S.At.Lift + r.S.Toe + r.S.ArmSwing), Is.False);
            r.S.Reset();
            Assert.That((r.S.Free, r.S.Planted, r.S.Landed, r.S.Push, r.S.ArmSwing), Is.EqualTo((0.0, false, false, 0.0, 0.0)));
        }
    }
}
