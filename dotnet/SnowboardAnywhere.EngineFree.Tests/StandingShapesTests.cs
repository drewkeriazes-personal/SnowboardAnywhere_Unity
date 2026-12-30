using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Game.Ride;
using SnowboardAnywhere.Game.Sky;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.EngineFree.Tests
{
    /// <summary>What is built round the camera becomes the shapes that hide the sky (StandingShapes, ColliderFeed)</summary>
    public sealed class StandingShapesTests
    {
        const double Snow = 100;

        static List<BuiltShape> Round(ColliderFeed feed = null, IReadOnlyList<JibShape> jibs = null, IEnumerable<double[]> towers = null,
            double x = 0, double y = 0) => StandingShapes.Round(x, y, (a, b) => Snow, feed, jibs, towers, out _);

        static double Share(List<BuiltShape> shapes, double x, double y) =>
            1 - shapes.Aggregate(1.0, (open, s) => open * (1 - s.Share(x, y)));

        [Test]
        public void PostsAndWallsShadeButTrunksRocksAndRemovedThingsDoNot()
        {
            var feed = new ColliderFeed();
            object sign = new object(), wood = new object();
            feed.Cylinder(sign, 0, 0, 0.1, Snow - 1, Snow + 3);
            Assert.AreEqual(1, feed.BuiltChanges);
            feed.Trunk(wood, 5, 0, Snow, 20);
            feed.Cylinder(wood, 9, 0, 1, Snow - 1, Snow + 1, 1, Snow);
            Assert.AreEqual(1, feed.BuiltChanges, "the trees and rocks stream in all ride long: nothing to draw again");
            Assert.That(Round(feed), Has.Count.EqualTo(1));
            feed.Footprint(new[] { new[] { 10.0, 10 }, new[] { 14.0, 10 }, new[] { 14.0, 14 }, new[] { 10.0, 14 } }, Snow - 2, Snow + 5);
            Assert.AreEqual(2, feed.BuiltChanges);
            Assert.That(Share(Round(feed), 9.9, 12), Is.GreaterThan(0.3), "at the foot of a wall");
            feed.Drop(wood);
            feed.Drop(new object());
            Assert.AreEqual(2, feed.BuiltChanges);
            feed.Drop(sign);
            Assert.AreEqual(3, feed.BuiltChanges);
            Assert.That(Round(feed), Has.Count.EqualTo(1), "the building stays");
        }

        [Test]
        public void APostIsReadWhereItsOwnerHasSinceStoodIt()
        {
            var feed = new ColliderFeed();
            var arch = feed.Cylinder(this, 0, 0, 0.2, 0, 0);
            Assert.That(Round(feed), Is.Empty, "not stood yet");
            arch[4] = (float)Snow + 4;
            Assert.That(Share(Round(feed), 0.3, 0), Is.GreaterThan(0.15));
        }

        [Test]
        public void WhatHasNoSnowUnderItYetWaits()
        {
            var towers = new[] { new[] { 0, 0, Snow, 12 } };
            var none = StandingShapes.Round(0, 0, (a, b) => double.NaN, null, null, towers, out bool waiting);
            Assert.That(none, Is.Empty);
            Assert.IsTrue(waiting);
            Assert.That(StandingShapes.Round(0, 0, (a, b) => Snow, null, null, towers, out waiting), Has.Count.EqualTo(1));
            Assert.IsFalse(waiting);
            StandingShapes.Round(500, 0, (a, b) => double.NaN, null, null, towers, out waiting);
            Assert.IsFalse(waiting, "nor does one far off");
        }

        [Test]
        public void ALiftTowerDarkensItsFootAndFadesInAFewMetres()
        {
            var t = Round(towers: new[] { new[] { 0, 0, Snow, 14 } });
            Assert.That(Share(t, 0.6, 0), Is.InRange(0.2, 0.5));
            Assert.That(Share(t, 3, 0), Is.InRange(0.01, 0.06));
            Assert.AreEqual(0, Share(t, 9, 0));
        }

        [TestCase(JibType.Rail, 0.01, 0.12)]
        [TestCase(JibType.Box, 0.25, 0.5)]
        public void ARailAndABoxShadeTheSnowBesideThemAndNotAtTheBuriedEnd(JibType type, double least, double most)
        {
            var j = JibShape.Build(type, JibProfile.Flat, 8, 0, 0, 0, 12, Snow);
            var s = Round(jibs: new[] { j });
            j.Point(j.PlanLength / 2, j.HalfTop + 0.1, out double x, out double y);
            double beside = Share(s, x, y);
            Assert.That(beside, Is.InRange(least, most));
            j.Point(j.PlanLength / 2, -j.HalfTop - 0.1, out x, out y);
            Assert.AreEqual(beside, Share(s, x, y), 0.01, "either side");
            j.Point(-0.3, 0, out x, out y);
            TestContext.WriteLine($"beside {beside:F4}, off the end {Share(s, x, y):F4}");
            Assert.That(Share(s, x, y), Is.LessThan(0.2 * beside), "off its uphill end, sunk in the snow");
            j.Point(j.PlanLength / 2, j.HalfTop + 6, out x, out y);
            Assert.That(Share(s, x, y), Is.LessThan(0.005));
            Assert.That(Round(jibs: new[] { j }, x: 400), Is.Empty, "far off");
        }
    }
}
