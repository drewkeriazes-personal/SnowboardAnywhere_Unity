using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.EngineFree.Tests;
using SnowboardAnywhere.Game.Lifts;
using SnowboardAnywhere.Game.Ride;
using SnowboardAnywhere.Game.UI;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Lifts.Tests
{
    /// <summary>
    /// The lift ride in a ride session (TS RideFrame.simulate) on synth's Synth Express: E in the gold ring boards, the
    /// rider is carried with no steps of their own, the tuck fast-forwards, E skips to the top, and they step off beside the
    /// station pushing off; outside the ring or too fast nothing boards; a teleport leaves the lift; a frame with no tick
    /// is not on a lift. Then the prompt's lift rows (TS ui/ContextPrompt.ts). Needs packs/synth; a missing pack is skipped.
    /// </summary>
    public sealed class LiftRideSessionTests
    {
        const double Dt = 0.1;
        RideSession _session;
        LiftNetwork _lifts;
        LiftRuntime _express;
        int _steps;
        ConcurrentQueue<string> _errors;

        [SetUp]
        public void Open()
        {
            _errors = new ConcurrentQueue<string>(); // NUnit keeps one fixture for every test
            var stream = new PackStream(PackReader.Load(Repo.PackDir("synth")), _errors.Enqueue);
            _session = new RideSession(stream);
            // the scene's network (LiftNetwork.Unity.cs) with nothing drawn: the shipped tower rule, every lift shown
            _lifts = new LiftNetwork(stream, Repo.Contract.LiftTowers, LiftRide.BOARD_RANGE, null);
            var buildings = stream.Reader.Features.Buildings;
            _session.Lift = new LiftRide(_session.RiderGround, buildings, _lifts, _session.Colliders.Collider.blocked);
            _express = _lifts.All.Single(l => l.feature.Name == "Synth Express");
            _steps = 0;
            _session.Rider.OnStep += () => _steps++;
        }

        /// <summary>a tile that failed to load (a Debug.LogError, which failed the old Unity test) fails the test</summary>
        [TearDown]
        public void NoTileFailed() => Assert.That(_errors, Is.Empty, "tiles that failed to load");

        /// <summary>the rider `back` m down the line from the loading point, facing up it</summary>
        void AtTheRing(double back)
        {
            var b = _express.bottom;
            double dx = _express.top[0] - b[0], dy = _express.top[1] - b[1], d = Math.Sqrt(dx * dx + dy * dy);
            _session.Place(b[0] - dx / d * back, b[1] - dy / d * back, Math.Atan2(dx, dy), false);
        }

        /// <summary>the rider moving up the line at `speed` m/s, over more than the frame's first step</summary>
        void UpTheLine(double speed)
        {
            var r = _session.Rider;
            r.Vx = Math.Sin(r.Heading) * speed; r.Vy = Math.Cos(r.Heading) * speed; r.Speed = speed;
        }

        void Tick(bool e = false, bool tuck = false) => _session.Tick(Dt, new Sim.Input { Tuck = tuck }, e);

        double FromTop() => Geom2D.Length(_session.Rider.X - _express.top[0], _session.Rider.Y - _express.top[1]);

        void Board()
        {
            AtTheRing(20);
            Tick(e: true);
            Assert.True(_session.OnLift, "E in the ring boards");
        }

        [Test]
        public void BoardsInTheRingRidesUpAndStepsOff()
        {
            AtTheRing(20); // inside the 28 m ring, outside the 14 m coast
            Tick();
            var lr = _session.Lift;
            Assert.True(lr.canBoard, "slow in the ring: boardable");
            Assert.AreEqual(1, lr.choices.Count);
            Assert.AreSame(_express, lr.nearby);
            Tick(e: true);
            Assert.True(_session.OnLift && lr.riding, "E boards");
            Assert.AreSame(_express, lr.lift);
            _steps = 0;
            bool tower = false;
            double up = lr.up;
            for (int i = 0; i < 20; i++) { Tick(); tower |= _session.Steps.TowerPassed; }
            Assert.That(lr.up - up, Is.EqualTo(20 * Dt * _express.speed * LiftRide.RIDE_SPEEDUP).Within(1e-6), "at 4x the chair's speed");
            up = lr.up;
            Tick(tuck: true);
            double fast = Dt * _express.speed * LiftRide.RIDE_SPEEDUP * LiftRide.FAST_FORWARD;
            Assert.That(lr.up - up, Is.EqualTo(fast).Within(1e-6), "the tuck held: 5x that");
            int frames = 0, carriedSteps = 0;
            while (_session.OnLift && frames++ < 5000)
            {
                Tick(tuck: true);
                tower |= _session.Steps.TowerPassed;
                if (_session.OnLift) carriedSteps = _steps; // the unload frame steps the rider, as TS RideFrame does
            }
            Assert.AreEqual(0, carriedSteps, "the rider takes no steps of their own while carried");
            Assert.True(tower, "the chair passed a tower (the clunk)");
            Assert.False(_session.OnLift || lr.riding, "off at the top");
            Assert.That(FromTop(), Is.LessThan(LiftRideUnloadReach), "stepped off beside the top station");
            // the unload frame also steps the rider (TS RideFrame), so the push is one frame of riding old
            Assert.That(_session.Rider.Speed, Is.EqualTo(LiftRide.UNLOAD_PUSH).Within(0.25), "pushing off the chair");
            Tick();
            Assert.That(_steps, Is.GreaterThan(0), "riding again");
        }

        /// <summary>the unload spot's search reaches 60 m round a point 9.5 m off the line (LiftRide.unloadSpot)</summary>
        const double LiftRideUnloadReach = 75;

        [Test]
        public void OutsideTheRingOrTooFastDoesNotBoard()
        {
            AtTheRing(40);
            Tick(e: true);
            Assert.False(_session.OnLift, "40 m out: outside the ring");
            Assert.AreSame(_express, _session.Lift.nearby, "but near enough for the prompt");
            AtTheRing(20);
            Tick(); // he is put down half a metre up: let him settle
            UpTheLine(10);
            Tick(e: true);
            Assert.False(_session.OnLift, "too fast to board");
            Assert.AreEqual("fast", _session.Lift.blocker);
        }

        [Test]
        public void TheRingEdgeIsTheBoardRange()
        {
            AtTheRing(LiftRide.BOARD_RANGE - 0.5);
            Tick(e: true);
            Assert.True(_session.OnLift, "just inside the 28 m ring: boards");
            AtTheRing(LiftRide.BOARD_RANGE + 0.5);
            Tick(e: true);
            Assert.False(_session.OnLift, "just outside: not");
        }

        [Test]
        public void TheCorralBoardsPastTheRing()
        {
            _session.Lift.gate = (l, x, y) => l == _express; // the scene's gate is LiftLines.InGate, the maze's corral
            AtTheRing(35);
            Tick(e: true);
            Assert.True(_session.OnLift, "in the lift line, 35 m out (past the ring, inside the maze reach): boards");
        }

        /// <summary>-boardRange 40 (GameOptions.BoardRange, which RideScene.Lifts sets on the ride) widens the ring</summary>
        [Test]
        public void AWiderBoardRangeBoardsFurtherOut()
        {
            _session.Lift.boardRange = 40;
            AtTheRing(35);
            Tick(e: true);
            Assert.True(_session.OnLift, "35 m out, inside a 40 m ring: boards");
        }

        /// <summary>a ring smaller than the corral still lets its back end board: the search reaches the maze at any range</summary>
        [Test]
        public void ASmallBoardRangeStillBoardsTheCorral()
        {
            _session.Lift.boardRange = 8;
            _session.Lift.gate = (l, x, y) => l == _express;
            AtTheRing(35);
            Tick(e: true);
            Assert.True(_session.OnLift, "the corral 35 m back boards with an 8 m ring");
        }

        [Test]
        public void ESkipsToTheTop()
        {
            Board();
            Tick(e: true);
            Assert.False(_session.OnLift, "E again: off at the top");
            Assert.That(FromTop(), Is.LessThan(LiftRideUnloadReach));
        }

        [Test]
        public void ATeleportLeavesTheLift()
        {
            Board();
            for (int i = 0; i < 10; i++) Tick();
            _session.Place(650, -1300, 0, false); // synth's start, as a restart puts the rider
            Assert.False(_session.OnLift || _session.Lift.riding, "the restart leaves the lift");
            _steps = 0;
            Tick();
            Assert.That(_steps, Is.GreaterThan(0), "and rides from the start");
            Assert.That(Geom2D.Length(_session.Rider.X - 650, _session.Rider.Y + 1300), Is.LessThan(5));
        }

        [Test]
        public void AFrameWithNoTickIsNotOnALift()
        {
            Board();
            _session.Hold(Dt);
            Assert.False(_session.OnLift, "the free camera's frame: not on a lift (TS !detached)");
            Assert.True(_session.Lift.riding, "the ride waits on the chair");
        }

        // ---------------------------------------------------------------- the prompt

        string Prompt(bool metric = true) => ContextPrompt.Text(new ContextPromptState
        {
            Ride = _session.Lift, OnLift = _session.OnLift, Rider = _session.Rider, Metric = metric,
            Name = l => (l as LiftRuntime)?.feature.Name, Key = a => $"[{a}]", PadKey = a => "", Keys = a => a, LookKey = "[look]",
        });

        [Test]
        public void ThePromptFollowsTheLift()
        {
            AtTheRing(50);
            Tick();
            StringAssert.Contains("Synth Express", Prompt());
            StringAssert.Contains("ride to the lift", Prompt());
            StringAssert.Contains("50 m", Prompt());
            StringAssert.Contains("164 ft", Prompt(metric: false));
            AtTheRing(20);
            Tick();
            StringAssert.Contains("[lift] ride up", Prompt());
            UpTheLine(10);
            Tick();
            StringAssert.Contains("slow down to board", Prompt());
            AtTheRing(20);
            Tick(e: true);
            StringAssert.Contains("[lift] skip to the top", Prompt());
            StringAssert.Contains("[tuck] hold for 5x speed", Prompt());
            AtTheRing(300);
            Tick();
            StringAssert.DoesNotContain("Synth Express", Prompt(), "no lift near: at most the strap row");
            StringAssert.DoesNotContain("[lift]", Prompt());
        }

        /// <summary>two lifts loading at one spot (a fake network over two copies of the line): pick a lift</summary>
        [Test]
        public void TwoLiftsInRangeAskForAPick()
        {
            var twins = new Twins(_express);
            _session.Lift = new LiftRide(_session.RiderGround, null, twins);
            AtTheRing(10);
            Tick(e: true);
            Assert.False(_session.OnLift, "E with two lifts in range does not board (the picker does)");
            Assert.AreEqual(2, _session.Lift.choices.Count);
            StringAssert.Contains("2 lifts here", Prompt());
            Assert.True(_session.Lift.boardLift(_session.Rider, _session.Lift.choices[1]), "the picked one boards");
            Assert.AreSame(twins.B, _session.Lift.lift);
        }

        sealed class Twins : ILiftNetwork
        {
            readonly LiftRuntime _a;
            public readonly LiftLine B;
            readonly ILiftNetwork _net;
            public Twins(LiftRuntime a)
            {
                _a = a;
                B = new LiftLine
                {
                    kind = a.kind, speed = a.speed, riderDrop = a.riderDrop, length = a.length, lateral = a.lateral, upFromA = a.upFromA,
                    bottom = a.bottom, top = a.top, towerUp = a.towerUp,
                };
                _net = new Straight();
            }
            public LiftLine nearestBoardable(double x, double y, double maxDist) => boardableNear(x, y, maxDist).FirstOrDefault();
            public IReadOnlyList<LiftLine> boardableNear(double x, double y, double maxDist) =>
                Geom2D.Length(_a.bottom[0] - x, _a.bottom[1] - y) < maxDist ? new LiftLine[] { _a, B } : new LiftLine[0];
            public double rideLength(LiftLine l) => LiftLine.rideLength(l);
            public Vec3 seatAt(LiftLine l, double up, Vec3 o) => _net.seatAt(l, up, o);
        }

        /// <summary>a seat straight up the line at the loading point's height plus 6 m</summary>
        sealed class Straight : ILiftNetwork
        {
            public LiftLine nearestBoardable(double x, double y, double maxDist) => null;
            public IReadOnlyList<LiftLine> boardableNear(double x, double y, double maxDist) => new LiftLine[0];
            public double rideLength(LiftLine l) => LiftLine.rideLength(l);
            public Vec3 seatAt(LiftLine l, double up, Vec3 o)
            {
                double u = up / rideLength(l);
                o.x = l.bottom[0] + (l.top[0] - l.bottom[0]) * u; o.y = l.bottom[1] + (l.top[1] - l.bottom[1]) * u; o.z = l.bottom[2] + 6;
                return o;
            }
        }
    }
}
