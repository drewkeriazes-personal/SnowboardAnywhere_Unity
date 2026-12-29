using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using static SnowboardAnywhere.Sim.Tests.Plane;

namespace SnowboardAnywhere.Sim.Tests
{
    /// <summary>
    /// A landing with the board no further across than he can slide round is not caught: off park jumps, a natural lip and
    /// moguls, whatever the steer. What a slide costs, and the catches he still earns.
    /// </summary>
    public class LandingCatchTests
    {
        public enum Off { Small, Medium, Large, Lip, Moguls }

        sealed class Down
        {
            public Landing? Landing;
            /// <summary>a fall in the watched time after it, and how long after</summary>
            public FallReason? Why;
            public double Ago;
            /// <summary>the speed over the map at the end over the speed just before the touchdown</summary>
            public double Kept;
            public bool Rode => Landing is Landing l && l.Quality != LandingQuality.Crash;
        }

        static readonly double[] Steers = { 0, -1, -0.3, 0.3, 1 };
        static readonly Dictionary<Off, (IGround ground, double start, double speed)> Grounds
            = new Dictionary<Off, (IGround ground, double start, double speed)>();

        /// <summary>the ground, his start on it and his speed there: a jump is hit to land a third of the way down its landing</summary>
        static (IGround ground, double start, double speed) On(Off off)
        {
            if (Grounds.TryGetValue(off, out var g)) return g;
            if (off == Off.Moguls) g = (new MogulPlane(25, 0.7, MogulShape.Default), 0, 9);
            else if (off == Off.Lip)
            {
                // a wind lip on a 20 deg hill: 6 m of snow curving up to 1.6 m, then the hill again
                double t = Math.Tan(20 * D);
                bool Up(double y) => y > 20 && y <= 26;
                g = (FnGround.FromGrad((x, y) => -t * y + (Up(y) ? (y - 20) * (y - 20) / 36 * 1.6 : 0),
                    (x, y) => (0, -t + (Up(y) ? (y - 20) / 18 * 1.6 : 0))), 0, 11);
            }
            else
            {
                var j = JumpShape.Build((JumpSize)Enum.Parse(typeof(JumpSize), off.ToString()), 0, 0, 0, 15);
                var hill = ParkPlane.Falling(15);
                hill.Edits = new TerrainEdits();
                hill.Edits.Add(j);
                double lo = 5, hi = 22;
                for (int i = 0; i < 12; i++)
                {
                    double v = (lo + hi) / 2;
                    var r = Riding(hill, -10, v, 1, 1);
                    bool down = false;
                    r.Landed += l => down = true;
                    while (!down && r.Y < j.EndS && r.Crashed <= 0) r.Update(DT, new Input());
                    if (r.Y >= j.LandingS + j.LandingLength / 3) hi = v; else lo = v;
                }
                g = (hill, -10, hi);
            }
            return Grounds[off] = g;
        }

        /// <summary>a Realistic rider on the snow at `y`, going `way` (1 north) at `v` m/s</summary>
        static Rider Riding(IGround g, double y, double v, int way, double seed)
        {
            var r = new Rider(g, null) { PressMode = PressMode.Off };
            r.Surface.Groomed = 1;
            r.Reset(0, y, way > 0 ? 0 : Math.PI, seed);
            r.Z = g.groundHeight(0, y);
            var n = g.groundNormal(0, y);
            r.Vy = way * v; r.Vz = -r.Vy * n[1] / n[2];
            return r;
        }

        /// <summary>
        /// Straight down to a takeoff, the board turned `turn` degrees in the air (`spin`: by a spin, else he left the snow that
        /// way), then `steer` for half a second from the touchdown.
        /// </summary>
        static Down Land(Off off, double turn, double steer, int seed, bool spin = true)
        {
            var (g, y, v) = On(off);
            bool moguls = off == Off.Moguls;
            var rng = new Random(seed);
            var r = Riding(g, y, v * (0.97 + 0.06 * rng.NextDouble()), moguls ? -1 : 1, seed + 1);
            if (moguls) r.X += rng.NextDouble() * 20;
            var d = new Down();
            r.Landed += l => { if (l.Air > 0.15) d.Landing ??= l; };
            r.Fell += why => d.Why ??= why;
            var input = new Input();
            bool turned = false;
            double had = 0;
            for (int i = 0; i < 20 * 120 && r.Crashed <= 0 && d.Ago < 0.5; i++)
            {
                if (d.Landing == null) had = Geom2D.Length(r.Vx, r.Vy); else input.Steer = steer;
                input.Squat = d.Landing == null && !r.OnGround; // legs bent for it: here only the angle counts
                r.Update(DT, input);
                if (d.Landing != null) d.Ago += DT;
                else if (r.OnGround) turned = false;
                else if (!turned && r.AirTime > 0.1) { r.Heading += turn * D; if (spin) r.Spin += turn * D; turned = true; }
            }
            d.Kept = Geom2D.Length(r.Vx, r.Vy) / had;
            return d;
        }

        /// <summary>the board short of the travel and past it, turned either way, and into switch; 858 is the log's own spin</summary>
        [Test]
        public void ALandingHeCanSlideRoundIsRiddenOutWhateverTheSteer([Values] Off off)
        {
            int rode = 0;
            var caught = new List<string>();
            foreach (int turn in new[] { 10, 20, 30, -35, 41, -45, 50, 138, -145, 858 })
                foreach (double steer in Steers)
                    for (int seed = 0; seed < 10; seed++)
                    {
                        var d = Land(off, turn, steer, seed);
                        if (!d.Rode) continue;
                        rode++;
                        if (d.Why == FallReason.Catch) caught.Add($"{turn} deg, steer {steer}: {f(d.Ago)} s after");
                    }
            TestContext.WriteLine($"{off}: {caught.Count} of {rode} landings caught within half a second");
            Assert.That(rode, Is.GreaterThan(300));
            Assert.That(caught, Is.Empty);
        }

        /// <summary>the further across, the more it scrubs; past what he can slide round it is no clean landing</summary>
        [Test]
        public void ABoardAcrossTheTravelCosts([Values(Off.Small, Off.Medium, Off.Large)] Off off)
        {
            double Kept(double turn, double steer, bool spin = true)
                => Enumerable.Range(0, 10).Average(s => Land(off, turn, steer, s, spin).Kept);
            foreach (double steer in new[] { 0, -0.3, -1 })
            {
                double[] kept = { Kept(0, steer), Kept(30, steer), Kept(50, steer), Kept(80, steer, false) };
                TestContext.WriteLine($"{off}, steer {steer}: straight keeps {f(kept[0])}, 30 deg {f(kept[1])}, "
                    + $"50 {f(kept[2])}, 80 with no spin {f(kept[3])}");
                Assert.That(kept[1], Is.LessThan(kept[0] * 0.95));
                Assert.That(kept[2], Is.LessThan(kept[0] * 0.92).And.LessThan(kept[1]));
                Assert.That(kept[3], Is.LessThan(kept[1]));
            }
        }

        /// <summary>a park landing is softer than a hop's, whatever the size: the edge catches on all of them all the same</summary>
        [Test]
        public void PastSixtyDegreesTheEdgeCatchesOnEverySize([Values(Off.Small, Off.Medium, Off.Large)] Off off, [Values(70, -70, 110)] int turn)
        {
            for (int seed = 0; seed < 5; seed++)
            {
                var d = Land(off, turn, 0, seed);
                TestContext.WriteLine($"{f(d.Landing?.Air ?? 0)} s of air, {f(d.Landing?.Impact ?? 0, 1)} m/s into the snow");
                Assert.That(d.Why, Is.EqualTo(FallReason.Catch));
            }
        }

        /// <summary>
        /// A rider on a groomed 15 deg plane who comes down after `air` s at 10 m/s with the board 45 deg off, steering back to
        /// his travel or `steer`: just landed.
        /// </summary>
        static (Rider r, Input input) Across(double air, JumpMode mode = JumpMode.Real, double steer = -1)
        {
            var r = brakeStart(15, 10);
            r.Surface.Groomed = 1;
            r.JumpMode = mode;
            r.PressMode = PressMode.Off;
            var input = new Input();
            Hop(r, input, air);
            Turn(r, 45);
            input.Steer = steer;
            return (r, input);
        }

        static void Hop(Rider r, Input input, double air)
        {
            r.LeaveSnow(Tuning.LateNever);
            r.Z = r.Pack.groundHeight(r.X, r.Y) + 1e-4; r.Vz += Tuning.G * air / 2;
            while (!r.OnGround) r.Update(DT, input);
        }

        /// <summary>the board `deg` off the travel, rolled onto the edge that leads</summary>
        static void Turn(Rider r, double deg)
        {
            r.Heading = Math.Atan2(r.Vx, r.Vy) + deg * D;
            r.Edge = -0.4 * Math.Sign(deg);
        }

        /// <summary>how long until the edge can catch, the board held `deg` across all the while (s; 1: not in a second)</summary>
        static double UntilRisk(Rider r, Input input, double deg = 45)
        {
            for (double t = DT; t < 1; t += DT)
            {
                Turn(r, deg);
                r.Update(DT, input);
                if (r.CatchRisk > 0 || r.Crashed > 0) return t;
            }
            return 1;
        }

        [Test]
        public void StillAcrossWhenTheTimeIsUpItCatches()
        {
            var (r, input) = Across(0.9);
            Assert.That(UntilRisk(r, input), Is.EqualTo(0.5).Within(0.02));
            int caught = 0;
            for (int seed = 0; seed < 20; seed++)
            {
                (r, input) = Across(0.9);
                r.Rng.seed(seed);
                for (double t = 0; t < 0.8 && r.Crashed <= 0; t += DT) { Turn(r, 45); r.Update(DT, input); }
                if (r.LastHit == "catch") caught++;
            }
            Assert.That(caught, Is.GreaterThan(15));
        }

        [Test]
        public void AHopExcusesNoMoreThanItsAir()
        {
            var (r, input) = Across(0.1);
            Assert.That(UntilRisk(r, input), Is.EqualTo(0.1).Within(0.03));
        }

        [Test]
        public void AHopAfterALandingTakesNothingFromIt()
        {
            var (r, input) = Across(0.9);
            Hop(r, input, 0.03);
            Assert.That(UntilRisk(r, input), Is.GreaterThan(0.35));
        }

        [Test]
        public void OnceTheBoardIsRoundItIsOver()
        {
            var (r, input) = Across(0.9, steer: 0);
            Turn(r, 10);
            r.Update(DT, input);
            Assert.That(UntilRisk(r, input), Is.LessThan(0.03), "thrown sideways again");
        }

        [Test]
        public void ArcadeCatchesAtOnceAsItDid()
        {
            var (r, input) = Across(0.9, JumpMode.Arcade);
            Assert.That(UntilRisk(r, input), Is.LessThan(0.03));
        }

        [Test]
        public void ARestartOrARewindEndsIt([Values] bool rewind)
        {
            var r = brakeStart(15, 10);
            r.Surface.Groomed = 1;
            r.PressMode = PressMode.Off;
            var input = new Input();
            if (rewind)
            {
                var replay = new Replay();
                for (double t = 0; t < 2; t += 0.05)
                    replay.samples.Add(new ReplaySample
                    {
                        t = t, y = 10 * t, z = r.Pack.groundHeight(0, 10 * t), vy = 10, vz = -Math.Tan(15 * D) * 10, f = 1,
                    });
                replay.t = replay.samples[replay.samples.Count - 1].t;
                Hop(r, input, 0.9);
                var back = new Rewind();
                replay.overlay(r, back.Frame(replay, 0.25), r.Pack);
                Assert.That(back.Land(replay, r, r.Pack), Is.True);
            }
            else
            {
                for (int i = 0; i < 240; i++) r.Update(DT, input);
                Hop(r, input, 0.9);
                r.Reset(0, 0, 0);
                r.Z = 0; r.Vy = 10; r.Vz = -Math.Tan(15 * D) * 10;
            }
            input.Steer = -1;
            Assert.That(UntilRisk(r, input), Is.LessThan(0.03));
        }

        /// <summary>drifting flat down through bumps with the board across, chattering off them all the way, he is still caught</summary>
        [Test]
        public void ASideslipThroughMogulsIsStillCaught()
        {
            var times = new List<double>();
            for (int seed = 0; seed < 40; seed++)
            {
                var r = Riding(On(Off.Moguls).ground, -20, 6, -1, seed + 1);
                r.X += seed / 2.0;
                var input = new Input();
                bool caught = false;
                r.Fell += why => caught |= why == FallReason.Catch;
                double t = 0;
                for (; t < 6 && r.Crashed <= 0; t += DT) { if (r.OnGround) r.Heading = Math.PI + 50 * D; r.Update(DT, input); }
                times.Add(caught ? t : 99);
            }
            times.Sort();
            TestContext.WriteLine($"{times.Count(t => t < 99)} of 40 caught in 6 s, half of them by {f(times[20])} s");
            Assert.That(times.Count(t => t < 99), Is.GreaterThan(20));
        }
    }
}
