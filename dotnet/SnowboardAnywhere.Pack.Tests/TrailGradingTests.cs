using System;
using NUnit.Framework;

namespace SnowboardAnywhere.Pack.Tests
{
    /// <summary>how a resort's country marks its runs: the pack's word, else where it lies</summary>
    public sealed class TrailGradingTests
    {
        static TrailGrading Of(string keys) => PackMeta.Parse("{\"zRange\": [0, 1]" + keys + "}").Grading;

        [TestCase("north_america", TrailGrading.NorthAmerica)]
        [TestCase("europe", TrailGrading.Europe)]
        [TestCase("japan", TrailGrading.Japan)]
        public void ThePacksWordGoesFirst(string word, TrailGrading grading) =>
            Assert.That(Of($", \"grading\": \"{word}\", \"lonlat\": [6.87, 45.92]"), Is.EqualTo(grading));

        [TestCase(6.87, 45.92, TrailGrading.Europe, TestName = "Chamonix")]
        [TestCase(-19.5, 65.6, TrailGrading.Europe, TestName = "Iceland")]
        [TestCase(140.69, 42.86, TrailGrading.Japan, TestName = "Niseko")]
        [TestCase(128.68, 37.65, TrailGrading.NorthAmerica, TestName = "Korea's Yongpyong")]
        [TestCase(-106.36, 39.61, TrailGrading.NorthAmerica, TestName = "Vail")]
        [TestCase(168.74, -45.05, TrailGrading.NorthAmerica, TestName = "New Zealand's Coronet Peak")]
        public void APackWithNoWordOrOneItDoesNotKnowGoesByItsPlace(double lon, double lat, TrailGrading grading)
        {
            string place = FormattableString.Invariant($", \"lonlat\": [{lon}, {lat}]");
            Assert.That((Of(place), Of(place + ", \"grading\": \"moon\"")), Is.EqualTo((grading, grading)));
        }

        [Test]
        public void WithNoPlaceEitherItIsNorthAmericas() => Assert.That(Of(""), Is.EqualTo(TrailGrading.NorthAmerica));
    }
}
