using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

namespace SnowboardAnywhere.Pack.Tests
{
    /// <summary>The game's own JSON: broken text is nothing, a wrong kind is the default, and text is JSON.stringify's</summary>
    public sealed class GameJsonTests
    {
        sealed class Kinds
        {
            public double Number { get; set; } = 1.5;
            public int Whole { get; set; } = 7;
            public bool Flag { get; set; } = true;
            public string Word { get; set; } = "w";
            public object WordOrNumber { get; set; } = "pack";
            public double[] Row { get; set; } = { 9 };
            public List<Kinds> Inner { get; set; } = new List<Kinds>();
        }

        [TestCase(null)]
        [TestCase("")]
        [TestCase("null")]
        [TestCase("{\"a\":1")]
        [TestCase("[1,2")]
        [TestCase("\"cut")]
        [TestCase("{\"a\":1} x")]
        [TestCase("{\"a\":1}{}")]
        [TestCase("not json")]
        public void NoJsonIsNull(string text) => Assert.That(GameJson.Parse(text), Is.Null);

        [Test]
        public void AMissingFileIsNull() =>
            Assert.That(GameJson.ReadFile<JObject>(Path.Combine(Path.GetTempPath(), "sba-no-such-file.json")), Is.Null);

        [Test]
        public void ADateStaysTheTextItIs()
        {
            const string saved = "{\"date\":\"2026-11-20T10:00:00.000Z\"}";
            Assert.That(GameJson.Str(((JObject)GameJson.Parse(saved))["date"]), Is.EqualTo("2026-11-20T10:00:00.000Z"));
            Assert.That(GameJson.Write(GameJson.Parse(saved)), Is.EqualTo(saved));
        }

        [TestCase("{\"Number\":\"2\",\"Whole\":true,\"Flag\":1,\"Word\":3,\"WordOrNumber\":false,\"Row\":\"x\",\"Inner\":5}")]
        [TestCase("{\"Number\":null,\"Whole\":null,\"Flag\":null,\"Word\":null,\"WordOrNumber\":null,\"Row\":null,\"Inner\":null}")]
        [TestCase("{\"Number\":[1],\"Whole\":{\"a\":1},\"Flag\":[],\"Word\":{},\"WordOrNumber\":[2],\"Row\":{},\"Inner\":{}}")]
        public void AnotherKindKeepsTheDefault(string text)
        {
            var k = GameJson.Read<Kinds>(text);
            Assert.That((k.Number, k.Whole, k.Flag, k.Word, k.WordOrNumber), Is.EqualTo((1.5, 7, true, "w", (object)"pack")));
            Assert.That(k.Row, Is.EqualTo(new[] { 9.0 }));
            Assert.That(k.Inner, Is.Empty);
        }

        [Test]
        public void ABrokenEntryIsLeftOutAndTheRestStay()
        {
            var k = GameJson.Read<Kinds>("{\"Row\":[1,\"2\",null,3],"
                + "\"Inner\":[{\"Whole\":2.9,\"Word\":4,\"Flag\":false}],\"Word\":\"after\"}");
            Assert.That(k.Row, Is.EqualTo(new[] { 1.0, 3 }), "and the saved list replaces the default one");
            Assert.That((k.Inner[0].Whole, k.Inner[0].Word, k.Inner[0].Flag), Is.EqualTo((2, "w", false)), "a count is cut toward zero");
            Assert.That(k.Word, Is.EqualTo("after"));
        }

        [Test]
        public void AWordOrANumber()
        {
            Assert.That(GameJson.Read<Kinds>("{\"WordOrNumber\":9}").WordOrNumber, Is.EqualTo(9.0).And.TypeOf<double>());
            Assert.That(GameJson.Read<Kinds>("{\"WordOrNumber\":\"now\"}").WordOrNumber, Is.EqualTo("now"));
        }

        [Test]
        public void AnotherShapeIsNull()
        {
            Assert.That(GameJson.Read<Kinds>("[1]"), Is.Null);
            Assert.That(GameJson.Read<Kinds>("5"), Is.Null);
            Assert.That(GameJson.Read<List<string>>("{\"a\":1}"), Is.Null);
        }

        [Test]
        public void AWholeNumberPastLongIsANumber() =>
            Assert.That(GameJson.Num(GameJson.Parse("123456789012345678901234")), Is.EqualTo(1.2345678901234568e23));

        [Test]
        public void WritesPlacesAwayFromZeroAndNoNaN()
        {
            Assert.That(GameJson.Write(new { a = 0.00006, b = -0.00006, c = 2.0, n = double.NaN, i = double.PositiveInfinity }, 4),
                Is.EqualTo("{\"a\":0.0001,\"b\":-0.0001,\"c\":2,\"n\":null,\"i\":null}"));
            Assert.That(GameJson.Write(new JObject { ["t"] = double.PositiveInfinity, ["s"] = "a\"\n\u00e9" }),
                Is.EqualTo("{\"t\":null,\"s\":\"a\\\"\\n\u00e9\"}"));
        }

        /// <summary>expected strings printed by Node (Number::toString)</summary>
        [TestCase(1e-5, "0.00001")]
        [TestCase(1e-6, "0.000001")]
        [TestCase(1e-7, "1e-7")]
        [TestCase(0.000001234, "0.000001234")]
        [TestCase(0.1, "0.1")]
        [TestCase(1.5, "1.5")]
        [TestCase(-2.25, "-2.25")]
        [TestCase(123456789.0, "123456789")]
        [TestCase(1e20, "100000000000000000000")]
        [TestCase(1e21, "1e+21")]
        [TestCase(1.5e21, "1.5e+21")]
        [TestCase(-1e-7, "-1e-7")]
        [TestCase(5e-324, "5e-324")]
        [TestCase(1.7976931348623157e308, "1.7976931348623157e+308")]
        [TestCase(0.30000000000000004, "0.30000000000000004")]
        [TestCase(100.0, "100")]
        [TestCase(1234.5678, "1234.5678")]
        [TestCase(-0.000015, "-0.000015")]
        [TestCase(2.5e-6, "0.0000025")]
        [TestCase(123e18, "123000000000000000000")]
        [TestCase(0.0, "0")]
        [TestCase(double.NaN, "null")]
        public void NumbersAsJsWritesThem(double v, string js)
        {
            Assert.That(GameJson.Number(v), Is.EqualTo(js));
            Assert.That(GameJson.Write(new[] { v }), Is.EqualTo("[" + js + "]"));
        }
    }
}
