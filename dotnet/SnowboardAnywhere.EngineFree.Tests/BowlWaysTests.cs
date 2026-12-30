using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Game.Props;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.SignPlan;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.EngineFree.Tests
{
    /// <summary>the ways from a lift's top into the bowls drawn as outlines, and the rows they get on the signs</summary>
    public sealed class BowlWaysTests
    {
        const double Deg = Math.PI / 180;
        static readonly SignFont Font = SignFont.Parse(File.ReadAllText(Path.Combine(Repo.Assets, "Game/Props/Resources/SignFont.json")));

        /// <summary>down to the south, one in five, as <see cref="TrailSignPlaceTests.Hill"/></summary>
        static double Slope(double x, double y) => 500 + 0.2 * y;

        /// <summary>a ridge `high` m over the ground, `aside` m from its crest</summary>
        static double Ridge(double aside, double high, double wide) => high * Math.Max(0, 1 - Math.Abs(aside) / wide);

        static RunFeature Bowl(string name, double west, double east, double south, double north,
            Func<double, double, double> ground = null, string difficulty = "expert")
        {
            double[] At(double x, double y) => new[] { x, y, (ground ?? Slope)(x, y) };
            return new RunFeature
            {
                Name = name, Area = true, Difficulty = difficulty,
                Points = new[] { At(west, north), At(east, north), At(east, south), At(west, south), At(west, north) },
            };
        }

        static RunFeature Line(string name, params (double x, double y)[] at) =>
            new RunFeature { Name = name, Difficulty = "easy", Points = at.Select(p => new[] { p.x, p.y, Slope(p.x, p.y) }).ToArray() };

        /// <summary>a lift up from the south to (0, 0), so its riders get off facing north</summary>
        static Features Lift(params RunFeature[] runs)
        {
            var f = new Features();
            f.Lifts.Add(new LiftFeature { Name = "Up", Stations = new[] { new[] { 0.0, -900, 320 }, new[] { 0.0, 0, 500 } } });
            f.Runs.AddRange(runs);
            return f;
        }

        static BowlWays Ways(Func<double, double, double> ground, params RunFeature[] runs) => new BowlWays(Lift(runs), ground);

        static List<TrailSignSite> Sites(Features f) => TrailSignSites.Of(f, new BowlWays(f, Slope));

        static double Off(double heading, double degrees) => Math.Abs(TrailSignSites.Turn(heading - degrees * Deg)) / Deg;

        [Test]
        public void ABowlBelowTheLiftHasAWayStraightDownToIt()
        {
            var way = Ways(Slope, Bowl("Bowl", -100, 100, -400, -100)).Ways.Single();
            Assert.That(way.Bowl.Name, Is.EqualTo("Bowl"));
            Assert.That(way.Ride, Is.InRange(100, 115));
            Assert.That(Off(way.Leaves, 180), Is.LessThan(1));
        }

        [Test]
        public void ABowlBehindARiseIsAClimb()
        {
            double Ground(double x, double y) => Slope(x, y) + Ridge(y + 70, 20, 30);
            var ways = Ways(Ground, Bowl("Bowl", -100, 100, -400, -110));
            Assert.That(ways.Ways, Is.Empty);
            Assert.That(ways.Why("Bowl"), Is.EqualTo(BowlWhy.Climb));
        }

        [Test]
        public void ItsLowerHalfAloneIsNoWayIn()
        {
            var ways = Ways(Slope, Bowl("Bowl", 40, 300, -200, 300));
            Assert.That(ways.Ways, Is.Empty, "its rim is 60 m over the lift");
            Assert.That(ways.Why("Bowl"), Is.EqualTo(BowlWhy.Climb));
        }

        [Test]
        public void ABowlNextToTheLiftButALongRideRoundIsFar()
        {
            // a wall down to y -400, and behind it the bowl on a bench that falls away east
            double Ground(double x, double y) => 500 + 0.02 * y - Math.Max(0, Math.Min(20, x - 40)) - 0.2 * Math.Max(0, x - 80)
                + (y > -400 ? Ridge(x - 40, 60, 20) : 0);
            var ways = Ways(Ground, Bowl("Bowl", 80, 200, -300, -10, Ground));
            Assert.That(ways.Ways, Is.Empty);
            Assert.That(ways.Why("Bowl"), Is.EqualTo(BowlWhy.Far));
            Assert.That(Ways(Slope, Bowl("Away", -100, 100, -3000, -2000)).Why("Away"), Is.EqualTo(BowlWhy.Far));
        }

        [Test]
        public void OverACliffIsNoWayIn()
        {
            // 60 m down in 10, right across the way
            double Ground(double x, double y) => Slope(x, y) - Math.Max(0, Math.Min(60, -6 * (y + 60)));
            var ways = Ways(Ground, Bowl("Bowl", -100, 100, -400, -100, Ground));
            Assert.That(ways.Ways, Is.Empty);
            Assert.That(ways.Why("Bowl"), Is.EqualTo(BowlWhy.Far));
        }

        [TestCase("expert", BowlWhy.HasWay)]
        [TestCase("extreme", BowlWhy.Climb)]
        public void AnExtremeBowlThatStartsOverTheLiftIsHikedTo(string difficulty, BowlWhy why)
        {
            var ways = Ways(Slope, Bowl("Bowl", -100, 100, -300, 25, null, difficulty));
            Assert.That(ways.Why("Bowl"), Is.EqualTo(why));
            Assert.That(ways.Ways.Count, Is.EqualTo(why == BowlWhy.HasWay ? 1 : 0));
        }

        [Test]
        public void FromALiftInsideTheBowlTheArrowGoesDownIntoIt()
        {
            var way = Ways(Slope, Bowl("Bowl", -100, 100, -300, 50)).Ways.Single();
            Assert.That(way.Ride, Is.LessThan(TrailSignSites.Shows));
            Assert.That(Off(way.Leaves, 180), Is.LessThan(15));
        }

        [Test]
        public void RoundARidgeTheArrowIsTheWayHeSetsOff()
        {
            // a wall across the way down, open to the east of x 60
            double Ground(double x, double y) => Slope(x, y) + (x < 60 ? Ridge(y + 100, 40, 20) : 0);
            var way = Ways(Ground, Bowl("Bowl", -60, 60, -400, -200)).Ways.Single();
            Assert.That(way.Leaves / Deg, Is.InRange(115, 160), "south-east to the gap, not south to the bowl");
        }

        [Test]
        public void TheArrowHoldsBetweenTheGridsDirections()
        {
            var way = Ways(Slope, Bowl("Bowl", 95, 135, -317, -237)).Ways.Single();
            Assert.That(Off(way.Leaves, 157.5), Is.LessThan(8));
        }

        [TestCase("Beginner Learning Area", BowlWhy.Lesson)]
        [TestCase("School Yard Training Area", BowlWhy.Lesson)]
        [TestCase("Jersey Cream Race Center", BowlWhy.Lesson)]
        [TestCase("Stade de slalom", BowlWhy.Lesson)]
        [TestCase("Enchanted Forest Adventure Zone", BowlWhy.Lesson)]
        [TestCase("Bone Crusher Hiking Area", BowlWhy.Climb)]
        [TestCase("Terrace Bowl", BowlWhy.HasWay)]
        [TestCase("Progression Park", BowlWhy.HasWay)]
        public void LessonsRacesAndHikesAreLeftOutByName(string name, BowlWhy why)
        {
            var ways = Ways(Slope, Bowl(name, -100, 100, -400, -100));
            Assert.That(ways.Why(name), Is.EqualTo(why));
            Assert.That(ways.Ways.Any(), Is.EqualTo(why == BowlWhy.HasWay));
        }

        [Test]
        public void AnOutlineWithHardlyAnyDropIsAPlayground()
        {
            var ways = Ways(Slope, Bowl("Tree Fort", -100, 100, -150, -100));
            Assert.That(ways.Ways, Is.Empty);
            Assert.That(ways.Why("Tree Fort"), Is.EqualTo(BowlWhy.Lesson));
        }

        [Test]
        public void WithoutHeightsThereIsNoWay()
        {
            var flat = Bowl("Flat", -100, 100, -400, -100);
            flat.Points = flat.Points.Select(p => new[] { p[0], p[1] }).ToArray();
            var two = Bowl("Two", -100, 100, -400, -100);
            two.Points = two.Points.Take(2).ToArray();
            var hole = Bowl("Hole", -100, 100, -400, -100);
            hole.Points[1][2] = double.NaN;
            var none = new RunFeature { Name = "None", Area = true, Points = null };
            var ways = Ways(Slope, flat, two, hole, none);
            Assert.That(ways.Ways, Is.Empty);
            foreach (string name in new[] { "Flat", "Two", "Hole", "None" })
                Assert.That(ways.Why(name), Is.EqualTo(BowlWhy.NoHeights), name);
            Assert.That(Ways((x, y) => double.NaN, Bowl("Bowl", -100, 100, -400, -100)).Ways, Is.Empty, "no ground");
        }

        [Test]
        public void ANameHasOnePanelAndItsLineWins()
        {
            var twice = Sites(Lift(Bowl("Bowl", -100, 100, -200, -100), Bowl("Bowl", -100, 100, -400, -250)));
            Assert.That(twice.SelectMany(s => s.Panels).Select(p => p.Name), Is.EqualTo(new[] { "Bowl" }));
            var beside = Sites(Lift(Line("Run", (0, -12), (0, -600)),
                Bowl("Bowl", -100, 100, -200, -100), Bowl("Bowl", -100, 100, -400, -250)));
            Assert.That(beside.Single().Bowls.Select(p => p.Name), Is.EqualTo(new[] { "Bowl" }), "on a run's sign");
            var drawn = Sites(Lift(Line("Bowl", (0, -12), (0, -600)), Bowl("Bowl", -100, 100, -400, -100)));
            Assert.That(drawn.Single().Bowls, Is.Empty);
        }

        /// <summary>`runs` lines that fan out from the lift's top, and bowls one below the other</summary>
        static Features Crowded(int runs, int bowls)
        {
            var f = Lift(Enumerable.Range(0, runs).Select(i => Line($"R{i}", (i, 0), (-400 + 100 * i, -500))).ToArray());
            for (int i = 0; i < bowls; i++) f.Runs.Add(Bowl($"Bowl {i}", -100, 100, -190 - 90 * i, -100 - 90 * i));
            return f;
        }

        [Test]
        public void TheNearestBowlsTakeTheRowsASignHasLeft()
        {
            var sites = Sites(Crowded(5, 4));
            Assert.That(sites.Select(s => s.Id), Is.EqualTo(new[] { "lift top R0, R1, R2, R3, R4", "lift top Bowl 2, Bowl 3" }));
            Assert.That(sites[0].Panels.Count, Is.EqualTo(5));
            Assert.That(sites[0].Bowls.Select(p => p.Name), Is.EqualTo(new[] { "Bowl 0", "Bowl 1" }));
        }

        [Test]
        public void ABowlEverySignIsTooFullForGetsABoardOfItsOwnLastOfAll()
        {
            var f = Crowded(7, 1);
            var before = TrailSignSites.Of(f);
            var sites = Sites(f);
            Assert.That(sites.Select(s => s.Id), Is.EqualTo(before.Select(s => s.Id).Append("lift top Bowl 0")));
            Assert.That(sites.Take(before.Count).Select(s => s.Bowls.Count), Is.All.Zero);
        }

        [Test]
        public void ALiftWhereNoRunStartsHasASignForItsBowlAlone()
        {
            var site = Sites(Lift(Bowl("Bowl", -100, 100, -400, -100))).Single();
            Assert.That((site.Id, site.Reason, site.Panels.Single().Symbol),
                Is.EqualTo(("lift top Bowl", TrailSignReason.LiftTop, TrailSymbol.Diamonds)));
        }

        static double Wide(TrailSignSite site) => new TrailSignKit(site.Panels, site.Stations[0].Comes, Font).Wide;

        [Test]
        public void ASignWithBowlsStillHasItsLeftArrowsAtTheTop()
        {
            var f = Lift(Line("West", (-10, 0), (-400, -60)), Line("East", (10, 0), (400, -60)),
                Bowl("Bowl", -300, -100, -300, -100));
            var site = Sites(f).Single();
            Assert.That(site.Panels.Select(p => p.Name), Is.EqualTo(new[] { "West", "East" }));
            var place = new TrailSignPlace(f, "test", new TrailSignPlaceTests.Hill { Trees = 999 },
                Array.Empty<(double, double, double)>());
            Assert.That(place.Find(site, Wide(site), null, out var spot) && spot != null);
            Assert.That(place.WithBowls(site, spot.Value, Wide).Panels.Select(p => p.Name), Is.EqualTo(new[] { "Bowl", "West", "East" }));
        }

        static PlannedSigns Plan(Features f, TrailSignPlaceTests.Hill hill, bool bowls = true) => Planner.Plan(f, "test", hill,
            Array.Empty<(double, double, double)>(), Font, new Dictionary<string, TrailSignFix>(),
            bowls: bowls ? () => new BowlWays(f, hill.Height) : (Func<BowlWays>)null);

        [Test]
        public void ASignNeverMovesForABowlAndStandsWithoutOneThatDoesNotFit()
        {
            const string Long = "The Bowl With The Longest Name There Is";
            var f = Lift(Line("South", (0, -12), (0, -600)), Bowl(Long, -100, 100, -400, -100));
            var site = Sites(f).Single();
            double plain = Wide(site), wider = Wide(site.With(site.Panels.Concat(site.Bowls)));
            Assert.That(wider, Is.GreaterThan(plain + 0.4));
            // room between the way off the lift and the trees for the sign as it is, and not for the wider one
            foreach (var (trees, panels) in new[] { (999.0, 2), (5 + (plain + wider) / 2 - 0.1, 1) })
            {
                var hill = new TrailSignPlaceTests.Hill { Trees = trees };
                var (with, without) = (Plan(f, hill), Plan(f, hill, false));
                var (sign, was) = (with.TrailSigns.Signs.Single(), without.TrailSigns.Signs.Single());
                Assert.That((sign.Id, sign.X, sign.Y, sign.Heading), Is.EqualTo((was.Id, was.X, was.Y, was.Heading)));
                Assert.That(sign.Panels.Count, Is.EqualTo(panels));
                Assert.That(with.Runs.Unsigned.Select(u => (u.Name, u.Why)), Is.EqualTo(panels == 2
                    ? Array.Empty<(string, PlannedSigns.UnsignedWhy)>() : new[] { (Long, PlannedSigns.UnsignedWhy.NoPlace) }));
            }
        }

        [Test]
        public void ThePlanSaysWhyABowlIsOnNoSign()
        {
            var f = Lift(Bowl("Kids Race", -100, 100, -400, -100), Bowl("Over", 40, 300, -200, 300), Bowl("Away", -100, 100, -3000, -2000));
            var runs = JObject.Parse(Plan(f, new TrailSignPlaceTests.Hill { Trees = 999 }).Json())["runs"];
            Assert.That(runs["unsigned"].Select(u => $"{u["name"]} {u["why"]}"), 
                Is.EqualTo(new[] { "Away far", "Kids Race lesson", "Over climb" }));
        }

        /// <summary>the game asks while it loads and the stills before it has, so the answer must not hang on what is in</summary>
        [TestCase("breckenridge")]
        public void TheWaysAreTheSameWhateverIsLoaded(string slug)
        {
            var pack = PackReader.Load(Repo.PackDir(slug));
            List<(string, double, double)> Asked() => BowlWays.Of(pack).Ways.Select(w => (w.Bowl.Name, w.Ride, w.Leaves)).ToList();
            var none = Asked();
            Assert.That(none, Is.Not.Empty);
            Assert.That(pack.Coarse.LoadedCount, Is.Zero, "it leaves the game's own tiles alone");
            pack.Coarse.LoadAll();
            Assert.That(Asked(), Is.EqualTo(none), "all in");
            pack.SetTilesAside();
            Assert.That(Asked(), Is.EqualTo(none), "set aside");
        }

        [TestCase("breckenridge", "Imperial Bowl")]
        [TestCase("whistler-blackcomb", "Harmony Bowl")]
        public void APacksSignsOnlyGainRows(string slug, string bowl)
        {
            var pack = PackSigns.Of(slug);
            var now = pack.Plan.TrailSigns.Signs.ToDictionary(s => s.Id);
            foreach (var was in pack.Bowlless.TrailSigns.Signs)
            {
                Assert.That(now.TryGetValue(was.Id, out var sign), $"{was.Id} is gone");
                Assert.That((sign.X, sign.Y, sign.Heading), Is.EqualTo((was.X, was.Y, was.Heading)), was.Id);
                var names = was.Panels.Select(p => p.Name).ToList();
                Assert.That(sign.Panels.Select(p => p.Name).Where(names.Contains), Is.EqualTo(names), was.Id);
            }
            Assert.That(now.Values.Select(s => s.Panels.Count), Is.All.LessThanOrEqualTo(TrailSignSites.MostPanels));
            Assert.That(now.Values.Any(s => s.Reason == TrailSignReason.LiftTop && s.Panels.Any(p => p.Name == bowl)), bowl);
            Assert.That(pack.Plan.Runs.Signed, Is.GreaterThan(pack.Bowlless.Runs.Signed));
        }
    }
}
