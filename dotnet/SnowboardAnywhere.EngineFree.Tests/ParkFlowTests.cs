using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Game.Buildings;
using SnowboardAnywhere.Game.Ride;
using SnowboardAnywhere.Game.Trees;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.EngineFree.Tests
{
    /// <summary>
    /// Every line of the real park layouts, ridden from its drop-in jump after jump on the pack's own snow with everything built:
    /// pointed, with setup carves, and with a speed check before the jump asked about. The table it prints is the one to
    /// read after a change to the shapes. Skipped for a pack with no parks block.
    /// </summary>
    public sealed class ParkFlowTests
    {
        const double Mph = 2.23694, Feet = 3.28084;
        /// <summary>what dropping in from far above brings to the natural drop-in (m/s, 36 mph)</summary>
        const double Hot = 16;

        /// <summary>how a line is ridden: `Checks` brakes of `Seconds` at `Depth` in the last 32 m before the jump asked about</summary>
        sealed class Style
        {
            public string Name;
            public bool Carve;
            public int Checks;
            public double Seconds, Depth, Start;
        }

        static readonly Style Point = new Style { Name = "pointed" }, Carves = new Style { Name = "setup carves", Carve = true },
            Light = new Style { Name = "light check", Checks = 1, Seconds = 0.5, Depth = 0.5 },
            Hard = new Style { Name = "two hard checks", Checks = 2, Seconds = 0.7, Depth = 1 },
            Above = new Style { Name = "from far above", Start = Hot },
            AboveChecked = new Style { Name = "from far above, one check", Start = Hot, Checks = 1, Seconds = 0.7, Depth = 1 };

        sealed class Run
        {
            public double Lip = double.NaN, Down = double.NaN, Impact;
            public LandingQuality? Quality;

            public string Text(JumpShape j) => double.IsNaN(Down) ? "never got there"
                : $"{Lip * Mph:F0} mph, {(Down - j.LipS) * Feet:F0} ft, {Where(j)}, {Quality}";

            string Where(JumpShape j) => Down < j.KnuckleS ? "short" : Down < j.LandingS ? "on the roll"
                : Down <= j.RunOutS ? "landing" : Down < j.EndS ? "run-out" : "flat";
        }

        /// <summary>the pack's ground, groomed off the parks' lanes too</summary>
        sealed class Groomed : IGround, IBuiltGround
        {
            readonly DemGround _g;
            public Groomed(DemGround g) { _g = g; }
            public TerrainEdits Built => _g.Built;
            public double groundHeight(double x, double y, double z = double.NaN) => _g.groundHeight(x, y, z);
            public double[] groundNormal(double x, double y, double[] o = null, double z = double.NaN) => _g.groundNormal(x, y, o, z);
            public double mogulAmp(double x, double y, bool render, double[] line) => _g.mogulAmp(x, y, render, line);
            public double wornAt(double x, double y) => _g.wornAt(x, y);
            public double[] maskSample(double x, double y, double[] o)
            {
                o = _g.maskSample(x, y, o);
                if (o != null) o[2] = 1;
                return o;
            }
            public double[] exposureAt(double x, double y, double[] o) => _g.exposureAt(x, y, o);
            public int coarseFallbacks => _g.coarseFallbacks;
            public bool physicsSampling { get => _g.physicsSampling; set => _g.physicsSampling = value; }
        }

        PackParks _parks;
        List<ParkFeature> _features;
        DemGround _ground;
        IGround _snow;
        RideSession _session;
        ICollider _solid;
        /// <summary>how he pumps on the way: his own, as Realistic rides, unless a test sets it; with `_timed` the squat too</summary>
        PumpTune _pump = PumpTune.Real;
        bool _timed;
        readonly List<(string Name, List<JumpShape> Jumps)> _lines = new List<(string, List<JumpShape>)>();

        void Open(string slug, bool groomed)
        {
            _pump = PumpTune.Real; _timed = false;
            var pack = PackReader.Load(Repo.PackDir(slug));
            if (pack.Features.Parks == null) Assert.Ignore($"the {slug} pack has no parks in it");
            var session = _session = new RideSession(new PackStream(pack, new ConcurrentQueue<string>().Enqueue));
            PackParks.LoadGround(pack.Fine, pack.Features.Parks, pack.Moguls);
            _ground = session.Ground;
            _parks = PackParks.Lay(pack.Features, _ground);
            foreach (var j in _parks.Jumps) session.Surround(j.X, j.Y);
            _features = pack.Features.Parks.Parks.SelectMany(p => p.Lines).SelectMany(l => l.Features).ToList();
            _ground.edits = _parks.Ridden();
            _snow = groomed ? new Groomed(_ground) : (IGround)_ground;
            _lines.Clear();
            _solid = null;
            foreach (var park in pack.Features.Parks.Parks)
                foreach (var line in park.Lines)
                {
                    var jumps = line.Features.SelectMany(f => _parks.Jumps.Where(j => j.X == f.X && j.Y == f.Y)).ToList();
                    if (jumps.Count > 0) _lines.Add((park.Name + " / " + line.Name, jumps));
                }
            Assert.That(_lines, Is.Not.Empty);
        }

        /// <summary>on the snow the ride has, groomed in the lanes, and on snow groomed off them too, the fastest there is</summary>
        [TestCase("vail", true)]
        [TestCase("vail", false)]
        [TestCase("breckenridge", true)]
        [TestCase("breckenridge", false)]
        [TestCase("park-city-mountain", true)]
        [TestCase("park-city-mountain", false)]
        public void ALineFlowsPointedOrCarvedWithNoBrake(string slug, bool groomed)
        {
            Open(slug, groomed);
            Assert.Multiple(() =>
            {
                foreach (var (name, jumps) in _lines)
                {
                    TestContext.Out.WriteLine(name);
                    for (int i = 0; i < jumps.Count; i++)
                    {
                        var j = jumps[i];
                        string what = $"{name}, {j.Size} {i + 1} on {j.HillDeg:F1} deg";
                        TestContext.Out.WriteLine($"  {j.Size} on {j.HillDeg:F1} deg, {j.EndS:F0} m long: " +
                            $"sign {j.ClearSpeed * Mph:F0} mph, " +
                            $"lands from {j.LipSpeedTo(j.LandingS) * Mph:F0} to {j.LipSpeedTo(j.RunOutS) * Mph:F0} mph");
                        var runs = new[] { Point, Carves, Light, Hard, Above, AboveChecked }.ToDictionary(s => s, s => Ride(jumps, i, s));
                        foreach (var r in runs) TestContext.Out.WriteLine($"    {r.Key.Name}: {r.Value.Text(j)}");
                        foreach (var style in new[] { Point, Carves })
                        {
                            Assert.That(runs[style].Down, Is.InRange(j.LandingS, j.RunOutS), $"{what}: {style.Name}");
                            Assert.That(runs[style].Quality, Is.EqualTo(LandingQuality.Clean), $"{what}: {style.Name}");
                        }
                        // a Large keeps its gap: there a check too many comes up short
                        if (j.Size != JumpSize.Large)
                            Assert.That(runs[Light].Down, Is.InRange(j.LandingS, j.RunOutS), $"{what}: {Light.Name}");
                        if (i > 0) continue;
                        Assert.That(runs[Hard].Down, Is.LessThan(runs[Light].Down), $"{what}: {Hard.Name}");
                        Assert.That(runs[Above].Down, Is.GreaterThan(j.RunOutS), $"{what}: way too fast still overshoots");
                        Assert.That(runs[Above].Impact, Is.GreaterThan(1.5 * runs[Point].Impact), $"{what}: and the flat costs");
                        Assert.That(runs[Above].Impact * runs[Above].Impact / (2 * 9.81), Is.GreaterThan(3),
                            $"{what}: twice the drop legs take");
                        // off a Small's low lip that is a drop of about 3.7 m, under the 4 m the landing calls sketchy
                        if (j.Size != JumpSize.Small)
                            Assert.That(runs[Above].Quality, Is.Not.EqualTo(LandingQuality.Clean), $"{what}: and is not clean");
                        Assert.That(runs[AboveChecked].Down, Is.LessThan(runs[Above].Down - 5), $"{what}: a check is the tool for it");
                    }
                }
            });
        }

        /// <summary>the pointed speed the shape was built for is the one the ride has, or the fit is for nobody</summary>
        [TestCase("vail")]
        [TestCase("breckenridge")]
        [TestCase("park-city-mountain")]
        public void TheFlowSpeedIsTheRidesOwn(string slug)
        {
            Open(slug, true);
            Assert.Multiple(() =>
            {
                foreach (var (name, jumps) in _lines)
                    for (int i = 0; i < jumps.Count; i++)
                    {
                        double flow = jumps[i].FlowSpeed;
                        Assert.That(Ride(jumps, i, Point).Lip, Is.EqualTo(flow).Within(0.08 * flow), $"{name}, {i + 1}");
                    }
            });
        }

        /// <summary>pointed from the drop-in with no pump and with every one timed, each line lands as it does with his own</summary>
        [Test]
        public void ALineLandsWithNoPumpAndWithEveryOneTimed([Values("vail", "breckenridge", "park-city-mountain")] string slug,
            [Values] bool timed)
        {
            Open(slug, false);
            _pump = timed ? PumpTune.Real : PumpTune.Off;
            _timed = timed;
            Assert.Multiple(() =>
            {
                foreach (var (name, jumps) in _lines)
                    for (int i = 0; i < jumps.Count; i++)
                    {
                        var j = jumps[i];
                        var run = Ride(jumps, i, Point);
                        string what = $"{name}, {j.Size} {i + 1}: {run.Text(j)}; "
                            + $"built for {j.FlowSpeed * Mph:F1} mph, timed {j.TimedSpeed * Mph:F1}";
                        TestContext.Out.WriteLine(what);
                        Assert.That(run.Down, Is.InRange(j.LandingS, j.RunOutS), what);
                        Assert.That(run.Quality, Is.EqualTo(LandingQuality.Clean), what);
                    }
            });
        }

        sealed class Walls : IBuildingColliders
        {
            readonly ColliderFeed _feed;
            public Walls(ColliderFeed feed) { _feed = feed; }
            public void Post(double x, double y, double radius, double zBase, double zTop) =>
                _feed.Cylinder(this, x, y, radius, zBase, zTop);
            public void Footprint(double[][] pts, double zBase, double zTop) => _feed.Footprint(pts, zBase, zTop);
        }

        /// <summary>
        /// Every jump of every line, pointed and carved into, and every rail and box, hopped onto and ridden straight at, with the
        /// resort's trees and buildings solid round them: the same ride as with nothing there.
        /// </summary>
        [TestCase("vail")]
        [TestCase("breckenridge")]
        [TestCase("park-city-mountain")]
        public void NothingStandsInAFlightOverAParkFeature(string slug)
        {
            Open(slug, true);
            var pack = _session.Pack;
            var burial = _session.Trees.Burial = new TreeBurial(pack, Snowpack.snowpackState(2, SnowDay.mid, 0));
            var town = new BuildingMesh(pack.Features.Buildings, new Dictionary<BuildingFeature, Shelter>(), Repo.Contract.BigLodge,
                BuildingDress.RegionOf(slug));
            foreach (var p in town.Plans) p.Solid(new Walls(_session.Colliders));
            var generator = new TreeGenerator(pack, Repo.Contract) { Burial = burial };
            var cells = new Dictionary<(int, int), TreeCell>();
            var stems = new StemColliders(() => cells, _session.Colliders);
            var inst = pack.Meta.Instances;
            void Round(double x, double y)
            {
                _session.Surround(x, y);
                double reach = inst.CellSize / 2 + StemColliders.Reach;
                foreach (var c in generator.Cells())
                    if (!cells.ContainsKey(c) && Math.Abs(inst.MinX + (c.cx + 0.5) * inst.CellSize - x) < reach
                        && Math.Abs(inst.MinY + (c.cy + 0.5) * inst.CellSize - y) < reach) cells[c] = generator.Build(c.cx, c.cy, 1, false);
                stems.Update(x, y);
            }
            var solid = _session.Colliders.Collider;
            int near = 0, jumped = 0, slid = 0;
            Assert.Multiple(() =>
            {
                foreach (var (name, jumps) in _lines)
                    for (int i = 0; i < jumps.Count; i++)
                    {
                        Round(jumps[i].X, jumps[i].Y);
                        near += solid.near(jumps[i].X, jumps[i].Y, 8).Count;
                        foreach (var style in new[] { Point, Carves })
                        {
                            _solid = null;
                            var clear = Ride(jumps, i, style);
                            _solid = solid;
                            var run = Ride(jumps, i, style);
                            Assert.That((run.Lip, run.Down, run.Quality), Is.EqualTo((clear.Lip, clear.Down, clear.Quality)),
                                $"{name}, {i + 1}, {style.Name}");
                            if (!double.IsNaN(run.Down)) jumped++;
                        }
                    }
                foreach (var jib in _parks.Jibs)
                {
                    Round(jib.X, jib.Y);
                    foreach (bool hop in new[] { false, true })
                    {
                        var clear = Slide(jib, null, hop, out bool grind);
                        Assert.That(Slide(jib, solid, hop, out _), Is.EqualTo(clear),
                            $"{jib.Type} {jib.Profile} at ({jib.X:F0}, {jib.Y:F0}), hop {hop}");
                        if (grind) slid++;
                    }
                }
            });
            TestContext.Out.WriteLine($"{jumped} jump flights and {slid} slides of {_parks.Jibs.Count} rails and boxes, "
                + $"{solid.cylinderCount} trunks and posts in, {near} within 8 m of a jump's run-in");
            Assert.That(jumped, Is.GreaterThan(0));
            Assert.That(_parks.Jibs.Count == 0 || slid > 0);
        }

        /// <summary>straight down a rail's line from above it, off its end and 2 s on: where he ends up, and by which way</summary>
        (double, double, double, double) Slide(JibShape jib, ICollider solid, bool hop, out bool grind)
        {
            var r = new Rider(_snow, solid) { PressMode = PressMode.Off, Jibs = _parks.Jibs };
            jib.Point(-PackParks.JibDropInAbove, 0, out double x, out double y);
            r.Reset(x, y, jib.Heading);
            r.Z = _snow.groundHeight(x, y);
            var n = _snow.groundNormal(x, y);
            r.Vx = Math.Sin(jib.Heading) * 8; r.Vy = Math.Cos(jib.Heading) * 8; r.Vz = -(r.Vx * n[0] + r.Vy * n[1]) / n[2];
            grind = false;
            double path = 0;
            for (int i = 0; i < 6 / Tuning.Step; i++)
            {
                double s = (r.X - jib.X) * Math.Sin(jib.Heading) + (r.Y - jib.Y) * Math.Cos(jib.Heading);
                r.Update(Tuning.Step, new Input
                {
                    JumpHeld = hop && s < -2, JumpReleased = hop && s >= -2 && r.JumpCharge > 0.1 && r.OnGround,
                });
                grind |= r.Grinding;
                path += r.X + r.Y + r.Z; // any step apart shows
            }
            return (r.X, r.Y, r.Z, path);
        }

        /// <summary>a jump's box with a NaN in it takes every built feature of the resort off the ground</summary>
        [TestCase("vail")]
        [TestCase("breckenridge")]
        [TestCase("park-city-mountain")]
        public void EveryJumpIsOnTheGroundAndClearOfTheNext(string slug)
        {
            Open(slug, true);
            Assert.Multiple(() =>
            {
                foreach (var j in _parks.Jumps)
                {
                    j.PointAt(j.LipS - 0.01, out double x, out double y);
                    Assert.That(_ground.edits.At(x, y), Is.GreaterThan(0.8 * j.LipHeight), $"{j.Size} at ({j.X:F0}, {j.Y:F0})");
                }
                foreach (var (name, jumps) in _lines)
                    for (int i = 1; i < jumps.Count; i++)
                    {
                        jumps[i].Local(jumps[i - 1].X, jumps[i - 1].Y, out double s, out _);
                        Assert.That(-s - jumps[i - 1].EndS, Is.GreaterThan(4), $"{name}: snow between {i} and {i + 1}");
                    }
            });
        }

        /// <summary>from the pipe onto the run-in the snow, and the speed on it, go on with no step, off the flat and off a wall</summary>
        [Test]
        public void ThePipesFootRunsOutOntoTheHillWithNoStep([Values(3, 8, 15)] double speed, [Values(-7, 0, 7)] double across)
        {
            Open("breckenridge", true);
            var p = _parks.Pipes.Single();
            p.FromPlan(p.Length * p.CosPitch - 10, across, out double dx, out double dy);
            var r = Rider(p.X + dx, p.Y + dy, p.Heading, speed);
            var idle = new Input();
            r.Update(Tuning.Step, idle);
            Assert.That(r.InPipe, Is.True);
            bool left = false;
            for (double along = 0; along < p.Length * p.CosPitch + 20;)
            {
                double z = r.Z, v = r.Speed;
                bool was = r.InPipe;
                r.Update(Tuning.Step, idle);
                p.Plan(r.X, r.Y, out along, out _);
                Assert.That(r.OnGround && r.Crashed <= 0, Is.True, $"on the snow at {along:F1}");
                if (!was || r.InPipe) continue;
                left = true;
                Assert.That(r.Speed, Is.EqualTo(v).Within(0.05), "the speed as he leaves it");
                Assert.That(z - r.Z, Is.InRange(0, 0.5 * v * Tuning.Step), "the height as he leaves it");
            }
            Assert.That(left, Is.True);
        }

        double[] DropIn(JumpShape j) => _parks.DropIn(_features.Single(f => _parks.Built(f) == j));

        /// <summary>a rider on the snow among everything built, `speed` m/s down `heading`</summary>
        Rider Rider(double x, double y, double heading, double speed)
        {
            var r = new Rider(_snow, _solid) { PressMode = PressMode.Off, Pipes = _parks.Pipes, PumpTune = _pump };
            r.Reset(x, y, heading);
            var n = _ground.groundNormal(x, y);
            r.Vx = Math.Sin(heading) * speed; r.Vy = Math.Cos(heading) * speed;
            r.Vz = -(r.Vx * n[0] + r.Vy * n[1]) / n[2];
            return r;
        }

        /// <summary>
        /// Rides `jumps` in turn from the drop-in and gives the takeoff and landing on the one numbered `to`. He steers down the line,
        /// and carves only where there is room between two jumps.
        /// </summary>
        Run Ride(List<JumpShape> jumps, int to, Style style)
        {
            var at = DropIn(jumps[0]);
            var way = new List<(double X, double Y)> { (at[0], at[1]) };
            foreach (var snow in _parks.PipeSnows)
                if (snow.Covers(at[0], at[1])) { snow.LaneEnd(out double ex, out double ey); way.Add((ex, ey)); }
            var path = new LinePath(way, jumps, to, style.Carve);
            var r = Rider(at[0], at[1], at[2], style.Start);
            var run = new Run();
            r.Landed += l => { run.Quality = l.Quality; run.Impact = l.Impact; };
            double along = 0, braking = 0, wait = 0;
            int k = 0, checks = 0;
            var pilot = _timed ? new PumpPilot() : null;
            for (double t = 0; t < 60 && r.Crashed <= 0; t += Tuning.Step)
            {
                var j = jumps[k];
                j.Local(r.X, r.Y, out double s, out _);
                along = path.Nearest(along, r.X, r.Y);
                path.At(along + Math.Max(4, 0.5 * r.Speed), out double ax, out double ay);
                double travel = r.Speed > 1 ? Math.Atan2(r.Vx, r.Vy) : r.Heading;
                double off = Math.IEEERemainder(Math.Atan2(ax - r.X, ay - r.Y) - travel, 2 * Math.PI);
                var input = new Input { Steer = r.OnGround ? Math.Clamp(4 * off, -1, 1) : 0 };
                input.Squat = s < 0 && pilot != null && pilot.Squat(r, Tuning.Step); // soft knees at a lip take air out
                if (k == to && r.OnGround && s < 0 && s > -35)
                {
                    if (braking <= 0 && checks < style.Checks && wait <= 0 && s > -32) { braking = style.Seconds; checks++; wait = 0.5; }
                    if (braking > 0) { input.Brake = true; input.BrakeDepth = style.Depth; braking -= Tuning.Step; }
                    else wait -= Tuning.Step;
                }
                if (k == to && r.OnGround && s < j.LipS) run.Lip = Geom2D.Length(r.Vx, r.Vy);
                bool air = !r.OnGround;
                if (air) run.Quality = null;
                r.Update(Tuning.Step, input);
                j.Local(r.X, r.Y, out s, out _);
                if (k == to && air && run.Quality != null && s > j.LipS) { run.Down = s; return run; }
                if (k == to && s > j.EndS + 5 && r.OnGround) return run;
                if (k < to && s > j.EndS - 0.5 && r.OnGround) k++;
            }
            return run;
        }

        /// <summary>
        /// the way a rider goes down a line from the last of `way`, the places he comes by first: straight over each jump, between them
        /// straight or in turns 3 m to a side. Out of a pipe he goes straight: its flat is 4 m wide, no room for a setup carve.
        /// </summary>
        sealed class LinePath
        {
            readonly List<(double X, double Y)> _p;
            readonly int _way;
            readonly double[] _at;
            readonly bool _carve;

            public LinePath(List<(double X, double Y)> way, List<JumpShape> jumps, int to, bool carve)
            {
                _carve = carve; _p = way; _way = way.Count;
                for (int i = 0; i <= to; i++) { Add(jumps[i], i == 0 ? -10 : -6); Add(jumps[i], jumps[i].EndS); }
                Add(jumps[to], jumps[to].EndS + 60);
                _at = new double[_p.Count];
                for (int i = 1; i < _at.Length; i++) _at[i] = _at[i - 1] + Geom2D.Length(_p[i].X - _p[i - 1].X, _p[i].Y - _p[i - 1].Y);
            }

            void Add(JumpShape j, double s) { j.PointAt(s, out double x, out double y); _p.Add((x, y)); }

            public void At(double d, out double x, out double y)
            {
                int i = 1;
                while (i < _at.Length - 1 && _at[i] < d) i++;
                double length = _at[i] - _at[i - 1], u = (d - _at[i - 1]) / length, side = 0;
                double ux = (_p[i].X - _p[i - 1].X) / length, uy = (_p[i].Y - _p[i - 1].Y) / length;
                bool between = i >= _way && (i - _way) % 2 == 0 && i < _at.Length - 1;
                if (_carve && between && length > 16) side = 3 * Math.Sin(Math.PI * u * Math.Max(1, Math.Round(length / 20)));
                x = _p[i - 1].X + ux * length * u + uy * side; y = _p[i - 1].Y + uy * length * u - ux * side;
            }

            public double Nearest(double from, double x, double y)
            {
                double best = double.PositiveInfinity, at = from;
                for (double d = from; d < from + 6; d += 0.2)
                {
                    At(d, out double px, out double py);
                    double off = Geom2D.Length(px - x, py - y);
                    if (off < best) { best = off; at = d; }
                }
                return at;
            }
        }
    }
}
