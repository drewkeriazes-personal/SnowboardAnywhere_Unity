using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Game.RiderBody;
using SnowboardAnywhere.Game.UI;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Settings.Tests
{
    /// <summary>A board's card tells the truth: its sizes agree with each other, and its bars stand in the order the boards ride.</summary>
    public class BoardStatsTests
    {
        static readonly string[] Boards = { "plain", "mountainRepair", "twinSuns", "ridgeline", "retroStripes", "nightMoon", "tealLeaves" };

        static BoardStats Card(string art, string mode = "real")
        {
            var s = Game.UI.Settings.Defaults();
            s.Outfit["boardArt"] = art;
            s["jumpMode"] = mode;
            return BoardStats.Of(s);
        }

        static float Bar(string art, string label) => Card(art).Ride.Single(b => b.Label == label).Fill;

        /// <summary>radius = edge squared over four times how much wider the tips are than the waist</summary>
        [Test]
        public void EachRealBoardsEdgeWidthsAndSidecutAgree()
        {
            foreach (BoardArt art in Enum.GetValues(typeof(BoardArt)))
            {
                var p = BoardPlan.Of(art);
                if (p.Estimated) continue;
                double radius = p.Edge / 1000.0 * p.Edge / (4 * ((p.Nose + p.Tail) / 2 - p.Waist));
                Assert.That(radius, Is.EqualTo(p.Sidecut).Within(2).Percent,
                    $"{art}, m: widths are published to the millimetre, which alone is 2%");
                Assert.That(p.Outline == BoardOutline.TrueTwin, Is.EqualTo(p.Nose == p.Tail && p.NoseTip == p.TailTip && p.Stance == 0),
                    $"{art}: a twin is the same both ways");
                if (p.Outline == BoardOutline.DirectionalTwin)
                    Assert.That((p.Nose == p.Tail, p.NoseTip > p.TailTip, p.SetBack), Is.EqualTo((true, true, 0f)), $"{art}");
            }
        }

        [Test]
        public void ASidecutOnTheCardIsTheOneItIsRiddenOn()
        {
            foreach (string art in Boards)
            {
                var feel = BoardTune.For(BoardShape.TypeOf((BoardArt)Enum.Parse(typeof(BoardArt), art, true)));
                if (feel != null) Assert.That(Card(art).Plan.Sidecut, Is.EqualTo(feel.Sidecut).Within(1e-4), art);
            }
        }

        [Test]
        public void TheMountainBoardSaysWhatItsMakerDoes()
        {
            var c = Card("mountainRepair");
            Assert.That(c.Sizes.Select(x => x.value), Is.EqualTo(new[] { "158 cm", "262 mm, wide", "305 mm", "305 mm", "1165 mm",
                "7.9 m" }));
            Assert.That((c.Kind, c.Profile, c.Outline), Is.EqualTo(("All mountain", "Camber", "Directional")));
            Assert.That((c.Flex, c.Stance), Is.EqualTo(("Medium, 4 to 7 of 10", "Set back 12.5 mm, 51% on the tail")));
            Assert.That(c.Note, Is.Null);
        }

        [TestCase("Pop", "twinSuns", "mountainRepair", "ridgeline", "nightMoon", "retroStripes")]
        [TestCase("Edge hold", "mountainRepair", "ridgeline", "twinSuns", "nightMoon", "retroStripes")]
        [TestCase("Ice grip", "mountainRepair", "ridgeline", "twinSuns", "nightMoon", "retroStripes")]
        [TestCase("Powder float", "retroStripes", "ridgeline", "mountainRepair", "nightMoon", "twinSuns")]
        [TestCase("Forgiveness", "nightMoon", "retroStripes", "ridgeline", "twinSuns", "mountainRepair")]
        public void TheBarsStandInTheOrderTheyRide(string label, params string[] best)
        {
            var bars = best.Select(b => Bar(b, label)).ToArray();
            Assert.That(bars, Is.Ordered.Descending);
            Assert.That(bars.Distinct().Count(), Is.EqualTo(bars.Length));
        }

        [Test]
        public void NoBarRunsOffItsTrackAndThePlainBoardIsAtItsMark()
        {
            foreach (string art in Boards)
                foreach (var b in Card(art).Ride) Assert.That(b.Fill, Is.InRange(0.04f, 0.97f), $"{art} {b.Label}");
            foreach (string art in new[] { "plain", "tealLeaves" })
                Assert.That(Card(art).Ride.Select(b => b.Fill), Is.All.EqualTo(BoardStats.Bar.Plain).Within(1e-6), art);
        }

        [Test]
        public void ArcadeSaysTheyRideAlikeAndSkisHaveNoCard()
        {
            var c = Card("retroStripes", "arcade");
            Assert.That(c.Ride.Select(b => b.Fill), Is.All.EqualTo(BoardStats.Bar.Plain).Within(1e-6));
            Assert.That(c.Note, Does.Contain("Arcade"));
            Assert.That(Card("plain").Note, Does.Contain("estimates"));
            var s = Game.UI.Settings.Defaults();
            s["discipline"] = "ski";
            Assert.That(BoardStats.Of(s), Is.Null);
        }
    }
}
