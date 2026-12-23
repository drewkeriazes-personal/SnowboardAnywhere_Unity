using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Game.Ride;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.EngineFree.Tests
{
    /// <summary>
    /// The parks' lanes groomed smooth on the real packs: how hard the bumps under each jump still push, where the groomed snow
    /// meets the hill and a pipe, and that everything built stands on the snow that is ridden. Skipped for a pack with no parks.
    /// </summary>
    [TestFixture("vail")]
    [TestFixture("breckenridge")]
    [TestFixture("park-city-mountain")]
    public sealed class ParkSmoothTests
    {
        const double Mph = 2.23694, G = 9.81;

        readonly string _slug;
        PackReader _pack;
        PackParks _parks;
        DemGround _ground;
        TerrainEdits _edits;
        /// <summary>heights that missed the 1 m tiles while the parks were laid</summary>
        int _missed;

        public ParkSmoothTests(string slug) { _slug = slug; }

        [OneTimeSetUp]
        public void Open()
        {
            _pack = PackReader.Load(Repo.PackDir(_slug));
            if (_pack.Features.Parks == null) Assert.Ignore($"the {_slug} pack has no parks in it");
            var session = new RideSession(new PackStream(_pack, new ConcurrentQueue<string>().Enqueue));
            PackParks.LoadGround(_pack.Fine, _pack.Features.Parks, _pack.Moguls);
            _ground = session.Ground;
            _parks = PackParks.Lay(_pack.Features, _ground);
            _missed = _pack.CoarseFallbacks + _pack.OtherFallbacks;
            foreach (var j in _parks.Jumps) session.Surround(j.X, j.Y);
            _ground.edits = _edits = _parks.Ridden();
        }

        /// <summary>the ridden snow without the shapes on it</summary>
        double Snow(double x, double y) => _ground.groundHeight(x, y) - _edits.At(x, y);

        /// <summary>the hill with nothing built or groomed, its moguls in</summary>
        double Hill(double x, double y)
        {
            _ground.edits = null;
            double h = _ground.groundHeight(x, y);
            _ground.edits = _edits;
            return h;
        }

        /// <summary>how hard the snow's curve over 3 m pushes a rider going (ux, uy) at 27 mph (g)</summary>
        static double Push(Func<double, double, double> snow, double x, double y, double ux, double uy)
        {
            const double v = 27 / Mph, d = 1.5;
            return v * v * (snow(x - ux * d, y - uy * d) - 2 * snow(x, y) + snow(x + ux * d, y + uy * d)) / (d * d) / G;
        }

        double[] Row(JumpShape j, Func<double, double, double> snow)
        {
            double At(double s)
            {
                j.PointAt(s, out double x, out double y);
                return Push(snow, x, y, Math.Sin(j.Heading), Math.Cos(j.Heading));
            }
            double Rms(double from, double to)
            {
                var all = new List<double>();
                for (double s = from; s <= to; s += 0.5) all.Add(At(s));
                return Math.Sqrt(all.Average(g => g * g));
            }
            double worst = 0;
            for (double s = -25; s <= j.EndS; s += 0.5) worst = Math.Max(worst, Math.Abs(At(s)));
            return new[] { Rms(0, j.LipS), Rms(j.LandingS, j.RunOutS), Rms(-25, 0), worst, Rms(-25, j.EndS) };
        }

        /// <summary>
        /// Many lips take the same speeds, so grooming must not swap one for another: each is the one fitted to the hill as it is.
        /// One a pack may move, where a bump at the lip itself was what let a taller one work.
        /// </summary>
        [Test]
        public void GroomingKeepsTheLipsAJumpHas()
        {
            var moved = new List<string>();
            _ground.edits = null;
            try
            {
                foreach (var park in _pack.Features.Parks.Parks)
                    foreach (var line in park.Lines)
                    {
                        JumpShape above = null;
                        foreach (var f in line.Features)
                        {
                            if (!(_parks.Built(f) is JumpShape j)) continue;
                            above = JumpLine.At(_ground, j.X, j.Y, j.Heading, j.Size, out _, above, PackParks.Room(park, f));
                            if (Math.Abs(above.LipHeight - j.LipHeight) > 0.15)
                                moved.Add($"{j.Size} at ({j.X:F0}, {j.Y:F0}): {above.LipHeight:F2} to {j.LipHeight:F2} m");
                        }
                    }
            }
            finally { _ground.edits = _edits; }
            Assert.That(moved, Has.Count.LessThan(2), string.Join("; ", moved));
        }

        [Test]
        public void TheSnowUnderTheJumpsIsSmooth()
        {
            var names = new[] { "ramp", "landing", "before the run-in", "worst", "all" };
            double[] Mean(Func<double, double, double> snow)
            {
                var rows = _parks.Jumps.Select(j => Row(j, snow)).ToList();
                return names.Select((_, i) => rows.Average(r => r[i])).ToArray();
            }
            double[] hill = Mean(Hill), snow = Mean(Snow);
            for (int i = 0; i < names.Length; i++)
                TestContext.Out.WriteLine($"{_slug}, {names[i]}: {hill[i]:F2} g on the hill, {snow[i]:F2} g groomed");
            Assert.That(snow[4], Is.LessThan(0.12), "all of it");
            Assert.That(snow[0], Is.LessThan(0.12), "the ramps");
            Assert.That(snow[3], Is.LessThan(0.35), "each jump's worst bump");
        }

        /// <summary>
        /// in from the side and at the ends of every feature's lane the snow is no rougher than the hill is there, and past the
        /// fade it is the hill. The odd place is: a pit or a wall of a metre in the hill itself, half filled where the fade crosses it
        /// </summary>
        [Test]
        public void ALaneMeetsTheHillWithNoStep()
        {
            var over = new List<double>();
            int apart = 0;
            foreach (var f in Features())
            {
                var rec = new double[JumpShape.PackedLength];
                f.Pack(rec, 0);
                double ux = rec[2], uy = rec[3], half = rec[JumpShape.LaneRow + 1];
                double from = rec[JumpShape.LaneRow + 2], to = rec[JumpShape.LaneRow + 3];
                (double, double) Way(double s, double t) => (rec[0] + ux * s + uy * t, rec[1] + uy * s - ux * t);
                void Cross(double s, double t, double ds, double dt)
                {
                    // the direction he crosses in, over the ground
                    double gx = ux * ds + uy * dt, gy = uy * ds - ux * dt;
                    for (double d = -LaneSnow.Fade - 3; d <= 3; d += 0.5)
                    {
                        var (x, y) = Way(s + ds * d, t + dt * d);
                        double rough = 0; // the hill's own roughest within the window he crosses
                        for (double e = -3; e <= 3; e += 0.5) rough = Math.Max(rough, Math.Abs(Push(Hill, x + gx * e, y + gy * e, gx, gy)));
                        over.Add(Math.Abs(Push(Snow, x, y, gx, gy)) - rough);
                    }
                    var (ox, oy) = Way(s - ds * (LaneSnow.Fade + 0.8), t - dt * (LaneSnow.Fade + 0.8));
                    if (_edits.Lanes.Share(ox, oy) > 0) return; // another lane's
                    Assert.That(_edits.Lift(ox, oy), Is.EqualTo(0));
                    apart++;
                }
                for (double s = from; s <= to; s += 4) { Cross(s, -half, 0, 1); Cross(s, half, 0, -1); }
                for (double t = -half; t <= half; t += 2) { Cross(from, t, 1, 0); Cross(to, t, -1, 0); }
            }
            over.Sort();
            double nearly = over[(int)(0.995 * over.Count)];
            TestContext.Out.WriteLine($"{_slug}: over the hill's own bumps, 99.5% of {over.Count} places under {nearly:F2} g, the worst "
                + $"{over[^1]:F2} g; {apart} ways in from the open hill");
            Assert.That(apart, Is.GreaterThan(100));
            Assert.That(nearly, Is.LessThan(0.15));
        }

        IEnumerable<IParkFeature> Features() => _edits.All.OfType<IParkFeature>();

        /// <summary>a jump's speeds and a rail's height come from the snow it was laid on: the very snow he rides, down the line</summary>
        [Test]
        public void EverythingIsLaidOnTheSnowThatIsRidden()
        {
            Assert.That(_missed, Is.Zero, "every height came from the 1 m tiles");
            var laid = new SmoothSnow(_ground);
            double[] a = new double[3], b = new double[3];
            var bare = new TerrainEdits { Lanes = _edits.Lanes };
            _ground.edits = bare;
            try
            {
                foreach (var j in _parks.Jumps)
                    for (double s = 2 - j.LaneLead; s <= j.EndS; s += 0.7) // the last metre blends with the fade
                    {
                        j.PointAt(s, out double x, out double y);
                        Assert.That(_ground.groundHeight(x, y), Is.EqualTo(laid.groundHeight(x, y)).Within(1e-5), $"{j.Size}, {s:F0} m");
                        Assert.That(_ground.groundNormal(x, y, a), Is.EqualTo(laid.groundNormal(x, y, b)).Within(1e-5));
                    }
                foreach (var j in _parks.Jibs)
                    Assert.That(j.Z0, Is.EqualTo(_ground.groundHeight(j.X, j.Y)).Within(1e-5), "the uphill end");
            }
            finally { _ground.edits = _edits; }
        }

        /// <summary>the snow under a rail or box is as far down as it was built to be, all the way along it</summary>
        [Test]
        public void RailsAndBoxesStandAtTheirHeight()
        {
            List<double> off = new List<double>(), was = new List<double>();
            foreach (var j in _parks.Jibs)
                for (double s = 0; s <= j.PlanLength; s += 0.5)
                {
                    j.Point(s, 0, out double x, out double y);
                    j.Point(j.PlanLength, 0, out double ex, out double ey);
                    was.Add(Math.Abs(Hill(x, y) - Hill(j.X, j.Y) + (Hill(j.X, j.Y) - Hill(ex, ey)) * s / j.PlanLength));
                    off.Add(Math.Abs(j.TopAt(s, out _) - _ground.groundHeight(x, y) - j.StandAt(s)));
                }
            if (off.Count == 0) Assert.Ignore("no rails or boxes");
            TestContext.Out.WriteLine($"{_slug}: {off.Average():F3} m off on average, {off.Max():F3} at most "
                + $"(the raw hill, off its own grade: {was.Average():F3} and {was.Max():F3})");
            Assert.That(off.Average(), Is.LessThan(0.05));
            Assert.That(off.Max(), Is.LessThan(0.2));
        }

        /// <summary>a pipe's own snow replaces the groomed hill, so its walls and decks stay as they are cut</summary>
        [Test]
        public void APipeKeepsItsShape()
        {
            if (_parks.Pipes.Count == 0) Assert.Ignore("no pipe");
            for (int i = 0; i < _parks.Pipes.Count; i++)
            {
                var p = _parks.Pipes[i];
                double edge = p.HalfWidth + PipeSnow.Deck, length = p.Length * p.CosPitch;
                for (double along = 5; along < length; along += 3)
                    for (double across = -edge + 0.5; across < edge; across += 0.7)
                    {
                        p.FromPlan(along, across, out double dx, out double dy);
                        double x = p.X + dx, y = p.Y + dy;
                        Assert.That(_ground.groundHeight(x, y), Is.EqualTo(_parks.PipeSnows[i].Height(x, y)).Within(0.05),
                            $"{along:F0}, {across:F1}");
                    }
            }
        }

        /// <summary>no moguls in a lane, whatever a storm leaves of the fields round it; off the lanes they stay</summary>
        [Test]
        public void AStormLeavesALaneAsItIs()
        {
            var line = new double[1];
            double Read(JumpShape j, double s, double t)
            {
                j.Point(s, t, out double x, out double y);
                return _ground.groundHeight(x, y);
            }
            double Field(JumpShape j, double s, double t)
            {
                j.Point(s, t, out double x, out double y);
                return _pack.Moguls.SampleBilinear(x, y, new double[4])[0];
            }
            int bumps = 0;
            foreach (var j in _parks.Jumps)
                for (double s = -10; s <= j.EndS; s += 1)
                {
                    if (Field(j, s, 0) > 0.1) bumps++;
                    j.PointAt(s, out double x, out double y);
                    Assert.That(_ground.mogulAmp(x, y, true, line), Is.LessThan(1e-6));
                    double before = Read(j, s, 0);
                    _ground.setMoguls(0.4, 3);
                    try { Assert.That(Read(j, s, 0), Is.EqualTo(before).Within(1e-6)); }
                    finally { _ground.setMoguls(1, 0); }
                }
            if (_slug == "vail") Assert.That(bumps, Is.GreaterThan(5), "two of Vail's jumps stand in a mogul field");
        }

        /// <summary>groomed snow between two features is no built shape: a kicker's launch rules stay on the kicker</summary>
        [Test]
        public void TheLaneIsNoShape()
        {
            foreach (var j in _parks.Jumps)
            {
                double most = 0;
                for (double s = -12; s <= -6; s += 0.5)
                {
                    j.PointAt(s, out double x, out double y);
                    if (Features().Any(f => f.Offset(x, y, out _, out _) != 0)) continue;
                    most = Math.Max(most, Math.Abs(_edits.Lift(x, y)));
                    Assert.That(_edits.At(x, y), Is.EqualTo(0));
                }
            }
            Assert.That(_edits.Lift(double.NaN, 0), Is.EqualTo(0));
            Assert.That(_edits.Lift(_edits.Lanes.MinX - 1, _edits.Lanes.MinY), Is.EqualTo(0));
        }
    }
}
