using System.Linq;
using Newtonsoft.Json;
using NUnit.Framework;

namespace SnowboardAnywhere.Pack.Tests
{
    /// <summary>The pack's JSON files read into their typed classes: defaults, number shapes, and the keys TS type-checks.</summary>
    public class PackJsonTests
    {
        static PackMeta Meta(string more) => PackMeta.Parse("{\"zRange\": [0, 1]" + more + "}");

        [Test]
        public void NullKeepsTheDefault()
        {
            var m = Meta(", \"version\": null, \"terrain\": {\"fine\": null}, \"instances\": {\"cellsX\": null, \"treeCells\": null}, " +
                "\"cover\": {\"levels\": null}, \"lonlat\": null");
            Assert.That(m.Version, Is.EqualTo(0));
            Assert.That(m.Fine, Is.Null);
            Assert.That(m.Instances.CellsX, Is.EqualTo(0));
            Assert.That(m.Instances.TreeCells, Is.Null);
            Assert.That(m.Cover.Levels, Is.Empty, "levels null or absent read empty");
            Assert.That(Meta(", \"cover\": {}").Cover.Levels, Is.Empty);
            Assert.That(m.LonLat, Is.Null);
            var f = Features.Parse("{\"runs\": null, \"lifts\": [{\"name\": \"A\", \"stations\": null}], \"roads\": [{}]}");
            Assert.That(f.Runs, Is.Empty);
            Assert.That(f.Lifts.Single().Stations, Is.Empty);
            Assert.That(f.Lifts.Single().Towers, Is.Empty, "absent points read empty");
            Assert.That(f.Roads.Single().Points, Is.Empty);
        }

        [Test]
        public void AnIntWrittenAsAFloatTruncates()
        {
            var m = Meta(", \"terrain\": {\"fine\": {\"tileSize\": 512.0, \"tilesX\": 16.9, \"res\": 1}}, \"treeSpecies\": 3.0");
            Assert.That(m.Fine.TileSize, Is.EqualTo(512));
            Assert.That(m.Fine.TilesX, Is.EqualTo(16), "truncated, as (int) of the double");
            Assert.That(m.Fine.Res, Is.EqualTo(1.0));
            Assert.That(m.TreeSpecies, Is.EqualTo(3));
        }

        [Test]
        public void ADateStringStaysItsText()
        {
            Assert.That(Meta(", \"build\": \"2026-11-17T12:00:00Z\"").Build, Is.EqualTo("2026-11-17T12:00:00Z"));
            const string date = "2026-11-17T12:00:00Z";
            var g = Gateways("[{" + Good.Replace("\"text\": \"T\"", "\"text\": \"" + date + "\"") + "}]");
            Assert.That(g.Single().Text, Is.EqualTo(date), "a landmark's text read as a token is still a string, not a date");
        }

        [Test]
        public void NumericStringCoerces()
        {
            Assert.That(Meta(", \"terrain\": {\"fine\": {\"res\": \"2.5\", \"tileSize\": \"16\"}}").Fine.Res, Is.EqualTo(2.5));
            Assert.That(Meta(", \"terrain\": {\"fine\": {\"tileSize\": \"16\"}}").Fine.TileSize, Is.EqualTo(16));
        }

        [Test]
        public void WrongTypeFailsTheLoad()
        {
            Assert.Throws<JsonReaderException>(() => Meta(", \"terrain\": {\"fine\": {\"res\": \"fine\"}}"));
            Assert.Throws<JsonReaderException>(() => Meta(", \"terrain\": {\"fine\": {\"res\": [1]}}"));
            Assert.Throws<JsonSerializationException>(() => Meta(", \"lonlat\": \"-106, 39\""));
            var e = Assert.Throws<JsonSerializationException>(() => PackMeta.Parse("{}"));
            Assert.That(e.Message, Does.Contain("zRange"));
        }

        [Test]
        public void TreeSpeciesKeyIsPresentOrNot()
        {
            Assert.That(Meta("").HasTreeSpecies, Is.False);
            Assert.That(Meta(", \"treeSpecies\": 3").HasTreeSpecies, Is.True);
            Assert.That(Meta(", \"treeSpecies\": null").HasTreeSpecies, Is.True, "TS: only undefined is legacy");
        }

        [Test]
        public void UnparsedMetaReadsAsNoKeys()
        {
            var m = new PackMeta();
            Assert.That(m.Gateways, Is.Empty);
            Assert.That((m.Vegetation, m.LonLat, m.Sun), Is.EqualTo(((VegetationMeta)null, (double[])null, (SunMeta)null)));
            Assert.That((m.HasTreeline, m.HasTreeSpecies), Is.EqualTo((false, false)));
            var contract = PackContract.Load(TestContext.CurrentContext.TestDirectory);
            Assert.That(contract.TreelineOf(m), Is.EqualTo(contract.DefaultTreeline), "no treeline key: the contract's default");
        }

        [Test]
        public void SunAndVegetationRead()
        {
            var m = Meta(", \"sun\": {\"azimuth\": 160}, \"vegetation\": {\"region\": \"west\", \"treeSpecies\": {\"spruce\": 0.3, \"fir\": 0}}");
            Assert.That((m.SunAzimuth, m.SunElevation, m.Sun.Elevation), Is.EqualTo((160.0, 0.0, (double?)null)));
            Assert.That(m.Vegetation.Region, Is.EqualTo("west"));
            Assert.That(m.Vegetation.TreeSpecies.Keys, Is.EqualTo(new[] { "spruce", "fir" }), "in the file's order");
            Assert.That(m.Vegetation.FarTreeSpecies, Is.Null);
        }

        const string Good = "\"kind\": \"gateway\", \"name\": \"N\", \"text\": \"T\", \"x\": 1, \"y\": 2.5, \"heading\": 162, \"span\": 7.1, \"clearance\": 3.55";

        static Gateway[] Gateways(string list) => Meta(", \"landmarks\": " + list).Gateways.ToArray();

        [Test]
        public void GatewaysAreTheWellFormedLandmarks()
        {
            var g = Gateways("[{\"id\": \"g\", " + Good + ", \"sub\": [\"ELEV.\", \"11,250\"], \"source\": \"photo\", \"start\": true}]").Single();
            Assert.That((g.Id, g.Name, g.Text, g.Source, g.X, g.Y, g.Heading, g.Span, g.Clearance, g.Start),
                Is.EqualTo(("g", "N", "T", "photo", 1.0, 2.5, 162.0, 7.1, 3.55, true)));
            Assert.That(g.Sub, Is.EqualTo(new[] { "ELEV.", "11,250" }));
            Assert.That(Gateways("{\"a\": 1}"), Is.Empty, "not an array");
            Assert.That(Gateways("null"), Is.Empty);
            Assert.That(Meta("").Gateways, Is.Empty);
            Assert.That(Gateways("[5, \"x\", null, [1]]"), Is.Empty, "elements that are not objects");
            foreach (var bad in new[]
            {
                Good.Replace("\"gateway\"", "\"sign\""), Good.Replace("\"name\": \"N\"", "\"name\": 3"),
                Good.Replace("\"text\": \"T\"", "\"text\": null"), Good.Replace("\"x\": 1, ", ""),
                Good.Replace("\"y\": 2.5", "\"y\": \"2.5\""), Good.Replace("\"span\": 7.1", "\"span\": NaN"),
            })
                Assert.That(Gateways("[{" + bad + "}]"), Is.Empty, bad);
            var typed = Gateways("[5, {" + Good + ", \"sub\": \"ELEV.\", \"start\": \"yes\", \"id\": 4}, {" + Good + ", \"sub\": [1, \"a\"]}]");
            Assert.That(typed.Length, Is.EqualTo(2), "a bad sub, start or id keeps the gateway");
            Assert.That((typed[0].Sub, typed[0].Start, typed[0].Id), Is.EqualTo(((string[])null, false, (string)null)));
            Assert.That(typed[1].Sub, Is.EqualTo(new[] { null, "a" }));
        }

        [Test]
        public void FeaturesReadTheOsmIdAsJsPrintsIt()
        {
            var f = Features.Parse("{\"runs\": [{\"osmId\": 123456789012}, {\"osmId\": \"w42\"}, {\"osmId\": null}, {}, {\"osmId\": 1.5}, {\"osmId\": 5.0}]}");
            Assert.That(f.Runs.Select(r => r.OsmId), Is.EqualTo(new[] { "123456789012", "w42", null, null, "1.5", "5" }), "5.0 prints 5, as JS");
        }

        [Test]
        public void TreeLinesOfAnotherShapeReadNull()
        {
            Assert.That(BakedTreeLines.Parse("{\"lines\": []}"), Is.Null, "no version");
            Assert.That(BakedTreeLines.Parse("{\"version\": \"1\", \"lines\": []}"), Is.Null, "a version that is not a number");
            Assert.That(BakedTreeLines.Parse("{\"version\": 1}"), Is.Null, "no lines");
            Assert.That(BakedTreeLines.Parse("[1]"), Is.Null, "not an object");
            var t = BakedTreeLines.Parse("{\"version\": 1.0, \"step\": 3, \"lines\": [{}]}");
            Assert.That(t.Lines.Single().P, Is.Empty);
            Assert.That(t.Lines.Single().Open, Is.Null);
        }

        [Test]
        public void UnknownKeysAreIgnored()
        {
            var m = Meta(", \"buildStages\": [{\"stage\": \"dem\", \"s\": 1}], \"next\": {\"a\": [null, [1]]}, " +
                "\"terrain\": {\"fine\": {\"res\": 1, \"extra\": {}}}");
            Assert.That(m.Fine.Res, Is.EqualTo(1));
        }
    }
}
