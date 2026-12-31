using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Game.Props;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.EngineFree.Tests
{
    /// <summary>the handwritten patrol signs: what they may say, how it fits on the disc, and where they stand</summary>
    public sealed class PatrolSignTests
    {
        static readonly SignFont Font =
            SignFont.Parse(File.ReadAllText(Path.Combine(Repo.Assets, "Game/Props/Resources/SignFont.json")));

        static PatrolRun Run(Action<PatrolRun> set, int? arrow = 6)
        {
            var run = new PatrolRun { Way = new PatrolWay("BORN FREE", arrow), Length = 1000 };
            set(run);
            return run;
        }

        /// <summary>a place where everything can be said</summary>
        static PatrolFacts Everything()
        {
            var f = new PatrolFacts { Rope = new PatrolWay("", 1), Rocks = new PatrolWay("", 7), HighestLift = true };
            f.Hikes.Add((new PatrolWay("PEAK 8", 0), 10));
            f.Runs.Add(Run(r => (r.Length, r.Easy, r.Groomed) = (4000, true, true)));
            f.Runs.Add(Run(r => r.Gladed = true));
            f.Runs.Add(Run(r => r.Expert = true));
            return f;
        }

        [Test]
        public void EveryMessageCanBeWrittenBigEnoughAndStaysOnItsDisc()
        {
            foreach (var words in PatrolMessages.For(Everything()))
            {
                int written = 0;
                for (uint seed = 1; seed <= 20; seed++)
                {
                    var disc = new PatrolDisc(seed, words.Hazard);
                    var strokes = PatrolFace.Write(words, disc, seed, out double cap);
                    if (strokes == null) continue;
                    written++;
                    Assert.That(cap, Is.GreaterThan(PatrolFace.LeastCap - 0.003), words.Text);
                    foreach (var (x, y) in strokes.SelectMany(s => s.Points))
                        Assert.That(Math.Abs(x), Is.LessThan(disc.HalfWide(y) + 0.03), $"{words.Text}, seed {seed}: ({x:F2}, {y:F2})");
                }
                Assert.That(written, Is.GreaterThan(0), $"nobody can write: {words.Text}");
            }
        }

        [Test]
        public void WhatIsTooLongToReadOrHasLettersTheHandLacksIsNotWritten()
        {
            var words = new PatrolWords { Key = "long", Text = "LIKE GROOMERS? " + string.Join(" ", Enumerable.Repeat("THE LONG WAY ROUND", 4)) };
            Assert.That(PatrolFace.Write(words, new PatrolDisc(1, false), 1), Is.Null);
            Assert.That(MarkerHand.Plain("Caf\u00e9 \u00c9t\u00e9"), Is.EqualTo("CAFE ETE"));
            Assert.That(PatrolFace.Writes("CAFE~ETE"), Is.True);
            Assert.That(PatrolFace.Writes("\u96ea"), Is.False);
        }

        [Test]
        public void TheSameSeedWritesTheSameAndNoLetterTwiceAlike()
        {
            List<MarkerStroke> Write(uint seed)
            {
                var to = new List<MarkerStroke>();
                new MarkerHand(seed, false).Line(to, "LL", 0, 0, 0.15, 1);
                return to;
            }
            var points = Write(5).SelectMany(s => s.Points).ToList();
            Assert.That(Write(5).SelectMany(s => s.Points), Is.EqualTo(points));
            Assert.That(Write(6).SelectMany(s => s.Points), Is.Not.EqualTo(points));
            var a = points.Take(points.Count / 2).Select(p => (p.x - points[0].x, p.y - points[0].y)).ToList();
            var second = points.Skip(points.Count / 2).ToList();
            var b = second.Select(p => (p.x - second[0].x, p.y - second[0].y)).ToList();
            Assert.That(b, Is.Not.EqualTo(a), "the two Ls");
        }

        [Test]
        public void WarningsAreOrangeAndCarryNoJoke()
        {
            var all = PatrolMessages.For(Everything()).ToList();
            Assert.That(all.Where(w => w.Hazard).Select(w => w.Key), Is.EquivalentTo(new[] { "rope", "rocks", "experts" }));
            Assert.That(all.Where(w => w.Hazard).Select(w => w.Drawing), Has.All.Null);
            for (uint seed = 1; seed < 60; seed++)
            {
                Assert.That(Orange(new PatrolDisc(seed, true)), Is.True, $"warning {seed}");
                Assert.That(Orange(new PatrolDisc(seed, false)), Is.False, $"friendly {seed}");
            }
            static bool Orange(PatrolDisc d) => d.Plastic.R > 3 * d.Plastic.G && d.Plastic.G > d.Plastic.B;
        }

        [Test]
        public void NothingIsSaidOfWhatIsBehindTheReaderOrNotThere()
        {
            var f = new PatrolFacts { Rope = new PatrolWay("", null), Rocks = new PatrolWay("", null) };
            f.Hikes.Add((new PatrolWay("PEAK 8", null), 10));
            f.Runs.Add(Run(r => r.Easy = true, null));
            var said = PatrolMessages.For(f).ToList();
            Assert.That(said.Where(w => w.Text.Contains("PEAK 8") || w.Text.Contains("BORN FREE") || w.Hazard), Is.Empty);
            Assert.That(said.Select(w => w.Key), Has.No.Member("highest").And.No.Member("legs").And.Member("biscuit"));
        }

        [Test]
        public void ARunIsOnlySentToThoseItIsFor()
        {
            List<string> Of(Action<PatrolRun> set)
            {
                var f = new PatrolFacts();
                f.Runs.Add(Run(set));
                return PatrolMessages.For(f).Where(w => w.Arrow != null).Select(w => w.Key).ToList();
            }
            Assert.That(Of(r => r.Expert = true), Is.EqualTo(new[] { "experts" }), "no first day, no favorite");
            Assert.That(Of(r => r.Easy = true), Has.Member("first day").And.No.Member("deep"));
            Assert.That(Of(r => { }), Has.No.Member("first day").And.No.Member("groomers").And.Member("deep"));
            Assert.That(Of(r => r.Groomed = true), Has.Member("groomers").And.No.Member("deep"), "no powder on a groomer");
        }

        [Test]
        public void ThePoleIsBehindTheWordsAndInFrontPastTheSlots()
        {
            const double Pole = 0.021, Words = 0.76;
            for (uint seed = 1; seed < 60; seed++)
            {
                var disc = new PatrolDisc(seed, false);
                foreach (double y in new[] { -Words, 0, Words })
                    Assert.That(disc.Depth(y * disc.B), Is.LessThan(-Pole), $"seed {seed} at {y}");
                Assert.That(disc.Depth(disc.B), Is.GreaterThan(0));
            }
        }

        [Test]
        public void FarLevelsAreLighterAndHaveNoPrint()
        {
            var words = PatrolMessages.For(Everything()).First(w => w.Key == "biscuit");
            uint seed = 1;
            while (PatrolFace.Write(words, new PatrolDisc(seed, false), seed) == null) seed++;
            var disc = new PatrolDisc(seed, false);
            var sign = new PatrolSign { Id = "a", Words = words, Seed = seed, Disc = disc, Strokes = PatrolFace.Write(words, disc, seed) };
            var (near, print) = PatrolSignKit.Build(sign, Font);
            var (far, none) = PatrolSignKit.Build(sign, Font, 0.45);
            Assert.That(print.Tri, Is.Not.Empty);
            Assert.That(none, Is.Null);
            Assert.That(far.Tri.Count, Is.LessThan(near.Tri.Count / 3));
        }

        /// <summary>a full stop, or the last piece of a curve: with the I squeezed into it, it drew as two grey ticks</summary>
        [Test]
        public void AShortStrokeIsAsSharpAsALongOne()
        {
            const double Wide = 0.02;
            double Tightest(params (double, double)[] line)
            {
                var p = new SignPrint(Font);
                p.Stroke(line, 0, Wide, (0, 0, 0));
                return Enumerable.Range(0, p.Pos.Count / 2 - 1).Max(i => Math.Abs(p.Uv[2 * i + 2].v - p.Uv[2 * i].v) * Font.Side
                    / Geom2D.Length(p.Pos[2 * i + 2].X - p.Pos[2 * i].X, p.Pos[2 * i + 2].Y - p.Pos[2 * i].Y));
            }
            double across = 2 * 3.7 / Wide; // texels a metre over the line's width
            Assert.That(Tightest((0, 0), (1, 0)), Is.EqualTo(across).Within(0.01 * across));
            Assert.That(Tightest((0, 0), (0.004, 0)), Is.LessThan(1.01 * across));
            Assert.That(Tightest((0, 0), (0.1, 0), (0.104, 0.001)), Is.LessThan(1.01 * across));
        }

        [Test]
        public void TheSnowAtItsFootReachesTheGroundOnASlope()
        {
            for (uint seed = 1; seed <= 20; seed++)
            {
                var disc = new PatrolDisc(seed, false);
                var words = new PatrolWords { Key = "a", Text = "HI" };
                var sign = new PatrolSign { Id = "a", Words = words, Seed = seed, Disc = disc, Strokes = PatrolFace.Write(words, disc, seed) };
                foreach (double finest in new[] { 0, 0.05, 0.14 })
                {
                    var foot = PatrolSignKit.Build(sign, Font, finest).mesh.Pos.Where(p => p.Y < 0.5 && Geom2D.Length(p.X, p.Z) > 0.5);
                    Assert.That(foot.Max(p => p.Y / Geom2D.Length(p.X, p.Z)), Is.LessThan(-Math.Tan(25 * Math.PI / 180)), $"{seed}, {finest}");
                }
            }
        }

        [Test]
        public void AStrokeIsAsWideAsAskedAndFacesTheReaderAsALetterDoes()
        {
            double[] Areas(SignPrint p) => Enumerable.Range(0, p.Tri.Count / 3).Select(i =>
            {
                Float3 a = p.Pos[p.Tri[3 * i]], b = p.Pos[p.Tri[3 * i + 1]], c = p.Pos[p.Tri[3 * i + 2]];
                return (double)((b.X - a.X) * (c.Y - a.Y) - (b.Y - a.Y) * (c.X - a.X));
            }).ToArray();
            var letter = new SignPrint(Font);
            letter.Symbol("I", 0, 0, 0, 1, (0, 0, 0));
            var stroke = new SignPrint(Font);
            stroke.Stroke(new[] { (0.0, 0.0), (1.0, 0.0), (1.0, 1.0) }, 0, 0.02, (0, 0, 0));
            int way = Math.Sign(Areas(letter)[0]);
            Assert.That(Areas(stroke).Select(Math.Sign), Has.All.EqualTo(way));
            // the ribbon is wider than the ink by the field on both sides: 7.4 of the I's 33 texels are ink
            var start = stroke.Pos.Where(p => Math.Abs(p.X) < 1e-6).ToList();
            double wide = start.Max(p => p.Y) - start.Min(p => p.Y);
            Assert.That(wide * 7.4 / Font.Symbol("I").Wide, Is.EqualTo(0.02).Within(0.002));
        }

        /// <summary>a lift up a south-facing hill to (0, 0), its run back down, a peak on the way on up, and the rope to the
        /// north at `rope`</summary>
        static Features Resort(double peakZ, double rope = 600)
        {
            var f = TrailSignPlaceTests.Runs();
            f.Lifts.Add(new LiftFeature
            {
                Name = "a chair", Type = "chair_lift", Stations = new[] { new[] { 0.0, -400, 420 }, new[] { 0.0, 0, 500 } },
            });
            f.Boundary.Add(new BoundaryFeature
            {
                Points = new[] { new[] { -500.0, -700 }, new[] { 500.0, -700 }, new[] { 500.0, rope }, new[] { -500.0, rope } },
            });
            f.Peaks.Add(new PointFeature { Name = "Old Baldy", X = 0, Y = 300, Z = peakZ });
            return f;
        }

        static TrailSignPlaceTests.Hill Wide => new TrailSignPlaceTests.Hill { Half = 40, Trees = 60 };

        static List<PatrolSign> Plan(Features f, IPropGround ground, params TrailSignSpot[] trail) =>
            new PatrolPlan(f, "test", null, ground, Array.Empty<(double, double, double)>(), trail).Signs;

        static bool Hikes(PatrolSign s) => s.Words.Key.StartsWith("hike");

        [Test]
        public void ALiftBelowAPeakSendsHikersUpIt()
        {
            var sign = Plan(Resort(560), Wide).Single(Hikes);
            Assert.That(sign.Words.Text, Does.Contain("OLD BALDY").And.Contain("15~MIN"), "300 m and 60 m up");
            Assert.That(sign.Words.Arrow, Is.AnyOf(0, 1, 7));
            Assert.That(sign.Spot.Y, Is.InRange(12, 60), "past the top, where he gets off");
            Assert.That(Math.Abs(sign.Spot.X), Is.InRange(2, 11), "beside his way, no further than he can read");
            Assert.That(Math.Abs(sign.Spot.Heading - Math.Atan2(sign.Spot.X, sign.Spot.Y)), Is.LessThan(0.2), "turned to the lift");
        }

        [Test]
        public void NobodyIsSentUpAPeakThatIsLowerOrPastTheRopeOrACliff()
        {
            Assert.That(Plan(Resort(560, 250), Wide).Where(Hikes), Is.Empty, "past the rope");
            Assert.That(Plan(Resort(510), Wide).Where(Hikes), Is.Empty);
            var cliff = Wide;
            cliff.Bump = (x, y) => y > 200 ? 100 : 0;
            Assert.That(Plan(Resort(660), cliff).Where(Hikes), Is.Empty);
        }

        [Test]
        public void TheyKeepOffATrailSignAndTheSnowItIsReadOver()
        {
            var first = Plan(Resort(560), Wide).Single(Hikes).Spot;
            foreach (var s in Plan(Resort(560), Wide, first))
            {
                Assert.That(Geom2D.Length(s.Spot.X - first.X, s.Spot.Y - first.Y), Is.GreaterThan(8.9));
                double ex = first.X - 40 * Math.Sin(first.Heading), ey = first.Y - 40 * Math.Cos(first.Heading);
                Assert.That(Geom2D.SegDist(s.Spot.X, s.Spot.Y, first.X, first.Y, ex, ey), Is.GreaterThan(3));
            }
        }

        [Test]
        public void APackWithNoGroundHasNone() =>
            Assert.That(Plan(Resort(560), new TrailSignPlaceTests.Hill { Has = (x, y) => false }), Is.Empty);

        [Test]
        public void TheWholeGroundIsThePacksWhateverIsLoaded()
        {
            var pack = PackReader.Load(Repo.PackDir("synth"));
            var ground = WholeGround.Of(pack);
            var set = pack.Coarse ?? pack.Mid;
            double x = (pack.Meta.Bounds.MinX + pack.Meta.Bounds.MaxX) / 2, y = (pack.Meta.Bounds.MinY + pack.Meta.Bounds.MaxY) / 2;
            double before = ground.Height(x, y);
            Assert.That(set.Sample(x, y), Is.NaN, "the game's own tiles are left alone");
            set.LoadAll();
            Assert.That(before, Is.EqualTo(set.Sample(x, y)));
        }

        /// <summary>Breckenridge has both hikes: Peak 8 from Imperial, Peak 6 from Kensho</summary>
        [Test]
        public void ARealResortHasEachMessageOnceTheSameEveryTimeAndNoPairAlike()
        {
            string dir = Repo.PackDir("breckenridge");
            List<PatrolSign> Signs()
            {
                var pack = PackReader.Load(dir);
                return PatrolPlan.Of(pack, Repo.Contract, Array.Empty<(double, double, double)>(), true, false, _ => 0).Signs;
            }
            static object What(PatrolSign s) => (s.Id, s.Words.Text, s.Seed, s.Spot);
            var signs = Signs();
            Assert.That(signs.Select(What), Is.EqualTo(Signs().Select(What)));
            Assert.That(signs.Select(s => s.Words.Key), Is.Unique);
            Assert.That(signs.Where(Hikes).Select(s => s.Words.Text), Has.Some.Contains("PEAK 8").And.Some.Contains("PEAK 6"));
            var pairs = signs.Where(s => s.Id.EndsWith(" b")).Select(b => (a: signs.Single(s => s.Id + " b" == b.Id), b)).ToList();
            Assert.That(pairs, Is.Not.Empty);
            foreach (var (a, b) in pairs)
            {
                Assert.That(a.Words.Hazard || b.Words.Hazard, Is.False, "a warning stands alone");
                Assert.That(Math.Abs(a.Disc.Plastic.R - b.Disc.Plastic.R) + Math.Abs(a.Disc.Plastic.G - b.Disc.Plastic.G)
                    + Math.Abs(a.Disc.Plastic.B - b.Disc.Plastic.B), Is.GreaterThanOrEqualTo(0.25), a.Id);
            }
        }
    }
}
