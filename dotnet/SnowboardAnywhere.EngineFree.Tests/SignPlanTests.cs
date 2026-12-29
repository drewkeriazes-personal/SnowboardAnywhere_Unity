using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Game.Props;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.SignPlan;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.EngineFree.Tests
{
    /// <summary>the sign plan MapPacker asks for, and the signs the game reads back from it</summary>
    public sealed class SignPlanTests
    {
        const double Deg = Math.PI / 180;
        static readonly SignFont Font = SignFont.Parse(File.ReadAllText(Path.Combine(Repo.Assets, "Game/Props/Resources/SignFont.json")));

        /// <summary>Pylônes straight down to the south, and Évettes off it to his left</summary>
        static Features Runs()
        {
            var f = new Features();
            f.Runs.Add(new RunFeature { Name = "Pylônes", Difficulty = "intermediate", Groomed = true,
                Points = new[] { new[] { 0.0, 0, 500 }, new[] { 0.0, -600, 380 } } });
            f.Runs.Add(new RunFeature { Name = "Évettes", Points = new[] { new[] { 0.0, -300, 440 }, new[] { 300.0, -330, 420 } } });
            return f;
        }

        static PlannedSigns Plan(Features f, IPropGround ground, string fixes = "{}") => Planner.Plan(f, "test", ground,
            Array.Empty<(double, double, double)>(), Font, JsonConvert.DeserializeObject<Dictionary<string, TrailSignFix>>(fixes));

        /// <summary>as MapPacker puts it into features.json and the game reads it</summary>
        static TrailSignsBlock Packed(PlannedSigns plan) => Packed(plan.Json());

        static TrailSignsBlock Packed(string answer) =>
            Features.Parse(new JObject { ["trailSigns"] = JObject.Parse(answer)["trailSigns"] }.ToString()).TrailSigns;

        [Test]
        public void ItWritesPlainJson()
        {
            string json = Plan(Runs(), new TrailSignPlaceTests.Hill()).Json();
            Assert.That(json, Does.Not.Contain("\r"));
            Assert.That(json, Does.Match("\"heading\": \\d+,\\s").And.Match("\"leaves\": \\d+\\s"), "whole degrees");
            Assert.That(json, Does.Not.Contain(".0"));
            var plan = JObject.Parse(json);
            Assert.That(plan.Properties().Select(p => p.Name), Is.EqualTo(new[] { "trailSigns", "unknownFixes", "fixWarnings", "runs" }));
            Assert.That(((int)plan["trailSigns"]["version"], (bool)plan["trailSigns"]["estimated"]), Is.EqualTo((1, true)));
            var sign = plan["trailSigns"]["signs"].Single(s => (string)s["reason"] == "split");
            Assert.That((string)sign["id"], Is.EqualTo("split Pylônes, Évettes"));
            Assert.That(sign["panels"].Select(p => string.Join(" ", ((JObject)p).Properties().Select(o => o.Name))),
                Is.EqualTo(new[] { "name kind leaves", "name kind difficulty groomed leaves" }), "what a run has not is left out");
            Assert.That(sign["panels"].Select(p => (string)p["kind"]), Is.All.EqualTo("run"));
            Assert.That(((int)plan["runs"]["named"], (int)plan["runs"]["signed"]), Is.EqualTo((2, 2)));
        }

        [Test]
        public void RoundingNeverTurnsAnArrow()
        {
            int moved = 0;
            for (double heading = -190; heading < 190; heading += 7.31)
                for (double turn = -181; turn <= 181; turn += 0.07)
                {
                    double leaves = heading + turn;
                    int rounded = ((int)Math.Round(heading) % 360 + 360) % 360;
                    int degrees = Planner.Leaves(leaves * Deg, heading * Deg, rounded);
                    Assert.That(degrees, Is.InRange(0, 359));
                    Assert.That(TrailSignSites.Arrow(degrees * Deg, rounded * Deg),
                        Is.EqualTo(TrailSignSites.Arrow(leaves * Deg, heading * Deg)), $"{leaves} read at {heading}");
                    double off = Math.Abs(Math.IEEERemainder(degrees - leaves, 360));
                    Assert.That(off, Is.LessThanOrEqualTo(1.5 + 1e-9));
                    if (off > 0.5 + 1e-9) moved++;
                }
            Assert.That(moved, Is.GreaterThan(0), "plain rounding would have turned some");
        }

        [TestCase("vail")]
        [TestCase("breckenridge")]
        [TestCase("synth")]
        public void APacksSignsAreTheGamesOwn(string slug)
        {
            var pack = PackReader.Load(Repo.PackDir(slug));
            pack.LoadAllTiles();
            var keepOut = TrailSignPlace.KeepOut(pack.Meta, TrialSigns.Layout(Courses.buildCourses(pack.Features,
                Repo.Contract.Course))).ToList();
            var fixes = TrailSignBook.For(File.ReadAllText(Path.Combine(Repo.Assets, "Game/Props/Resources/TrailSigns.json")), slug,
                Assert.Fail).Fixes;
            SignTrees Trees(IEnumerable<TrailSignSite> sites) => SignTrees.Near(pack, Repo.Contract, sites);
            var plan = Planner.Plan(pack.Features, slug, new PackGround(pack), keepOut, Font, fixes, Trees);
            var read = TrailSignPack.Read(Packed(plan)).ToList();
            // as TrailSigns stands them when the pack has none
            var place = new TrailSignPlace(pack.Features, slug, new PackGround(pack), keepOut, Trees(TrailSignSites.Of(pack.Features)));
            var own = new List<(TrailSignSite site, TrailSignSpot spot)>();
            foreach (var site in TrailSignSites.Of(pack.Features))
                if (place.Find(site, new TrailSignKit(site.Panels, site.Stations[0].Comes, Font).Wide, fixes.GetValueOrDefault(site.Id),
                    out var spot) && spot != null) own.Add((site, spot.Value));
            Assert.That(read.Select(s => s.site.Id), Is.EqualTo(own.Select(s => s.site.Id)));
            foreach (var (mine, theirs) in own.Zip(read))
            {
                string id = mine.site.Id;
                Assert.That(Geom2D.Length(mine.spot.X - theirs.spot.X, mine.spot.Y - theirs.spot.Y), Is.LessThan(0.08), id);
                Assert.That(Math.Abs(TrailSignSites.Turn(mine.spot.Heading - theirs.spot.Heading)),
                    Is.LessThanOrEqualTo(0.5 * Deg + 1e-9), id);
                Assert.That(theirs.site.Reason, Is.EqualTo(mine.site.Reason), id);
                Assert.That(Said(theirs), Is.EqualTo(Said(mine)), id);
            }
            TestContext.Out.WriteLine($"{slug}: {read.Count} signs, {plan.TrailSigns.Left.Count} left");
        }

        static IEnumerable<(string, TrailSymbol, TrailPanelKind, bool, int)> Said((TrailSignSite site, TrailSignSpot spot) s) =>
            s.site.Panels.Select(p => (p.Name, p.Symbol, p.Kind, p.Groomed, TrailSignSites.Arrow(p.Leaves, s.spot.Heading)));

        [Test]
        public void ASignWithNoPlaceSaysWhy()
        {
            TrailSignLeftWhy Why(TrailSignPlaceTests.Hill hill)
            {
                var plan = Plan(Runs(), hill);
                Assert.That(plan.TrailSigns.Signs, Is.Empty);
                Assert.That(plan.Runs.Signed, Is.Zero);
                return plan.TrailSigns.Left.Select(l => l.Why).Distinct().Single();
            }
            Assert.That(Why(new TrailSignPlaceTests.Hill { Trees = 0 }), Is.EqualTo(TrailSignLeftWhy.Trees));
            Assert.That(Why(new TrailSignPlaceTests.Hill { Has = (x, y) => false }), Is.EqualTo(TrailSignLeftWhy.NoGround));
            Assert.That(Why(new TrailSignPlaceTests.Hill { Map = (x, y) => false }), Is.EqualTo(TrailSignLeftWhy.OffMap));
        }

        [Test]
        public void HandFixes()
        {
            const string Split = "split Pylônes, Évettes";
            var hill = new TrailSignPlaceTests.Hill();
            var hidden = Plan(Runs(), hill, $"{{\"{Split}\":{{\"hide\":true}},\"split Old\":{{\"x\":1,\"y\":2}}}}");
            Assert.That(hidden.TrailSigns.Signs.Select(s => s.Id).Concat(hidden.TrailSigns.Left.Select(l => l.Id)),
                Has.None.EqualTo(Split));
            Assert.That(hidden.UnknownFixes, Is.EqualTo(new[] { "split Old" }));
            var moved = Plan(Runs(), hill, $"{{\"{Split}\":{{\"x\":7.04,\"y\":-0.04,\"heading\":-71}}}}").TrailSigns.Signs
                .Single(s => s.Id == Split);
            Assert.That((moved.X, moved.Y, moved.Heading), Is.EqualTo((7.0, 0.0, 289.0)));
            var off = Plan(Runs(), new TrailSignPlaceTests.Hill { Trees = 999 }, $"{{\"{Split}\":{{\"x\":-45,\"y\":-270}}}}");
            Assert.That(JObject.Parse(off.Json())["fixWarnings"].Select(w => ((string)w["id"], (string)w["why"])),
                Is.EqualTo(new[] { (Split, "offRun") }));
            Assert.That(off.TrailSigns.Signs.Select(s => s.Id), Does.Contain(Split), "it stands there all the same");
        }

        [Test]
        public void EveryNamedRunIsCountedAndSaysWhyItIsOnNoSign()
        {
            var f = Runs();
            void Add(string name, bool area = false, string type = null, params double[][] points) =>
                f.Runs.Add(new RunFeature { Name = name, Area = area, PisteType = type, Points = points });
            Add("Bowl", true, null, new[] { 900.0, 0, 500 }, new[] { 900.0, -300, 400 }, new[] { 1200.0, -300, 400 });
            Add("Level", false, null, new[] { 2000.0, 0, 500 }, new[] { 2000.0, -300, 500 });
            Add("Bare", false, null, new[] { 3000.0, 0 }, new[] { 3000.0, -300 });
            Add("Dot", false, null, new[] { 4000.0, 0, 500 });
            Add("Hidden", false, "snow_park", new[] { 5000.0, 0, 500 }, new[] { 5000.0, -300, 400 });
            Add("Lost", false, null, new[] { 6000.0, 0, 500 }, new[] { 6000.0, -300, 400 });
            Add("Pylônes", true, null, new[] { 900.0, 0, 500 }, new[] { 900.0, -300, 400 }); // on a sign by its line
            Add("Loipe", false, "nordic", new[] { 7000.0, 0, 500 }, new[] { 7000.0, -300, 400 });
            var hill = new TrailSignPlaceTests.Hill { Trees = 999, Map = (x, y) => x < 5500 };
            var runs = JObject.Parse(Plan(f, hill, "{\"top Hidden\":{\"hide\":true}}").Json())["runs"];
            Assert.That(runs["unsigned"].Select(u => $"{u["name"]} {u["why"]}"), Is.EqualTo(new[]
                { "Bare noHeights", "Bowl area", "Dot other", "Hidden other", "Level flat", "Lost noPlace" }));
            Assert.That(((int)runs["named"], (int)runs["signed"]), Is.EqualTo((8, 2)));
        }

        [Test]
        public void ARunDrawnInOnePieceOrTwoGetsTheSameSigns()
        {
            double[] top = { 0.0, 0, 500 }, middle = { 0.0, -150, 470 }, end = { 0.0, -600, 380 };
            string Drawn(params double[][][] pieces)
            {
                var f = Runs();
                var south = f.Runs[0];
                f.Runs.RemoveAt(0);
                foreach (var p in pieces)
                    f.Runs.Add(new RunFeature { Name = south.Name, Difficulty = south.Difficulty, Groomed = true, Points = p });
                return Plan(f, new TrailSignPlaceTests.Hill()).Json();
            }
            string one = Drawn(new[] { top, middle, end });
            Assert.That(Drawn(new[] { top, middle }, new[] { middle, end }), Is.EqualTo(one));
            Assert.That(Drawn(new[] { middle, end }, new[] { middle, top }), Is.EqualTo(one), "either order, one of them drawn uphill");
        }

        /// <summary>
        /// the share of the signs on the map that found a place, on hills whose mask is forest or summer rock from side to side:
        /// v1 of the rule stood 31 of Mount Bohemia's 94 and 320 of Whistler's 468
        /// </summary>
        [TestCase("mount-bohemia", 0.95)]
        [TestCase("whistler-blackcomb", 0.97)]
        [TestCase("mont-tremblant-resort-station-mont-tremblant", 0.95)]
        [TestCase("snowbird", 0.97)]
        public void ForestAndRockHillsGetTheirSigns(string slug, double least)
        {
            var (output, error) = (new StringWriter(), new StringWriter());
            Assert.That(Command.Run(new[] { Repo.PackDir(slug) }, output, error), Is.Zero, error.ToString());
            var block = Packed(output.ToString());
            int left = block.Left.Count(l => l.Why != TrailSignLeftWhy.OffMap);
            TestContext.Out.WriteLine(error.ToString());
            Assert.That(block.Signs.Count / (double)(block.Signs.Count + left), Is.GreaterThanOrEqualTo(least));
            Assert.That(block.Left.Select(l => l.Why), Has.None.EqualTo(TrailSignLeftWhy.Unknown));
        }

        [Test]
        public void ASignWithNothingOnItIsLeftOut()
        {
            var block = Packed(Plan(Runs(), new TrailSignPlaceTests.Hill()));
            int all = block.Signs.Count;
            block.Signs[0].Panels.Clear();
            Assert.That(TrailSignPack.Read(block).Count(), Is.EqualTo(all - 1));
        }

        [Test]
        public void WhatItCannotAnswer()
        {
            string bad = Path.Combine(TestContext.CurrentContext.WorkDirectory, "bad-fixes.json");
            File.WriteAllText(bad, "[]");
            foreach (var args in new[] { new string[0], new[] { "a", "b", "c" }, new[] { "no-such-pack" }, new[] { "no-such-pack", bad },
                new[] { "no-such-pack", "no-such-fixes.json" } })
            {
                var (output, error) = (new StringWriter(), new StringWriter());
                Assert.That(Command.Run(args, output, error), Is.EqualTo(2), string.Join(" ", args));
                Assert.That(output.ToString(), Is.Empty);
                Assert.That(error.ToString(), Is.Not.Empty);
            }
        }

        [TestCase("{\"split A, B\":{\"headng\":90}}", "headng")]
        [TestCase("{\"split A, B\":{\"x\":1}}", "x without y")]
        [TestCase("{\"split A, B\":{\"y\":1,\"heading\":2}}", "y without x")]
        [TestCase("{\"split A, B\":null}", "is empty")]
        public void ASlipInTheHandFileNamesTheSign(string fixes, string what)
        {
            string file = Path.Combine(TestContext.CurrentContext.WorkDirectory, "slip-fixes.json");
            File.WriteAllText(file, fixes);
            var (output, error) = (new StringWriter(), new StringWriter());
            Assert.That(Command.Run(new[] { Repo.PackDir("synth"), file }, output, error), Is.EqualTo(2));
            Assert.That(output.ToString(), Is.Empty);
            Assert.That(error.ToString(), Does.Contain("split A, B").And.Contain(what));
        }

        [Test]
        public void TheSamePackGivesTheSameBytes([Values("synth", "mount-bohemia")] string slug)
        {
            string Answer()
            {
                var output = new StringWriter();
                Assert.That(Command.Run(new[] { Repo.PackDir(slug) }, output, new StringWriter()), Is.Zero);
                return output.ToString();
            }
            Assert.That(Answer(), Is.EqualTo(Answer()));
        }

        [Test]
        public void TheCommandAnswersForAPack()
        {
            var (output, error) = (new StringWriter(), new StringWriter());
            Assert.That(Command.Run(new[] { Repo.PackDir("synth") }, output, error), Is.Zero, error.ToString());
            Assert.That(Packed(output.ToString()).Signs, Is.Not.Empty);
            Assert.That(error.ToString(), Does.Contain("synth"));
        }
    }
}
