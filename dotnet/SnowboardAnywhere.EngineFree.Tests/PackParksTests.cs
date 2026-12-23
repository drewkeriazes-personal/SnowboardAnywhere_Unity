using System;
using System.Collections.Concurrent;
using System.Globalization;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Game.Ride;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.EngineFree.Tests
{
    /// <summary>
    /// A pack's `parks` block (MapPacker DATA-018) read and built on synth's ground: a hand-made block in the pack format,
    /// its jumps where synth's -parkTest line puts them, every jump, rail and box of every line built at its x, y and
    /// heading, a bad size, kind or hill reported, and -parkTest's drop-in above the named park or line.
    /// </summary>
    public sealed class PackParksTests
    {
        PackReader _pack;
        IGround _ground;

        [SetUp]
        public void Open()
        {
            _pack = PackReader.Load(Repo.PackDir("synth"));
            _ground = new RideSession(new PackStream(_pack, new ConcurrentQueue<string>().Enqueue)).Ground;
        }

        /// <summary>a parks block with the test line's three jumps as one park's line, a rail between and two bad jumps</summary>
        string Block(out JumpShape[] line)
        {
            line = ParkTestLine.Lay(_pack.Features, _pack.Meta.Bounds, _ground, "Fall Line", (x, y) => { }).Jumps.ToArray();
            Assume.That(line.Length, Is.EqualTo(3));
            string Jump(JumpShape j, string size) => string.Format(CultureInfo.InvariantCulture,
                "{{\"type\":\"jump\",\"size\":\"{0}\",\"at\":10,\"offset\":0,\"x\":{1},\"y\":{2},\"heading\":{3}}}",
                size, j.X, j.Y, (j.Heading * 180 / Math.PI + 360) % 360);
            var flat = line[0];
            // a rail or box `side` m to the right of a jump's run-in start, down its heading
            string Jib(string type, string kind, JumpShape j, double side) => string.Format(CultureInfo.InvariantCulture,
                "{{\"type\":\"{0}\",\"kind\":\"{1}\",\"length\":6,\"at\":10,\"offset\":{2},\"x\":{3},\"y\":{4},\"heading\":{5}}}",
                type, kind, side, j.X + Math.Cos(j.Heading) * side, j.Y - Math.Sin(j.Heading) * side, (j.Heading * 180 / Math.PI + 360) % 360);
            return "{\"season\":\"2025-26\",\"parks\":[{\"name\":\"Synth Park\",\"osmId\":42,\"size\":\"large\",\"width\":40," +
                "\"line\":[[0,0,0],[0,10,0]],\"outline\":[[0,0],[1,0],[1,1]],\"lines\":[" +
                "{\"name\":\"Main\",\"features\":[" + Jump(line[0], "small") + "," +
                Jib("rail", "down", line[0], 8) + "," + Jib("tube", "flat", line[0], -8) + "," +
                Jump(line[1], "medium") + "," + Jump(line[2], "large") + "]}," +
                "{\"name\":\"Rails\",\"features\":[" + Jib("box", "rainbow", line[1], 8) + "," + Jib("box", "spiral", line[1], -8) + "]}," +
                "{\"name\":\"Odd\",\"features\":[" + Jump(flat, "huge") + "," +
                // facing back up the hill: the ground rises ahead, too flat for any jump
                string.Format(CultureInfo.InvariantCulture, "{{\"type\":\"jump\",\"size\":\"small\",\"at\":5,\"offset\":0,\"x\":{0},\"y\":{1},\"heading\":{2}}}",
                    flat.X, flat.Y, (flat.Heading * 180 / Math.PI + 180) % 360) + "]}]}]}";
        }

        [Test]
        public void EveryJumpIsBuiltAtItsPlaceAndHeading()
        {
            var features = Features.Parse("{\"parks\":" + Block(out var line) + "}");
            Assert.That(features.Parks.Season, Is.EqualTo("2025-26"));
            Assert.That(features.Parks.Parks[0].OsmId, Is.EqualTo("42"));
            var parks = PackParks.Lay(features, _ground);
            Assert.That(parks.Jumps.Select(j => j.Size), Is.EqualTo(new[] { JumpSize.Small, JumpSize.Medium, JumpSize.Large }),
                "the jumps in order; the rail is not a jump");
            for (int i = 0; i < 3; i++)
            {
                Assert.That(parks.Jumps[i].X, Is.EqualTo(line[i].X).Within(1e-9));
                Assert.That(parks.Jumps[i].Y, Is.EqualTo(line[i].Y).Within(1e-9));
                Assert.That(Math.IEEERemainder(parks.Jumps[i].Heading - line[i].Heading, 2 * Math.PI), Is.EqualTo(0).Within(1e-9));
                Assert.That(parks.Jumps[i].HillDeg, Is.EqualTo(line[i].HillDeg).Within(0.15),
                    "the hill there, as the test line measures it with its bumps in");
            }
            Assert.That(parks.Jibs.Select(j => (j.Type, j.Profile)), Is.EqualTo(new[] { (JibType.Rail, JibProfile.Down), (JibType.Box, JibProfile.Rainbow) }),
                "every rail and box of a kind the game builds; a tube is no feature it knows");
            Assert.That(parks.Jibs[0].X, Is.EqualTo(line[0].X + Math.Cos(line[0].Heading) * 8).Within(1e-9), "at its x, y");
            Assert.That(Math.IEEERemainder(parks.Jibs[0].Heading - line[0].Heading, 2 * Math.PI), Is.EqualTo(0).Within(1e-9));
            Assert.That(parks.Jibs[0].HillDeg, Is.GreaterThan(0), "on the hill's downhill grade");
            Assert.That(parks.Problems.Count, Is.EqualTo(3), string.Join("\n", parks.Problems));
            Assert.That(parks.Problems[0], Does.Contain("kind the game does not build"));
            Assert.That(parks.Problems[1], Does.Contain("no size"));
            Assert.That(parks.Problems[2], Does.Contain("too flat or too steep"));
            TestContext.Out.WriteLine(parks.Text());
        }

        [Test]
        public void ARailOrBoxIsBuiltAtThePacksWidthAndMake()
        {
            Block(out var line);
            string at = string.Format(CultureInfo.InvariantCulture, "\"length\":6,\"kind\":\"flat\",\"x\":{0},\"y\":{1},\"heading\":{2}",
                line[0].X, line[0].Y, (line[0].Heading * 180 / Math.PI + 360) % 360);
            JibShape One(string f) => PackParks.Lay(Features.Parse("{\"parks\":{\"parks\":[{\"line\":[[0,0,0],[0,10,0]],\"lines\":[{\"features\":[{"
                + f + "," + at + "}]}]}]}}"), _ground).Jibs.Single();
            Assert.That(One("\"type\":\"box\",\"width\":1.2").HalfTop, Is.EqualTo(0.6));
            Assert.That(One("\"type\":\"box\"").HalfTop, Is.EqualTo(0.225), "none: the usual box");
            Assert.That(One("\"type\":\"box\",\"width\":-1").HalfTop, Is.EqualTo(0.225), "no real one: the usual box");
            Assert.That(One("\"type\":\"rail\",\"shape\":\"corkscrew\"").Top, Is.EqualTo(RailTop.Round));
            foreach (var (name, top) in new[] { ("flat-bar", RailTop.FlatBar), ("double", RailTop.Double), ("tube", RailTop.Tube) })
                Assert.That(One($"\"type\":\"rail\",\"shape\":\"{name}\"").Top, Is.EqualTo(top));
        }

        [Test]
        public void TheFinestGroundUnderAParkIsInBeforeItIsLaid()
        {
            var features = Features.Parse("{\"parks\":" + Block(out var line) + "}");
            var fine = _pack.Fine;
            var j = line[2];
            Assume.That(fine.Contains(j.X, j.Y), "the block's park is on the finest set");
            Assume.That(double.IsNaN(fine.SampleNearest(j.X, j.Y)), "and its tile is not in at load");
            Assume.That(_pack.Moguls.Has(j.X, j.Y), Is.False, "nor its moguls");
            PackParks.LoadGround(fine, features.Parks, _pack.Moguls);
            Assert.That(fine.SampleNearest(j.X, j.Y), Is.Not.NaN);
            Assert.That(_pack.Moguls.Has(j.X, j.Y), "the moguls the jumps' speeds count");
            Assert.DoesNotThrow(() => PackParks.LoadGround(null, features.Parks), "a pack with no finest set");
            Assert.DoesNotThrow(() => PackParks.LoadGround(fine, null), "a pack with no parks");
        }

        [Test]
        public void TheDropInIsAboveTheNamedParksFirstJump()
        {
            var parks = PackParks.Lay(Features.Parse("{\"parks\":" + Block(out var line) + "}"), _ground);
            foreach (string name in new[] { "", "synth park" })
            {
                var d = parks.DropIn(name, out string park);
                Assert.That(park, Is.EqualTo("Synth Park"));
                Assert.That(Geom2D.Length(d[0] - line[0].X, d[1] - line[0].Y), Is.EqualTo(JumpLine.DropIn(line[0].Size)).Within(1e-6));
                line[0].PointAt(-JumpLine.DropIn(line[0].Size), out double x, out double y);
                Assert.That(d[0], Is.EqualTo(x).Within(1e-6), "up the jump's line");
                Assert.That(d[1], Is.EqualTo(y).Within(1e-6));
            }
            Assert.That(parks.DropIn("Nowhere", out _), Is.Null);
            Assert.That(parks.DropIn("Odd", out _), Is.Null, "a line with nothing built");
            var jib = parks.Jibs[1];
            foreach (string name in new[] { "rails", "Synth Park/Rails" })
            {
                var d = parks.DropIn(name, out string at);
                Assert.That(at, Is.EqualTo("Synth Park / Rails"));
                Assert.That(d[0], Is.EqualTo(jib.X - Math.Sin(jib.Heading) * PackParks.JibDropInAbove).Within(1e-6), "up the box's line");
                Assert.That(d[1], Is.EqualTo(jib.Y - Math.Cos(jib.Heading) * PackParks.JibDropInAbove).Within(1e-6));
            }
        }

        /// <summary>a pipe entry where -pipeTest finds room for one on synth, with these sizes</summary>
        string PipeEntry(out PipeShape at, string sizes = "\"wall\":6.7,\"width\":19,\"length\":120")
        {
            var session = new RideSession(new PackStream(_pack, new ConcurrentQueue<string>().Enqueue));
            at = PipeTestLine.Lay(_pack.Features, _pack.Meta.Bounds, session.Ground, "length=120", session.Surround).Pipe;
            Assume.That(at, Is.Not.Null);
            at.FromPlan(at.Length * at.CosPitch, 0, out double dx, out double dy);
            return string.Format(CultureInfo.InvariantCulture,
                "{{\"name\":\"Synth Pipe\",\"park\":\"Synth Park\",\"line\":[[{0},{1}],[{2},{3}]],\"heading\":{4},{5}}}",
                at.X, at.Y, at.X + dx, at.Y + dy, (at.Heading * 180 / Math.PI + 360) % 360, sizes);
        }

        static Features Pipes(string entry, string parks = "") =>
            Features.Parse("{\"parks\":{\"season\":\"s\",\"parks\":[" + parks + "],\"pipes\":[" + entry + "]}}");

        [Test]
        public void APackPipeIsBuiltAtItsPlaceAndSize()
        {
            var parks = PackParks.Lay(Pipes(PipeEntry(out var at)), _ground);
            Assert.That(parks.Problems, Is.Empty);
            var p = parks.Pipes.Single();
            Assert.That((p.X, p.Y), Is.EqualTo((at.X, at.Y))
                .Using<(double, double)>((a, b) => Math.Abs(a.Item1 - b.Item1) + Math.Abs(a.Item2 - b.Item2) < 1e-6));
            Assert.That((p.Spec.Wall, p.Spec.Width, p.Length), Is.EqualTo((6.7, 19.0, 120.0)));
            Assert.That(Math.Cos(p.Heading - at.Heading), Is.EqualTo(1).Within(1e-9), "down the pack's heading");
            Assert.That(p.HillDeg, Is.EqualTo(at.HillDeg).Within(2));
            Assert.That(parks.Ridden().All.Count, Is.EqualTo(1));
            Assert.That(parks.Drawn().All.Single(), Is.Not.SameAs(parks.Ridden().All.Single()), "the terrain draws it sunk under the mesh");
            var d = parks.PipeDropIn();
            p.Plan(d[0], d[1], out double along, out double across);
            Assert.That((along, across), Is.EqualTo((-40.0, 0.0))
                .Using<(double, double)>((a, b) => Math.Abs(a.Item1 - b.Item1) + Math.Abs(a.Item2 - b.Item2) < 1e-6));
            Assert.That(parks.Text(), Does.Contain("Synth Pipe"));
        }

        [TestCase("\"wall\":6.7,\"width\":19")]
        [TestCase("\"wall\":6.7,\"length\":120")]
        [TestCase("\"width\":12")]
        [TestCase("\"wall\":60,\"width\":19,\"length\":120")]
        [TestCase("\"wall\":6.7,\"width\":19,\"length\":0")]
        [TestCase("\"wall\":null")]
        public void APipeWithoutAllItsSizesOrOneNoPipeHasIsLeftOut(string sizes)
        {
            var parks = PackParks.Lay(Pipes(PipeEntry(out _, sizes)), _ground);
            Assert.That(parks.Pipes, Is.Empty);
            Assert.That(parks.Problems.Single(), Does.Contain("Synth Pipe"));
            Assert.That(parks.Drawn(), Is.Null);
            Assert.That(parks.Ridden().All, Is.Empty);
            Assert.That(parks.PipeDropIn(), Is.Null);
        }

        [Test]
        public void PipeTestsKnobsGoOverThePacksSizesAndABadOneKeepsThem()
        {
            var f = Pipes(PipeEntry(out _));
            var s = PackParks.Lay(f, _ground, "wall=5").Pipes.Single().Spec;
            Assert.That((s.Wall, s.Width), Is.EqualTo((5.0, 19.0)));
            var bad = PackParks.Lay(f, _ground, "depth=5");
            Assert.That(bad.Pipes.Single().Spec.Wall, Is.EqualTo(6.7));
            Assert.That(bad.Problems.Single(), Does.Contain("depth"));
        }

        [Test]
        public void AJumpOrARailOnThePipesSnowIsLeftOut()
        {
            string pipe = PipeEntry(out var at);
            string Feature(string kind, double along)
            {
                at.FromPlan(along, 0, out double dx, out double dy);
                return string.Format(CultureInfo.InvariantCulture, "{{{0},\"at\":10,\"offset\":0,\"x\":{1},\"y\":{2},\"heading\":{3}}}",
                    kind, at.X + dx, at.Y + dy, (at.Heading * 180 / Math.PI + 360) % 360);
            }
            const string jump = "\"type\":\"jump\",\"size\":\"small\"", rail = "\"type\":\"rail\",\"kind\":\"flat\",\"length\":6";
            string Park(params string[] features) => "{\"name\":\"Synth Park\",\"width\":40,\"line\":[],\"outline\":[],\"lines\":[{\"name\":\"Main\","
                + "\"features\":[" + string.Join(",", features) + "]}]}";
            var on = PackParks.Lay(Pipes(pipe, Park(Feature(jump, 40), Feature(rail, 60))), _ground);
            Assert.That(on.Jumps, Is.Empty);
            Assert.That(on.Jibs, Is.Empty);
            Assert.That(on.Problems.Count(p => p.Contains("pipe's snow")), Is.EqualTo(2), string.Join("\n", on.Problems));
            var clear = PackParks.Lay(Pipes(pipe, Park(Feature(rail, -40))), _ground);
            Assert.That(clear.Jibs.Count, Is.EqualTo(1), string.Join("\n", clear.Problems));
        }

        /// <summary>a wall is no place to stand: the drop-in of a line below a pipe is on its flat, facing what it is for</summary>
        [Test]
        public void ADropInOnAPipesWallGoesToItsFlat([Values(-6, 6)] double across)
        {
            string pipe = PipeEntry(out var at);
            double foot = at.Length * at.CosPitch;
            at.FromPlan(foot + 12.5, across, out double dx, out double dy);
            double x = at.X + dx, y = at.Y + dy;
            var parks = PackParks.Lay(Pipes(pipe, string.Format(CultureInfo.InvariantCulture,
                "{{\"name\":\"Synth Park\",\"width\":40,\"line\":[],\"outline\":[],\"lines\":[{{\"name\":\"Main\","
                + "\"features\":[{{\"type\":\"rail\",\"kind\":\"flat\",\"length\":6,\"at\":10,\"offset\":0,\"x\":{0},\"y\":{1},\"heading\":{2}}}]}}]}}",
                x, y, (at.Heading * 180 / Math.PI + 360) % 360)), _ground);
            Assert.That(parks.Jibs.Count, Is.EqualTo(1), string.Join("\n", parks.Problems));
            var d = parks.DropIn("", out _);
            parks.Pipes.Single().Plan(d[0], d[1], out double along, out double off);
            Assert.That(off, Is.EqualTo(0).Within(1e-6), "the middle of the flat");
            Assert.That(along, Is.EqualTo(foot + 12.5 - PackParks.JibDropInAbove).Within(0.01), "as far up as before");
            Assert.That(Math.Cos(d[2] - Math.Atan2(x - d[0], y - d[1])), Is.EqualTo(1).Within(1e-9), "facing the rail");
        }

        [Test]
        public void TheGroundUnderAPipeIsInBeforeItIsLaid()
        {
            var f = Pipes(PipeEntry(out var at)); // no park round it
            var pack = PackReader.Load(Repo.PackDir("synth"));
            Assume.That(double.IsNaN(pack.Fine.SampleNearest(at.X, at.Y)), "its tile is not in at load");
            PackParks.LoadGround(pack.Fine, f.Parks, pack.Moguls);
            Assert.That(pack.Fine.SampleNearest(at.X, at.Y), Is.Not.NaN);
            Assert.That(pack.Moguls.Has(at.X, at.Y), "and its moguls");
        }

        [Test]
        public void APackWithoutParksBuildsNone()
        {
            Assert.That(_pack.Features.Parks, Is.Null, "synth has no parks block");
            var parks = PackParks.Lay(_pack.Features, _ground);
            Assert.That(parks.Jumps, Is.Empty);
            Assert.That(parks.Pipes, Is.Empty);
            Assert.That(parks.Drawn(), Is.Null, "the terrain draws the ridden snow");
            Assert.That(parks.DropIn("", out _), Is.Null);
        }
    }
}
