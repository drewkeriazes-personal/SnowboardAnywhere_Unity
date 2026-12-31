using System;
using NUnit.Framework;
using static SnowboardAnywhere.Sim.Tests.Plane;

namespace SnowboardAnywhere.Sim.Tests
{
    /// <summary>
    /// The air off the park jumps: ramps that add no speed and a launch that is the same from any line, spins, flips and
    /// pops started after the takeoff against ones set up on the snow, and Arcade keeping the air it had.
    /// </summary>
    public partial class JumpTests
    {
        /// <summary>a flight off a jump, up to its landing</summary>
        sealed class Flight
        {
            /// <summary>energy per kg on the snow: at the start, and the most before the takeoff</summary>
            public double StartE, MostE = double.NegativeInfinity;
            /// <summary>the launch's speed over the speed just before it; the highest built snow ridden</summary>
            public double Launch = double.NaN, Built;
            /// <summary>
            /// the last spin before the landing and the most the rider pitched (rad), the peak's height, where it landed (and how
            /// far off the line)
            /// </summary>
            public double Spin, Flip, TopZ = double.NegativeInfinity, LandS = double.NaN, LandT;
            /// <summary>how hard the landing was, as a drop onto the flat (m)</summary>
            public double Drop;
            public LandingQuality? Quality;
            public string Trick = "";
        }

        /// <summary>
        /// Rides over the middle of the lip from 10 m before the run-in, `angle` off the jump's line, at `v0` m/s, under
        /// `input` (given the rider and how far along the line he is), until the landing.
        /// </summary>
        static Flight Fly(JumpShape j, double v0, Func<Rider, double, Input> input = null, JumpMode mode = JumpMode.Real, double angle = 0)
        {
            double back = j.LipS + 10;
            return FlyFrom(j, -Math.Sin(angle) * back, j.LipS - Math.Cos(angle) * back, angle, v0, input, mode);
        }

        static Flight FlyFrom(JumpShape j, double x, double y, double heading, double v0, Func<Rider, double, Input> input, JumpMode mode)
        {
            var g = On(j);
            var r = new Rider(g, null) { PressMode = PressMode.Off, FallLine = 0, JumpMode = mode };
            r.Surface.Groomed = 1;
            r.Reset(x, y, heading);
            r.Z = g.groundHeight(x, y);
            r.Vx = Math.Sin(heading) * v0; r.Vy = Math.Cos(heading) * v0;
            var n = g.groundNormal(x, y);
            r.Vz = -(r.Vx * n[0] + r.Vy * n[1]) / n[2];
            var f = new Flight();
            r.Landed += l => { if (f.Quality == null) { f.Quality = l.Quality; f.Drop = LandTune.Drop(l.Impact); } };
            r.TrickLanded += t => f.Trick = t;
            double Speed() => Geom2D.Length(r.Vx, r.Vy, r.Vz);
            double Energy() => Speed() * Speed() / 2 + Tuning.G * r.Z;
            f.StartE = Energy();
            var none = new Input();
            bool flown = false;
            for (int i = 0; i < 8 * 120 && r.Crashed <= 0; i++)
            {
                double before = Speed();
                r.Update(DT, input?.Invoke(r, r.Y) ?? none); // the jump runs north from the origin
                if (!r.OnGround)
                {
                    if (!flown) f.Launch = Speed() / before;
                    flown = true;
                    f.Spin = r.Spin; f.Flip = Math.Max(f.Flip, Math.Abs(r.Flip)); f.TopZ = Math.Max(f.TopZ, r.Z);
                }
                else if (flown) { f.LandS = r.Y; f.LandT = r.X; break; }
                else { f.MostE = Math.Max(f.MostE, Energy()); f.Built = Math.Max(f.Built, g.Edits.At(r.X, r.Y)); }
                if (r.Y > j.EndS + 60) { if (flown) f.LandS = double.PositiveInfinity; break; } // over the whole jump
            }
            return f;
        }

        /// <summary>the run-in speed that lands a straight Realistic run on the sweet spot</summary>
        static double Approach(JumpShape j)
        {
            double lo = 5, hi = 20;
            for (int i = 0; i < 12; i++)
            {
                double v = (lo + hi) / 2;
                if (Fly(j, v).LandS >= j.LandingS + j.LandingLength / 3) hi = v; else lo = v;
            }
            return hi;
        }

        /// <summary>steer held from 0.15 s into the air until the spin reaches `until` (rad)</summary>
        static Func<Rider, double, Input> LateSteer(double until = double.PositiveInfinity)
        {
            bool done = false;
            return (r, s) =>
            {
                done |= r.Spin >= until;
                return new Input { Steer = !r.OnGround && r.AirTime >= 0.15 && !done ? 1 : 0 };
            };
        }

        // ---- ramps and the launch

        [Test]
        public void ARampAddsNoSpeedFromAnyLine([ValueSource(nameof(Sizes))] JumpSize size, [Values(-12, 0, 12)] double angle)
        {
            var j = Jump(size);
            var f = Fly(j, Approach(j), angle: angle * D);
            TestContext.WriteLine($"{size} at {angle} deg: energy {f.StartE:F1} J/kg, at most {f.MostE:F1}, launch x{f.Launch:F3}");
            Assert.That(f.Built, Is.GreaterThan(0.5), "up the kicker");
            Assert.That(f.MostE, Is.LessThan(f.StartE + 0.5), "no energy from the ramp");
            Assert.That(f.Launch, Is.EqualTo(j.Spec.LipBoost).Within(0.02), "the lip's launch, the same from any line");
        }

        [Test]
        public void AKickersWallKicksNobodyUp([ValueSource(nameof(Sizes))] JumpSize size)
        {
            var j = Jump(size);
            var f = FlyFrom(j, -j.Spec.Width / 2 - 7, j.LipS * 0.85, Math.PI / 2, 12, null, JumpMode.Real);
            TestContext.WriteLine($"{size}: energy {f.StartE:F1} J/kg, at most {f.MostE:F1}, launch x{f.Launch:F3}");
            Assert.That(f.Built, Is.GreaterThan(0.3), "onto the wall");
            Assert.That(f.MostE, Is.LessThan(f.StartE + 0.5));
            if (!double.IsNaN(f.Launch)) Assert.That(f.Launch, Is.LessThan(1.02), "no lip there to launch off");
        }

        [Test]
        public void OneRunInSpeedClearsTheJumpInBothModes([ValueSource(nameof(Sizes))] JumpSize size)
        {
            var j = Jump(size);
            double v = Approach(j);
            Flight real = Fly(j, v), arcade = Fly(j, v, mode: JumpMode.Arcade);
            TestContext.WriteLine($"{size} at {v:F2} m/s: down at {real.LandS:F1}, Arcade {arcade.LandS:F1}; "
                + $"Arcade energy +{arcade.MostE - arcade.StartE:F1}");
            Assert.That(real.LandS, Is.InRange(j.LandingS, j.RunOutS));
            Assert.That(arcade.LandS, Is.EqualTo(real.LandS).Within(1), "the launch gives back the air the free speed gave");
            Assert.That(arcade.Launch, Is.LessThan(1.01), "Arcade has no launch factor");
        }

        // ---- spins and flips

        [Test]
        public void ALateSpinIsWorthSomethingAndAWoundOneFarMore([ValueSource(nameof(Sizes))] JumpSize size)
        {
            var j = Jump(size);
            double v = Approach(j);
            double late = Fly(j, v, LateSteer()).Spin / D;
            var steer = LateSteer();
            double wound = Fly(j, v, (r, s) => { if (!r.OnGround) r.SpinCharge = 1; return steer(r, s); }).Spin / D;
            double arcade = Fly(j, v, LateSteer(), JumpMode.Arcade).Spin / D;
            TestContext.WriteLine($"{size}: late {late:F0} deg, wound up {wound:F0} deg");
            Assert.That(late, Is.GreaterThan(size == JumpSize.Small ? 110 : 180));
            Assert.That(wound, Is.GreaterThan(2 * late));
            Assert.That(arcade, Is.EqualTo(0), "Arcade: no wind-up, no spin, as ever");
        }

        [Test]
        public void ALate180LandsCleanAndALate360Pays()
        {
            var j = Jump(JumpSize.Medium);
            double v = Approach(j);
            var round = Fly(j, v, LateSteer(Math.PI - 0.03));
            Assert.That(round.Quality, Is.EqualTo(LandingQuality.Clean));
            Assert.That(round.Trick, Does.EndWith("180"));

            j = Jump(JumpSize.Large);
            var greedy = Fly(j, Approach(j), LateSteer(2 * Math.PI)); // a 360 with nothing set up
            TestContext.WriteLine($"a late 360 off a Large: {greedy.Spin / D:F0} deg, {greedy.Quality}");
            Assert.That(greedy.Spin / D, Is.LessThan(310), "it never comes round");
            Assert.That(greedy.Quality, Is.Not.EqualTo(LandingQuality.Clean));
        }

        [Test]
        public void ASetUp360LandsClean()
        {
            var j = Jump(JumpSize.Large);
            bool popped = false, round = false;
            var f = Fly(j, Approach(j), (r, s) =>
            {
                round |= r.Spin >= 2 * Math.PI - 0.05;
                if (s < j.LipS - 8) return new Input();
                if (!popped && s < j.LipS - 0.2) return new Input { JumpHeld = true, Steer = s > j.LipS - 4 ? 1 : 0 };
                bool release = !popped;
                popped = true;
                return new Input { JumpReleased = release, Steer = round ? 0 : 1 };
            });
            TestContext.WriteLine($"spin {f.Spin / D:F0} deg, down at {f.LandS:F1}, {f.Quality}, {f.Trick}");
            Assert.That(f.Quality, Is.EqualTo(LandingQuality.Clean));
            Assert.That(f.Trick, Does.EndWith("360"));
        }

        [Test]
        public void ALateFlipOnlyPitchesAndALoadedOneGoesRound([ValueSource(nameof(Sizes))] JumpSize size)
        {
            var j = Jump(size);
            double v = Approach(j), most = AirTune.Real.Flip;
            Input Late(Rider r, double s) => new Input { Tuck = !r.OnGround && r.AirTime >= 0.15 };
            var late = Fly(j, v, Late);
            TestContext.WriteLine($"{size}: late {late.Flip / D:F0} deg, {late.Quality}");
            Assert.That(late.Flip / D, Is.InRange(10, most * 1.06), "it answers, and stops short of a trick");
            Assert.That(late.Quality, Is.EqualTo(LandingQuality.Clean), "a tuck held off the lip is no crash");
            Assert.That(Fly(j, v, Late, JumpMode.Arcade).Flip / D, Is.GreaterThan(2 * most), "Arcade flips freely, as ever");
            if (size == JumpSize.Small) return; // too little air for a flip
            var loaded = Fly(j, v, (r, s) => r.OnGround
                ? new Input { JumpHeld = s > j.LipS - 8, Lean = s > j.LipS - 8 ? 1 : 0 }
                : Late(r, s));
            Assert.That(loaded.Flip, Is.GreaterThan(2 * Math.PI), "a loaded nollie goes round");
        }

        [Test]
        public void ADropWithNoLipAnswersOnlyOnceItIsBigAir()
        {
            double t = Math.Tan(60 * D);
            var g = new ParkPlane((x, y) => y < 30 ? 0 : -(y - 30) * t, (x, y) => (0, y < 30 ? 0 : -t));
            var r = new Rider(g, null) { PressMode = PressMode.Off, FallLine = 0 };
            r.Surface.Groomed = 1;
            r.Reset(0, 0, 0); r.Vy = 12;
            double hop = double.NaN, big = double.NaN;
            for (int i = 0; i < 1200 && double.IsNaN(big); i++)
            {
                r.Update(DT, new Input { Steer = r.OnGround ? 0 : 1 });
                if (!r.OnGround && r.AirTime <= 0.6) hop = r.Spin;
                if (!r.OnGround && r.AirTime >= 1.5) big = r.Spin;
            }
            Assert.That(hop, Is.EqualTo(0), "a hop's worth of air holds its line");
            Assert.That(big / D, Is.GreaterThan(45), "a big drop is not dead");
        }

        // ---- the late pop

        /// <summary>jump held from 8 m before the lip and let go when `when` says so</summary>
        static Func<Rider, double, Input> HeldUntil(JumpShape j, Func<Rider, double, bool> when)
        {
            bool gone = false;
            return (r, s) =>
            {
                if (gone || s < j.LipS - 8) return new Input();
                gone = when(r, s);
                return new Input { JumpHeld = !gone, JumpReleased = gone };
            };
        }

        [Test]
        public void APopJustAfterTheLipFliesAsOneOnIt([Values] JumpMode mode)
        {
            var j = Jump(JumpSize.Medium);
            double v = Approach(j);
            Flight At(double air) => Fly(j, v, HeldUntil(j, (r, s) => !r.OnGround && r.AirTime >= air), mode);
            var lip = Fly(j, v, HeldUntil(j, (r, s) => s >= j.LipS - 0.15), mode);
            Flight late = At(0.05), missed = At(0.2), never = At(double.PositiveInfinity);
            TestContext.WriteLine($"{mode} peaks: on the lip {lip.TopZ:F2}, 0.05 s late {late.TopZ:F2}, "
                + $"0.2 s late {missed.TopZ:F2}, never {never.TopZ:F2}");
            Assert.That(missed.TopZ, Is.EqualTo(never.TopZ), "past the wait the lip has spent the jump");
            if (mode == JumpMode.Arcade)
            {
                Assert.That(late.TopZ, Is.EqualTo(never.TopZ), "Arcade: no late pop, as ever");
                return;
            }
            Assert.That(late.TopZ, Is.EqualTo(lip.TopZ).Within(0.25));
            Assert.That(late.TopZ, Is.GreaterThan(never.TopZ + 0.3));
        }

        [Test]
        public void LandingInsideTheWaitSpendsTheJump()
        {
            var r = new Rider(new PlaneGround(0), null) { PressMode = PressMode.Off };
            r.Reset(0, 0, 0);
            r.Z = 0.001; r.Vy = 8; r.Vz = -1; r.OnGround = false; r.JumpCharge = 1;
            r.LatePop.Left = 0.1; r.LatePop.Spent = true;
            r.Update(DT, new Input { JumpHeld = true });
            Assert.That((r.OnGround, r.JumpCharge, r.LatePop.Left), Is.EqualTo((true, 0.0, 0.0)), "the lip had spent it");
        }

        [Test]
        public void TheAirKnobsParseOverTheJumpMode()
        {
            Assert.AreSame(AirTune.Real, AirTune.Parse(null, JumpMode.Real));
            Assert.AreSame(AirTune.Arcade, AirTune.Parse(" ", JumpMode.Arcade));
            var t = AirTune.Parse("spin=0.5, pop=0.15,flip=360", JumpMode.Real);
            Assert.AreEqual("spin=0.5,flip=360,pop=0.15,ramp=1,lip=1,soak=1.5,drop=8,pophard=8.5,popdrop=11", t.ToString());
            var pops = AirTune.Parse("popHard=9,popdrop=12", JumpMode.Real);
            Assert.That((pops.PopHard, pops.PopDrop, pops.Drop), Is.EqualTo((9.0, 12.0, 8.0)));
            foreach (string bad in new[] { "hold=1", "spin=-1", "spin=NaN", "spin" })
                Assert.Throws<FormatException>(() => AirTune.Parse(bad, JumpMode.Real), bad);
            Assert.AreSame(t, new Rider(null, null) { AirKnobs = t }.AirTune, "the rider rides the knobs");
        }
    }
}
