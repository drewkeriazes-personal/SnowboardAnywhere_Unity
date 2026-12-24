using System.IO;
using NUnit.Framework;
using SnowboardAnywhere.Pack;

namespace SnowboardAnywhere.Pack.Tests
{
    /// <summary>features.json `parks` (MapPacker DATA-018) read from fixtures/pack/parks-features.json.</summary>
    public sealed class ParksTests
    {
        internal static string Fixture()
        {
            for (var d = new DirectoryInfo(TestContext.CurrentContext.TestDirectory); d != null; d = d.Parent)
            {
                string p = Path.Combine(d.FullName, "fixtures", "pack", "parks-features.json");
                if (File.Exists(p)) return File.ReadAllText(p);
            }
            throw new FileNotFoundException("no fixtures/pack/parks-features.json above the test directory");
        }

        [Test]
        public void AbsentReadsNull()
        {
            Assert.IsNull(Features.Parse("{\"runs\": []}").Parks);
        }

        [Test]
        public void ReadsParksFeaturesAndPipes()
        {
            var b = Features.Parse(Fixture()).Parks;
            Assert.AreEqual("2025-26", b.Season);
            Assert.AreEqual(2, b.Parks.Count);
            var gp = b.Parks[0];
            Assert.AreEqual(("Golden Peak Terrain Park", "191547027", ParkSize.Large, 40.0), (gp.Name, gp.OsmId, gp.Size, gp.Width));
            Assert.AreEqual(2, gp.Line.Length);
            Assert.AreEqual(4, gp.Outline.Length);
            Assert.AreEqual(new[] { "Upper", "Small Features" }, new[] { gp.Lines[0].Name, gp.Lines[1].Name });
            var jump = gp.Lines[0].Features[0];
            Assert.AreEqual((ParkFeatureType.Jump, ParkSize.Large, 100.0, 440.0, 180.0), (jump.Type, jump.Size, jump.X, jump.Y, jump.Heading));
            var rail = gp.Lines[1].Features[2];
            Assert.AreEqual((ParkFeatureType.Rail, JibKind.DownFlatDown, 12.0, -8.0), (rail.Type, rail.Kind, rail.Length, rail.Offset));
            Assert.AreEqual(JibKind.FlatDown, gp.Lines[1].Features[1].Kind);
            Assert.AreEqual(ParkSize.Unknown, b.Parks[1].Size, "an OSM snow park has no size");
            Assert.AreEqual(0, b.Parks[1].Lines.Count);
            Assert.AreEqual((6.7, 19.0), (b.Pipes[0].Wall, b.Pipes[0].Width));
            Assert.IsNull(b.Pipes[1].Park);
            Assert.IsNull(b.Pipes[1].Wall);
        }

        [Test]
        public void ARailsMakeAndAWidthAreReadAndMayBeMissingOrOdd()
        {
            var f = Features.Parse("{\"parks\": {\"parks\": [{\"lines\": [{\"features\": ["
                + "{\"type\": \"rail\", \"kind\": \"up-down\", \"shape\": \"flat-bar\", \"width\": 0.12},"
                + "{\"type\": \"box\", \"kind\": \"up-flat-down\"},"
                + "{\"type\": \"rail\", \"kind\": \"flat\", \"shape\": \"corkscrew\"}]}]}]}}").Parks.Parks[0].Lines[0].Features;
            Assert.AreEqual((JibKind.UpDown, RailShape.FlatBar, (double?)0.12), (f[0].Kind, f[0].Shape, f[0].Width));
            Assert.AreEqual((JibKind.UpFlatDown, RailShape.Unknown, (double?)null), (f[1].Kind, f[1].Shape, f[1].Width));
            Assert.AreEqual(RailShape.Unknown, f[2].Shape);
        }

        [Test]
        public void UnknownKindsReadUnknown()
        {
            var f = Features.Parse(Fixture()).Parks.Parks[0].Lines[1].Features[3];
            Assert.AreEqual(ParkFeatureType.Unknown, f.Type, "a type no pack writes yet");
            var odd = Features.Parse("{\"parks\": {\"parks\": [{\"size\": 3, \"lines\": [{\"features\": [{\"type\": \"jump\", \"size\": \"xl\", \"kind\": {\"a\": 1}}]}]}]}}");
            Assert.AreEqual(ParkSize.Unknown, odd.Parks.Parks[0].Size, "a number");
            var g = odd.Parks.Parks[0].Lines[0].Features[0];
            Assert.AreEqual((ParkFeatureType.Jump, ParkSize.Unknown, JibKind.Unknown), (g.Type, g.Size, g.Kind), "an unknown size, an object");
        }
    }
}
