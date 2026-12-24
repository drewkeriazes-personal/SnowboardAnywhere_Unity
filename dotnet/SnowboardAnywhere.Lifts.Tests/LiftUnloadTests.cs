using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.EngineFree.Tests;
using SnowboardAnywhere.Game.Lifts;
using SnowboardAnywhere.Game.Ride;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Lifts.Tests
{
    /// <summary>
    /// Every chairlift and gondola of a pack unloaded at the top (port of TS tools/liftunloadcheck.mjs): the rider is set
    /// down off every roof near the top station, outside the drawn terminal, 3 m or more to the side of the cable coming
    /// up, and off a chair moving 2 to 3 m/s away from the station, or out of a gondola on foot, strapping in, facing away.
    /// The geometry is worked out again from the pack, not from <see cref="LiftRide.unloadKeepOut"/>. Synth's one chair is
    /// also run as a gondola (TS gondolacheck rebuilds it so), which is the only gondola CI sees; vail's real ones need
    /// packs/vail and are skipped without it.
    /// </summary>
    public sealed class LiftUnloadTests
    {
        /// <summary>the drawn terminals (world/LiftModels): length along the line and width across it, m</summary>
        const double ChairTerminalL = 14, ChairTerminalW = 7, GondolaTerminalL = 20, GondolaTerminalW = 9;
        /// <summary>how far outside both ropes the rider must be, m</summary>
        const double CableClear = 1.4;
        /// <summary>roofs this near the station node count, and the rider must be this far off each, m</summary>
        const double RoofNear = 60, RoofClear = 0.5;

        [TestCase("synth", false)]
        [TestCase("synth", true)]
        [TestCase("vail", false)]
        public void EveryLiftUnloadsClearOfTheStationAndTheCable(string pack, bool asGondola)
        {
            var errors = new ConcurrentQueue<string>();
            var stream = new PackStream(PackReader.Load(Repo.PackDir(pack)), errors.Enqueue);
            var session = new RideSession(stream);
            var network = new LiftNetwork(stream, Repo.Contract.LiftTowers, LiftRide.BOARD_RANGE, null);
            var buildings = stream.Reader.Features.Buildings;
            var ride = session.Lift = new LiftRide(session.RiderGround, buildings, network, session.Colliders.Collider.blocked);
            var lifts = network.All.Where(l => l.kind == LiftKind.chair || l.kind == LiftKind.gondola).ToList();
            Assert.That(lifts, Is.Not.Empty, "the pack has chairlifts or gondolas");
            Assert.Multiple(() =>
            {
                foreach (var l in lifts)
                {
                    if (asGondola) l.kind = LiftKind.gondola; // a fresh network each test: no other test sees it
                    Unload(session, ride, network, l, buildings);
                }
                Assert.That(errors, Is.Empty, "tiles that failed to load");
            });
        }

        /// <summary>the rider unloaded at the top of `l`, as the ride frame does it, and each rule asserted on its own</summary>
        static void Unload(RideSession session, LiftRide ride, LiftNetwork network, LiftRuntime l, IReadOnlyList<BuildingFeature> buildings)
        {
            double dx = l.top[0] - l.bottom[0], dy = l.top[1] - l.bottom[1], len = Geom2D.Length(dx, dy), d = len > 0 ? len : 1;
            double ux = dx / d, uy = dy / d;
            double nx = l.top[0] + ux * LiftLine.LOAD_OFFSET, ny = l.top[1] + uy * LiftLine.LOAD_OFFSET;
            // the ground, masks and trees round the top, as every ride frame brings them in under the rider on the lift
            session.Surround(nx, ny);
            var r = session.Rider;
            ride.cancel();
            ride.lift = l;
            ride.up = l.RideLength;
            ride.update(r, 1.0 / 60, false); // past the top: unloads

            bool gondola = l.kind == LiftKind.gondola;
            string name = $"{l.feature.Name ?? "(unnamed)"} ({(gondola ? "gondola" : "chair")})";
            double a = (r.X - nx) * ux + (r.Y - ny) * uy, c = Math.Abs((r.X - nx) * uy - (r.Y - ny) * ux);
            string at = $"{Geom2D.Length(r.X - nx, r.Y - ny):F1} m from the station node (along {a:F1}, across {c:F1})";

            Assert.False(ride.riding, $"{name}: off the lift");
            var roofs = buildings.Where(b => b.Points.Length >= 3 && Buildings.polyDist(b.Points, nx, ny) < RoofNear).ToList();
            double roof = roofs.Count > 0 ? roofs.Min(b => Buildings.polyDist(b.Points, r.X, r.Y)) : double.PositiveInfinity;
            Assert.That(roof, Is.GreaterThan(RoofClear), $"{name}: off every roof near the station ({roofs.Count} near), {at}");
            double tl = gondola ? GondolaTerminalL : ChairTerminalL, tw = gondola ? GondolaTerminalW : ChairTerminalW;
            // the terminal is about the middle of the two ropes
            double off = (r.X - nx) * l.lateral[0] + (r.Y - ny) * l.lateral[1] - l.Middle;
            Assert.False(Math.Abs(a) < tl / 2 && Math.Abs(off) < tw / 2, $"{name}: outside the {tl} x {tw} m terminal, {at}");
            Assert.False(a < 0 && a > -(d + 2 * LiftLine.LOAD_OFFSET) && Math.Abs(off) < l.gauge / 2 + CableClear, $"{name}: not under the cable, {at}");
            double speed = Geom2D.Length(r.Vx, r.Vy);
            if (gondola)
            {
                Assert.True(r.IsOnFoot && r.StrapState == StrapState.On, $"{name}: out on foot, strapping in ({r.StrapState})");
                Assert.That(speed, Is.LessThan(0.1), $"{name}: standing");
                Assert.That(Math.Sin(r.Heading) * (r.X - nx) + Math.Cos(r.Heading) * (r.Y - ny), Is.GreaterThan(0),
                    $"{name}: facing away from the station, {at}");
            }
            else
            {
                Assert.That(speed, Is.InRange(2.0, 3.0), $"{name}: pushing off the chair");
                Assert.That(r.Vx * (r.X - nx) + r.Vy * (r.Y - ny), Is.GreaterThan(0), $"{name}: moving away from the station, {at}");
            }
        }

        /// <summary>
        /// A building over the nominal unload spot (9.5 m beside a chair's top station node) on a 6 degree slope: the spot
        /// found is off its roof. With no keep-out the nominal spot itself would do, so this fails when
        /// <see cref="LiftRide.unloadKeepOut"/> is bypassed, which a pack's lifts may not show.
        /// </summary>
        [Test]
        public void TheSpotKeepsOffARoofOverTheNominalSpot()
        {
            var chair = new LiftLine
            {
                kind = LiftKind.chair, speed = 5, length = 416, bottom = new double[] { 0, -400, 0 }, top = new double[] { 0, 0, 40 },
                lateral = new double[] { 1, 0 }, upFromA = true,
            };
            var roof = new BuildingFeature
            {
                Points = new[] { new double[] { 4, 0 }, new double[] { 20, 0 }, new double[] { 20, 16 }, new double[] { 4, 16 } },
            };
            var ride = new LiftRide(new Slope(), new[] { roof }, new NoLifts());
            Assume.That(Buildings.polyDist(roof.Points, 9.5, LiftLine.LOAD_OFFSET), Is.EqualTo(0), "the roof covers the nominal spot");
            var spot = ride.unloadSpot(chair);
            Assert.That(Buildings.polyDist(roof.Points, spot[0], spot[1]), Is.GreaterThan(RoofClear),
                $"set down at ({spot[0]:F1}, {spot[1]:F1})");
        }

        /// <summary>snow falling to the north at 0.1 m per m (about 6 degrees, past the unload's 4 degree minimum)</summary>
        sealed class Slope : IGround
        {
            public double groundHeight(double x, double y, double z = double.NaN) => -0.1 * y;

            public double[] groundNormal(double x, double y, double[] o = null, double z = double.NaN)
            {
                o ??= new double[3];
                double n = Math.Sqrt(1.01);
                o[0] = 0; o[1] = 0.1 / n; o[2] = 1 / n;
                return o;
            }

            public double mogulAmp(double x, double y, bool render, double[] line) => 0;
            public double wornAt(double x, double y) => 0;
            public double[] maskSample(double x, double y, double[] o) => null;
            public double[] exposureAt(double x, double y, double[] o) { o[0] = 0; o[1] = 0; return o; }
            public int coarseFallbacks => 0;
            public bool physicsSampling { get; set; }
        }

        sealed class NoLifts : ILiftNetwork
        {
            public LiftLine nearestBoardable(double x, double y, double maxDist) => null;
            public IReadOnlyList<LiftLine> boardableNear(double x, double y, double maxDist) => new LiftLine[0];
            public double rideLength(LiftLine l) => LiftLine.rideLength(l);
            public Vec3 seatAt(LiftLine l, double up, Vec3 o) => o;
        }
    }
}
