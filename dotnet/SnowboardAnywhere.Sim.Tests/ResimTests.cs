using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Pack;
using static SnowboardAnywhere.Sim.Tests.Plane;

namespace SnowboardAnywhere.Sim.Tests
{
    /// <summary>
    /// A run ridden again from its inputs is the run: two minutes on the synth pack (in CI) and down Vail, and each thing
    /// that changes the rider or his snow from outside a step. And the check itself: a push the log does not hold shows.
    /// </summary>
    public class ResimTests
    {
        static readonly PlaneGround Hill = new PlaneGround(15);

        /// <summary>a rider with a past of his own, none of which may reach the run</summary>
        static Rider Other(IGround ground, Collider collider = null)
        {
            var r = new Rider(ground, collider) { Goofy = true, PressMode = PressMode.Off, FallLine = 0.3 };
            r.Reset(3, 5, 2, 77);
            var i = new Input { Steer = 0.7, Tuck = true, JumpHeld = true };
            for (int k = 0; k < 90; k++) r.Update(DT, i);
            return r;
        }

        static TapedRide OnTheHill(double v = 9)
        {
            var r = new Rider(Hill, null);
            r.Surface.Groomed = 1;
            r.Reset(0, 0, 0);
            r.Vy = v; r.Vz = -Math.Tan(15 * D) * v;
            return new TapedRide(r);
        }

        static void Weave(Input i, Rider r) { i.Steer = Math.Sin(r.Steps * DT * 2) * 0.8; i.Tuck = r.Steps % 400 < 60; }

        static void IsTheSame(ResimResult again)
        {
            TestContext.WriteLine(again);
            Assert.That(again.Compared, Is.GreaterThan(20), "samples to compare with");
            Assert.That(again.Same, again.ToString());
        }

        // ---- the two minutes

        /// <summary>down the fall line in turns, with a tuck, a brake, and a jump popped and spun with a grab every 7 s</summary>
        static Action<Input, Rider> AllOfIt(DemGround g)
        {
            var fall = new double[2];
            return (i, r) =>
            {
                double t = r.Steps * DT, beat = t % 7;
                g.fallAt(r.X, r.Y, fall);
                double way = Math.Atan2(fall[0], fall[1]) + 0.7 * Math.Sin(t * 1.3);
                i.Steer = r.OnGround ? Math.Max(-1, Math.Min(1, 2 * RiderMath.Wrap(way - r.Heading))) : 1;
                i.Tuck = beat < 1.5; i.TuckDepth = 0.6;
                i.Brake = beat > 3 && beat < 3.6;
                i.BrakeDepth = 0.5;
                bool charge = beat > 4.5 && beat < 5.2;
                if (!charge && i.JumpHeld) i.JumpReleased = true;
                i.JumpHeld = charge;
                i.Grab = !r.OnGround;
                i.Skate = r.Speed < 3;
            };
        }

        static void TwoMinutes(Rider r, Func<Rider> fresh, DemGround g, Action<Rider> load = null)
        {
            var ride = new TapedRide(r).Ride(120, AllOfIt(g), load);
            TestContext.WriteLine($"{ride.Path.samples.Count} samples, {ride.Tricks.Count} tricks, falls: {string.Join(", ", ride.Falls)}");
            Assert.That(ride.Path.samples.Any(s => (s.f & 1) == 0), "he was in the air");
            Assert.That(ride.Log.Parts.Count(p => !p.Continues), Is.EqualTo(1), "in one go");
            // the frames do not add up to 120 s to the step, so a last short part can follow the two minutes
            int steps = ride.Log.Parts.Sum(p => p.Steps.Count);
            Assert.That(ride.Log.Parts.Count, Is.EqualTo((steps + RunLog.PartSteps - 1) / RunLog.PartSteps), "its state checked each minute");
            int step = 0;
            for (int run = 0; run < 2; run++)
                IsTheSame(ride.Again(fresh(), x => { if (step++ % 60 == 0) load?.Invoke(x); }));
        }

        [Test]
        public void TwoMinutesOnTheSynthPack()
        {
            var w = Synth.World;
            var r = new Rider(w.ground, w.collider) { Lines = w.ground.treeLines };
            r.Reset(781, -400, 0);
            TwoMinutes(r, () => { var o = Other(w.ground, w.collider); o.Lines = w.ground.treeLines; return o; }, w.ground);
        }

        [Test]
        public void TwoMinutesDownVail()
        {
            var v = VailRide.Get(MogulShape.Default);
            var run = v.Pack.Features.Runs.Where(q => q.Points.Length > 1)
                .OrderByDescending(q => Math.Abs(q.Points[0][2] - q.Points[q.Points.Length - 1][2])).First();
            double[] a = run.Points[0], b = run.Points[run.Points.Length - 1], top = a[2] > b[2] ? a : b;
            v.LoadAround(top[0], top[1], 400);
            var r = v.NewRider();
            r.Reset(top[0], top[1], 0);
            v.SetDay(r, 11, SnowDay.mid, 0, 0.3);
            TwoMinutes(r, () => Other(v.Ground, v.Collider), v.Ground, x => v.LoadAround(x.X, x.Y, 400));
        }

        // ---- the check bites

        [Test]
        public void APushTheLogDoesNotHoldShows()
        {
            var ride = OnTheHill().Ride(70, Weave);
            int step = 0;
            var again = ride.Again(Other(Hill), r => { if (step++ == 600) r.Vx += 0.05; });
            TestContext.WriteLine(again);
            Assert.That(again.Same, Is.False);
            Assert.That(again.Worst, Is.GreaterThan(0.05));
            Assert.That(again.Drift, Does.Contain("X"), "and the minute's state says what differs");
        }

        [Test]
        public void OneStepsSteerChangedIsAnotherRun()
        {
            void Once(Input i, Rider r) { Weave(i, r); if (r.Steps == 600) i.Steer = -i.Steer; }
            var ride = OnTheHill().Ride(20, Weave);
            var other = OnTheHill().Ride(20, Once);
            var again = Resim.Run(other.Saved(), Other(Hill), ride.Path.samples);
            TestContext.WriteLine(again);
            Assert.That(again.Worst, Is.GreaterThan(1e-3).And.LessThan(double.PositiveInfinity));
        }

        // ---- what changes him from outside

        static readonly Dictionary<string, Action<Rider>> Outside = new Dictionary<string, Action<Rider>>
        {
            ["a restart"] = r => { r.Reset(20, 0, 0.2); r.Surface.Groomed = 1; },
            ["unstrapping"] = r => { r.Vx = r.Vy = r.Vz = r.Speed = 0; r.ToggleBoard(); },
            ["the stance"] = r => r.Goofy = !r.Goofy,
            ["the jump height"] = r => r.JumpMode = r.JumpMode == JumpMode.Real ? JumpMode.Arcade : JumpMode.Real,
            ["the press setting"] = r => r.PressMode = r.PressMode == PressMode.Off ? PressMode.On : PressMode.Off,
            ["the fall line setting"] = r => r.FallLine = 0,
            ["the trigger setting"] = r => r.SnowTriggers = r.SnowTriggers == SnowTriggers.Dig ? SnowTriggers.Swing : SnowTriggers.Dig,
            ["skis"] = r => r.Discipline = Discipline.Ski,
            ["a hard knock from another rider"] = r => { r.Vx *= 0.7; r.Vy *= 0.7; r.LandingShock = 0.5; },
            ["run into another rider"] = r => { r.Vx *= 0.5; r.Vy *= 0.5; r.Crash(1.2, 0); },
            ["another board"] = r => r.Board = BoardTune.For(BoardType.PowderSurfer),
        };
        static IEnumerable<string> OutsideNames => Outside.Keys;

        [TestCaseSource(nameof(OutsideNames))]
        public void AChangeFromOutsideStartsAPart(string what)
        {
            var ride = OnTheHill().Ride(5, Weave);
            Outside[what](ride.R);
            ride.Ride(5, Weave);
            Assert.That(ride.Log.Parts.Select(p => p.Continues), Is.EqualTo(new[] { false, false }));
            IsTheSame(ride.Again(Other(Hill)));
        }

        // ---- the board he rode

        [Test]
        public void ARunGoesAgainOnTheBoardItWasRiddenOn()
        {
            var ride = OnTheHill();
            ride.R.Board = BoardTune.For(BoardType.PowderSurfer);
            ride.Ride(70, Weave);
            Assert.That(ride.Log.Parts.Count, Is.EqualTo(2), "a minute's check in it");
            var fresh = Other(Hill);
            IsTheSame(ride.Again(fresh));
            Assert.That(fresh.Board.Slide, Is.EqualTo(ride.R.Board.Slide));
        }

        /// <summary>a plain run is saved as every run was before boards rode differently: with no word of one</summary>
        [Test]
        public void ARunWithNoBoardInItIsThePlainOnes()
        {
            var ride = OnTheHill().Ride(70, Weave);
            Assert.That(ride.Log.Parts.Select(p => p.State["Board"]), Is.All.Null);
            var fresh = Other(Hill);
            fresh.Board = BoardTune.For(BoardType.PowderSurfer);
            IsTheSame(ride.Again(fresh));
            Assert.That(fresh.Board, Is.Null);
        }

        [Test]
        public void ANumberTheSavedBoardLacksIsThePlainOnes()
        {
            var mine = BoardTune.For(BoardType.Park);
            double pop = mine.Pop, slide = mine.Slide;
            var state = RiderState.Of(new Rider(Hill, null) { Board = mine });
            ((JObject)state["Board"]).Remove("Pop");
            var r = new Rider(Hill, null) { Board = mine };
            RiderState.Put(state, r);
            Assert.That((r.Board.Pop, r.Board.Slide), Is.EqualTo((1.0, slide)));
            Assert.That(mine.Pop, Is.EqualTo(pop), "the shared board is not written into");
        }

        [Test]
        public void ALiftsZoneSlowingHimIsKeptStepByStep()
        {
            TapedRide Past(bool lift)
            {
                var chair = GameplayWorld.LIFTS[0];
                var r = new Rider(GameplayWorld.ground, null);
                r.Reset(chair.bottom[0], chair.bottom[1] - 25, 0);
                r.Vy = 8;
                var ride = new TapedRide(r);
                if (lift)
                    ride.Clock.Lift = new LiftRide(GameplayWorld.ground, GameplayWorld.features().Buildings, GameplayWorld.network,
                        GameplayWorld.blocked);
                return ride.Ride(6);
            }
            var slowed = Past(true);
            Assert.That(slowed.R.Y, Is.LessThan(Past(false).R.Y - 1), "the zone slowed him");
            Assert.That(slowed.Log.Parts.Count, Is.EqualTo(1), "a nudge a step, not a part a step");
            IsTheSame(slowed.Again(Other(GameplayWorld.ground)));
        }

        [Test]
        public void AnotherRiderHeLeansOnIsKeptStepByStep()
        {
            var ride = OnTheHill().Ride(2, Weave);
            // put back at arm's length each frame and slowed, as Crowd.Bump does
            ride.Ride(3, Weave, r => { r.X += 0.01; r.Y -= 0.004; r.Vx *= 0.99; });
            ride.Ride(2, Weave);
            Assert.That(ride.Log.Parts.Count, Is.EqualTo(1), "a nudge a frame, not his whole state a frame");
            IsTheSame(ride.Again(Other(Hill)));
        }

        [Test]
        public void ThePushOfTheBoostIsKept()
        {
            var ride = OnTheHill().Ride(3, Weave);
            ride.R.Boost = true;
            ride.Ride(3, Weave);
            ride.R.Boost = false;
            ride.Ride(3, Weave);
            Assert.That(ride.Log.Parts.Count, Is.EqualTo(1));
            Assert.That(ride.Log.Parts[0].Steps.Count(s => s.Boost), Is.InRange(300, 420));
            IsTheSame(ride.Again(Other(Hill)));
        }

        [Test]
        public void ADayThatMovesUnderHimIsKept()
        {
            var w = Synth.World;
            var g = w.ground;
            var (scale, creep, grown, snow) = (g.mogulScale, g.mogulCreep, g.Afternoon, g.Snow);
            try
            {
                var r = new Rider(g, w.collider) { Lines = g.treeLines };
                r.Reset(781, -400, 0);
                var ride = new TapedRide(r);
                double T() => r.Steps * DT;
                ride.Ride(12, AllOfIt(g), x =>
                {
                    x.SnowWorld.newSnow = Math.Min(1, T() / 10); x.SnowWorld.hour = 10 + T() / 5;
                    g.setMoguls(1 - 0.05 * T(), creep);
                    g.SetAfternoon(T() / 12);
                    g.Snow = new SnowpackState { @base = 1, fresh = T() / 20, sun = 0.4 };
                });
                Assert.That(ride.Log.Parts.Count, Is.EqualTo(1));
                Assert.That(ride.Log.Parts[0].Unheld, Is.False, "no wells, so all of it is held");
                IsTheSame(ride.Again(Other(g, w.collider)));
            }
            finally
            {
                g.setMoguls(scale, creep);
                g.SetAfternoon(grown);
                g.Snow = snow;
            }
        }

        [Test]
        public void AGhostsPathUnderHimIsNotPromised()
        {
            var ride = OnTheHill().Ride(1);
            Assert.That(ride.Log.Parts.Last().Unheld, Is.False);
            ride.R.SnowPatch = new OneSnow(new SnowFeel(0.5, 0.04, 0, 1, 0.4, 0.004));
            ride.Ride(1);
            Assert.That(ride.Log.Parts.Last().Unheld);
            Assert.That(Resim.Run(ride.Saved(), Other(Hill)).Unheld);
        }
    }
}
