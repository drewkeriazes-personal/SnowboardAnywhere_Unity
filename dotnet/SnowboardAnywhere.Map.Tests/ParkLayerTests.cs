using System.IO;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Game.UI.Map;
using SnowboardAnywhere.Pack;

namespace SnowboardAnywhere.Map.Tests
{
    /// <summary>
    /// The terrain parks on the 2D map, from fixtures/pack/parks-features.json (MapPacker DATA-018's shape): Golden Peak
    /// down x 100 from y 500 to 100, a superpipe below it, an OSM snow park with no lineup and an OSM halfpipe in no park.
    /// </summary>
    public sealed class ParkLayerTests
    {
        static ParksBlock Block()
        {
            for (var d = new DirectoryInfo(TestContext.CurrentContext.TestDirectory); d != null; d = d.Parent)
            {
                string p = Path.Combine(d.FullName, "fixtures", "pack", "parks-features.json");
                if (File.Exists(p)) return Features.Parse(File.ReadAllText(p)).Parks;
            }
            throw new FileNotFoundException("no fixtures/pack/parks-features.json above the test directory");
        }

        [Test]
        public void NoParksNoLayer()
        {
            var layer = new ParkLayer(Features.Parse("{\"runs\": []}").Parks);
            Assert.IsTrue(layer.IsEmpty);
            Assert.AreEqual(0, layer.Marks.Count);
            Assert.AreEqual(-1, layer.Step(-1, 1), "P does nothing");
            Assert.IsNull(layer.Nearest(0, 0, 1e9));
        }

        [Test]
        public void FeaturesLandAtTheirPackPositions()
        {
            var block = Block();
            var layer = new ParkLayer(block);
            var known = block.Parks[0].Lines.SelectMany(l => l.Features).Where(f => f.Type != ParkFeatureType.Unknown).ToList();
            var features = layer.Marks.Where(m => m.Feature != null).ToList();
            Assert.AreEqual(known.Count, features.Count);
            foreach (var (f, m) in known.Zip(features, (f, m) => (f, m)))
            {
                Assert.AreSame(f, m.Feature);
                Assert.AreEqual((f.X, f.Y, f.Heading), (m.X, m.Y, m.Heading));
            }
            Assert.AreEqual(new[] { ParkMarkKind.Jump, ParkMarkKind.Jump, ParkMarkKind.Jump, ParkMarkKind.Box, ParkMarkKind.Rail },
                features.Select(m => m.Kind).ToArray());
            Assert.AreEqual(new[] { ParkSize.Large, ParkSize.Medium, ParkSize.Small }, features.Take(3).Select(m => m.Size).ToArray());
            Assert.AreEqual(("Upper", "Golden Peak Terrain Park"), (features[0].LineName, features[0].ParkName));

            var view = new MapViewport(MapGrid.Over(new Box { MinX = -1024, MinY = -1024, MaxX = 1024, MaxY = 1024 }));
            view.Zoom = 6; view.CenterX = 100; view.CenterY = 300;
            var (sx, sy) = view.ToScreen(features[0].X, features[0].Y, 800, 600);
            Assert.AreEqual(400, sx, 1e-9, "x 100 is the centre's");
            Assert.Less(sy, 300, "y 440 is north of the centre, up the screen");
        }

        [Test]
        public void ParkWithNoGroundStillShowsItsFeatures()
        {
            var block = new ParksBlock();
            var p = new Park { Name = "Bare" };
            p.Lines.Add(new ParkLine { Name = "Only" });
            p.Lines[0].Features.Add(new ParkFeature { Type = ParkFeatureType.Jump, Size = ParkSize.Small, X = 3, Y = 4, Heading = 180 });
            block.Parks.Add(p);
            var layer = new ParkLayer(block);
            Assert.IsTrue(layer.IsEmpty, "no line or outline: no badge");
            var m = layer.Marks.Single();
            Assert.AreEqual((ParkMarkKind.Jump, 3.0, 4.0, "Bare", "Only"), (m.Kind, m.X, m.Y, m.ParkName, m.LineName));
        }

        [Test]
        public void UnknownKindIsSkipped()
        {
            var layer = new ParkLayer(Block());
            Assert.IsFalse(layer.Marks.Any(m => m.Feature != null && m.Feature.Type == ParkFeatureType.Unknown));
            Assert.IsNull(layer.Nearest(100, 140, 3), "the tube at (100, 140) is not drawn");
        }

        [Test]
        public void JibsRunDownTheirHeading()
        {
            var rail = new ParkLayer(Block()).Marks.Single(m => m.Kind == ParkMarkKind.Rail);
            Assert.AreEqual(108, rail.EndX, 1e-9);
            Assert.AreEqual(148, rail.EndY, 1e-9, "12 m south from y 160");
            var east = new ParksBlock();
            var p = new Park { Name = "E", Line = new[] { new[] { 0.0, 0 }, new[] { 50.0, 0 } } };
            p.Lines.Add(new ParkLine());
            p.Lines[0].Features.Add(new ParkFeature { Type = ParkFeatureType.Box, Length = 10, X = 5, Y = 7, Heading = 90 });
            east.Parks.Add(p);
            var box = new ParkLayer(east).Marks.Single();
            Assert.AreEqual(15, box.EndX, 1e-9, "heading 90 is east");
            Assert.AreEqual(7, box.EndY, 1e-9);
        }

        [Test]
        public void SizelessParkHasNoLetter()
        {
            var layer = new ParkLayer(Block());
            Assert.AreEqual("Snow Park", layer.Spots[1].Name);
            Assert.IsNull(ParkLayer.Letter(layer.Spots[1].Size));
            Assert.AreEqual(new[] { "S", "M", "L" }, new[] { ParkSize.Small, ParkSize.Medium, ParkSize.Large }.Select(ParkLayer.Letter).ToArray());
            Assert.AreEqual((-250.0, 0.0), (layer.Spots[1].BadgeX, layer.Spots[1].BadgeY), "the badge halfway down its line");
        }

        [Test]
        public void PipesWithoutAParkFrame()
        {
            var layer = new ParkLayer(Block());
            Assert.AreEqual(3, layer.Spots.Count, "two parks and the halfpipe in none");
            var gp = layer.Spots[0].Frame;
            Assert.AreEqual((80.0, -40.0, 120.0, 500.0), (gp.MinX, gp.MinY, gp.MaxX, gp.MaxY), "its ground and its superpipe");
            var lone = layer.Spots[2];
            Assert.AreEqual((600.0, 700.0, 640.0, 900.0), (lone.Frame.MinX, lone.Frame.MinY, lone.Frame.MaxX, lone.Frame.MaxY));
            Assert.AreEqual(2, layer.Marks.Count(m => m.Kind == ParkMarkKind.Pipe));
            Assert.AreEqual(19, layer.Marks.First(m => m.Kind == ParkMarkKind.Pipe).Width);
        }

        [Test]
        public void DegenerateParkDoesNotThrow()
        {
            var b = new ParksBlock();
            b.Parks.Add(new Park { Name = "nothing" });
            b.Parks.Add(new Park { Name = "a point", Line = new[] { new[] { 3.0, 4, 5 } } });
            b.Pipes.Add(new ParkPipe { Name = "no line" });
            var layer = new ParkLayer(b);
            Assert.AreEqual(1, layer.Spots.Count);
            var s = layer.Spots[0];
            Assert.AreEqual((3.0, 4.0, 3.0, 4.0), (s.BadgeX, s.BadgeY, s.Frame.MaxX, s.Frame.MaxY));
        }

        [Test]
        public void StepWrapsBothWays()
        {
            var layer = new ParkLayer(Block());
            Assert.AreEqual(0, layer.Step(-1, 1));
            Assert.AreEqual(2, layer.Step(-1, -1));
            Assert.AreEqual(0, layer.Step(2, 1));
            Assert.AreEqual(2, layer.Step(0, -1));
        }

        [Test]
        public void NearestFindsTheFeatureUnderTheCursor()
        {
            var layer = new ParkLayer(Block());
            Assert.AreEqual(ParkMarkKind.Rail, layer.Nearest(109, 154, 3).Kind, "beside the rail's middle");
            Assert.AreEqual(ParkSize.Large, layer.Nearest(101, 441, 3).Size);
            Assert.IsNull(layer.Nearest(140, 441, 3), "too far");
            Assert.AreEqual("Superpipe", layer.Nearest(105, 0, 10).Pipe.Name, "by its line");
        }

        [Test]
        public void DetailFromHalfAPixelAMetre()
        {
            Assert.IsFalse(ParkLayer.Detail(0.49));
            Assert.IsTrue(ParkLayer.Detail(0.5));
        }

        [Test]
        public void HoverWords()
        {
            var layer = new ParkLayer(Block());
            Assert.AreEqual("<noparse>Large jump · Upper · Golden Peak Terrain Park</noparse>", MapText.ParkMark(layer.Marks[0], true));
            var rail = layer.Marks.Single(m => m.Kind == ParkMarkKind.Rail);
            Assert.AreEqual("<noparse>12 m down-flat-down rail · Small Features · Golden Peak Terrain Park</noparse>", MapText.ParkMark(rail, true));
            StringAssert.StartsWith("<noparse>39 ft down-flat-down rail", MapText.ParkMark(rail, false));
            var pipes = layer.Marks.Where(m => m.Kind == ParkMarkKind.Pipe).ToList();
            Assert.AreEqual("<noparse>Superpipe, 6.7 m walls · Golden Peak Terrain Park</noparse>", MapText.ParkMark(pipes[0], true));
            Assert.AreEqual("<noparse>Halfpipe</noparse>", MapText.ParkMark(pipes[1], true));
            StringAssert.Contains(" · P go to park · ", MapText.Help(false, 1, true));
            StringAssert.Contains(" · R1 L1 parks · ", MapText.Help(true, 1, true));
            StringAssert.DoesNotContain("park", MapText.Help(false, 1));
        }
    }
}
