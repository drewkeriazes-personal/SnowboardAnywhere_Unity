using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Game.Lifts;
using SnowboardAnywhere.Game.People;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.EngineFree.Tests
{
    /// <summary>
    /// The other riders seated on the lifts (LiftRiders) on hand-made lifts over a 15 degree plane falling to +y: a base
    /// chair with greens at its foot, a quiet chair far from any run, a gondola, a platter and a carpet. The switch, the
    /// player's chair, the up rope between the load points, the share by the crowd at the foot and the density, riders
    /// kept for a whole trip and through the BUG-058 shift, the range and where the seats are. No pack needed.
    /// </summary>
    public sealed class LiftRidersTests
    {
        static readonly PlaneGround Plane = new PlaneGround(15);
        const int Base = 0, Quiet = 1, Gondola = 2, Platter = 3, Carpet = 4;

        List<LiftRuntime> _lifts;
        LiftRiders _riders;
        Crowd _crowd;
        readonly List<LiftSeat> _seats = new List<LiftSeat>();

        static LiftFeature Lift(string name, string type, double x, double y, double up, double capacity = 2400) => new LiftFeature
        {
            Name = name, Type = type, Capacity = capacity,
            Stations = new[] { new[] { x, y, Plane.groundHeight(x, y) }, new[] { x, y - up, Plane.groundHeight(x, y - up) } },
        };

        static RunFeature Green(double x, double y0, double y1)
        {
            var pts = new double[11][];
            for (int i = 0; i <= 10; i++)
            {
                double y = y0 + (y1 - y0) * i / 10;
                pts[i] = new[] { x, y, Plane.groundHeight(x, y) };
            }
            return new RunFeature { Name = "Green", Difficulty = "easy", Points = pts };
        }

        [SetUp]
        public void Make()
        {
            var f = new Features();
            f.Lifts.Add(Lift("Base Quad", "chair_lift", 0, 0, 1200));
            f.Lifts.Add(Lift("Summit Double", "chair_lift", 5000, -5000, 800, 1000));
            f.Lifts.Add(Lift("Gondola", "gondola", -3000, 0, -1500)); // drawn from the top: its up rope runs b to a
            f.Lifts.Add(Lift("Platter", "platter", -6000, 0, 400));
            f.Lifts.Add(Lift("Carpet", "magic_carpet", -8000, 0, 80));
            // greens down to the base quad's and the gondola's foot: the crowd's base area
            foreach (double x in new[] { -60, 60 }) f.Runs.Add(Green(x, -900, 0));
            foreach (double x in new[] { -3060, -2940 }) f.Runs.Add(Green(x, 600, 1500));
            _lifts = f.Lifts.Select(l => LiftRuntime.Build(l, (x, y) => double.NaN, Repo.Contract.LiftTowers)).ToList();
            _crowd = new Crowd(f, Plane, null, 3) { Enabled = true };
            _riders = new LiftRiders(_lifts, _crowd.Lines);
        }

        /// <summary>lift i's riders at time t, the focus at its loading point</summary>
        List<LiftSeat> Fill(int i, double t, int hidden = -1)
        {
            var l = _lifts[i];
            _riders.Fill(i, t, hidden, l.bottom[0], l.bottom[1], _crowd, _seats);
            return _seats.ToList();
        }

        /// <summary>
        /// carrier k's distance along the cable from the bottom station (on the way up; on the way down, from the top
        /// station), and whether CarrierAt has it on the up rope
        /// </summary>
        static (double up, bool upRope) Where(LiftRuntime l, int k, double t)
        {
            int side = l.CarrierAt(k, t, new double[3]);
            double loop = 2 * l.length, p = k * l.spacing + t * l.speed + l.offset + l.shift - (l.upFromA ? 0 : l.length);
            double q = (p % loop + loop) % loop;
            return (q <= l.length ? q : q - l.length, side == (l.upFromA ? 1 : -1));
        }

        [Test]
        public void OffSeatsNobody()
        {
            Assert.That(Fill(Base, 10), Is.Not.Empty, "on: the base quad carries riders");
            _crowd.Enabled = false;
            Assert.That(Fill(Base, 10), Is.Empty, "Other riders off (or -people off): nobody on the lifts");
        }

        [Test]
        public void ThePlayersChairStaysFree()
        {
            _crowd.Density = CrowdDensity.Busy;
            int k = Fill(Base, 10).First().Carrier;
            var seats = Fill(Base, 10, hidden: k);
            Assert.That(seats.Select(s => s.Carrier), Does.Not.Contain(k), "the player's own chair is never taken");
            Assert.That(seats, Is.Not.Empty, "the others still are");
        }

        [TestCase(Base, 0.0)]
        [TestCase(Gondola, 0.0)]
        [TestCase(Base, -0.45)]
        public void OnlyTheUpRopeBetweenTheLoadPoints(int i, double shiftSpacings)
        {
            var l = _lifts[i];
            if (i == Gondola) Assert.False(l.upFromA, "drawn from the top, so its up rope is the one back to station a");
            l.shift = shiftSpacings * l.spacing; // as the BUG-058 shift leaves it once the player rides
            _crowd.Density = CrowdDensity.Busy;
            int down = 0, seated = 0;
            for (double t = 0; t < 600; t += 7)
            {
                var taken = Fill(i, t).Select(s => s.Carrier).Distinct().ToList();
                seated += taken.Count;
                foreach (int k in taken)
                {
                    var (up, upRope) = Where(l, k, t);
                    Assert.True(upRope, $"carrier {k} at {t} s seated on the way down");
                    Assert.That(up, Is.InRange(LiftLine.LOAD_OFFSET, l.length - LiftLine.LOAD_OFFSET),
                        $"carrier {k} at {t} s seated outside the load points");
                }
                for (int k = 0; k < l.nCarriers; k++) if (!Where(l, k, t).upRope) down++;
            }
            Assert.That(down, Is.GreaterThan(0), "the down rope had chairs to leave empty");
            Assert.That(seated, Is.GreaterThan(0));
        }

        [Test]
        public void SurfaceLiftsAndCarpetsCarryNobody()
        {
            _crowd.Density = CrowdDensity.Busy;
            for (double t = 0; t < 300; t += 11)
            {
                Assert.That(Fill(Platter, t), Is.Empty, "a platter's riders stand on the snow");
                Assert.That(Fill(Carpet, t), Is.Empty, "a carpet has no carriers");
            }
            Assert.That(Fill(Gondola, 10), Is.Not.Empty, "a gondola's cabins carry riders");
        }

        [Test]
        public void BaseLiftsAreBusier()
        {
            double busy = _riders.Share(Base, 1), quiet = _riders.Share(Quiet, 1);
            Assert.That(quiet, Is.EqualTo(LiftRiders.Quiet).Within(1e-9), "no crowd at its foot: the quiet share");
            Assert.That(busy, Is.GreaterThan(quiet + 0.2).And.LessThanOrEqualTo(LiftRiders.Full), "the base quad runs busy");
            // what is drawn follows the share: seats taken over many trips, against the seats there were
            Assert.That(Taken(Base), Is.EqualTo(busy).Within(0.05));
            Assert.That(Taken(Quiet), Is.EqualTo(quiet).Within(0.05));
        }

        /// <summary>the share of lift i's up-rope seats between the load points taken, over an hour</summary>
        double Taken(int i)
        {
            var l = _lifts[i];
            double taken = 0, offered = 0;
            for (double t = 0; t < 3600; t += 13)
            {
                taken += Fill(i, t).Count;
                for (int k = 0; k < l.nCarriers; k++)
                {
                    var (up, upRope) = Where(l, k, t);
                    var o = new double[3];
                    l.CarrierAt(k, t, o);
                    bool inRange = Geom2D.Length(o[0] - l.bottom[0], o[1] - l.bottom[1]) <= LiftRiders.DrawR;
                    if (upRope && inRange && up > LiftLine.LOAD_OFFSET + 1 && up < l.length - LiftLine.LOAD_OFFSET - 1) offered += l.seats;
                }
            }
            return taken / offered;
        }

        [Test]
        public void DensityScalesTheShare()
        {
            double Seated(CrowdDensity d)
            {
                _crowd.Density = d;
                double n = 0;
                for (double t = 0; t < 3600; t += 13) n += Fill(Base, t).Count;
                return n;
            }
            double few = Seated(CrowdDensity.Few), normal = Seated(CrowdDensity.Normal), busy = Seated(CrowdDensity.Busy);
            Assert.That(few, Is.LessThan(normal * 0.9), "Few seats fewer");
            Assert.That(busy, Is.GreaterThan(normal * 1.1), "Busy seats more");
            Assert.That(_riders.Share(Base, 0), Is.EqualTo(LiftRiders.Quiet).Within(1e-9));
            Assert.That(_riders.Share(Base, 100), Is.EqualTo(LiftRiders.Full).Within(1e-3), "never past Full");
        }

        [TestCase(Base)]
        [TestCase(Gondola)]
        public void ARideKeepsItsRiders(int i)
        {
            var l = _lifts[i];
            var trips = new List<string>();
            string trip = null;
            // follow carrier 0 up the line for a dozen trips, the focus on it so it is always in range
            for (double t = 0; t < 12 * 2 * l.length / l.speed; t += 3)
            {
                var (up, upRope) = Where(l, 0, t);
                if (!upRope || up < LiftLine.LOAD_OFFSET + 2 || up > l.length - LiftLine.LOAD_OFFSET - 2)
                {
                    if (trip != null) trips.Add(trip);
                    trip = null;
                    continue;
                }
                var o = new double[3];
                l.CarrierAt(0, t, o);
                _riders.Fill(i, t, -1, o[0], o[1], _crowd, _seats);
                string load = string.Join(";", _seats.Where(s => s.Carrier == 0).Select(s => $"{s.X},{s.Skis},{s.Outfit},{s.Who}"));
                if (trip == null) trip = load;
                else Assert.That(load, Is.EqualTo(trip), $"the chair's riders changed on the way up at {t} s");
            }
            Assert.That(trips.Count, Is.GreaterThanOrEqualTo(10));
            Assert.That(trips.Distinct().Count(), Is.GreaterThan(3), "each trip draws its riders again");
        }

        [TestCase(Base)]
        [TestCase(Gondola)]
        public void NobodyMatchesWhoTheySitWith(int i)
        {
            _crowd.Density = CrowdDensity.Busy;
            int together = 0;
            for (double t = 0; t < 3600; t += 31)
                foreach (var carrier in Fill(i, t).GroupBy(s => s.Carrier))
                {
                    Assert.That(carrier.Select(s => s.Outfit), Is.Unique, $"carrier {carrier.Key} at {t} s");
                    if (carrier.Count() > 1) together++;
                }
            Assert.That(together, Is.GreaterThan(100));
        }

        [Test]
        public void TheKeepStepShiftLeavesRidersSeated()
        {
            var l = _lifts[Base];
            _crowd.Density = CrowdDensity.Busy;
            const double t = 40;
            var before = Fill(Base, t);
            var midBefore = Enumerable.Range(0, l.nCarriers).Where(k => Mid(l, k, t)).ToList();
            // the player boarding somewhere up to 300 m up: the line moves by under half a spacing
            for (double up = 280; up < 300 && Math.Abs(l.shift) < 3; up++)
            {
                l.shift = 0;
                l.KeepStep(t, up);
            }
            Assert.That(Math.Abs(l.shift), Is.GreaterThanOrEqualTo(3).And.LessThanOrEqualTo(l.spacing / 2));
            var after = Fill(Base, t);
            var both = midBefore.Where(k => Mid(l, k, t)).ToHashSet();
            Assert.That(both.Count, Is.GreaterThan(5));
            Assert.That(after.Where(s => both.Contains(s.Carrier)).Select(Key),
                Is.EqualTo(before.Where(s => both.Contains(s.Carrier)).Select(Key)), "a chair mid-line keeps its riders through the shift");
        }

        static bool Mid(LiftRuntime l, int k, double t)
        {
            var (up, upRope) = Where(l, k, t);
            return upRope && up > 60 && up < LiftRiders.DrawR - 30;
        }

        static string Key(LiftSeat s) => $"{s.Carrier}:{s.X}:{s.Skis}:{s.Outfit}:{s.Who}";

        [Test]
        public void FarChairsDrawNobody()
        {
            var l = _lifts[Base];
            _riders.Fill(Base, 10, -1, 1e5, 1e5, _crowd, _seats);
            Assert.That(_seats, Is.Empty, "nothing within reach of a focus far away");
            var seats = Fill(Base, 10);
            Assert.That(seats, Is.Not.Empty);
            Assert.That(seats.Max(s => s.Distance), Is.LessThanOrEqualTo(LiftRiders.DrawR));
            Assert.That(l.length, Is.GreaterThan(2 * LiftRiders.DrawR), "the line reaches past the range, so the cut is tested");
        }

        [Test]
        public void SeatsSitOnTheBench()
        {
            foreach (int seats in new[] { 2, 4, 6 })
            {
                double w = LiftRuntime.ChairWidth(seats);
                for (int s = 0; s < seats; s++)
                {
                    var seat = LiftRiders.Seat(0, s, seats, false, true, 0, 0, 0);
                    Assert.That(Math.Abs(seat.X), Is.LessThan(w / 2 - 0.2), "inside the chair's arms");
                    Assert.That(seat.Y, Is.EqualTo(LiftRuntime.CHAIR_SEAT_TOP - LiftRuntime.SEAT_TOP).Within(1e-6));
                    Assert.False(seat.FacesBack || seat.Cabin);
                }
                var xs = Enumerable.Range(0, seats).Select(s => LiftRiders.Seat(0, s, seats, false, true, 0, 0, 0).X).ToList();
                Assert.That(xs, Is.Ordered.And.Unique, "one rider a seat");
            }
            for (int s = 0; s < LiftRiders.CabinSeats; s++)
            {
                var seat = LiftRiders.Seat(0, s, LiftRiders.CabinSeats, true, true, 0, 0, 0);
                Assert.That(Math.Abs(seat.X), Is.LessThan((LiftRuntime.CABIN_W - 0.2) / 2), "on the bench");
                Assert.That(seat.Y, Is.EqualTo(LiftRuntime.CABIN_FLOOR_Y + LiftRuntime.CABIN_BENCH_H - LiftRuntime.SEAT_TOP).Within(1e-6));
                // Unity model space: -z is up the line; the back bench (+z) faces up it, the front bench faces back
                Assert.That(seat.FacesBack, Is.EqualTo(seat.Z < 0));
                Assert.That(Math.Abs(seat.Z), Is.EqualTo(LiftRuntime.CABIN_SEAT_Z).Within(1e-6));
            }
        }
    }
}
