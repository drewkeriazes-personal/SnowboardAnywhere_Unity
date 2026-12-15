using System;
using NUnit.Framework;
using SnowboardAnywhere.Game.World;

namespace SnowboardAnywhere.Trees.Tests
{
    /// <summary>
    /// <see cref="UnityMath.FloatToHalf"/>, which every tree's height and crown go to the GPU through. Unity's EditMode
    /// FloatToHalfTests sweeps it against Mathf.FloatToHalf; here it is checked against System.Half (nearest, ties to
    /// even) off the ties, and against the bits Mathf gave for the ties and the specials.
    /// </summary>
    public class FloatToHalfTests
    {
        static float Bits(uint b) => BitConverter.Int32BitsToSingle((int)b);
        static ushort Net(float v) => (ushort)BitConverter.HalfToInt16Bits((Half)v);
        static double Value(ushort h) => (double)BitConverter.Int16BitsToHalf((short)h);

        [Test]
        public void OffTheTiesItIsTheNearestHalf()
        {
            var rng = new Random(739);
            var buf = new byte[4];
            int ties = 0;
            for (int i = 0; i < 2000000; i++)
            {
                float v;
                if (i < 0x7C00 * 8)
                {
                    // every finite half, the midpoint to the next and a float either side of it
                    ushort h = (ushort)(i / 8);
                    double a = Value(h), b = Value((ushort)(h + 1));
                    uint mid = (uint)BitConverter.SingleToInt32Bits((float)((a + b) / 2));
                    v = (i & 3) == 0 ? (float)a : Bits(mid + (uint)(i & 3) - 2);
                    if ((i & 4) != 0) v = -v;
                }
                else { rng.NextBytes(buf); v = BitConverter.ToSingle(buf, 0); }
                if (float.IsNaN(v)) continue;
                ushort ours = UnityMath.FloatToHalf(v), net = Net(v);
                if (ours == net) continue;
                ties++;
                double lo = Value(net), hi = Value(ours);
                Assert.That((double)v, Is.EqualTo((lo + hi) / 2), $"0x{BitConverter.SingleToInt32Bits(v):X8} is not a tie");
                Assert.That(Math.Abs(hi), Is.GreaterThan(Math.Abs(lo)), $"0x{BitConverter.SingleToInt32Bits(v):X8}: a tie goes away from zero");
            }
            Assert.That(ties, Is.GreaterThan(1000), "the ties were reached");
        }

        /// <summary>what Mathf.FloatToHalf gave on Unity 6000.3.29f1 (the EditMode sweep checks every one of these)</summary>
        [TestCase(0x00000000u, (ushort)0x0000, TestName = "zero")]
        [TestCase(0x80000000u, (ushort)0x8000, TestName = "minus zero")]
        [TestCase(0x3F800000u, (ushort)0x3C00, TestName = "one")]
        [TestCase(0x3F801000u, (ushort)0x3C01, TestName = "a tie above one goes up")]
        [TestCase(0x3F803000u, (ushort)0x3C02, TestName = "a tie with an odd half below goes up")]
        [TestCase(0xBF801000u, (ushort)0xBC01, TestName = "a negative tie goes down")]
        [TestCase(0x477FE000u, (ushort)0x7BFF, TestName = "65504, the largest half")]
        [TestCase(0x477FEFFFu, (ushort)0x7BFF, TestName = "just under the midpoint past it")]
        [TestCase(0x477FF000u, (ushort)0x7C00, TestName = "65520 is infinity")]
        [TestCase(0x7F7FFFFFu, (ushort)0x7C00, TestName = "the largest float")]
        [TestCase(0x7F800000u, (ushort)0x7C00, TestName = "infinity")]
        [TestCase(0xFF800000u, (ushort)0xFC00, TestName = "minus infinity")]
        [TestCase(0x7FC00000u, (ushort)0x7F00, TestName = "quiet NaN")]
        [TestCase(0xFFC00000u, (ushort)0xFF00, TestName = "minus quiet NaN")]
        [TestCase(0x7F800001u, (ushort)0x7F00, TestName = "NaN with a payload under the half's")]
        [TestCase(0x7F802000u, (ushort)0x7F01, TestName = "NaN with the half's lowest payload bit")]
        [TestCase(0x7FBFFFFFu, (ushort)0x7FFF, TestName = "NaN with every payload bit")]
        [TestCase(0x38800000u, (ushort)0x0400, TestName = "the smallest normal half")]
        [TestCase(0x387FE000u, (ushort)0x0400, TestName = "a subnormal tie that carries into it")]
        [TestCase(0x33800000u, (ushort)0x0001, TestName = "the smallest subnormal half")]
        [TestCase(0x33000000u, (ushort)0x0001, TestName = "half of it, a tie, goes up")]
        [TestCase(0x32FFFFFFu, (ushort)0x0000, TestName = "under that is zero")]
        [TestCase(0x00000001u, (ushort)0x0000, TestName = "a float subnormal")]
        public void TheBitsMathfGives(uint f, ushort h) => Assert.That(UnityMath.FloatToHalf(Bits(f)), Is.EqualTo(h));
    }
}
