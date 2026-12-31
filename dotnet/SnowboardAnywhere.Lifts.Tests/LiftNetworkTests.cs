using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.EngineFree.Tests;
using SnowboardAnywhere.Game.Lifts;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Lifts.Tests
{
    /// <summary>
    /// The lift network's rules with nothing drawn: rebuilds as better ground arrives, every 0.5 s; each lift hidden until
    /// the terrain under its whole cable is real (TS Lifts.reveal), a rebuild keeping it so; the carriers' clock; and the
    /// lifts boardable from a point. Needs packs/synth (and packs/vail for the ordering); a missing pack is skipped.
    /// </summary>
    public sealed class LiftNetworkTests
    {
        readonly ConcurrentQueue<string> _errors = new ConcurrentQueue<string>();

        [TearDown]
        public void NoTileFailed() => Assert.That(_errors, Is.Empty, "tiles that failed to load");

        PackStream Stream(string slug) => new PackStream(PackReader.Load(Repo.PackDir(slug)), _errors.Enqueue);

        static LiftNetwork Network(PackStream s, Func<double, double, double, double, bool> groundReady = null) =>
            new LiftNetwork(s, Repo.Contract.LiftTowers, LiftRide.BOARD_RANGE, groundReady);

        static LiftRuntime Express(LiftNetwork n) => n.All.Single(l => l.feature.Name == "Synth Express");

        static bool AllShown(LiftNetwork n) => Enumerable.Range(0, n.All.Count).All(n.Shown);

        static bool NoneShown(LiftNetwork n) => !Enumerable.Range(0, n.All.Count).Any(n.Shown);

        [Test]
        public void ALiftWaitsForTheGroundUnderItsCable()
        {
            bool ready = false;
            var asked = new List<double[]>();
            var lifts = Network(Stream("synth"), (x0, y0, x1, y1) => { asked.Add(new[] { x0, y0, x1, y1 }); return ready; });
            Assert.Greater(lifts.All.Count, 0, "synth has lifts");
            lifts.Advance(0);
            Assert.IsTrue(NoneShown(lifts), "hidden while the ground is coming");
            var l = lifts.All[0];
            var box = new[] { l.curve.Min(p => p[0]), l.curve.Min(p => p[1]), l.curve.Max(p => p[0]), l.curve.Max(p => p[1]) };
            Assert.That(asked, Has.Some.EqualTo(box), "asked about the cable's box");
            ready = true;
            lifts.Advance(1);
            Assert.IsTrue(AllShown(lifts), "shown once the ground is real");
            ready = false;
            var express = Express(lifts);
            lifts.Settle(express.bottom[0], express.bottom[1]);
            Assert.IsTrue(AllShown(lifts), "a rebuild of a shown lift keeps it shown");
        }

        [Test]
        public void ARebuildOfAHiddenLiftKeepsItHidden()
        {
            var lifts = Network(Stream("synth"), (x0, y0, x1, y1) => false);
            var express = Express(lifts);
            lifts.Settle(express.bottom[0], express.bottom[1]);
            Assert.IsTrue(NoneShown(lifts));
        }

        [Test]
        public void WithNoGroundQueryEveryLiftShowsAtOnce() => Assert.IsTrue(AllShown(Network(Stream("synth"))));

        /// <summary>every tile under the line in: a pass each 0.5 s, coarse to far (level 1), then fine (level 2), then done</summary>
        [Test]
        public void MaintainPassesEveryHalfSecond()
        {
            var stream = Stream("synth");
            var lifts = Network(stream);
            var express = Express(lifts);
            var st = express.feature.Stations;
            double x0 = st.Min(p => p[0]) - 30, y0 = st.Min(p => p[1]) - 30, x1 = st.Max(p => p[0]) + 30, y1 = st.Max(p => p[1]) + 30;
            Repo.Until(() => stream.Reader.Sets.All(s => stream.Request(s, x0, y0, x1, y1)), () => stream.Apply(),
                "the tiles under the line");
            double bx = express.bottom[0], by = express.bottom[1];
            Assert.AreEqual(0, lifts.Maintain(0.25, bx, by), "a quarter second: no pass");
            Assert.AreEqual(1, lifts.Maintain(0.25, bx, by), "half a second: rebuilt on coarse to far");
            Assert.AreEqual(0, lifts.Maintain(0.25, bx, by), "the clock starts again");
            Assert.AreEqual(1, lifts.Maintain(0.25, bx, by), "then on the fine tiles");
            Assert.AreEqual(0, lifts.Maintain(0.5, bx, by), "nothing better to come");
        }

        [Test]
        public void CarrierTimePinsTheClock()
        {
            var stream = Stream("synth");
            double Shift(double? pinned, double simTime)
            {
                var lifts = Network(stream);
                lifts.CarrierTime = pinned;
                var express = Express(lifts);
                lifts.Advance(simTime, express, 30);
                return express.shift;
            }
            Assert.That(Shift(5, 100), Is.EqualTo(Shift(null, 5)), "pinned to 5 s, whatever the sim time");
            Assert.That(Shift(null, 100), Is.Not.EqualTo(Shift(null, 5)), "unpinned, the sim time moves the carriers");
        }

        [Test]
        public void TheExpressBoardsWithin14m()
        {
            var lifts = Network(Stream("synth"));
            var express = Express(lifts);
            double[] b = express.bottom;
            Assert.AreSame(express, lifts.NearestBoardable(b[0] + 13.9, b[1]));
            Assert.IsNull(lifts.NearestBoardable(b[0] + 14.1, b[1]), "the 14 m default");
            Assert.AreSame(express, lifts.NearestBoardable(b[0] + 20, b[1], 28), "a wider reach");
            Assert.That(lifts.BoardableNear(b[0], b[1], 1), Is.EqualTo(new[] { express }));
            Assert.That(lifts.BoardableNear(b[0] + 500, b[1], 28), Is.Empty);
        }

        [Test]
        public void BoardableNearIsNearestFirst()
        {
            var lifts = Network(Stream("vail"));
            var pete = lifts.All.First(l => l.feature.Name == "Pete's Express Lift");
            double x = pete.bottom[0], y = pete.bottom[1];
            var near = lifts.BoardableNear(x, y, 3000);
            var d = near.Select(l => Geom2D.Length(l.bottom[0] - x, l.bottom[1] - y)).ToList();
            Assert.That(near.Count, Is.GreaterThan(2), "vail has lifts within 3 km of Pete's");
            Assert.That(d, Is.Ordered, "nearest first");
            Assert.That(d.All(v => v < 3000));
            Assert.AreSame(near[0], lifts.NearestBoardable(x, y, 3000), "the nearest is the first");
            int within = lifts.All.Count(l => Geom2D.Length(l.bottom[0] - x, l.bottom[1] - y) < 3000);
            Assert.That(near.Count, Is.EqualTo(within), "all of them");
        }

        /// <summary>what a lift's stations look like, by its name and capacity where the pack gives them</summary>
        [TestCase("chair_lift", "Mountain Top Express Lift #4", null, StationKind.Express)]
        [TestCase("chair_lift", "Ramcharger HIGH SPEED 8", null, StationKind.Express)]
        [TestCase("chair_lift", "Little Eagle", 2400.0, StationKind.Express)]
        [TestCase("chair_lift", "Little Eagle", 2999.0, StationKind.Express)]
        [TestCase("chair_lift", "Kensho SuperChair", 3000.0, StationKind.SixSeat)]
        [TestCase("chair_lift", "Little Eagle", 1200.0, StationKind.Fixed)]
        [TestCase("chair_lift", null, null, StationKind.Fixed)]
        [TestCase("gondola", "Gondola One", null, StationKind.Gondola)]
        [TestCase("gondola", "Gondola One", 3600.0, StationKind.Gondola)]
        [TestCase("t-bar", "Express T-bar", null, StationKind.Surface)]
        public void AStationFollowsItsLift(string type, string name, double? capacity, StationKind station)
        {
            var f = new LiftFeature
            {
                Type = type, Name = name, Capacity = capacity, Stations = new[] { new[] { 0.0, 0, 0 }, new[] { 0.0, 500, 100 } },
            };
            Assert.That(LiftRuntime.Build(f, (x, y) => double.NaN, Repo.Contract.LiftTowers).Station, Is.EqualTo(station));
        }
    }
}
