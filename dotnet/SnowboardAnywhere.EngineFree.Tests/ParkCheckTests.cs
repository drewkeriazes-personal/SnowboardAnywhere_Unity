using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Game.Ride;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.ParkCheck;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.EngineFree.Tests
{
    /// <summary>
    /// The park check: the exit code, the JSON and the reasons on synth, with a line of jumps where its -parkTest line stands, and
    /// Vail's and Breckenridge's own parks where those packs are here.
    /// </summary>
    public sealed class ParkCheckTests
    {
        string _list;

        [SetUp]
        public void NewList() => _list = Path.Combine(Path.GetTempPath(), "sba-parks-" + Guid.NewGuid().ToString("N") + ".json");

        [TearDown]
        public void DropList() => File.Delete(_list);

        (int Code, JObject Report, string Error) Run(string pack, string candidates = null)
        {
            var output = new StringWriter();
            var error = new StringWriter();
            if (candidates != null) File.WriteAllText(_list, candidates);
            int code = Command.Run(candidates == null ? new[] { pack } : new[] { pack, _list }, Stream.Null, output, error);
            string text = output.ToString();
            return (code, text.Length > 0 ? JObject.Parse(text) : null, error.ToString());
        }

        static IEnumerable<JToken> Features(JObject report) => report.SelectTokens("$.parks[*].lines[*].features[*]");

        /// <summary>
        /// a small, medium and large jump down a synth run with room to spare between them: clear of its moguls down Blue Streak, or
        /// where they would stand with none there
        /// </summary>
        internal static JumpShape[] TestLine(string run = "Blue Streak", bool onMoguls = false)
        {
            var pack = PackReader.Load(Repo.PackDir("synth"));
            var session = new RideSession(new PackStream(pack, new ConcurrentQueue<string>().Enqueue));
            var line = ParkTestLine.Lay(pack.Features, pack.Meta.Bounds, session.Ground, run,
                (x, y) => { if (!onMoguls) session.Surround(x, y); }).Jumps.ToArray();
            Assert.That(line.Length, Is.EqualTo(3));
            return line;
        }

        static string Entry(string what, JumpShape at, double along = 0, double turn = 0)
        {
            at.PointAt(along, out double x, out double y);
            return FormattableString.Invariant(
                $"{{{what},\"at\":10,\"x\":{x},\"y\":{y},\"heading\":{(at.Heading * 180 / Math.PI + turn + 360) % 360}}}");
        }

        internal static string Jump(string size, JumpShape at, double along = 0, double turn = 0) =>
            Entry($"\"type\":\"jump\",\"size\":\"{size}\"", at, along, turn);

        internal static string Parks(params string[] features) =>
            "[{\"name\":\"Synth Park\",\"lines\":[{\"name\":\"Main\",\"features\":[" + string.Join(",", features) + "]}]}]";

        [Test]
        public void JumpsThatBuildAndLandAreOk()
        {
            var line = TestLine();
            var (code, report, error) = Run(Repo.PackDir("synth"), Parks(Jump("small", line[0]), Jump("medium", line[1])));
            Assert.That(code, Is.Zero, report?.ToString() + error);
            Assert.That((bool)report["ok"]);
            Assert.That((string)report["pack"], Is.EqualTo("synth"));
            var first = Features(report).First();
            Assert.That(((string)first["type"], (string)first["size"]), Is.EqualTo(("jump", "small")), "the pack's own words");
            Assert.That((double)first["jump"]["length"], Is.LessThan((double)first["jump"]["room"]));
            Assert.That((bool)first["jump"]["sign"]["lands"] && (bool)first["jump"]["pointed"]["lands"]
                && (bool)first["jump"]["timed"]["lands"]);
            Assert.That(first["fits"].Values<string>(), Does.Contain("small"));
            Assert.That(Features(report).Last()["jump"]["room"].Type, Is.EqualTo(JTokenType.Null), "nothing below it");
        }

        [Test]
        public void AJumpAmongMogulsStandsOnGroomedSnowAndLands()
        {
            var (code, report, _) = Run(Repo.PackDir("synth"), Parks(Jump("medium", TestLine("Fall Line", onMoguls: true)[1])));
            var jump = Features(report).Single();
            Assert.That(code, Is.Zero);
            Assert.That(((bool)jump["built"], (bool)jump["ok"]), Is.EqualTo((true, true)), jump.ToString());
        }


        /// <summary>a Large turned across the hill: he points it and comes to the lip at little over half the speed it needs</summary>
        [Test]
        public void AJumpTheHillGivesNoSpeedForDoesNotLand()
        {
            var (code, report, _) = Run(Repo.PackDir("synth"), Parks(Jump("large", TestLine()[0], turn: 70)));
            var jump = Features(report).Single();
            Assert.That(code, Is.EqualTo(1));
            Assert.That(((bool)jump["built"], (bool)jump["ok"], (string)jump["reason"]), Is.EqualTo((true, false, "doesNotLand")),
                jump.ToString());
            Assert.That((double)jump["jump"]["pointed"]["speed"], Is.LessThan(0.7 * (double)jump["jump"]["sign"]["speed"]));
        }

        [Test]
        public void EachFeatureTheGameWillNotBuildSaysWhyAndFailsTheCheck()
        {
            var line = TestLine();
            var (code, report, _) = Run(Repo.PackDir("synth"), Parks(Jump("small", line[0]),
                Jump("small", line[1], turn: 180), Jump("huge", line[1]), Entry("\"type\":\"box\",\"kind\":\"spiral\",\"length\":6", line[1]),
                Entry("\"type\":\"tube\"", line[1])));
            Assert.That(code, Is.EqualTo(1));
            Assert.That((bool)report["ok"], Is.False);
            Assert.That(Features(report).Select(f => (string)f["reason"]),
                Is.EqualTo(new[] { null, "hill", "unknownSize", "unknownKind", "unknownType" }));
            var flat = Features(report).ElementAt(1);
            Assert.That((bool)flat["built"], Is.False);
            Assert.That((double)flat["hillDeg"], Is.LessThan(0), "it faces up the hill");
            Assert.That((string)flat["problem"], Does.Contain("too flat or too steep"));
        }

        [Test]
        public void ASizeIsAnsweredAsAParkWithThatSizeThere()
        {
            var line = TestLine();
            string pack = Repo.PackDir("synth");
            var asked = Features(Run(pack, Parks(Jump("small", line[0]), Jump("small", line[1]))).Report).Last();
            var medium = Features(Run(pack, Parks(Jump("small", line[0]), Jump("medium", line[1]))).Report).Last();
            Assert.That(JToken.DeepEquals(asked["sizes"]["medium"]["jump"]["pointed"], medium["jump"]["pointed"]), asked["sizes"] + "\n" + medium);
            Assert.That(JToken.DeepEquals(asked["sizes"]["medium"]["jump"]["sign"], medium["jump"]["sign"]), "off the jump above, on its own snow");
            Assert.That(JToken.DeepEquals(asked["sizes"]["small"]["jump"], asked["jump"]), "the size asked for is the one built");
        }

        [Test]
        public void AJumpThatRunsOntoTheNextOneHasNoRoom()
        {
            var line = TestLine();
            var (code, report, _) = Run(Repo.PackDir("synth"), Parks(Jump("large", line[2]), Entry("\"type\":\"tube\"", line[2], along: 20)));
            var large = Features(report).First();
            Assert.That(code, Is.EqualTo(1));
            Assert.That(((bool)large["built"], (bool)large["ok"], (string)large["reason"]), Is.EqualTo((true, false, "noRoom")));
            Assert.That((double)large["jump"]["length"], Is.GreaterThan((double)large["jump"]["room"]));
            Assert.That(large["fits"].Values<string>(), Does.Not.Contain("large"));
        }

        [Test]
        public void APlaceIsTakenFromTheParksLine()
        {
            // 10 m north, then east: a spot on the bend heads on down the line, and its offset is to the rider's right
            const string park = "[{\"name\":\"P\",\"line\":[[100,200,9],[100,210,8],[150,210,3]],\"lines\":[{\"name\":\"L\",\"features\":[" +
                "{\"type\":\"jump\",\"at\":5,\"offset\":2},{\"type\":\"jump\",\"at\":10,\"offset\":2},{\"type\":\"jump\",\"at\":30}," +
                "{\"type\":\"jump\",\"at\":30,\"x\":1,\"y\":2,\"heading\":3}]}]}]";
            var placed = Candidates.Parse(park, null).Parks[0].Lines[0].Features;
            Assert.That(placed.Select(f => (f.X, f.Y, f.Heading)),
                Is.EqualTo(new[] { (102.0, 205.0, 0.0), (100.0, 208.0, 90.0), (120.0, 210.0, 90.0), (1.0, 2.0, 3.0) }));
        }

        [TestCase("not json")]
        [TestCase("7")]
        [TestCase("{\"season\":\"s\"}")]
        [TestCase("[null]")]
        [TestCase("[{\"name\":\"P\",\"lines\":7}]")]
        [TestCase("[{\"name\":\"P\",\"lines\":[{\"features\":[{\"type\":\"jump\",\"at\":5}]}]}]")]
        [TestCase("[{\"name\":\"P\",\"line\":[[0,0],[0,50]],\"lines\":[{\"features\":[{\"type\":\"jump\"}]}]}]")]
        [TestCase("[{\"name\":\"P\",\"line\":[[0,0],[0,50]],\"lines\":[{\"features\":[{\"type\":\"jump\",\"at\":51}]}]}]")]
        public void AListItCannotReadOrPlaceIsNoAnswer(string list)
        {
            var (code, report, error) = Run(Repo.PackDir("synth"), list);
            Assert.That(code, Is.EqualTo(2));
            Assert.That(report, Is.Null, "nothing on stdout");
            Assert.That(error, Does.Contain("could not check"));
        }

        [Test]
        public void NoPackOrAFormatTheGameDoesNotReadIsNoAnswer()
        {
            Assert.That(Command.Run(new string[0], Stream.Null, TextWriter.Null, TextWriter.Null), Is.EqualTo(2));
            Assert.That(Run(Path.Combine(Path.GetTempPath(), "sba-no-such-pack")).Code, Is.EqualTo(2));
            string dir = Repo.TempPack();
            try
            {
                string meta = Path.Combine(dir, "meta.json");
                var json = JObject.Parse(File.ReadAllText(meta));
                json["formatVersion"] = 99;
                File.WriteAllText(meta, json.ToString());
                var (code, report, error) = Run(dir);
                Assert.That((code, report), Is.EqualTo((2, (JObject)null)));
                Assert.That(error, Does.Contain("99"));
            }
            finally { Directory.Delete(dir, true); }
        }

        [Test]
        public void APackWithNoParksIsOkAndSaysSo()
        {
            var (code, report, error) = Run(Repo.PackDir("synth"));
            Assert.That(code, Is.Zero);
            Assert.That(report["parks"], Is.Empty);
            Assert.That(error, Does.Contain("no parks"));
        }

        [Test]
        public void AnUnsizedPipeIsLeftOutAndASizedOneThatDoesNotBuildFails()
        {
            string Pipe(string sizes) => "{\"parks\":[],\"pipes\":[{\"name\":\"Pipe\",\"line\":[[0,0],[0,50]],\"heading\":0" + sizes + "}]}";
            var bare = Run(Repo.PackDir("synth"), Pipe(""));
            Assert.That((bare.Code, (string)bare.Report["pipes"][0]["reason"]), Is.EqualTo((0, "pipeSize")));
            Assert.That(Run(Repo.PackDir("synth"), Pipe(",\"wall\":60,\"width\":19,\"length\":120")).Code, Is.EqualTo(1));
        }

        [Test]
        public void ARiderWhoNeverReachesTheLipDoesNotLandAndNoNumberIsNaN()
        {
            var pack = PackReader.Load(Repo.PackDir("synth"));
            var j = TestLine()[0];
            var ride = new ParkRide(new LoadedPack(pack),
                SnowboardAnywhere.Pack.Features.Parse("{\"parks\":{\"parks\":" + Parks(Jump("small", j)) + "}}"));
            ride.Build(ride.Parks.Jumps);
            foreach (double speed in new[] { double.NaN, 0 }) Assert.That(ride.AtTheLip(ride.Parks.Jumps[0], speed).LandsClean(j), Is.False);
            var report = new Report { Pipes = { new PipeRow { HillDeg = double.NaN } } };
            Assert.That(JObject.Parse(report.Json())["pipes"][0]["hillDeg"].Type, Is.EqualTo(JTokenType.Null));
        }

        /// <summary>
        /// Every feature the game builds today, and every jump lands pointed too, as ParkFlowTests rides the whole line. The same
        /// parks as a list, placed from `at` and `offset`, stand where the pack has them.
        /// </summary>
        [TestCase("vail")]
        [TestCase("breckenridge")]
        public void ThePacksOwnParksAreOkAndTheSameListed(string slug)
        {
            string dir = Repo.PackDir(slug);
            var own = PackReader.Load(dir).Features.Parks;
            if (own == null) Assert.Ignore($"the {slug} pack has no parks in it");
            var (code, report, _) = Run(dir);
            Assert.That(code, Is.Zero, report.ToString());
            Assert.That(Features(report).Count(), Is.EqualTo(own.Parks.Sum(p => p.Lines.Sum(l => l.Features.Count))));
            Assert.That(Features(report).All(f => (bool)f["built"]));

            var block = JObject.Parse(File.ReadAllText(Path.Combine(dir, "features.json")))["parks"];
            var listed = Run(dir, block["parks"].ToString());
            Assert.That(listed.Report["pipes"].Count(), Is.EqualTo(own.Pipes.Count), "the pack's pipes stand");
            foreach (var (a, b) in Features(report).Zip(Features(listed.Report)))
                Assert.That(JToken.DeepEquals(a["jump"] ?? "", b["jump"] ?? ""), a + "\n" + b);

            foreach (var f in block.SelectTokens("$.parks[*].lines[*].features[*]").Cast<JObject>().ToList())
                foreach (string key in new[] { "x", "y", "heading" }) f.Remove(key);
            var placed = Candidates.Parse(block.ToString(), null).Parks;
            foreach (var (a, b) in own.Parks.SelectMany(p => p.Lines).SelectMany(l => l.Features)
                .Zip(placed.SelectMany(p => p.Lines).SelectMany(l => l.Features)))
            {
                // the pack's line is rounded to the centimetre, after its features were placed
                Assert.That((b.X, b.Y), Is.EqualTo((a.X, a.Y))
                    .Using<(double, double)>((p, q) => Geom2D.Length(p.Item1 - q.Item1, p.Item2 - q.Item2) < 0.03));
                Assert.That(Math.IEEERemainder(b.Heading - a.Heading, 360), Is.Zero.Within(0.11));
            }
        }
    }
}
