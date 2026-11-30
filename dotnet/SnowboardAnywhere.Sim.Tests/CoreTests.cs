using NUnit.Framework;

namespace SnowboardAnywhere.Sim.Tests
{
    /// <summary>U-20's start: the JS number helpers and mulberry32 against values printed by the TS code in Node.</summary>
    public class CoreTests
    {
        [TestCase(1.0, new[] { 0.6270739405881613, 0.002735721180215478, 0.5274470399599522, 0.9810509674716741, 0.9683778982143849 }, 567894474u)]
        [TestCase(42.0, new[] { 0.6011037519201636, 0.44829055899754167, 0.8524657934904099, 0.6697340414393693, 0.17481389874592423 }, 567894515u)]
        [TestCase(4294967295.0, new[] { 0.8964226141106337, 0.189478256739676, 0.7156526781618595, 0.9440599093213677, 0.8452364315744489 }, 567894472u)]
        public void RngMatchesTs(double seed, double[] want, uint state)
        {
            var g = new Rng(seed);
            foreach (var w in want) Assert.That(g.next(), Is.EqualTo(w));
            Assert.That(typeof(Rng).GetField("s", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).GetValue(g), Is.EqualTo(state));
        }

        [Test]
        public void JsMath()
        {
            Assert.That(Js.imul(0x7fffffff, 3), Is.EqualTo(2147483645));
            Assert.That(Js.imul(-5, 0x12345678), Is.EqualTo(-1527099480));
            Assert.That(Js.hypot(3e-5, 1.0000001), Is.EqualTo(1.0000001004499999));
            Assert.That(Js.hypot(0.1, 0.2, 0.3), Is.EqualTo(0.37416573867739417));
            Assert.That(Js.toInt32(4294967297.5), Is.EqualTo(1));
            Assert.That(Js.toInt32(-1.5), Is.EqualTo(-1));
            Assert.That(Js.round(-2.5), Is.EqualTo(-2));
            Assert.That(double.IsNegative(Js.round(-0.5)) && double.IsNegative(Js.round(-0.2)) && !double.IsNegative(Js.round(0.2))); // JS keeps -0
            Assert.That(Js.sign(-0.0), Is.EqualTo(0));
            Assert.That(double.IsNaN(Js.sign(double.NaN)));
        }
    }
}
