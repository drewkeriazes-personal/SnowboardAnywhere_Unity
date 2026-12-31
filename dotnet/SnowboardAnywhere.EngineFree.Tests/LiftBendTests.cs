using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Game.Buildings;
using SnowboardAnywhere.Game.Lifts;
using SnowboardAnywhere.Game.UI.Map;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Game.World.Built;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.EngineFree.Tests
{
    /// <summary>
    /// A lift that turns on its way: its ropes, carriers, towers, stations and the rider's seat follow the line there. On a
    /// gondola built here with BreckConnect's legs, and on the pack's own bent lifts (skipped without the packs).
    /// </summary>
    public sealed class LiftBendTests
    {
        /// <summary>BreckConnect's legs: length (m) and heading (degrees from north)</summary>
        static readonly (double length, double heading)[] Breck = { (817, -61), (72, -101), (963, -117), (117, -157), (305, 174) };

        static LiftFeature Gondola((double length, double heading)[] legs, bool upFromA = true, double tower = 60)
        {
            var at = new[] { 0.0, 0, 0 };
            var line = new List<double[]> { at };
            foreach (var (length, heading) in legs)
            {
                int n = Math.Max(1, (int)(length / tower));
                double a = heading * Math.PI / 180;
                for (int i = 1; i <= n; i++)
                    line.Add(new[] { at[0] + Math.Sin(a) * length * i / n, at[1] + Math.Cos(a) * length * i / n, 0 });
                at = line[line.Count - 1];
            }
            for (int i = 0; i < line.Count; i++) line[i][2] = 2900 + (upFromA ? 1 : -1) * 5.0 * i;
            return new LiftFeature
            {
                Name = "a bent gondola", Type = "gondola", Stations = new[] { line[0], line[line.Count - 1] },
                Towers = line.Skip(1).Take(line.Count - 2).Select(p => new[] { p[0], p[1], p[2], 14 }).ToArray(),
            };
        }

        static LiftRuntime Built(LiftFeature f) => LiftRuntime.Build(f, (x, y) => double.NaN, Repo.Contract.LiftTowers);

        static LiftRuntime Named(string pack, string name) => Built(BuiltTests.Pack(pack).Lifts.First(l => l.Name == name));

        static double Turn(double from, double to) => Math.IEEERemainder(to - from, 2 * Math.PI) * 180 / Math.PI;

        static double Heading(double[] way) => Math.Atan2(way[0], way[1]);

        /// <summary>the lifts with a real turn on the way, and no other; every other lift has one direction</summary>
        [TestCase("bigsky")]
        [TestCase("vail", "Riva Bahn Express Lift")] // an angle station on Golden Peak
        [TestCase("breckenridge", "BreckConnect Gondola", "Snowflake", "Horseshoe Bowl T-Bar")]
        public void OnlyTheLiftsWithATurnBend(string pack, params string[] turning)
        {
            var bent = new List<string>();
            foreach (var f in BuiltTests.Pack(pack).Lifts.Where(f => f.Stations?.Length > 1))
            {
                if (LiftBends.Corners(f).Length > 2) { bent.Add(f.Name); continue; }
                var l = Built(f);
                Assert.That(l.along.All(w => w[0] == l.along[0][0] && w[1] == l.along[0][1]), $"{f.Name}: one direction");
            }
            Assert.That(bent, Is.EquivalentTo(turning));
        }

        /// <summary>its one turn, of about 7 degrees, wherever the pack has its top station to a few metres</summary>
        [Test]
        public void RivaBahnTurnsOnceOnGoldenPeak()
        {
            var c = LiftBends.Corners(BuiltTests.Pack("vail").Lifts.First(l => l.Name == "Riva Bahn Express Lift"));
            Assert.That(c.Length, Is.EqualTo(3));
            double turn = Turn(Heading(LiftBends.Direction(c[0], c[1])), Heading(LiftBends.Direction(c[1], c[2])));
            Assert.That(turn, Is.EqualTo(-7).Within(1));
        }

        /// <summary>a short last leg to a station mapped a few metres off, 8 degrees round, makes no bend by itself</summary>
        [Test]
        public void AStationMappedAFewMetresOffIsNoBend()
        {
            Assert.That(LiftBends.Corners(Gondola(new[] { (1200.0, 0.0), (48.0, 8.0) })).Length, Is.EqualTo(2), "a straight lift");
            var turning = LiftBends.Corners(Gondola(new[] { (1467.0, 144.0), (1197.0, 137.0), (48.0, 132.5) }));
            Assert.That(turning.Length, Is.EqualTo(3), "a lift with one turn");
            Assert.That(Geom2D.Length(turning[1][0], turning[1][1]), Is.EqualTo(1467).Within(1e-6), "at its angle station");
        }

        [TestCase(true)]
        [TestCase(false)]
        public void TheLineTurnsSmoothlyAndItsRopesStayAGaugeApart(bool upFromA)
        {
            var l = Built(Gondola(Breck, upFromA));
            Assert.That(LiftBends.Corners(l.feature).Length, Is.EqualTo(Breck.Length + 1), "every bend, and no other tower");
            double turned = 0, most = 0;
            for (int i = 1; i < l.along.Length; i++)
            {
                double step = Turn(Heading(l.along[i - 1]), Heading(l.along[i]));
                Assert.That(step, Is.LessThan(1e-6), $"point {i}: turns back");
                (turned, most) = (turned + step, Math.Max(most, -step));
            }
            Assert.That(turned, Is.EqualTo(-125).Within(1e-6), "from the first leg to the last");
            Assert.That(most, Is.LessThan(6), "no corner left");
            double[] a = new double[3], b = new double[3];
            for (double d = 0; d < l.length; d += 0.5)
            {
                l.OnRope(d, 1, a);
                l.OnRope(d, -1, b);
                Assert.That(Geom2D.Length(a[0] - b[0], a[1] - b[1]), Is.EqualTo(l.gauge).Within(0.02), $"{d} m along");
            }
        }

        static void AssertCabinsPassClear(LiftRuntime l)
        {
            var shell = LiftKit.CabinShell().Pos;
            double x0 = shell.Min(p => p.X), x1 = shell.Max(p => p.X), z0 = shell.Min(p => p.Z), z1 = shell.Max(p => p.Z);
            var at = new double[3];
            double[][] Outline(double d, int side)
            {
                var (ax, ay) = l.OnRope(d, side, at);
                double n = side / Geom2D.Length(ax, ay), fx = ax * n, fy = ay * n; // its front, the model's -z, and its right
                return new[] { (x0, z0), (x1, z0), (x1, z1), (x0, z1) }
                    .Select(c => new[] { at[0] - c.Item1 * fy - c.Item2 * fx, at[1] + c.Item1 * fx - c.Item2 * fy }).ToArray();
            }
            double least = double.PositiveInfinity, where = 0;
            for (double d = 5; d < l.length - 5; d += 1)
            {
                var up = Outline(d, 1);
                for (double off = -4; off <= 4; off += 0.5)
                {
                    var down = Outline(d + off, -1);
                    double gap = Math.Min(up.Min(p => Buildings.polyDist(down, p[0], p[1])),
                        down.Min(p => Buildings.polyDist(up, p[0], p[1])));
                    if (gap < least) (least, where) = (gap, d);
                }
            }
            TestContext.WriteLine($"{l.feature.Name}: cabins pass {least:F2} m apart at the least, {where:F0} m along {l.length:F0}");
            Assert.That(least, Is.GreaterThan(1));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void CabinsPassClearAllAlongABentLine(bool upFromA) => AssertCabinsPassClear(Built(Gondola(Breck, upFromA)));

        [Test]
        public void CabinsPassClearAllAlongBreckConnect() => AssertCabinsPassClear(Named("breckenridge", "BreckConnect Gondola"));

        /// <summary>each carrier faces the way it is moving, on both ropes and through every bend</summary>
        [Test]
        public void CarriersFaceTheirTravel()
        {
            var l = Built(Gondola(Breck));
            double[] a = new double[3], b = new double[3];
            const double Dt = 0.02;
            int sides = 0;
            for (double time = 0; time < 60; time += 1.7)
                for (int i = 0; i < l.nCarriers; i++)
                {
                    int side = l.CarrierAt(i, time, a, out double heading);
                    if (l.CarrierAt(i, time + Dt, b) != side) continue;
                    sides |= side > 0 ? 1 : 2;
                    double moved = Math.Atan2(b[0] - a[0], b[1] - a[1]);
                    Assert.That(Math.Abs(Turn(moved, heading)), Is.LessThan(4), $"carrier {i} at {time} s on rope {side}");
                }
            Assert.That(sides, Is.EqualTo(3), "carriers on both ropes");
        }

        /// <summary>the line's carrier in the rider's place is at their seat and faces their way, all the way up</summary>
        [TestCase(true)]
        [TestCase(false)]
        public void TheLinesCarrierStaysWithTheRider(bool upFromA)
        {
            var l = Built(Gondola(Breck, upFromA));
            double[] seat = new double[3], ahead = new double[3], at = new double[3];
            double time = 100, turned = 0, was = double.NaN;
            for (double up = 0; up < l.RideLength - 2; up += 1, time += 0.05)
            {
                l.KeepStep(time, up);
                l.SeatAt(up, seat);
                l.SeatAt(up + 2, ahead); // as LiftRide.place turns the rider
                double best = double.PositiveInfinity, facing = 0;
                for (int i = 0; i < l.nCarriers; i++)
                {
                    l.CarrierAt(i, time, at, out double heading);
                    double away = Geom2D.Length(at[0] - seat[0], at[1] - seat[1], at[2] - l.riderDrop - seat[2]);
                    if (away < best) (best, facing) = (away, heading);
                }
                double rider = Math.Atan2(ahead[0] - seat[0], ahead[1] - seat[1]);
                Assert.That(best, Is.LessThan(0.01), $"{up} m up");
                Assert.That(Math.Abs(Turn(rider, facing)), Is.LessThan(5), $"{up} m up: the rider's heading");
                if (!double.IsNaN(was)) turned = Math.Max(turned, Math.Abs(Turn(was, rider)));
                was = rider;
            }
            Assert.That(turned, Is.LessThan(5), "the rider's view never jumps round a corner (degrees a metre)");
        }

        [Test]
        public void ACameraGetsBentCarriersWhereTheyAreFacingTheirWay()
        {
            var l = Built(Gondola(Breck));
            var view = new BuiltView();
            var seen = new SeenCarrier[1];
            var middle = WorldFrame.Point(l.curve[l.curve.Length / 2][0], l.curve[l.curve.Length / 2][1], 2950);
            view.Look(middle, 1, 1e5, 5000); // everything, by its shadow
            for (int i = 0; i < 6; i++) view.Side(i, Float3.Up, 1e6);
            var at = new double[3];
            foreach (double time in new[] { 0, 33.3, 512 })
            {
                int n = new LiftSpans(l).See(view, time, -1, 3, ref seen);
                Assert.That(n, Is.EqualTo(l.nCarriers), "all of them");
                for (int i = 0; i < l.nCarriers; i++)
                {
                    int side = l.CarrierAt(i, time, at, out double heading);
                    var p = WorldFrame.Point(at[0], at[1], at[2]);
                    var c = seen.Take(n).OrderBy(s => Math.Abs(s.X - p.X) + Math.Abs(s.Y - p.Y) + Math.Abs(s.Z - p.Z)).First();
                    string what = $"carrier {i} at {time} s";
                    Assert.That(Math.Abs(c.X - p.X) + Math.Abs(c.Y - p.Y) + Math.Abs(c.Z - p.Z), Is.LessThan(0.005), what);
                    Assert.That(c.Side, Is.EqualTo(side), what);
                    Assert.That(c.East, Is.EqualTo(Math.Sin(heading)).Within(1e-5), what);
                    Assert.That(c.North, Is.EqualTo(Math.Cos(heading)).Within(1e-5), what);
                }
            }
        }

        [TestCase(true)]
        [TestCase(false)]
        public void TowersAndStationsStandUnderTheRopesSquareToThem(bool upFromA)
        {
            var l = Built(Gondola(Breck, upFromA));
            double[] a = new double[3], b = new double[3];
            // (x, y) is under the middle of the ropes, and heading is the way they run there
            void Under(double x, double y, double heading, string what)
            {
                double best = double.PositiveInfinity, way = 0;
                for (double d = 0; d <= l.length; d += 0.1)
                {
                    var (ax, ay) = l.OnRope(d, 1, a);
                    l.OnRope(d, -1, b);
                    double away = Geom2D.Length((a[0] + b[0]) / 2 - x, (a[1] + b[1]) / 2 - y);
                    if (away < best) (best, way) = (away, Math.Atan2(ax, ay));
                }
                Assert.That(best, Is.LessThan(0.1), $"{what}: under the ropes");
                Assert.That(Math.Abs(Turn(way, heading)), Is.LessThan(1), $"{what}: square to them");
            }
            foreach (var t in l.towers)
            {
                var (x, y, z, heading) = l.Stand(t);
                Assert.That(z, Is.EqualTo(t[2]));
                Under(x, y, heading, $"tower at {t[0]:F0}, {t[1]:F0}");
                // 1.6 m to the middle of the ropes, and 2.6 m in at the sharpest bend
                Assert.That(Geom2D.Length(x - t[0], y - t[1]), Is.LessThan(4.5));
            }
            foreach (bool atB in new[] { false, true })
            {
                var s = LiftKit.Stand(l, atB, null);
                int back = atB ? 1 : -1;
                Under(s.X, s.Y, Math.Atan2(back * s.BackX, back * s.BackY), atB ? "station b" : "station a");
            }
        }

        /// <summary>the loading and unloading points are at the seat's two ends, for the ride and for a drop from the map</summary>
        [TestCase(true)]
        [TestCase(false)]
        public void ItLoadsAndUnloadsOnItsOwnLine(bool upFromA)
        {
            var f = Gondola(Breck, upFromA);
            var l = Built(f);
            var features = new Features();
            features.Lifts.Add(f);
            var map = DropZones.Lifts(features, Repo.Contract.LiftTowers).Single();
            foreach (var line in new LiftLine[] { l, map })
            {
                var o = l.SeatAt(0, new double[3]);
                Assert.That(Geom2D.Length(o[0] - line.bottom[0], o[1] - line.bottom[1]), Is.EqualTo(l.lateralOff).Within(0.1), "loads");
                l.SeatAt(l.RideLength, o);
                Assert.That(Geom2D.Length(o[0] - line.top[0], o[1] - line.top[1]), Is.EqualTo(l.lateralOff).Within(0.1), "unloads");
                Assert.That(line.upFromA, Is.EqualTo(upFromA));
                var last = upFromA ? Breck[4].heading : Breck[0].heading + 180;
                Assert.That(Turn(last * Math.PI / 180, Math.Atan2(line.UpAtTop.x, line.UpAtTop.y)),
                    Is.EqualTo(0).Within(1e-6), "up at the top");
            }
            var first = upFromA ? Breck[0].heading : Breck[4].heading + 180;
            Assert.That(Turn(first * Math.PI / 180, Math.Atan2(l.UpAtBottom.x, l.UpAtBottom.y)),
                Is.EqualTo(0).Within(1e-6), "up at the bottom");
            var ends = Shelters.Stations(new[] { f });
            Assert.That(new[] { ends[0].ux, ends[0].uy }, Is.EqualTo(l.along[0]), "a shelter's posts keep off the line at station a");
            Assert.That(new[] { ends[1].ux, ends[1].uy }, Is.EqualTo(l.along[l.along.Length - 1]), "and at station b");
        }

        /// <summary>a drop from the mountain view keeps as clear of the down rope as stepping off the lift does</summary>
        [TestCase("chair_lift", 2400, 0)]
        [TestCase("chair_lift", 3000, 2.9)]
        [TestCase("gondola", 3000, 3.2)]
        [TestCase("t-bar", 3000, 0)]
        [TestCase("magic_carpet", 3000, 0)]
        public void TheMapsLiftIsAsWideAsTheRides(string type, double capacity, double wider)
        {
            var f = Gondola(new[] { (600.0, 0.0) }); // straight, as every carpet is: a belt has no towers to turn at
            (f.Type, f.Capacity) = (type, capacity);
            var features = new Features();
            features.Lifts.Add(f);
            Assert.That(Built(f).downWider, Is.EqualTo(wider).Within(1e-9));
            Assert.That(DropZones.Lifts(features, Repo.Contract.LiftTowers).Single().downWider, Is.EqualTo(wider).Within(1e-9));
        }

        /// <summary>stepping off is kept out of the station as it stands, and from under the cable coming up to it</summary>
        [TestCase(true)]
        [TestCase(false)]
        public void TheKeepOutTurnsWithTheTopStation(bool upFromA)
        {
            var l = Built(Gondola(Breck, upFromA));
            var keepOut = LiftRide.unloadKeepOut(l, new BuildingFeature[0]);
            var (ux, uy) = l.UpAtTop;
            var node = l.feature.Stations[upFromA ? 1 : 0];
            Assert.True(keepOut(node[0] + ux * 11, node[1] + uy * 11), "the far end of the station");
            Assert.False(keepOut(node[0] + uy * 11, node[1] - ux * 11), "beside it");
            Assert.True(keepOut(node[0] - ux * 50, node[1] - uy * 50), "under the cable");
        }

        [Test]
        public void ItsTowersArePassedWhereTheCableIs()
        {
            var l = Built(Gondola(Breck));
            Assert.That(l.towerUp, Is.Ordered);
            // the straight distance from the bottom to the last tower is far less than the way there
            Assert.That(l.towerUp[l.towerUp.Length - 1], Is.EqualTo(l.length - 305.0 / 5).Within(3));
        }

        [Test]
        public void ARebuildOnNewGroundKeepsTheLine()
        {
            var f = Gondola(Breck);
            var l = Built(f);
            var rebuilt = LiftRuntime.Build(f, (x, y) => 2960, Repo.Contract.LiftTowers, l); // higher ground: more towers
            Assert.That(rebuilt, Is.SameAs(l));
            Assert.That(l.towers.Count, Is.GreaterThan(f.Towers.Length), "towers added");
            Assert.That(l.along.Length, Is.EqualTo(l.curve.Length));
            Assert.That(l.cum.Length, Is.EqualTo(l.curve.Length));
            AssertCabinsPassClear(l);
        }

        [Test]
        public void OddLinesStayFinite()
        {
            var noTowers = Gondola(Breck);
            noTowers.Towers = null;
            var loop = Gondola(new[] { (400.0, 0.0), (400.0, 180.0) });
            var close = Gondola(new[] { (200.0, 0.0), (20.0, 50.0), (20.0, 100.0), (200.0, 150.0) }, tower: 20);
            foreach (var (f, what) in new[] { (noTowers, "no towers"), (loop, "there and back"), (close, "two bends 20 m apart") })
            {
                var l = Built(f);
                var o = new double[3];
                for (int i = 0; i < l.nCarriers; i++)
                {
                    l.CarrierAt(i, 12, o, out double heading);
                    Assert.That(o.Append(heading).All(v => !double.IsNaN(v) && !double.IsInfinity(v)), what);
                }
                for (int i = 1; i < l.cum.Length; i++)
                    Assert.That(l.cum[i], Is.GreaterThan(l.cum[i - 1]), $"{what}: point {i} is further on");
            }
            Assert.That(LiftBends.Corners(noTowers).Length, Is.EqualTo(2));
        }
    }
}
