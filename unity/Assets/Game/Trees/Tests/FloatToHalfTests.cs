using System;
using System.Collections.Generic;
using NUnit.Framework;
using SnowboardAnywhere.Game.World;
using UnityEngine;

namespace SnowboardAnywhere.Game.Trees.Tests
{
    /// <summary>
    /// <see cref="UnityMath.FloatToHalf"/> gives Mathf.FloatToHalf's bits, which every tree's height and crown ride to the
    /// GPU in (TreeGpu.Hr): every half, the midpoint to the next one and a float either side of it, both signs, the
    /// specials, and a million seeded floats.
    /// </summary>
    public sealed class FloatToHalfTests
    {
        static float Bits(uint b) => BitConverter.Int32BitsToSingle((int)b);

        /// <summary>the specials and the ties dotnet's FloatToHalfTests pins to these bits, and the NaN payloads</summary>
        static readonly uint[] Specials =
        {
            0x00000000u, 0x3F800000u, 0x3F801000u, 0x3F803000u, 0x477FE000u, 0x477FEFFFu, 0x477FF000u, 0x7F7FFFFFu, 0x7F800000u,
            0x38800000u, 0x387FE000u, 0x33800000u, 0x33000000u, 0x32FFFFFFu, 0x00000001u, 0x007FFFFFu,
            0x7F800001u, 0x7F801FFFu, 0x7F802000u, 0x7FA00000u, 0x7FBFFFFFu, 0x7FC00000u, 0x7FC00001u, 0x7FE00000u, 0x7FFFFFFFu,
        };

        static IEnumerable<float> Sweep()
        {
            for (uint h = 0; h < 0x7C00u; h++)
            {
                float a = Mathf.HalfToFloat((ushort)h), b = Mathf.HalfToFloat((ushort)(h + 1));
                uint mid = (uint)BitConverter.SingleToInt32Bits((float)(((double)a + b) / 2));
                foreach (float v in new[] { a, Bits(mid - 1), Bits(mid), Bits(mid + 1) }) { yield return v; yield return -v; }
            }
            foreach (uint b in Specials)
            {
                yield return Bits(b);
                yield return Bits(b | 0x80000000u);
            }
            var rng = new System.Random(739);
            var buf = new byte[4];
            for (int i = 0; i < 1000000; i++) { rng.NextBytes(buf); yield return BitConverter.ToSingle(buf, 0); }
        }

        [Test]
        public void EveryHalfItsMidpointsAndTheSpecialsMatchMathf()
        {
            var wrong = new List<string>();
            int n = 0;
            foreach (float v in Sweep())
            {
                n++;
                ushort want = Mathf.FloatToHalf(v), got = UnityMath.FloatToHalf(v);
                if (want != got && wrong.Count < 20) wrong.Add($"0x{BitConverter.SingleToInt32Bits(v):X8} ({v:R}): Mathf 0x{want:X4}, ours 0x{got:X4}");
            }
            Assert.That(wrong, Is.Empty, $"of {n} floats");
        }
    }
}
