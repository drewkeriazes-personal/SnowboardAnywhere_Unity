using System;
using System.Globalization;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Game.People;
using SnowboardAnywhere.Game.RiderBody;
using Outfit = SnowboardAnywhere.Game.People.Outfit;

namespace SnowboardAnywhere.EngineFree.Tests
{
    /// <summary>The other people's outfits (Wardrobe): colours that read, mostly muted over dark pants, and the park's half</summary>
    public sealed class WardrobeTests
    {
        /// <summary>a colour's saturation and value (HSV), 0 to 1; throws on one that is not "#rrggbb", which the rig would skip</summary>
        static (double s, double v) Sv(string hex)
        {
            Assert.That(hex, Does.Match("^#[0-9a-f]{6}$"));
            var c = Enumerable.Range(0, 3).Select(i => int.Parse(hex.Substring(1 + 2 * i, 2), NumberStyles.HexNumber) / 255.0).ToArray();
            return (c.Max() > 0 ? (c.Max() - c.Min()) / c.Max() : 0, c.Max());
        }

        static bool Loud(string hex) => Sv(hex).s > 0.6 && Sv(hex).v > 0.7;

        [Test]
        public void EveryColourReads()
        {
            for (int row = 0; row < Wardrobe.Rows; row++)
                foreach (PersonPart part in Enum.GetValues(typeof(PersonPart)))
                {
                    Sv(Wardrobe.Colour(row, part));
                    Assert.That(Wardrobe.Gloss(row, part), Is.InRange(0, 1));
                }
        }

        /// <summary>a row is one outfit on one kind of person: the clothes stay, the skin and lens change</summary>
        [Test]
        public void TheSameOutfitOnSomebodyElse()
        {
            var o = Wardrobe.All[7];
            var people = Enumerable.Range(0, Wardrobe.People).Select(who => Wardrobe.Row(7, who)).ToList();
            Assert.That(people, Is.Unique.And.All.InRange(0, Wardrobe.Rows - 1));
            Assert.That(o.Sleeves, Is.Not.EqualTo(o.Jacket), "a two-tone jacket");
            foreach (int row in people)
            {
                Assert.That(Wardrobe.Worn(row), Is.SameAs(o));
                Assert.That(Wardrobe.Colour(row, PersonPart.Sleeves), Is.EqualTo(o.Sleeves));
            }
            Assert.That(people.Select(r => Wardrobe.Colour(r, PersonPart.Skin)), Is.Unique);
            Assert.That(people.Select(r => Wardrobe.Colour(r, PersonPart.Goggles)), Is.Unique);
            Assert.That(Wardrobe.Row(7, 1000 * Wardrobe.People + 2), Is.EqualTo(people[2]), "any number is somebody");
        }

        [Test]
        public void PeopleAreOfManyHeights()
        {
            var tall = Enumerable.Range(0, 1000).Select(Wardrobe.Height).ToList();
            Assert.That(tall, Is.All.InRange(0.93, 1.05));
            Assert.That(tall.Max() - tall.Min(), Is.GreaterThan(0.11));
            Assert.That(tall.Zip(tall.Skip(1), (a, b) => Math.Abs(a - b)).Min(), Is.GreaterThan(0.03), "no two in a row alike");
        }

        [Test]
        public void MostAreMutedOverDarkOrEarthPants()
        {
            var all = Wardrobe.All;
            Assert.That(all.Count(o => Loud(o.Jacket)), Is.InRange(3, all.Count / 4), "a few loud jackets");
            Assert.That(all.Where(o => Sv(o.Pants).v > 0.6 || Loud(o.Pants)).Select(o => o.Name), Is.Empty, "no bright pants");
            Assert.That(all.Select(o => (o.Jacket, o.Pants)), Is.Unique, "no two look alike");
            Assert.That(all.Select(o => o.Name), Is.Unique);
        }

        [Test]
        public void MostWearAHelmetAndTheParkHasTheBeanies()
        {
            var all = Wardrobe.All;
            int Beanies(Func<Outfit, int, bool> who) => all.Where(who).Count(o => o.HeadPiece == HeadPiece.Beanie);
            Assert.That(all.All(o => o.HeadPiece is HeadPiece.Helmet or HeadPiece.Beanie), "the pieces the crowd's body has");
            Assert.That(Beanies((o, i) => true), Is.InRange(1, all.Count / 5));
            Assert.That(Beanies((o, i) => i < Wardrobe.Park), Is.GreaterThan(Beanies((o, i) => i >= Wardrobe.Park)));
            Assert.That(all.Select(o => o.HandPiece).Distinct().Count(), Is.EqualTo(2));
        }

        /// <summary>on the runs and in the park; it goes over the face of whoever wears the outfit</summary>
        [Test]
        public void SomeWearABalaclava()
        {
            var all = Wardrobe.All;
            var masked = Enumerable.Range(0, all.Count).Where(i => all[i].Balaclava != null).ToList();
            Assert.That(masked.Count, Is.InRange(all.Count / 4, all.Count / 2));
            Assert.That(masked.Count(i => i < Wardrobe.Park), Is.InRange(3, masked.Count - 3));
            foreach (int i in masked)
                Assert.That(Enumerable.Range(0, Wardrobe.People).Select(who => Wardrobe.Colour(Wardrobe.Row(i, who), PersonPart.Skin)),
                    Is.All.EqualTo(all[i].Balaclava), all[i].Name);
        }

        /// <summary>half, as when three of six were the park's: who turns into one, and every draw after it, hangs on it (Crowd.ComeIn)</summary>
        [Test]
        public void HalfOfThemAreTheParks() => Assert.That(2 * Wardrobe.Park, Is.EqualTo(Wardrobe.All.Count));

        [Test]
        public void TheNextOneNobodyWears()
        {
            int park = Wardrobe.Park;
            Assert.That(Wardrobe.Unworn(3, o => false), Is.EqualTo(3), "free: as drawn");
            Assert.That(Wardrobe.Unworn(3, o => o >= 3), Is.EqualTo(0), "the park's go round among themselves");
            Assert.That(Wardrobe.Unworn(park + 3, o => o < park || o >= park + 3), Is.EqualTo(park), "and so do the rest");
            Assert.That(Wardrobe.Unworn(3, o => true), Is.EqualTo(3), "all worn: as drawn");
        }
    }
}
