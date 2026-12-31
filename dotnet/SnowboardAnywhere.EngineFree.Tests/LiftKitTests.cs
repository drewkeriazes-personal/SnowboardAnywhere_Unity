using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Game.Lifts;
using SnowboardAnywhere.Game.People;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Game.World.Built;
using SnowboardAnywhere.Pack;

namespace SnowboardAnywhere.EngineFree.Tests
{
    /// <summary>
    /// The lifts' cabins, stations and surface lifts: sound meshes, a cabin whose size and seats are the ride's, and
    /// everything that hangs from a rope passing everything that stands beside it
    /// </summary>
    public sealed class LiftKitTests
    {
        static readonly StationKind[] Kinds = (StationKind[])Enum.GetValues(typeof(StationKind));
        /// <summary>half the gap between the ropes: of a chair, one for six, a gondola and a surface lift (LiftRuntime.gauge)</summary>
        const double Rope = 1.6, SixRope = LiftRuntime.SIX_GAUGE / 2, CabinRope = LiftRuntime.GONDOLA_GAUGE / 2, TowRope = 0.9;

        static IEnumerable<TestCaseData> Pieces()
        {
            TestCaseData Case(string name, Func<double, BuiltMesh> make) => new TestCaseData(make).SetArgDisplayNames(name);
            yield return Case("cabin", LiftKit.CabinShell);
            foreach (var k in Kinds) yield return Case($"{k} station", f => LiftKit.Station(k, f));
            yield return Case("gondola tower", f => LiftKit.Tower(14, f, CabinRope));
            yield return Case("six-seat tower", f => LiftKit.Tower(11, f, SixRope));
            yield return Case("lowest sheltered station", f => LiftKit.Sheltered(1.5, 0, f));
            yield return Case("sheltered station", f => LiftKit.Sheltered(3, -5.5, f));
            yield return Case("surface tower", f => LiftKit.SurfaceTower(4.5, f));
            yield return Case("platter", f => LiftKit.Tow(false, f));
            yield return Case("t-bar", f => LiftKit.Tow(true, f));
        }

        [TestCaseSource(nameof(Pieces))]
        public void EveryVersionOfAPieceIsSoundAndEachIsNoHeavier(Func<double, BuiltMesh> make)
        {
            var levels = BuiltDetail.Make(make);
            for (int i = 0; i < levels.Length; i++)
            {
                BuiltTests.Sound(levels[i], $"level {i}");
                if (i > 0) Assert.That(levels[i].Tri.Count, Is.LessThanOrEqualTo(levels[i - 1].Tri.Count), $"level {i}");
            }
            Assert.That(levels[^1].Tri.Count, Is.LessThan(levels[0].Tri.Count / 2), "the last is not worth having");
        }

        [Test]
        public void ThePlainPiecesAreSound()
        {
            BuiltTests.Sound(LiftKit.CabinGlass(), "the cabin's glass");
            BuiltTests.Sound(LiftKit.Hanger(), "the hanger");
            BuiltTests.Sound(LiftKit.Carpet(new[] { new Float3(0, 0, 0), new Float3(1, 0.5f, 4), new Float3(3, 1, 8) }), "a carpet");
        }

        /// <summary>near, a level ray through the window band meets nothing, so the riders inside show; far, it meets glass</summary>
        [Test]
        public void TheNearCabinIsSeenIntoAndTheFarOneIsSolid()
        {
            BuiltMesh near = LiftKit.CabinShell(), far = LiftKit.CabinShell(BuiltDetail.Finest(1));
            double window = (LiftKit.Cabin.SillY + LiftKit.Cabin.HeadY) / 2, low = LiftKit.Cabin.SillY - 0.5;
            foreach (double off in new[] { -0.6, 0.05, 0.6 })
            {
                Assert.That(Meets(near, off, window), Is.False, $"through the ends at x {off}");
                Assert.That(Meets(far, off, window), $"the far one's end at x {off}");
                Assert.That(Meets(near, off, low), $"the lower body at x {off}");
            }
        }

        /// <summary>whether the line along z at (x, y) meets the mesh</summary>
        static bool Meets(BuiltMesh m, double x, double y) => Triangles(m).Any(t =>
        {
            double Side(Float3 a, Float3 b) => (b.X - a.X) * (y - a.Y) - (b.Y - a.Y) * (x - a.X);
            double p = Side(t[0], t[1]), q = Side(t[1], t[2]), r = Side(t[2], t[0]);
            return (p > 0 && q > 0 && r > 0) || (p < 0 && q < 0 && r < 0);
        });

        [Test]
        public void TheCabinIsTheSizeTheRideKnows()
        {
            var body = LiftKit.CabinShell().Pos.Where(p => p.Y < LiftKit.Cabin.HeadY && p.Y > LiftKit.Cabin.SillY + 0.1).ToList();
            Assert.That(body.Max(p => Math.Abs(p.X)), Is.EqualTo(LiftRuntime.CABIN_W / 2).Within(0.09));
            Assert.That(body.Max(p => Math.Abs(p.Z)), Is.EqualTo(LiftRuntime.CABIN_D / 2).Within(0.09));
            double bench = LiftRuntime.CABIN_FLOOR_Y + LiftRuntime.CABIN_BENCH_H;
            Assert.That(LiftKit.CabinShell().Pos.Any(p => Math.Abs(p.Y - bench) < 0.001 && Math.Abs(p.Z) > LiftRuntime.CABIN_SEAT_Z - 0.3
                && Math.Abs(p.Z) < LiftRuntime.CABIN_SEAT_Z + 0.3), "a bench's top under the riders");
        }

        /// <summary>the riders in a cabin stop past the last of its see-through glass, and not long past it</summary>
        [Test]
        public void CabinRidersAreDrawnWhileTheGlassIsSeeThrough()
        {
            double gone = BuiltDetail.From(1, Math.Tan(Math.PI / 6)) * BuiltDetail.Fade;
            Assert.That(LiftRiders.CabinDrawR, Is.InRange(gone, gone * 1.5));
        }

        static IEnumerable<TestCaseData> Passing()
        {
            TestCaseData Case(string name, BuiltMesh rides, BuiltMesh stands, double rope, double height, double below, double end) =>
                new TestCaseData(rides, stands, rope, height, below, end).SetArgDisplayNames(name);
            var chairs = new[] { 2, 4, 6 }.Select(n => (name: $"{n} seat chair", mesh: LiftKit.Chair(n), seats: n,
                rope: n == 6 ? SixRope : Rope)).ToList();
            var cabin = LiftKit.CabinShell();
            // a carrier's front is past the rope's end by half its length as it turns back
            foreach (var c in chairs.Where(c => c.seats < 6))
                yield return Case($"{c.name}, fixed station", c.mesh, LiftKit.Station(StationKind.Fixed), Rope, LiftKit.StationRope, 9,
                    0.4);
            foreach (var c in chairs)
            {
                var kind = c.seats == 6 ? StationKind.SixSeat : StationKind.Express;
                yield return Case($"{c.name}, express station", c.mesh, LiftKit.Station(kind), c.rope, LiftKit.StationRope, 9, 0.4);
                // under a shelter it stands on the station's node, 1.6 m from the up rope; the other is as far or further
                yield return Case($"{c.name}, sheltered station", c.mesh, LiftKit.Sheltered(5, -5.5), Rope, LiftKit.StationRope, 9, 0.4);
            }
            yield return Case("cabin, gondola station", cabin, LiftKit.Station(StationKind.Gondola), CabinRope, LiftKit.StationRope, 9, 1.25);
            // under the wheels the rope runs on
            foreach (double h in new[] { 11.0, 14 })
            {
                yield return Case($"cabin, {h} m tower", cabin, LiftKit.Tower(h, 0, CabinRope), CabinRope, h, -0.2, 99);
                foreach (var c in chairs)
                    yield return Case($"{c.name}, {h} m tower", c.mesh, LiftKit.Tower(h, 0, c.rope), c.rope, h, -0.2, 99);
            }
            foreach (bool t in new[] { false, true })
                yield return Case(t ? "t-bar" : "platter", LiftKit.Tow(t), LiftKit.SurfaceTower(4.5), TowRope, 4.5, -0.2, 99);
        }

        /// <summary>
        /// Seen along the line, what `rides` the rope and what `stands` by it (up to `end` past the rope's end, and `below` the
        /// rope) overlap nowhere, on either rope. The riders' right is the side away from the middle on both.
        /// </summary>
        [TestCaseSource(nameof(Passing))]
        public void WhatRidesARopePassesWhatStandsByIt(BuiltMesh rides, BuiltMesh stands, double rope, double height, double below,
            double end)
        {
            const double Slack = 0.004;
            var still = Triangles(stands).Select(t => Cut(Cut(t, p => end - p.Z), p => height + below - p.Y)).Where(t => t.Count > 2)
                .Select(t => Flat(t, 0, 0, 1)).ToList();
            foreach (int side in new[] { -1, 1 })
            {
                var moving = Triangles(rides).Select(t => Cut(t, p => below - p.Y)).Where(t => t.Count > 2)
                    .Select(t => Flat(t, side * rope, height, -side)).ToList();
                double inner = moving.Min(b => b.Min(p => p.x)), outer = moving.Max(b => b.Max(p => p.x));
                foreach (var a in still.Where(a => a.Max(p => p.x) > inner && a.Min(p => p.x) < outer))
                    foreach (var b in moving)
                        if (Overlap(a, b, Slack))
                            Assert.Fail($"rope {side}: at x {b.Average(p => p.x):F2}, {b.Average(p => p.y):F2} m up");
            }
        }

        /// <summary>two cabins pass with a clear metre between them, racks and all, and the rider's rope is where it was</summary>
        [TestCase(true)]
        [TestCase(false)]
        public void CabinsPassWellClearOfEachOther(bool upFromA)
        {
            var feature = new LiftFeature
            {
                Name = "a gondola", Type = "gondola", Towers = new double[0][],
                Stations = new[] { new[] { 0.0, 0, upFromA ? 2500 : 2800 }, new[] { 0.0, 1000, upFromA ? 2800 : 2500 } },
            };
            var l = LiftRuntime.Build(feature, (x, y) => double.NaN, Repo.Contract.LiftTowers);
            // the line runs north, so east is x and a rope's place; both cabins have the same side to the middle
            double inner = LiftKit.CabinShell().Pos.Max(p => p.X);
            double gap = Math.Abs(l.RopeAt(1) - l.RopeAt(-1)) - 2 * inner;
            TestContext.WriteLine($"a cabin reaches {inner:F2} m in from its rope: {gap:F2} m clear");
            Assert.That(gap, Is.GreaterThan(1));
            Assert.That(l.SeatAt(100, new double[3])[0], Is.EqualTo(upFromA ? 1.6 : -1.6).Within(1e-9));
            var at = new double[3];
            var ropes = Enumerable.Range(0, l.nCarriers).Select(i => (side: l.CarrierAt(i, 0, at), x: at[0])).Distinct().ToList();
            Assert.That(ropes, Is.EquivalentTo(new[] { (1, l.RopeAt(1)), (-1, l.RopeAt(-1)) }));
        }

        /// <summary>a chairlift north from (0, 0) for this many people an hour, its b end the higher or the lower</summary>
        static LiftRuntime Chairlift(double capacity, bool upFromA, LiftRuntime into = null) => LiftRuntime.Build(new LiftFeature
        {
            Name = "a chair", Type = "chair_lift", Capacity = capacity, Towers = new[] { new[] { 0.0, 500, 2650, 11 } },
            Stations = new[] { new[] { 0.0, 0, upFromA ? 2500 : 2800 }, new[] { 0.0, 1000, upFromA ? 2800 : 2500 } },
        }, (x, y) => double.NaN, Repo.Contract.LiftTowers, into);

        /// <summary>
        /// chairs pass each other and the tower as the line hangs them, the riders' rope where it was. The down rope is on their left
        /// </summary>
        [Test]
        public void ChairsPassEachOtherAndTheirTower([Values(1000, 2400, 3000)] double capacity, [Values] bool upFromA)
        {
            var l = Chairlift(capacity, upFromA);
            int up = upFromA ? 1 : -1;
            Assert.That(l.SeatAt(100, new double[3])[0], Is.EqualTo(up * 1.6).Within(1e-9), "the up rope is where it was");
            Assert.That(l.RopeAt(-up), Is.EqualTo(up * (l.seats == 6 ? -4.5 : -1.6)).Within(1e-9), "the down rope");
            // both chairs have the same side to the middle
            double inner = LiftKit.Chair(l.seats).Pos.Max(p => p.X);
            Assert.That(Math.Abs(l.RopeAt(1) - l.RopeAt(-1)) - 2 * inner, Is.GreaterThan(0.6), "between two chairs");
            Assert.That(l.standing.Count, Is.EqualTo(l.towers.Count));
            foreach (var tower in l.standing)
                foreach (int side in new[] { 1, -1 })
                    Assert.That(Math.Abs(l.RopeAt(side) - tower[0]) - inner, Is.GreaterThan(0.33), $"rope {side} and the tube");
        }

        [Test]
        public void ARebuiltLineTakesTheGaugeOfItsOwnSeats()
        {
            var l = Chairlift(3000, true);
            Assert.That((l.seats, l.gauge), Is.EqualTo((6, 6.1)));
            Chairlift(2400, true, l);
            Assert.That((l.seats, l.gauge, l.downWider), Is.EqualTo((4, 3.2, 0.0)));
            Chairlift(3000, true, l);
            Assert.That((l.seats, l.gauge), Is.EqualTo((6, 6.1)));
        }

        /// <summary>
        /// a name's place is plain and in the open: a blue panel that size, with nothing of the station over its face
        /// </summary>
        [TestCase(StationKind.Gondola)]
        [TestCase(StationKind.Express)]
        [TestCase(StationKind.SixSeat)]
        [TestCase(StationKind.Fixed)]
        public void AStationHasRoomForItsName(StationKind kind)
        {
            var station = Triangles(LiftKit.Station(kind)).ToList();
            var bands = LiftKit.Bands(kind);
            Assert.That(bands.Length, Is.EqualTo(4));
            foreach (var b in bands)
            {
                Assert.That(b.High, Is.GreaterThanOrEqualTo(0.5f));
                Assert.That(b.Wide, Is.GreaterThanOrEqualTo(2f));
                var across = BuiltMesh.Cross(new Float3(0, 1, 0), b.Outward);
                double Out(Float3 p) => BuiltMesh.Dot(p - b.Middle, b.Outward);
                double Off(Float3 p) => BuiltMesh.Dot(p - b.Middle, across);
                IEnumerable<IReadOnlyList<Float3>> Within(double from, double to) => station.Select(t => Cut(Cut(Cut(Cut(Cut(Cut(t, p =>
                    Out(p) - from), p => to - Out(p)), p => b.Wide / 2 - 0.02 - Off(p)), p => b.Wide / 2 - 0.02 + Off(p)), p => b.High / 2
                    - 0.02 - (p.Y - b.Middle.Y)), p => b.High / 2 - 0.02 + (p.Y - b.Middle.Y))).Where(t => t.Count > 2);
                Assert.That(Within(0.005, 0.6), Is.Empty, $"in front of the band facing {b.Outward.X}, {b.Outward.Z}");
                Assert.That(Within(-0.001, 0.001), Is.Not.Empty, "the band itself");
            }
        }

        static IEnumerable<IReadOnlyList<Float3>> Triangles(BuiltMesh m)
        {
            for (int i = 0; i < m.Tri.Count; i += 3) yield return new[] { m.Pos[m.Tri[i]], m.Pos[m.Tri[i + 1]], m.Pos[m.Tri[i + 2]] };
        }

        /// <summary>the part of a convex polygon where `keep` is not negative</summary>
        static IReadOnlyList<Float3> Cut(IReadOnlyList<Float3> poly, Func<Float3, double> keep)
        {
            var left = new List<Float3>();
            for (int i = 0; i < poly.Count; i++)
            {
                Float3 a = poly[i], b = poly[(i + 1) % poly.Count];
                double ka = keep(a), kb = keep(b);
                if (ka >= 0) left.Add(a);
                if ((ka < 0) != (kb < 0)) left.Add(a + (b - a) * (float)(ka / (ka - kb)));
            }
            return left;
        }

        /// <summary>seen along z, turned about the rope where `turn` is -1</summary>
        static (double x, double y)[] Flat(IReadOnlyList<Float3> t, double x, double y, double turn) =>
            t.Select(p => (x + turn * p.X, y + p.Y)).ToArray();

        /// <summary>whether two convex outlines share more than `slack` m (no edge of either parts them)</summary>
        static bool Overlap((double x, double y)[] a, (double x, double y)[] b, double slack)
        {
            if (Parts(a, b, 1, 0, slack) || Parts(a, b, 0, 1, slack)) return false;
            foreach (var o in new[] { a, b })
                for (int i = 0; i < o.Length; i++)
                {
                    var (p, q) = (o[i], o[(i + 1) % o.Length]);
                    double nx = q.y - p.y, ny = p.x - q.x, l = Math.Sqrt(nx * nx + ny * ny);
                    if (l > 1e-6 && Parts(a, b, nx / l, ny / l, slack)) return false;
                }
            return true;
        }

        static bool Parts((double x, double y)[] a, (double x, double y)[] b, double nx, double ny, double slack)
        {
            double a0 = 1e9, a1 = -1e9, b0 = 1e9, b1 = -1e9;
            foreach (var p in a) { double d = p.x * nx + p.y * ny; a0 = Math.Min(a0, d); a1 = Math.Max(a1, d); }
            foreach (var p in b) { double d = p.x * nx + p.y * ny; b0 = Math.Min(b0, d); b1 = Math.Max(b1, d); }
            return a1 - b0 < slack || b1 - a0 < slack;
        }
    }
}
