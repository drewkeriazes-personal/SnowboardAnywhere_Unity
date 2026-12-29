using System;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Game.UI.Map;
using SnowboardAnywhere.Pack;

namespace SnowboardAnywhere.Map.Tests
{
    /// <summary>The base image over a 1024 x 512 m resort (1 m a pixel; lines sit on pixel centres so they cover whole pixels).</summary>
    public sealed class BaseMapTests
    {
        static readonly Box Bounds = new Box { MinX = 0, MinY = 0, MaxX = 1024, MaxY = 512 };

        static readonly (double, double)[] None = new (double, double)[0];

        static Features Resort()
        {
            var f = new Features();
            f.Lifts.Add(new LiftFeature { Name = "Lift", Type = "chair_lift", Stations = Line(100.5) });
            f.Runs.Add(new RunFeature { Name = "Easy", Difficulty = "easy", Points = Line(300) });
            f.Runs.Add(new RunFeature { Name = "Unrated", Difficulty = null, Points = Line(400) });
            return f;
        }

        /// <summary>a line from x 100 to 300 m at <paramref name="y"/></summary>
        static double[][] Line(double y) => new[] { new[] { 100.0, y, 0 }, new[] { 300.0, y, 0 } };

        static HeightSet Set()
        {
            var meta = new GridMeta { Res = 64, TileSize = 16, MinX = 0, MinY = 0, MaxX = 1024, MaxY = 1024, TilesX = 1, TilesY = 1 };
            return new HeightSet("", meta);
        }

        /// <summary>a height set over the resort: one 16 x 16 tile, 64 m a sample, every sample <paramref name="z"/></summary>
        static HeightSet Flat(float z)
        {
            var set = Set();
            set.SetTile(0, 0, Enumerable.Repeat(z, 256).ToArray());
            return set;
        }

        /// <summary>the pixel at a pack point</summary>
        static Rgba At(BaseMap m, double x, double y) => m.Canvas[(int)x, (int)(512 - y)];

        [Test]
        public void DrawsTheFeaturesOnPaper()
        {
            var m = new BaseMap(Bounds, Resort(), None);
            Assert.AreEqual(Rgba.Hex(0xdfe7f2), At(m, 900, 50), "the paper where nothing is");
            Assert.AreEqual(Rgba.Hex(0xd7263d), At(m, 100, 100.5), "the lift's end dot");
            Assert.AreEqual(Rgba.Hex(0xd7263d), At(m, 200, 100.5), "the lift line");
            Assert.AreEqual(Rgba.Hex(0x22c55e), At(m, 200, 300), "an easy run is green");
            Assert.AreEqual(Rgba.Hex(0x3b82f6), At(m, 200, 400), "no difficulty draws as intermediate");
            Assert.False(m.Shaded);
        }

        /// <summary>a map with one lift from (100.5, 100.5) to (500.5, 100.5) and this one tower</summary>
        static BaseMap WithLift(double towerX, double towerY)
        {
            var f = new Features();
            f.Lifts.Add(new LiftFeature
            {
                Name = "Lift", Type = "gondola", Stations = new[] { new[] { 100.5, 100.5, 0 }, new[] { 500.5, 100.5, 0 } },
                Towers = new[] { new[] { towerX, towerY, 0, 14 } },
            });
            return new BaseMap(Bounds, f, None);
        }

        [Test]
        public void ABentLiftIsDrawnThroughItsBends()
        {
            var m = WithLift(300.5, 300.5);
            Assert.AreEqual(Rgba.Hex(0xd7263d), At(m, 200.5, 200.5), "the first leg");
            Assert.AreEqual(Rgba.Hex(0xd7263d), At(m, 400.5, 200.5), "the second leg");
            Assert.AreEqual(Paper, At(m, 300.5, 100.5), "nothing straight between the stations");
            Assert.AreEqual(Paper, At(m, 300.5, 302.5), "a bend is no station: no dot");
            Assert.AreEqual(Rgba.Hex(0xd7263d), At(m, 500.5, 98.5), "a station's dot");
        }

        [Test]
        public void AStraightLiftIgnoresItsTowers()
        {
            var m = WithLift(300.5, 108.5);
            Assert.AreEqual(Rgba.Hex(0xd7263d), At(m, 300.5, 100.5), "straight between the stations");
            Assert.AreEqual(Paper, At(m, 300.5, 108.5), "not over to a tower mapped 8 m off");
        }

        [Test]
        public void ALiftWithoutTwoStationsIsLeftOut()
        {
            var f = Resort();
            f.Lifts.Add(new LiftFeature { Name = "None", Stations = null });
            f.Lifts.Add(new LiftFeature { Name = "One", Stations = new[] { new[] { 600.5, 200.5, 0 } } });
            var m = new BaseMap(Bounds, f, None);
            Assert.AreEqual(Paper, At(m, 600.5, 200.5));
            Assert.AreEqual(Rgba.Hex(0xd7263d), At(m, 200, 100.5), "the others are drawn");
        }

        [Test]
        public void ShadesOnlyOnceTheSetIsIn()
        {
            var m = new BaseMap(Bounds, Resort(), None);
            int asked = 0;
            Assert.False(m.TryShade(null, 0, 2000, s => { asked++; return true; }), "no height set");
            Assert.False(m.TryShade(Flat(1000), 0, 2000, s => { asked++; return false; }), "its tiles not in");
            Assert.False(m.Shaded);
            Assert.True(m.TryShade(Flat(1000), 0, 2000, s => { asked++; return true; }));
            Assert.True(m.TryShade(Flat(1000), 0, 2000, s => { asked++; return false; }), "shaded once, it stays");
            Assert.AreEqual(2, asked, "and never asks again");
        }

        [Test]
        public void FlatGroundTakesTheLightStraightOn()
        {
            var m = new BaseMap(Bounds, Resort(), None);
            m.TryShade(Flat(1000), 0, 2000, s => true);
            // a flat normal against the light (-0.5, 0.6, 0.62): shade 0.62, halfway up the range (t 0.5)
            double v = 0.45 + 0.55 * 0.62;
            Assert.AreEqual(new Rgba((byte)(int)(255 * v * 0.91), (byte)(int)(255 * v * 0.93), (byte)(int)(255 * v), 255), At(m, 900, 50));
            Assert.AreEqual(Rgba.Hex(0xd7263d), At(m, 100, 100.5), "the features over the hillshade");
        }

        [Test]
        public void NoDataShadesHalfway()
        {
            var m = new BaseMap(Bounds, Resort(), None);
            m.TryShade(Flat(float.NaN), 0, 2000, s => true);
            double v = 0.45 + 0.55 * 0.6;
            Assert.AreEqual(new Rgba((byte)(int)(255 * v * 0.91), (byte)(int)(255 * v * 0.93), (byte)(int)(255 * v), 255), At(m, 900, 50));
        }

        [Test]
        public void ASlopeFacingTheLightIsBrighter()
        {
            var lit = new BaseMap(Bounds, new Features(), None);
            var set = Set();
            // rising to the south: the slope faces north, toward the light
            set.SetTile(0, 0, Enumerable.Range(0, 256).Select(i => (float)(i / 16 * 32)).ToArray());
            lit.TryShade(set, 0, 2000, s => true);
            var flat = new BaseMap(Bounds, new Features(), None);
            flat.TryShade(Flat(500), 0, 2000, s => true);
            Assert.Greater(lit.Canvas[500, 300].B, flat.Canvas[500, 300].B);
        }

        [Test]
        public void ALandmarkIsAGoldDiamondOverTheHillshade()
        {
            // centred on a pixel, so the 5 px half diagonal ends on pixel centres
            var at = new[] { (600.5, 200.5) };
            var m = new BaseMap(Bounds, new Features(), at);
            Assert.AreEqual(Rgba.Hex(0xe8b931), At(m, 600.5, 200.5), "the gold fill");
            Assert.AreEqual(Rgba.Hex(0x3a2b20), At(m, 600.5, 205.5), "the dark edge at its top corner");
            Assert.AreEqual(Rgba.Hex(0xdfe7f2), At(m, 600.5, 208.5), "paper past it");
            m.TryShade(Flat(1000), 0, 2000, s => true);
            Assert.AreEqual(Rgba.Hex(0xe8b931), At(m, 600.5, 200.5), "drawn again over the hillshade");
        }

        static readonly Rgba Orange = Rgba.Hex(0xf97316), Paper = Rgba.Hex(0xdfe7f2);

        /// <summary>one run along y 200.5 (on pixel centres) with this difficulty and mogul score</summary>
        static Features MogulRun(string difficulty, double? score)
        {
            var f = new Features();
            f.Runs.Add(new RunFeature { Name = "Bumps", Difficulty = difficulty, MogulScore = score, Points = Line(200.5) });
            return f;
        }

        [Test]
        public void AMogulRunGetsTheOrangeUnderStrokeWithTheFlag()
        {
            var m = new BaseMap(Bounds, MogulRun("intermediate", 0.5), None, mogulStrokes: true);
            // width 2.2 + 2 + 3 x 0.5 = 5.7 px: 2 px off the line is all orange, the plain run (2.2 px) does not reach it
            Assert.AreEqual(Orange, At(m, 200, 202.5), "the under-stroke");
            Assert.AreEqual(Rgba.Hex(0x3b82f6), At(m, 200, 200.5), "the run's own colour over it");
            Assert.AreEqual(Paper, At(m, 200, 204.5), "paper past it");
        }

        [Test]
        public void TheUnderStrokeStartsAtAScoreOf0Point3()
        {
            Assert.AreEqual(Orange, At(new BaseMap(Bounds, MogulRun("intermediate", 0.3), None, true), 200, 202.5), "0.3 strokes");
            Assert.AreEqual(Paper, At(new BaseMap(Bounds, MogulRun("intermediate", 0.29), None, true), 200, 202.5), "0.29 does not");
            Assert.AreEqual(Paper, At(new BaseMap(Bounds, MogulRun("intermediate", null), None, true), 200, 202.5), "no score does not");
        }

        [Test]
        public void NoUnderStrokeWithoutTheFlag()
        {
            Assert.AreEqual(Paper, At(new BaseMap(Bounds, MogulRun("intermediate", 0.9), None), 200, 202.5));
        }

        [Test]
        public void TheUnderStrokeWidensWithTheScoreAndIsNarrowerOnAnAdvancedRun()
        {
            // 3 px off the line: all orange at score 1 on an intermediate (half width 3.6), only partly at 0.5 (2.85) or on
            // an advanced run at score 1 (1.6 + 2 + 3 = 6.6, half 3.3)
            Assert.AreEqual(Orange, At(new BaseMap(Bounds, MogulRun("intermediate", 1), None, true), 200, 203.5));
            Assert.AreNotEqual(Orange, At(new BaseMap(Bounds, MogulRun("intermediate", 0.5), None, true), 200, 203.5));
            var advanced = At(new BaseMap(Bounds, MogulRun("advanced", 1), None, true), 200, 203.5);
            Assert.AreNotEqual(Orange, advanced);
            Assert.AreNotEqual(Paper, advanced, "but it reaches there");
        }
    }
}
