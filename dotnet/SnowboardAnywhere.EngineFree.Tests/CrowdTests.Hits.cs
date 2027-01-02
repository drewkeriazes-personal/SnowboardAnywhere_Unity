using System;
using NUnit.Framework;
using SnowboardAnywhere.Game.People;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.EngineFree.Tests
{
    /// <summary>the player and another rider running into each other: how hard, whose doing, and how the other gets up again</summary>
    public sealed partial class CrowdTests
    {
        /// <summary>a rider at 10 m/s straight down the plane with the player half a metre uphill of him, closing at `closing` m/s</summary>
        static (Crowd crowd, CrowdRider g, Rider player) Behind(double closing)
        {
            var crowd = On(With(Run("intermediate", 0, 0, 3000)));
            crowd.Cap = 0;
            var g = crowd.Add(crowd.Lines.Lines[0], 1000);
            (g.Hx, g.Hy, g.Vx, g.Vy, g.Speed) = (0, 1, 0, 10, 10);
            var p = PlayerAt(g.X, g.Y - 0.5);
            p.Vy = 10 + closing;
            return (crowd, g, p);
        }

        [TestCase(2, "graze", 0, false)]
        [TestCase(5, "graze", 0.3, false)]
        [TestCase(8, "rider", 0, true)]
        public void HowHardTheyMeetDecidesIt(double closing, string heard, double jolt, bool fall)
        {
            var (_, g, p) = Behind(closing);
            Assert.True(Crowd.Bump(g, p));
            Assert.That(Geom2D.Length(p.X - g.X, p.Y - g.Y), Is.EqualTo(Crowd.ContactM).Within(1e-9), "back at contact distance");
            Assert.That((p.LastHit, p.Crashed > 0, g.State == CrowdState.Down), Is.EqualTo((heard, fall, fall)));
            Assert.That(p.LandingShock, jolt > 0 ? Is.GreaterThan(jolt) : (NUnit.Framework.Constraints.IResolveConstraint)Is.Zero);
            Assert.That(p.HitSpeed, Is.EqualTo(closing).Within(1e-9));
            Assert.That(p.Vy, Is.LessThan(10 + closing));
            if (fall) Assert.That(g.Vy, Is.GreaterThan(10), "he is thrown on by what the player lost");
        }

        [Test]
        public void AGlancingTouchIsNoFallHoweverFast()
        {
            var (_, g, p) = Behind(0);
            (p.X, p.Y) = (g.X - 0.7, g.Y); // beside him, and across into him at 8 while 20 faster down the hill
            (p.Vx, p.Vy) = (8, 30);
            Assert.True(Crowd.Bump(g, p));
            Assert.That((p.Crashed, g.State == CrowdState.Down), Is.EqualTo((0.0, false)));
            Assert.That(p.LandingShock, Is.GreaterThan(0), "but felt");
        }

        [Test]
        public void HitFromBehindTheOtherFallsAndNotThePlayer()
        {
            var (_, g, p) = Behind(0);
            p.Y = g.Y + 0.5;
            p.Vy = 1;
            Assert.True(Crowd.Bump(g, p));
            Assert.That((p.Crashed, g.State), Is.EqualTo((0.0, CrowdState.Down)), "his doing");
        }

        [Test]
        public void ArcadeAndOnFootOnlyEverBrush([Values] bool foot)
        {
            var (_, g, p) = Behind(12);
            if (foot) p.IsOnFoot = true;
            else p.JumpMode = JumpMode.Arcade;
            Assert.True(Crowd.Bump(g, p));
            Assert.That((p.LastHit, p.Crashed, p.LandingShock, g.State == CrowdState.Down), Is.EqualTo(("graze", 0.0, 0.0, false)));
        }

        [Test]
        public void OneHitCostsSpeedOnce()
        {
            var (_, g, p) = Behind(5);
            Crowd.Bump(g, p);
            p.Y = g.Y - 0.8; // still against him
            (g.Vy, p.LastHit) = (p.Vy - 4, ""); // he brakes
            Crowd.Bump(g, p);
            Assert.That((p.Vy, p.LastHit), Is.EqualTo((g.Vy, "")), "held to his speed, and no more off it");
            p.Y = g.Y - 2;
            Crowd.Bump(g, p); // clear of him
            p.Y = g.Y - 0.5;
            p.Vy = g.Vy + 5;
            Crowd.Bump(g, p);
            Assert.That(p.LastHit, Is.EqualTo("graze"), "and another is another");
        }

        /// <summary>the same ride into him, half a metre off his middle, whatever the frame rate and wherever in a frame they meet</summary>
        [Test]
        public void TheFrameRateDecidesNothing()
        {
            double? speed = null;
            foreach (double fps in new[] { 240.0, 60, 30, 10 })
                for (double start = 2; start < 3.2; start += 0.1)
                {
                    var (_, g, p) = Behind(0);
                    (p.X, p.Y, p.Vx, p.Vy) = (g.X + 0.5, g.Y - start, 0, 20);
                    g.Vy = 0;
                    bool hit = false;
                    for (int i = 0; i < 200 && !hit; i++)
                    {
                        p.Y += p.Vy / fps;
                        hit = Crowd.Bump(g, p, 1 / fps);
                    }
                    Assert.That(hit, $"{fps} fps from {start} m: he rode through him");
                    speed ??= p.HitSpeed;
                    Assert.That(p.HitSpeed, Is.EqualTo(speed.Value).Within(1e-6), $"{fps} fps from {start} m");
                    Assert.That(p.Crashed, Is.GreaterThan(0));
                    Assert.That(Geom2D.Length(p.X - g.X, p.Y - g.Y), Is.GreaterThan(Crowd.ContactM - 1e-9), "not in him");
                }
        }

        [Test]
        public void OverHisHeadIsNoHitAndLyingDownLessIsEnough()
        {
            var (_, g, p) = Behind(12);
            p.Z = g.Z + 0.8;
            g.Fallen = 1;
            g.State = CrowdState.Down;
            Assert.False(Crowd.Bump(g, p), "an ollie clears him lying down");
            g.Fallen = 0;
            g.State = CrowdState.Ride;
            Assert.True(Crowd.Bump(g, p), "and not standing");
            p.Z = g.Z + 2;
            Assert.False(Crowd.Bump(g, p));
        }

        /// <summary>ridden in the crowd's own steps, past the grace: the player is set behind him again each frame until they meet</summary>
        static (Crowd crowd, CrowdRider g, Rider player, int fell) Ridden(bool gentle = false, double rides = 2, bool standing = false)
        {
            var (crowd, g, p) = Behind(8);
            int fell = 0;
            crowd.Fell = _ => fell++;
            crowd.Gentle = gentle;
            if (standing) (g.State, g.StandLeft, g.Vy, g.Speed) = (CrowdState.Stand, 30, 0, 0);
            for (double t = 0; t < rides; t += 0.02)
            {
                (p.X, p.Y, p.Vx, p.Vy) = (g.X, g.Y - 30, 0, 0);
                crowd.Step(0.02, p, 0, 1, true);
            }
            (p.X, p.Y, p.Vx, p.Vy) = (g.X - 0.6 * g.Hx, g.Y - 0.6 * g.Hy, g.Vx + 12 * g.Hx, g.Vy + 12 * g.Hy);
            p.Z = Plane.groundHeight(p.X, p.Y);
            crowd.Step(0.02, p, 0, 1, true);
            return (crowd, g, p, fell);
        }

        [Test]
        public void NobodyFallsOnTheClockOrJustBackFromARewind()
        {
            var (_, g, p, fell) = Ridden();
            Assert.That((p.Crashed > 0, g.State, fell), Is.EqualTo((true, CrowdState.Down, 1)));
            (_, g, p, fell) = Ridden(gentle: true);
            Assert.That((p.Crashed, g.State == CrowdState.Down, fell, p.LastHit), Is.EqualTo((0.0, false, 0, "graze")), "on the clock");
            (_, g, p, fell) = Ridden(rides: 1);
            Assert.That((p.Crashed, g.State == CrowdState.Down, fell, p.LastHit), Is.EqualTo((0.0, false, 0, "graze")), "just back");
        }

        [Test]
        public void HeSlidesGetsUpAndGoesOnAsHeWas([Values] bool standing)
        {
            var (crowd, g, _, _) = Ridden(standing: standing);
            var far = PlayerAt(g.X + 60, g.Y);
            double down = 0, slid = g.Y;
            for (; g.State == CrowdState.Down && down < 20; down += 0.02)
            {
                crowd.Step(0.02, far, 0, 1, true);
                if (g.State == CrowdState.Down) Assert.False(g.OnSnow, "no track of a board he is not on");
                Assert.That(g.Z, Is.EqualTo(Plane.groundHeight(g.X, g.Y)).Within(1e-9));
            }
            Assert.That(down, Is.InRange(Crowd.DownS, 10.0));
            Assert.That(g.Y - slid, Is.GreaterThan(1), "down the hill");
            Assert.That((g.Lean, g.Turned, g.Fallen), Is.EqualTo((0.0, 0.0, 0.0)));
            Assert.That(g.State, Is.EqualTo(standing ? CrowdState.Stand : CrowdState.Ride).Or.EqualTo(standing ? CrowdState.Stand : CrowdState.Yield));
            double at = g.Y;
            for (int i = 0; i < 500; i++) crowd.Step(0.02, far, 0, 1, true);
            Assert.That(g.Y - at, standing ? Is.Zero : Is.GreaterThan(20), "on his way again");
        }
    }
}
