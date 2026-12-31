using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using NUnit.Framework;
using SnowboardAnywhere.Game.Props;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.SignPlan;
using SnowboardAnywhere.Sim;
using Hill = SnowboardAnywhere.EngineFree.Tests.TrailSignPlaceTests.Hill;

namespace SnowboardAnywhere.EngineFree.Tests
{
    /// <summary>a trail sign keeps clear of the lamp poles, on the south run of <see cref="TrailSignPlaceTests"/></summary>
    public sealed class TrailSignLampTests
    {
        const double Wide = TrailSignPlaceTests.Wide;
        static readonly (double, double, double)[] None = Array.Empty<(double, double, double)>();

        static LampPole Pole(double x, double y, double height = 10) =>
            new LampPole { X = x, Y = y, Height = height, Aim = new[] { x + 10, y - 12 } };

        static Features Lit(params LampPole[] poles)
        {
            var f = TrailSignPlaceTests.Runs();
            f.Lights = new LightsBlock();
            f.Lights.Poles.AddRange(poles);
            return f;
        }

        static TrailSignSpot Stand(params LampPole[] poles) => TrailSignPlaceTests.Find(Lit(poles), new Hill()).Value;

        /// <summary>where it stands with no lamp; it faces south, so the rider comes from the north</summary>
        static TrailSignSpot Unlit => TrailSignPlaceTests.Find(TrailSignPlaceTests.Runs(), new Hill()).Value;

        [Test]
        public void ALampPoleMovesItOutOfReach([Values(-3.4, -1.5, 0, 1.5, 3.4)] double aside)
        {
            var was = Unlit;
            var pole = Pole(was.X + aside, was.Y - 0.3);
            var now = Stand(pole);
            Assert.That(now, Is.Not.EqualTo(was));
            var (a, b) = (now.Across(-Wide / 2), now.Across(Wide / 2));
            Assert.That(Geom2D.SegDist(pole.X, pole.Y, a.x, a.y, b.x, b.y), Is.GreaterThanOrEqualTo(2));
        }

        [TestCase(0, 6, true, TestName = "straight before a name")]
        [TestCase(1.4, 8.5, true, TestName = "before its end, at the far end of the strip")]
        [TestCase(3.4, 8, true, TestName = "beside the strip, on the line from the middle of the run")]
        [TestCase(-4, 6, false, TestName = "beside the strip, away from the run")]
        [TestCase(0, -3, false, TestName = "behind it")]
        [TestCase(-4, 20, false, TestName = "further up, off every line of sight")]
        public void NoPoleStandsBeforeItsNames(double towardTheRun, double before, bool moves)
        {
            var was = Unlit;
            Assert.That(was.X, Is.LessThan(0), "right of the way down, so the run is to the east");
            Assert.That(!Stand(Pole(was.X + towardTheRun, was.Y + before)).Equals(was), Is.EqualTo(moves));
        }

        [Test]
        public void LampsThatAreNotDrawnMoveNothing()
        {
            var was = Unlit;
            Assert.That(Stand(), Is.EqualTo(was), "an empty list");
            var ownFoot = new LampPole { X = was.X, Y = was.Y, Height = 10, Aim = new[] { was.X, was.Y } };
            Assert.That(Stand(Pole(was.X, was.Y, 0), Pole(double.NaN, was.Y), ownFoot), Is.EqualTo(was));
        }

        /// <summary>a pole every 2 m, so there is no place clear of them</summary>
        static LampPole[] Everywhere() => (from i in Enumerable.Range(-15, 31) from j in Enumerable.Range(-210, 215)
            select Pole(i * 2, j * 2)).ToArray();

        [Test]
        public void WithPolesEverywhereThereIsNoneAndItSaysWhy()
        {
            var f = Lit(Everywhere());
            var site = TrailSignPlaceTests.Split(f);
            var place = new TrailSignPlace(f, "test", new Hill { Half = 0, Trees = 999 }, None);
            Assert.That(place.Find(site, Wide, null, out var spot) && spot == null, $"it stands at {spot?.X}, {spot?.Y}");
            Assert.That(place.Why(site, Wide), Is.EqualTo(TrailSignLeftWhy.Lamp));
        }

        [Test]
        public void ItDoubtsAHandPlaceByALamp()
        {
            var was = Unlit;
            IEnumerable<TrailSignDoubt> Doubts(params LampPole[] poles)
            {
                var f = Lit(poles);
                return new TrailSignPlace(f, "test", new Hill(), None).Doubts(TrailSignPlaceTests.Split(f), was, Wide);
            }
            Assert.That(Doubts(Pole(was.X + 3, was.Y)), Is.EqualTo(new[] { TrailSignDoubt.Lamp }), "against it");
            Assert.That(Doubts(Pole(was.X, was.Y + 6)), Is.EqualTo(new[] { TrailSignDoubt.Lamp }), "before it");
            Assert.That(Doubts(Pole(was.X, was.Y - 6)), Is.Empty, "behind it");
        }

        /// <summary>the lamps as a pack's features.json has them; the game searches in steps, the tool all at once</summary>
        [Test]
        public void TheGameAndTheToolStandTheSameSignsByLamps()
        {
            var font = SignFont.Parse(File.ReadAllText(Path.Combine(Repo.Assets, "Game/Props/Resources/SignFont.json")));
            double WideOf(TrailSignSite site) => new TrailSignKit(site.Panels, site.Stations[0].Comes, font).Wide;
            List<(string, double, double)> Tool(Features f) => Planner.Plan(f, "test", new Hill(), None, font,
                new Dictionary<string, TrailSignFix>()).TrailSigns.Signs.Select(s => (s.Id, s.X, s.Y)).ToList();
            var dark = Tool(TrailSignPlaceTests.Runs());
            var f = TrailSignPlaceTests.Runs();
            f.Lights = Features.Parse(JsonConvert.SerializeObject(new
            {
                runs = Array.Empty<object>(),
                lights = new { poles = dark.Select(s => new { x = s.Item2, y = s.Item3, height = 10, aim = new[] { 0, s.Item3 - 12 } }) },
            })).Lights;
            Assert.That(f.Lights.Poles.Count, Is.EqualTo(dark.Count).And.GreaterThan(0));
            var place = new TrailSignPlace(f, "test", new Hill(), None);
            var game = new List<(string, double, double)>();
            double time = 0;
            foreach (var site in TrailSignSites.Of(f))
            {
                TrailSignSpot? spot;
                while (place.Step(site, WideOf(site), () => time++, out spot) == TrailSignStep.Looking) { }
                if (spot is TrailSignSpot at) game.Add((site.Id, Math.Round(at.X, 1), Math.Round(at.Y, 1)));
            }
            var lit = Tool(f);
            Assert.That(lit, Is.EqualTo(game));
            Assert.That(lit.Select(s => s.Item1), Is.EqualTo(dark.Select(s => s.Item1)), "none is lost");
            Assert.That(lit.Zip(dark).All(p => p.First != p.Second), "each moved off its pole");
        }
    }
}
