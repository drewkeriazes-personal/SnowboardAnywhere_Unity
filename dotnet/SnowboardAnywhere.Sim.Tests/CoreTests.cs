using NUnit.Framework;

namespace SnowboardAnywhere.Sim.Tests
{
    /// <summary>U-20: the JS number helpers against values printed by the TS code in Node (mulberry32 is in HashVectorTests).</summary>
    public class CoreTests
    {
        [Test]
        public void JsMath()
        {
            Assert.That(DetMath.imul(0x7fffffff, 3), Is.EqualTo(2147483645));
            Assert.That(DetMath.imul(-5, 0x12345678), Is.EqualTo(-1527099480));
            Assert.That(DetMath.hypot(3e-5, 1.0000001), Is.EqualTo(1.0000001004499999));
            Assert.That(DetMath.hypot(0.1, 0.2, 0.3), Is.EqualTo(0.37416573867739417));
            Assert.That(DetMath.toInt32(4294967297.5), Is.EqualTo(1));
            Assert.That(DetMath.toInt32(-1.5), Is.EqualTo(-1));
            Assert.That(DetMath.round(-2.5), Is.EqualTo(-2));
            Assert.That(double.IsNegative(DetMath.round(-0.5)) && double.IsNegative(DetMath.round(-0.2)) && !double.IsNegative(DetMath.round(0.2))); // JS keeps -0
            Assert.That(DetMath.sign(-0.0), Is.EqualTo(0));
            Assert.That(double.IsNaN(DetMath.sign(double.NaN)));
        }
    }
}
