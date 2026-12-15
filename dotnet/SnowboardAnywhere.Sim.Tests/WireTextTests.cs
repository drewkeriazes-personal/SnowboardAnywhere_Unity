using NUnit.Framework;

namespace SnowboardAnywhere.Sim.Tests
{
    /// <summary>Saved settings read through WireText: TS's names in any case, and a value this build doesn't know never throws.</summary>
    public class WireTextTests
    {
        [Test]
        public void AKnownNameReadsInAnyCase()
        {
            Assert.That(WireText.ParseOr("skifree", OutrunDifficulty.normal), Is.EqualTo(OutrunDifficulty.skifree));
            Assert.That(WireText.ParseOr("easy", PressMode.On), Is.EqualTo(PressMode.Easy));
            Assert.That(WireText.ParseOr("OFF", PressMode.On), Is.EqualTo(PressMode.Off));
        }

        [TestCase("insane")]
        [TestCase("")]
        [TestCase(null)]
        [TestCase("7")]
        [TestCase("1")] // a member's number is not its wire name
        [TestCase("-1")]
        [TestCase(" 1")] // Enum.TryParse trims and takes a sign
        [TestCase("+1")]
        [TestCase("   ")]
        public void AnUnknownValueFallsBack(string saved)
        {
            Assert.That(WireText.ParseOr(saved, OutrunDifficulty.normal), Is.EqualTo(OutrunDifficulty.normal));
            Assert.That(WireText.TryParse(saved, out OutrunDifficulty _), Is.False);
        }
    }
}
