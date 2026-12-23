using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Game.Buildings;
using SnowboardAnywhere.Game.Lifts;
using SnowboardAnywhere.Game.Props;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Game.World.Built;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.EngineFree.Tests
{
    /// <summary>the far versions: lighter each step, the same size on screen, and one always drawn whatever the distance</summary>
    public sealed class BuiltDetailTests
    {
        static readonly double TanHalf = Math.Tan(Math.PI / 6);

        static IEnumerable<TestCaseData> Pieces()
        {
            foreach (double h in new[] { 6.5, 11, 30 })
                yield return new TestCaseData((Func<double, BuiltMesh>)(f => LiftKit.Tower(h, f)), 50.0).SetName($"a {h} m tower");
            foreach (int seats in new[] { 2, 4, 6 })
                yield return new TestCaseData((Func<double, BuiltMesh>)(f => LiftKit.Chair(seats, f)),
                    25.0).SetName($"a {seats} seat chair");
            foreach (JibProfile k in new[] { JibProfile.Rainbow, JibProfile.Down })
            {
                var j = JibShape.Build(JibType.Rail, k, 11, 40, -25, 0.7, 14, 100, 0, RailTop.FlatBar);
                yield return new TestCaseData((Func<double, BuiltMesh>)(f => RailKit.FlatBar(j, (j.X, j.Y, j.TopAt(0, out _)), f)), 25.0)
                    .SetName($"a {k} rail");
            }
        }

        [TestCaseSource(nameof(Pieces))]
        public void EachFarVersionIsLighterAndTheSameSize(Func<double, BuiltMesh> make, double lighter) => Check(BuiltDetail.Make(make),
            lighter);

        [Test]
        public void TheHeroBuildingsFarVersionsAreLighterAndTheSameSize()
        {
            var f = BuiltTests.Vail();
            var one = new List<DressedBuilding>();
            BuildingMesh.Cells(f, new Dictionary<BuildingFeature, Shelter>(), null, Repo.Contract.BigLodge, one);
            Check(one[0].Levels, 30);
        }

        static void Check(BuiltMesh[] levels, double lighter)
        {
            Assert.That(levels[^1].Tri.Count * lighter, Is.LessThan(levels[0].Tri.Count), "the last is not worth having");
            var (lo, hi) = Box(levels[0]);
            for (int i = 0; i < levels.Length; i++)
            {
                BuiltTests.Sound(levels[i], $"level {i}");
                if (i == 0) continue;
                Assert.That(levels[i].Tri.Count, Is.LessThanOrEqualTo(levels[i - 1].Tri.Count), $"level {i}");
                // two pixels at the switch: one for a part left out at the edge, one for a curve cut short
                double slack = 2 * BuiltDetail.Finest(i);
                var (a, b) = Box(levels[i]);
                foreach (var (was, now) in new[] { (lo.X, a.X), (lo.Y, a.Y), (lo.Z, a.Z), (hi.X, b.X), (hi.Y, b.Y), (hi.Z, b.Z) })
                    Assert.That(now, Is.EqualTo(was).Within(slack), $"level {i}'s box");
            }
        }

        static (Float3 lo, Float3 hi) Box(BuiltMesh m) => (new Float3(m.Pos.Min(p => p.X), m.Pos.Min(p => p.Y), m.Pos.Min(p => p.Z)),
            new Float3(m.Pos.Max(p => p.X), m.Pos.Max(p => p.Y), m.Pos.Max(p => p.Z)));

        [Test]
        public void ACurveIsCutShortByNoMoreThanHalfTheFinestSize()
        {
            const double Finest = 0.14;
            var arc = Enumerable.Range(0, 91).Select(i => i * Math.PI / 180).Select(a => new Float3((float)Math.Cos(a),
                (float)Math.Sin(a), 0))
                .ToList();
            var few = new BuiltMesh(Finest).Thinned(arc, p => p);
            Assert.That(few.Count, Is.LessThan(6));
            Assert.That(new BuiltMesh().Thinned(arc, p => p).Count, Is.EqualTo(91), "the near one keeps every step");
            for (int i = 0; i + 1 < few.Count; i++)
                Assert.That(1 - ((few[i] + few[i + 1]) * 0.5f).Magnitude, Is.LessThanOrEqualTo(Finest / 2 + 1e-6));
        }

        /// <summary>what the shader's dither keeps of a level at a distance</summary>
        static bool Kept(int level, double away, double dither)
        {
            var (x, y, z, w) = BuiltDetail.Band(level, TanHalf);
            double shareIn = y > 0 ? (away - x) / (y - x) : 2, shareOut = w > 0 ? (away - z) / (w - z) : -1;
            return shareIn > dither && shareOut <= dither;
        }

        [Test]
        public void EveryPixelIsDrawnOnceAtEveryDistance()
        {
            for (double away = 0.3; away < 4000; away *= 1.003)
            {
                for (double dither = 0; dither < 1; dither += 0.09)
                {
                    int n = 0;
                    for (int i = 0; i < BuiltDetail.Levels; i++)
                    {
                        if (!Kept(i, away, dither)) continue;
                        n++;
                        Assert.That(BuiltDetail.Drawn(i, away, TanHalf), $"level {i} is dithered in at {away:F1} m but not drawn");
                    }
                    Assert.That(n, Is.EqualTo(1), $"at {away:F1} m, dither {dither:F2}");
                }
                Assert.That(Enumerable.Range(0, BuiltDetail.Levels).Count(i => BuiltDetail.Drawn(i, away, TanHalf)),
                    Is.LessThanOrEqualTo(2));
            }
        }

        [Test]
        public void ALevelTakesOverWhereWhatItLeavesOutIsAPixel()
        {
            for (int i = 1; i < BuiltDetail.Levels; i++)
            {
                double away = BuiltDetail.From(i, TanHalf), pixels = BuiltDetail.Finest(i) / (2 * away * TanHalf) * BuiltDetail.PixelsHigh;
                Assert.That(pixels, Is.EqualTo(1).Within(1e-9));
                Assert.That(BuiltDetail.At(away * 1.001, TanHalf), Is.EqualTo(i));
                Assert.That(BuiltDetail.At(away * 0.999, TanHalf), Is.EqualTo(i - 1));
                // an object's LODGroup, which counts by share of the picture, is done at the same distance as an instanced fade
                Assert.That(12 / (2 * away * BuiltDetail.Fade * TanHalf), Is.EqualTo(BuiltDetail.Share(i, 12)).Within(1e-9));
                // a zoomed-in view holds the near one for longer
                Assert.That(BuiltDetail.From(i, TanHalf / 2), Is.EqualTo(2 * away).Within(1e-9));
            }
        }
    }
}
