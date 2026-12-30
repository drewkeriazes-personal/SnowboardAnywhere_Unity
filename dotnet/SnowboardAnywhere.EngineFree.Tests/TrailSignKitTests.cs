using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Game.Props;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Game.World.Built;
using SnowboardAnywhere.Pack;

namespace SnowboardAnywhere.EngineFree.Tests
{
    /// <summary>a trail sign's wood, boards and lettering</summary>
    public sealed class TrailSignKitTests
    {
        static readonly SignFont Font = SignFont.Parse(File.ReadAllText(Path.Combine(Repo.Assets, "Game/Props/Resources/SignFont.json")));

        static TrailPanel Panel(string name, bool groomed = false) =>
            new TrailPanel { Name = name, Groomed = groomed, Difficulty = "intermediate" };

        static TrailSignKit Kit(params string[] names) => new TrailSignKit(names.Select(n => Panel(n)).ToList(), 0, Font);

        [Test]
        public void EveryNameOfEveryPackFitsBetweenItsTiles([Values("vail", "breckenridge", "bigsky", "skieo-pine-creek")] string slug)
        {
            var left = new List<string>();
            foreach (string name in PackReader.Load(Repo.PackDir(slug)).Features.Runs.Select(r => r.Name).Where(n =>
                !string.IsNullOrWhiteSpace(n)).Distinct())
            {
                var kit = Kit(name);
                var (_, print) = kit.Build(0, 0);
                double half = kit.Wide / 2;
                Assert.That(print.Pos.All(p => !float.IsNaN(p.X) && Math.Abs(p.X) <= half + 0.06), $"{name} is on its board");
                Assert.That(print.Pos.All(p => p.Y > kit.Low - 0.06 && p.Y < kit.Top + 0.06), name);
                if (Font.Line(name).letters.Count < name.Count(c => !char.IsWhiteSpace(c))) left.Add(name);
            }
            Assert.That(left, Is.Empty, "letters the font has not");
        }

        [Test]
        public void ALongNameTakesTwoLinesAndAnUnknownLetterIsLeftOut()
        {
            Assert.That(Font.Fit("Born Free", 6).lines, Is.EqualTo(new[] { "Born Free" }));
            Assert.That(Font.Fit("Vail Village Catwalk - Middle", 5).lines, Is.EqualTo(new[] { "Vail Village", "Catwalk - Middle" }));
            var (lines, squeeze, size) = Font.Fit(new string('W', 60), 5);
            Assert.That(Font.Line(lines[0]).wide * squeeze * size, Is.LessThanOrEqualTo(5.0001));
            Assert.That(Font.Line("\u96ea A\u01cd").letters.Count, Is.EqualTo(2), "a letter with a rare accent is drawn without it");
            Assert.That(Kit("\u96ea").Build(0, 0).print.Pos, Is.Not.Empty);
        }

        [Test]
        public void ItsPostsReachTheSnowOnACrossSlopeAndItsPanelsStayLevel()
        {
            var level = Kit("One", "Two");
            var (flat, _) = level.Build(0, 0);
            var (sloped, _) = level.Build(-1.4, 0);
            Assert.That(sloped.Pos.Min(p => p.Y), Is.EqualTo(flat.Pos.Min(p => p.Y) - 1.4).Within(1e-3));
            Assert.That(sloped.Pos.Max(p => p.Y), Is.EqualTo(flat.Pos.Max(p => p.Y)).Within(1e-3));
        }

        [Test]
        public void FourPanelsStandInAFrameAndATagGoesOnlyBesideAGroomedRun()
        {
            Assert.That(Kit("A", "B", "C", "D").Wide, Is.GreaterThan(Kit("A", "B", "C").Wide + 0.4));
            double Tags(params bool[] groomed) => new TrailSignKit(groomed.Select(g => Panel("Run", g)).ToList(), 0, Font).Build(0,
                0).print.Pos.Count;
            Assert.That(Tags(true, false) - Tags(false, false), Is.EqualTo(4 * "GROOMED".Length));
            Assert.That(Tags(true, true) - Tags(true, false), Is.EqualTo(4 * "GROOMED".Length));
        }

        /// <summary>the colours a sign is printed in, in order, a colour once for each glyph run</summary>
        static List<(float, float, float)> Colours(TrailGrading grading, TrailPanel p, out TrailSignKit kit)
        {
            kit = new TrailSignKit(new[] { p }, 0, Font, 1, grading);
            return kit.Build(0, 0).print.Col.Where((c, i) => i % 4 == 0).ToList();
        }

        static readonly (float, float, float) White = TrailSignStyle.Paint, Black = TrailSignStyle.Black;

        static string Name((float r, float g, float b) c) => c == White ? "white" : c == Black ? "black"
            : c.g > c.r && c.g > c.b ? "green" : c.b > c.r ? "blue" : c.g > 0.15f ? "orange" : "red";

        [TestCase("novice", "green", "circle green", "circle green")]
        [TestCase("easy", "blue", "circle green", "circle green")]
        [TestCase("intermediate", "red", "square red", "square blue")]
        [TestCase("advanced", "black", "diamond black", "diamond black")]
        [TestCase("expert", "black", "diamond black", "diamonds black")]
        [TestCase("freeride", "orange", "diamond orange", "diamonds black")]
        [TestCase("extreme", "orange", "diamond orange", "diamonds black EX")]
        [TestCase(null, "white", null, null)]
        public void EachCountryMarksARunItsOwnWay(string difficulty, string europe, string japan, string america)
        {
            var run = new TrailPanel { Name = "X", Difficulty = difficulty };
            string Marked(TrailGrading g, bool park = false) => string.Join(", ", TrailSignStyle.Of(g).Marks(run, park)
                .Select(m => $"{m.Shape} {Name(m.Colour)}{(m.Ex ? " EX" : "")}"));
            Assert.That((Marked(TrailGrading.Europe), Marked(TrailGrading.Japan), Marked(TrailGrading.NorthAmerica)),
                Is.EqualTo(("", japan ?? "", america ?? "")));
            Assert.That((Marked(TrailGrading.Europe, true), Marked(TrailGrading.Japan, true)), Is.EqualTo(("", japan ?? "")),
                "no oval there");
            foreach (var grading in new[] { TrailGrading.NorthAmerica, TrailGrading.Unknown })
                Assert.That(Marked(grading, true), Is.EqualTo(america == null ? "oval orange" : america + ", oval orange"));
            var printed = Colours(TrailGrading.Europe, run, out _).Select(Name).ToList();
            Assert.That(printed, Is.EqualTo(new[] { europe, europe == "white" ? "black" : "white", "black" }), "block, arrow and name");
        }

        /// <summary>how far a quad's shape reaches, without the rim of the atlas's distances round it</summary>
        static (double left, double right, double low, double high) Reach(SignPrint print, int quad, SignGlyph g)
        {
            var at = print.Pos.Skip(4 * quad).Take(4).ToList();
            double rim = Font.Spread / g.Wide * (at.Max(p => p.X) - at.Min(p => p.X));
            double lip = Font.Spread / g.High * (at.Max(p => p.Y) - at.Min(p => p.Y));
            return (at.Min(p => p.X) + rim, at.Max(p => p.X) - rim, at.Min(p => p.Y) + lip, at.Max(p => p.Y) - lip);
        }

        [Test]
        public void ExtremeTerrainHasAWhiteLetterInsideEachDiamond()
        {
            SignPrint Print(string difficulty) =>
                new TrailSignKit(new[] { new TrailPanel { Name = "Z", Difficulty = difficulty } }, 0, Font).Build(0, 0).print;
            var ex = Print("extreme");
            // two tiles, the arrow, the diamonds, E, X
            Assert.That(ex.Col.Where((c, i) => i % 4 == 0).Skip(3).Take(3).Select(Name), Is.EqualTo(new[] { "black", "white", "white" }));
            var both = Reach(ex, 3, Font.Symbol("diamonds"));
            // bake_font.py: each diamond 0.24 of the symbol's square to a side and 0.4 up and down, 0.24 from the middle
            double middle = (both.left + both.right) / 2, wide = 0.24 * (both.right - both.left), high = 0.4 * (both.high - both.low);
            foreach (var (quad, letter, side) in new[] { (4, "E", -1), (5, "X", 1) })
            {
                var g = Font.Line(letter).letters.Single().glyph;
                Assert.That(ex.Uv[4 * quad].u * Font.Side, Is.EqualTo(g.X).Within(1e-2), letter);
                var (left, right, low, up) = Reach(ex, quad, g);
                double x = middle + side * wide, y = (both.low + both.high) / 2;
                double reach = Math.Max(right - x, x - left) / wide + Math.Max(up - y, y - low) / high;
                Assert.That(reach, Is.LessThan(0.85), $"{letter}'s corners are inside its diamond");
                Assert.That(up - low, Is.GreaterThan(0.1), $"{letter} is as big as there is room for");
            }
            Assert.That(ex.Pos.Count - Print("expert").Pos.Count, Is.EqualTo(4 * (2 + "ExtremeTerrain".Length - "ExpertsOnly".Length)));
        }

        static ParkRuns Parks(params string[] names)
        {
            var features = new Features();
            foreach (string name in names) features.Runs.Add(new RunFeature { Name = name, PisteType = "snow_park" });
            return ParkRuns.Of(features);
        }

        [Test]
        public void AParksOvalComesAfterItsSymbolAndTheNameMakesRoom([Values("Kings", "Golden Peak Terrain Park")] string name,
            [Values(null, "intermediate")] string difficulty)
        {
            var panels = new[] { new TrailPanel { Name = name, Difficulty = difficulty }, Panel(name + "s") };
            TrailSignKit plain = new TrailSignKit(panels, 0, Font), park = new TrailSignKit(panels, 0, Font, parks: Parks(name));
            Assert.That((park.Wide, park.PostAside), Is.EqualTo((plain.Wide, plain.PostAside)), "it stands where it was planned");
            var tile = Font.Symbol("tile");
            bool IsTile(SignPrint print, int quad) => Math.Abs(print.Uv[4 * quad].u * Font.Side - tile.X) < 1e-2
                && Math.Abs((1 - print.Uv[4 * quad + 1].v) * Font.Side - tile.Y) < 1e-2;
            List<double> Tiles(SignPrint print) => Enumerable.Range(0, print.Pos.Count / 4).Where(q => IsTile(print, q))
                .Select(q => Reach(print, q, tile).left).ToList();
            SignPrint before = plain.Build(0, 0).print, after = park.Build(0, 0).print;
            int graded = difficulty == null ? 0 : 1;
            Assert.That((Tiles(before).Count, Tiles(after).Count), Is.EqualTo((3 + graded, 4 + graded)), "arrows, squares, and one more");
            int oval = after.Col.FindIndex(c => Name(c) == "orange") / 4;
            var (left, right, low, high) = Reach(after, oval, Font.Symbol("oval"));
            Assert.That((right - left) / (high - low), Is.EqualTo(2).Within(0.15), "twice as wide as high");
            Assert.That(right, Is.LessThan(park.Wide / 2).And.GreaterThan(park.Wide / 2 - 0.12), "at the end");
            double first = Tiles(after)[1];
            if (difficulty != null) Assert.That(first, Is.EqualTo(Tiles(before)[1] - 0.46).Within(1e-3), "the symbol moves in for it");
            int words = oval + 1 + "FreestyleTerrain".Length, letters = name.Count(c => c != ' ');
            var said = after.Pos.Skip(4 * words).Take(4 * letters).ToList();
            Assert.That(said.Max(p => p.X), Is.LessThan(first), "the name keeps off the marks");
            Assert.That(said.Min(p => p.X), Is.GreaterThan(Tiles(after)[0] + 0.42), "and off the arrow");
            int second = 4 * (words + letters), was = before.Pos.Count - (after.Pos.Count - second);
            Assert.That(after.Pos.Skip(second), Is.EqualTo(before.Pos.Skip(was)), "the row under it is as it was");
        }

        [Test]
        public void ALiftWithAParksNameHasNoOval()
        {
            var lift = new TrailPanel { Name = "Groove Park", Kind = TrailPanelKind.Lift };
            Assert.That(new TrailSignKit(new[] { lift }, 0, Font, parks: Parks(lift.Name)).Build(0, 0).print.Pos,
                Is.EqualTo(new TrailSignKit(new[] { lift }, 0, Font).Build(0, 0).print.Pos));
        }

        [Test]
        public void AFrenchPanelIsWhiteWithItsArrowAtTheEndItPointsTo()
        {
            var style = TrailSignStyle.Of(TrailGrading.Europe);
            Assert.That((style.Board.R > 0.8, style.Tags, style.Pad.R > style.Pad.B), Is.EqualTo((true, false, true)));
            foreach (var (leaves, side) in new[] { (Math.PI / 2, 1), (-Math.PI / 2, -1), (0.0, -1) })
            {
                var run = new TrailPanel { Name = "Émotion", Difficulty = "easy", Groomed = true, Leaves = leaves };
                var print = new TrailSignKit(new[] { run }, 0, Font, 1, TrailGrading.Europe).Build(0, 0).print;
                Assert.That(Math.Sign(print.Pos[0].X + print.Pos[2].X), Is.EqualTo(side), $"{leaves}");
                Assert.That(print.Pos.Count, Is.EqualTo(4 * (2 + run.Name.Length)), "a block, an arrow, a name: no symbol, word or tag");
                double block = side * (print.Pos.Take(4).Min(p => side * p.X)), name = print.Pos.Skip(8).Max(p => side * p.X);
                Assert.That(name, Is.LessThan(side * block + 0.15), "the name keeps off the arrow, but for its glyphs' empty rims");
            }
            var lift = Colours(TrailGrading.Europe, new TrailPanel { Name = "Up", Kind = TrailPanelKind.Lift }, out _);
            Assert.That(lift.Take(2).Select(Name), Is.EqualTo(new[] { "black", "white" }), "a lift's block is dark");
        }

        [Test]
        public void NorthAmericasSignIsAsItWasAndIsTheDefault()
        {
            var print = Kit("Run").Build(0, 0).print;
            Assert.That(print.Pos.Count, Is.EqualTo(4 * (4 + "MoreDifficult".Length + 3)),
                "two tiles, arrow, square, its words and the name");
            Assert.That(print.Col.Take(8).Where((c, i) => i % 4 == 0).Select(Name), Is.EqualTo(new[] { "white", "black" }));
            Assert.That(TrailSignStyle.Of(TrailGrading.Unknown).Board, Is.EqualTo(TrailSignStyle.Of(TrailGrading.NorthAmerica).Board));
        }

        [Test]
        public void AccentsAreDrawn([Values("Évettes", "Pylônes", "Équilibre", "Émotion")] string name)
        {
            var drawn = Font.Line(name).letters.Select(l => l.glyph).ToList();
            string plain = new string(name.Normalize(System.Text.NormalizationForm.FormD).Where(c => c < 128).ToArray());
            Assert.That(drawn.Count, Is.EqualTo(name.Length));
            Assert.That(drawn, Is.Not.EqualTo(Font.Line(plain).letters.Select(l => l.glyph)), "not the bare letter");
            Assert.That(Font.Line(name.Normalize(System.Text.NormalizationForm.FormD)).letters.Select(l => l.glyph),
                Is.EqualTo(drawn), "a letter and its accent that come as two");
        }

        [Test]
        public void TheArrowTurnsClockwise()
        {
            var print = new SignPrint(Font);
            print.Symbol("arrow", 0, 0, 0, 1, (0, 0, 0));
            print.Symbol("arrow", 0, 0, 0, 1, (0, 0, 0), 2);
            Assert.That(print.Uv[1], Is.EqualTo(print.Uv[5]));
            Assert.That(print.Pos[1].X, Is.LessThan(0).And.EqualTo(-print.Pos[1].Y).Within(1e-5), "the head's left corner");
            Assert.That(print.Pos[5].X, Is.GreaterThan(0), "a quarter turn on it is on the right");
            Assert.That(print.Pos[5].Y, Is.GreaterThan(0), "and up");
        }

        [Test]
        public void EveryLevelIsSoundLighterAndAsTall([Values(2, 5)] int panels)
        {
            var kit = new TrailSignKit(Enumerable.Range(0, panels).Select(i => Panel($"Run {i}", true)).ToList(), 0, Font);
            var levels = Enumerable.Range(0, BuiltDetail.Levels).Select(i => kit.Build(0, -0.5, BuiltDetail.Finest(i))).ToList();
            string triangles = string.Join(" / ", levels.Select(l => l.mesh.Tri.Count / 3));
            TestContext.Out.WriteLine($"{panels} panels, {kit.Wide:F2} m wide, {kit.Top:F2} m tall: {triangles} triangles a level, "
                + $"print {levels[0].print.Tri.Count / 3}");
            for (int i = 0; i < levels.Count; i++)
            {
                var (m, print) = levels[i];
                Assert.That(m.Tri, Is.All.InRange(0, m.Pos.Count - 1));
                Assert.That(m.Pos.All(p => !float.IsNaN(p.X + p.Y + p.Z)));
                if (i > 0) Assert.That(m.Tri.Count, Is.LessThanOrEqualTo(levels[i - 1].mesh.Tri.Count));
                Assert.That(m.Pos.Max(p => p.Y), Is.EqualTo(levels[0].mesh.Pos.Max(p => p.Y)).Within(Math.Max(0.12,
                    BuiltDetail.Finest(i) / 2)));
                Assert.That(print == null, Is.EqualTo(BuiltDetail.Finest(i) >= 0.1));
            }
            var near = levels[0];
            Assert.That(near.print.Pos.All(p => p.Z < near.mesh.Pos.Where(q => q.Y > kit.Low && Math.Abs(q.X) < 0.2).Max(q => q.Z)));
        }

        [Test]
        public void TheSwitchTakesItsWordsTogetherAndSaysWhatItDoesNotKnow()
        {
            var said = new List<string>();
            foreach (string none in new[] { null, "" })
            {
                var plain = TrailSignSwitch.Parse(none, said.Add);
                Assert.That((plain.Off, plain.Size), Is.EqualTo((false, 1.0)));
            }
            var both = TrailSignSwitch.Parse("off,size=0.67", said.Add);
            Assert.That((both.Off, both.Size), Is.EqualTo((true, 0.67)));
            Assert.That(TrailSignSwitch.Parse("size=0.67", said.Add).Off, Is.False);
            Assert.That(TrailSignSwitch.Parse("off", said.Add).Off);
            var rule = TrailSignSwitch.Parse("rule,size=0.5", said.Add);
            Assert.That((rule.Rule, rule.Off, rule.Size, both.Rule), Is.EqualTo((true, false, 0.5, false)));
            Assert.That(said, Is.Empty);
            foreach (string bad in new[] { "some", "size=big", "size=0", "size=9", "size=NaN" })
                Assert.That(TrailSignSwitch.Parse(bad, said.Add).Size, Is.EqualTo(1), bad);
            Assert.That(said.Count, Is.EqualTo(5));
        }
    }
}
