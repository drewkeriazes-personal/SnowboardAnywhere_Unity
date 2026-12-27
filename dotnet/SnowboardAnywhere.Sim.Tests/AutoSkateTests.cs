using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Game.Ride;
using static SnowboardAnywhere.Sim.Tests.Plane;

namespace SnowboardAnywhere.Sim.Tests
{
    /// <summary>
    /// He skates on his own in Realistic: pushed forward he unclips only where he would stall, and clips in once he is carried.
    /// By key and by stick, through the game's own mapping.
    /// </summary>
    public class AutoSkateTests
    {
        public enum By { Key, Stick, ClassicStick, ClassicTrigger }

        /// <summary>a rider heading +y at `v` over a ground of the distance along y, and what his feet did</summary>
        sealed class Run
        {
            public readonly Rider R;
            public readonly RideMapping Map = new RideMapping();
            public readonly By How;
            public RideSnapshot Now;
            public double T;
            public readonly List<(double t, double y, double v, SkateState to)> Feet = new List<(double, double, double, SkateState)>();
            public int Out => Feet.Count(f => f.to == SkateState.Unclip);
            public int In => Feet.Count(f => f.to == SkateState.Clip);

            public Run(IGround g, double v = 0, By how = By.Key, double heading = 0, JumpMode mode = JumpMode.Real,
                Discipline gear = Discipline.Board, double newSnow = 0)
            {
                How = how;
                R = new Rider(g, null) { SkateTune = SkateTune.Parse(null, mode), JumpMode = mode, Discipline = gear,
                    PressMode = PressMode.On, SnowTriggers = how >= By.ClassicStick ? SnowTriggers.Classic : SnowTriggers.Dig };
                R.Surface.Groomed = newSnow > 0 ? 0 : 1;
                R.SnowWorld.newSnow = newSnow;
                R.Reset(0, 0, heading);
                R.Z = g.groundHeight(0, 0);
                R.Vx = v * Math.Sin(heading); R.Vy = v * Math.Cos(heading); R.Speed = v;
            }

            public Run Forward(bool on = true)
            {
                bool stick = How == By.Stick || How == By.ClassicStick;
                Now.Tuck = on && !stick ? 1 : 0;
                Now.StickY = on && stick ? 1 : 0;
                Now.AcrossRight = on && How == By.ClassicTrigger ? 1 : 0; // R2 is bound to both
                return this;
            }

            public Run Ride(double seconds, Action<Run> each = null, Func<Run, bool> until = null)
            {
                for (int n = (int)Math.Round(seconds / DT); n > 0 && !(until?.Invoke(this) ?? false); n--)
                {
                    each?.Invoke(this);
                    var was = R.Skate;
                    R.Update(DT, Map.Map(Now, R));
                    T += DT;
                    if (R.Skate != was) Feet.Add((T, R.Y, R.Speed, R.Skate));
                }
                return this;
            }

            /// <summary>skating along on the flat, the foot out</summary>
            public Run Skating()
            {
                Forward().Ride(1.5);
                Assert.That(R.Skating, "skating to start with");
                return this;
            }
        }

        static IGround Flat => new PlaneGround(0);

        /// <summary>legs of (length m, grade degrees, + down), the last one on for ever, rounded over a few metres</summary>
        static IGround Legs(params (double length, double deg)[] legs)
        {
            double At(double y)
            {
                double z = 0;
                for (int i = 0; ; i++)
                {
                    double tan = Math.Tan(legs[i].deg * D);
                    if (y <= legs[i].length || i == legs.Length - 1) return z - y * tan;
                    z -= legs[i].length * tan; y -= legs[i].length;
                }
            }
            double Round(double y) { double z = 0; for (int i = -4; i <= 4; i++) z += At(y + i * 0.5) / 9; return z; }
            return FnGround.Central((x, y) => Round(y), 0.25);
        }

        [Test]
        public void OnTheFlatHeSkatesAndGlidesWithTheFootOut([Values] By how, [Values(0.0, 8)] double v)
        {
            double low = 99, top = 0;
            int glides = 0;
            bool gliding = false;
            var r = new Run(Flat, v, how).Forward().Ride(150, q =>
            {
                if (q.Out == 0 || q.R.Speed < 2.9 && low == 99) return;
                low = Math.Min(low, q.R.Speed); top = Math.Max(top, q.R.Speed);
                if (q.R.SkateGliding && !gliding) glides++;
                gliding = q.R.SkateGliding;
            });
            Assert.That((r.Out, r.In), Is.EqualTo((1, 0)), "out once and never in");
            Assert.That(r.Feet[0].v, Is.LessThanOrEqualTo(2.5), "slowed down first");
            Assert.That(glides, Is.GreaterThan(2));
            Assert.That((low, top), Is.EqualTo((3.0, 4.2)).Using<double>((a, b) => Math.Abs(a - b) < 0.4), "the speeds he keeps between");
        }

        [Test]
        public void StandingOrGlidingWithNothingPushedHeNeverUnclips([Values(0.0, 1, 4)] double v, [Values(0.0, 3)] double deg)
        {
            var r = new Run(new PlaneGround(deg), v, By.Stick, Math.PI / 2).Forward(false).Ride(15);
            Assert.That(r.Feet, Is.Empty);
        }

        [Test]
        public void HeSkatesToTheSpeedTheFlatNeedsAndTheHillTakesHim([Values] By how, [Values(12.0, 30, 45)] double flat)
        {
            var r = new Run(Legs((flat, 0), (200, 7)), 0, how).Forward().Ride(40, until: q => q.R.Y > flat + 60);
            Assert.That((r.Out, r.In), Is.EqualTo((1, 1)), string.Join(" ", r.Feet));
            Assert.That(r.R.Y, Is.GreaterThan(flat + 60));
            var clip = r.Feet.First(f => f.to == SkateState.Clip);
            TestContext.WriteLine($"{how}, {flat} m: clips in at {clip.y:F0} m, {clip.v:F1} m/s");
            if (flat > 20) Assert.That(clip.y, Is.LessThan(flat), "glides the rest");
            Assert.That(r.R.Skate, Is.EqualTo(SkateState.None));
        }

        [Test]
        public void OutOfADipHeSkatesOverTheTopAndRidesOn([Values] By how, [Values(2.0, 4, 6, 8)] double climb)
        {
            double off = 0, end = 80 + 30;
            var r = new Run(Legs((40, 6), (40, -climb), (200, 6)), 1, how).Forward()
                .Ride(90, q => off = Math.Max(off, Math.Abs(angle(q.R.Heading))), q => q.R.Y > end);
            Assert.That(r.R.Y, Is.GreaterThan(end));
            Assert.That(off, Is.LessThan(5), "he kept his line");
            Assert.That((r.Out, r.In), Is.EqualTo((1, 1)).Or.EqualTo((0, 0)), string.Join(" ", r.Feet));
            Assert.That(r.R.Skate, Is.EqualTo(SkateState.None));
        }

        /// <summary>how steep: the mean speed up it over 10 s from a stand, printed; 9 degrees climbs, 12 he leaves alone</summary>
        [Test]
        public void HeClimbsUpToNineDegreesAndNoSteeper([Values(0.0, 1)] double newSnow)
        {
            foreach (double deg in new[] { 3.0, 6, 8, 8.9, 9.1, 12 })
            {
                var r = new Run(new PlaneGround(-deg), 0, newSnow: newSnow).Forward().Ride(10);
                TestContext.WriteLine($"{deg} deg, new snow {newSnow}: {r.R.Y / 10:F2} m/s up, unclipped {r.Out}");
                if (deg <= 9) Assert.That(r.R.Y / 10, Is.GreaterThan(newSnow > 0 ? 0.15 : 0.8), $"{deg}");
                else Assert.That(r.Out, Is.Zero, $"{deg}");
            }
        }

        [Test]
        public void AcrossAHillForwardIsDownItWithBothFeetIn([Values(By.Stick, By.Key)] By how,
            [Values(4.0, 6, 15)] double deg, [Values(-90.0, 90)] double off)
        {
            var r = new Run(new PlaneGround(deg), 0, how, off * D).Forward().Ride(5);
            Assert.That(r.Feet, Is.Empty);
            if (how == By.Stick) Assert.That((r.R.Speed > 2.5, Math.Abs(angle(r.R.Heading)) < 6), Is.EqualTo((true, true)));
            var before = new Run(new PlaneGround(deg), 0, how, off * D);
            before.R.SkateTune = SkateTune.Off;
            before.Forward().Ride(5);
            Assert.That((r.R.X, r.R.Y), Is.EqualTo((before.R.X, before.R.Y)), "to the bit as without it");
        }

        [Test]
        public void FromAStandFacingUpAClimbHeSkatesUpIt([Values] By how, [Values(2.0, 3, 5, 8)] double deg,
            [Values(-40.0, 0, 40)] double off)
        {
            var r = new Run(new PlaneGround(-deg), 0, how, off * D).Forward().Ride(6);
            Assert.That((r.Out, r.In), Is.EqualTo((1, 0)));
            Assert.That(r.R.Y, Is.GreaterThan(3), "up it");
            if (off == 0) Assert.That(Math.Abs(angle(r.R.Heading)), Is.LessThan(2));
        }

        [Test]
        public void SteeperThanHeCanSkateForwardIsDownTheHill([Values] By how, [Values(0.0, 30, 50)] double off)
        {
            var r = new Run(new PlaneGround(-12), 0, how, off * D).Forward().Ride(6);
            Assert.That((r.Out, r.R.Y < -5), Is.EqualTo((0, true)));
            if (how == By.Stick) Assert.That(Math.Abs(angle(r.R.Heading - Math.PI)), Is.LessThan(6), "and turned to it");
        }

        [Test]
        public void HeldAtTheAngleBetweenUpAndAcrossHeMakesUpHisMind([Values(40.0, 44, 46, 50, 60)] double off, [Values(-1, 1)] int side)
        {
            var r = new Run(new PlaneGround(-5), 0, By.Stick, side * off * D).Forward().Ride(8);
            Assert.That((r.Out, r.In), Is.EqualTo((off < 45 ? 1 : 0, 0)), string.Join(" ", r.Feet));
            Assert.That(r.R.Y, off < 45 ? Is.GreaterThan(5) : Is.LessThan(-5));
        }

        [Test]
        public void LettingGoOnAClimbStopsThePushing([Values] By how, [Values(3.0, 5, 8)] double deg)
        {
            var r = new Run(new PlaneGround(-deg), 0, how).Forward().Ride(4);
            double y = r.R.Y;
            r.Forward(false).Ride(0.6);
            Assert.That((r.R.Skate, r.R.SkateSense.Ahead), Is.EqualTo((SkateState.None, false)));
            double top = r.R.Y;
            r.Ride(5, q => top = Math.Max(top, q.R.Y));
            Assert.That(r.Feet.Count(f => f.to == SkateState.Unclip), Is.EqualTo(1));
            TestContext.WriteLine($"{how} {deg} deg: let go, {top - y:F1} m on up, then after 5.6 s "
                + $"{r.R.Y - top:F1} m from there at {r.R.Speed:F1} m/s, switch {r.R.Switch}");
        }

        /// <summary>a track 7 m wide cut into a 15 degree hillside: the snow under him is flat, so he skates along it</summary>
        [Test]
        public void AlongACatTrackHeSkates()
        {
            double tan = Math.Tan(15 * D);
            var track = FnGround.Central((x, y) => Math.Abs(x) < 3.5 ? 0 : -tan * (x - Math.Sign(x) * 3.5), 0.25);
            var r = new Run(track).Forward().Ride(10);
            Assert.That((r.Out, r.In), Is.EqualTo((1, 0)));
            Assert.That(r.R.Y, Is.GreaterThan(20));
        }

        [Test]
        public void LettingTheButtonGoWithForwardHeldKeepsHimSkating()
        {
            var r = new Run(new PlaneGround(-5), 0, By.Stick);
            r.Now.Skate = 1;
            r.Forward().Ride(0.2);
            r.Now.Skate = 0;
            r.Ride(4);
            Assert.That((r.In, r.R.Skating), Is.EqualTo((0, true)));
        }

        [Test]
        public void OverBumpsAndPatchesHisFeetDoNotFlicker([Values] By how, [Values(1, 2, 3)] int seed, [Values(1.0, 2, 3)] double tilt)
        {
            double a = 0.12, b = 0.3;
            var g = FnGround.Central((x, y) => -y * Math.Tan(tilt * D) + a * Math.Sin(y * 1.7 + seed) + b * Math.Sin(y * 0.37 + 2 * seed)
                + 0.6 * Math.Sin(y * 0.09 + seed), 0.25);
            var r = new Run(g, 3, how).Forward();
            r.R.SnowPatch = new Patches();
            r.Ride(60);
            for (int i = 1; i < r.Feet.Count; i++)
                if (r.Feet[i].to == SkateState.Unclip)
                    Assert.That(r.Feet[i].t - r.Feet[i - 1].t, Is.GreaterThan(0.5), "both feet in for a while");
            var ins = r.Feet.Where(f => f.to == SkateState.Clip).Select(f => f.t).ToList();
            for (int i = 1; i < ins.Count; i++) Assert.That(ins[i] - ins[i - 1], Is.GreaterThan(2));
            TestContext.WriteLine($"in {ins.Count} times in 60 s over {r.R.Y:F0} m");
        }

        /// <summary>5 m of ice, 5 m of slush, and so on</summary>
        sealed class Patches : ISnowPatch
        {
            static readonly SnowFeel Ice = new SnowFeel(0.5, 0.04, 0, 1, 0.4, 0.004), Slush = new SnowFeel(0.9, 0.5, 0.01, 0.85, 1.2, 0.06);
            public void Apply(double x, double y, SnowState snow, SurfaceInfo surface) =>
                ((int)Math.Floor(y / 5) % 2 == 0 ? Ice : Slush).BlendInto(snow, 1);
            public double Bank(double x, double y) => 0;
        }

        public enum Does { LetsGo, Brakes, StickBack, Jumps, Squats, Presses, OneTrigger }

        [Test]
        public void AnythingElseClipsHimIn([Values] Does what, [Values(By.Stick, By.Key)] By how)
        {
            var r = new Run(Flat, 0, how).Skating();
            switch (what)
            {
                case Does.LetsGo: r.Forward(false); break;
                case Does.Brakes: r.Now.Brake = 1; break;
                case Does.StickBack: r.Forward(false); r.Now.StickY = -1; break;
                case Does.Jumps: r.Now.Jump = 1; break;
                case Does.Squats: r.Now.Grab = 1; break;
                case Does.Presses: r.Now.PressTail = 1; break;
                case Does.OneTrigger: r.Now.AcrossLeft = 1; break;
            }
            r.Ride(0.6);
            Assert.That((r.R.Skate, r.In), Is.EqualTo((SkateState.None, 1)));
            if (what != Does.Jumps) return;
            r.Ride(0.6);
            Assert.That(r.R.JumpCharge, Is.GreaterThan(0.5), "and the jump still loads");
            r.Now.Jump = 0;
            r.Ride(0.1);
            Assert.That(r.R.OnGround, Is.False, "and pops");
        }

        /// <summary>the longer way out never costs the player: from any moment both feet are in as soon as with TS's 0.3 s</summary>
        [Test]
        public void WhateverHeAsksBothFeetAreInAsSoonAsWithTheQuickUnclip([Values(Does.LetsGo, Does.Brakes, Does.Jumps)] Does what)
        {
            double In(string knobs, double at)
            {
                var r = new Run(Flat);
                r.R.SkateTune = SkateTune.Parse(knobs, JumpMode.Real);
                r.Forward().Ride(at);
                if (what == Does.LetsGo) r.Forward(false);
                r.Now.Brake = what == Does.Brakes ? 1 : 0;
                r.Now.Jump = what == Does.Jumps ? 1 : 0;
                double from = r.T;
                r.Ride(2, until: q => q.R.Skate == SkateState.None);
                Assert.That(r.R.Skate, Is.EqualTo(SkateState.None));
                return r.T - from;
            }
            for (double at = DT; at < 1.2; at += DT)
                Assert.That(In(null, at), Is.LessThanOrEqualTo(In("unclip=0.3,rest=1", at) + 1e-9), $"asked at {at:F3} s");
        }

        [Test]
        public void AWobblingThumbKeepsTheFootOut()
        {
            var r = new Run(Flat, 0, By.Stick).Skating();
            r.Now.StickY = 0.55f; // about 0.45 of the way past the dead zone
            r.Ride(1);
            r.Now.StickY = 0;
            r.Ride(0.1);
            r.Forward().Ride(1);
            Assert.That((r.In, r.R.Skating), Is.EqualTo((0, true)));
            r.Now.StickY = float.NaN;
            r.Ride(0.6);
            Assert.That(r.R.Skate, Is.EqualTo(SkateState.None), "a pad that reads nothing pushes nothing");
        }

        [Test]
        public void AResetACrashTheBootsAndALiftForgetIt([Values(0, 1, 2, 3)] int what)
        {
            var r = new Run(Flat).Skating();
            r.R.Vx = r.R.Vy = r.R.Speed = 0;
            switch (what)
            {
                case 0: r.R.Reset(5, 5, 0); break;
                case 1: r.R.Crash(1); r.Ride(DT); break;
                case 2: Assert.That(r.R.ToggleBoard(), Is.Empty); break;
                case 3: r.R.StrapInNow(); break;
            }
            var s = r.R.SkateSense;
            Assert.That((r.R.Skate, s.Ahead, s.Out, s.Need), Is.EqualTo((SkateState.None, false, false, 0.0)));
        }

        [Test]
        public void ARewindClipsHimIn()
        {
            var r = new Run(Flat).Skating();
            var rp = new Replay();
            rp.samples.Add(new ReplaySample { f = 1, vy = 3 });
            rp.samples.Add(new ReplaySample { t = 0.05, f = 1, vy = 3 });
            rp.t = 0.05;
            var w = new Rewind();
            w.Frame(rp, 0.01);
            Assert.That(w.Land(rp, r.R, Flat));
            Assert.That((r.R.Skate, r.R.SkateSense.Ahead), Is.EqualTo((SkateState.None, false)));
        }

        /// <summary>a recording keeps no skating: it is shown with both feet in, and he skates on after it</summary>
        [Test]
        public void AReplayShowsBothFeetInAndGivesHisSkatingBack()
        {
            var r = new Run(Flat).Skating();
            var was = (r.R.Skate, r.R.SkateT, r.R.SkatePhase, r.R.SkateSense.Need);
            var rp = new Replay();
            for (int i = 0; i < 2; i++) rp.overlay(r.R, new ReplaySample { f = 1, vy = 9 }, Flat);
            Assert.That((r.R.OneFooted, r.R.SkateFoot), Is.EqualTo((false, 0.0)));
            rp.restore(r.R);
            Assert.That((r.R.Skate, r.R.SkateT, r.R.SkatePhase, r.R.SkateSense.Need), Is.EqualTo(was));
        }

        [Test]
        public void OntoARailThePlantedFootGoesIn()
        {
            var g = Flat;
            var r = new Run(g).Skating();
            r.R.Rail.Jib = JibShape.Build(JibType.Rail, JibProfile.Flat, 8, 0, 0, 0, 0, 0);
            r.Ride(DT);
            Assert.That(r.R.Skate, Is.EqualTo(SkateState.None));
            var before = new Run(g).Ride(DT).Forward();
            before.Ride(2, q => q.R.Rail.HeadedAt = q.R.Steps - 1);
            Assert.That(before.Feet, Is.Empty, "lined up for one he does not start");
        }

        [Test]
        public void OffTheSnowAndInAPipeTheFootGoesIn()
        {
            var r = new Run(Flat).Skating();
            r.R.Z += 3; r.R.LeaveSnow(Tuning.LateNever);
            r.Ride(0.45);
            Assert.That(r.R.Skate, Is.EqualTo(SkateState.None));
            var pipe = new PipeRun(pitch: 1).Put(20, 0, 0, 1);
            pipe.R.SkateTune = SkateTune.Real;
            bool ever = false;
            pipe.Ride(1, new Input { Ahead = 1 });
            pipe.Ride(4, new Input { Ahead = 1 }, () => { ever |= pipe.R.Skate != SkateState.None; return false; });
            Assert.That((pipe.R.InPipe, ever), Is.EqualTo((true, false)), "nor does it come out there");
        }

        [Test]
        public void SwitchAndGoofySkateTheSame([Values] bool sw, [Values] bool goofy)
        {
            Run Go(bool a, bool b) { var r = new Run(Legs((30, 0), (100, 7))); r.R.Switch = a; r.R.Goofy = b; return r.Forward().Ride(12); }
            var one = Go(sw, goofy);
            Assert.That(one.Feet, Is.EqualTo(Go(false, false).Feet));
            Assert.That(one.R.Switch, Is.EqualTo(sw));
        }

        [Test]
        public void PastTheEdgeOfTheGroundHeStillSkates()
        {
            var flat = FnGround.Central((x, y) => y > 25 || Math.Abs(x) > 5 ? double.NaN : 0, 0.25);
            var r = new Run(flat).Forward().Ride(3);
            Assert.That((r.Out, double.IsNaN(r.R.Speed), r.R.SkateSense.Need > 2), Is.EqualTo((1, false, true)));
        }

        /// <summary>a deck over a hollow: read by height, he sees the deck</summary>
        [Test]
        public void OnABridgeHeReadsTheDeckAhead()
        {
            var r = new Run(new Bridge()).Forward();
            r.R.Z = 0;
            r.Ride(10);
            Assert.That(r.R.Y, Is.GreaterThan(20), "well out on it");
            Assert.That((r.Out, r.R.SkateSense.Hill), Is.EqualTo((1, false)));
            Assert.That(r.R.SkateSense.Need, Is.InRange(4, 5));
        }

        sealed class Bridge : IGround
        {
            readonly PlaneGround _flat = new PlaneGround(0);
            public double groundHeight(double x, double y, double z = double.NaN) => y < 12 || z > -2 ? 0 : -6 - 0.2 * (y - 12);
            public double[] groundNormal(double x, double y, double[] o = null, double z = double.NaN) => _flat.groundNormal(x, y, o);
            public double mogulAmp(double x, double y, bool render, double[] line) => 0;
            public double wornAt(double x, double y) => 0;
            public double[] maskSample(double x, double y, double[] o) => null;
            public double[] exposureAt(double x, double y, double[] o) => o;
            public int coarseFallbacks => 0;
            public bool physicsSampling { get; set; }
        }

        [Test]
        public void ArcadeAndARiderNobodySetsRideAsBefore([Values] bool arcade)
        {
            var set = new Run(Flat, 1, By.Key, mode: arcade ? JumpMode.Arcade : JumpMode.Real);
            if (!arcade) set.R.SkateTune = SkateTune.Off;
            set.Forward().Ride(5);
            Assert.That(set.Feet, Is.Empty);
            Assert.That(set.R.Speed, Is.EqualTo(3).Within(0.1), "the tuck's own push");
            Assert.That(new Rider(Flat, null).SkateTune.On, Is.False);
        }

        [Test]
        public void SkisPushOnlyWhenTheyNeedToAndUnclipNothing()
        {
            int pushes = 0;
            bool on = false;
            var r = new Run(Flat, 0, By.Stick, gear: Discipline.Ski).Forward()
                .Ride(60, q => { if (q.R.Skating && !on) pushes++; on = q.R.Skating; });
            Assert.That((r.Out, r.In), Is.EqualTo((0, 0)));
            Assert.That(pushes, Is.InRange(2, 12));
            Assert.That(r.R.Speed, Is.InRange(2.8, 4.6));
        }

        [Test]
        public void TheHeldButtonStrokesAllTheWayUp([Values] bool forward)
        {
            var r = new Run(Flat, 0, By.Stick);
            r.Now.Skate = 1;
            r.Forward(forward).Ride(20);
            Assert.That(r.R.Speed, Is.GreaterThan(4.7), "past where he would glide on his own");
        }

        [Test]
        public void TheDrawnGlideHoldsTheBootOffTheSnow()
        {
            var r = new Run(Flat).Forward().Ride(12, until: q => q.R.SkateGliding);
            Assert.That(r.R.SkatePhase, Is.EqualTo(0.72));
            int plants = 0;
            r.R.SkateStroked += () => plants++;
            r.Ride(1);
            Assert.That((plants, r.R.SkatePhase, r.R.SkateFoot), Is.EqualTo((0, 0.72, 1.0)));
        }

        [Test]
        public void TheKnobsReadAndRefuse()
        {
            var t = SkateTune.Parse("from=3, climb=6,unclip=0", JumpMode.Real);
            Assert.That((t.On, t.From, t.Climb, t.Top), Is.EqualTo((true, 3.0, 6.0, SkateTune.Real.Top)));
            Assert.That(t.Unclip, Is.GreaterThan(0));
            Assert.That(SkateTune.Parse("off", JumpMode.Real).On || SkateTune.Parse("from=3", JumpMode.Arcade).On, Is.False);
            foreach (var bad in new[] { "from", "from=-1", "from=NaN", "speed=2" })
                Assert.Throws<FormatException>(() => SkateTune.Parse(bad, JumpMode.Real), bad);
            Assert.That(SkateTune.Parse(SkateTune.Real.ToString(), JumpMode.Real).ToString(), Is.EqualTo(SkateTune.Real.ToString()));
            var far = new Run(Flat);
            far.R.SkateTune = SkateTune.Parse("ahead=99999", JumpMode.Real);
            Assert.DoesNotThrow(() => far.Forward().Ride(1));
        }
    }
}
