using System;
using System.Runtime.InteropServices;
using NUnit.Framework;
using SnowboardAnywhere.Game.Trees;
using SnowboardAnywhere.Game.World;

namespace SnowboardAnywhere.Trees.Tests
{
    /// <summary>
    /// The 28-byte instance every tree, rock and shrub goes to the GPU as, read back the way Shaders/TreeKit.hlsl's
    /// UnpackTree reads it: a slip here corrupts every tree drawn.
    /// </summary>
    public class TreeGpuTests
    {
        static float Half(uint bits) => (float)BitConverter.Int16BitsToHalf((short)(ushort)bits);

        static TreeCell Cell() => new TreeCell
        {
            // x, y, z, height, radius, kind: two trees
            Records = new float[] { 120.5f, -340.25f, 2210.75f, 18.3f, 0, 0, -50, 60, 1900, 31.7f, 0, 0 },
            Crown = new[] { 2.4f, 4.1f }, Lone = new[] { false, true },
            Yaw = new[] { 1.1f, -2.9f },
            Species = new byte[] { 3, 9 },
            Variant = new byte[] { 1, 3 },
            Thin = new[] { 0.3f, 0.999f },
            Grow = new[] { 0.5f, 12f },
            Tint = new[] { 0.85f, 1.0f, 1.15f, 0.9f, 0.95f, 1.05f },
            Trim = new[] { 0.4f, 0.2f, 1.5f, 0, 0, 0 },
            Lean = new[] { 0.7f, 0.12f, 0, 0 },
        };

        [Test]
        public void TheLayoutIs28BytesInShaderOrder()
        {
            Assert.That(Marshal.SizeOf<TreeGpu>(), Is.EqualTo(TreeGpu.Stride).And.EqualTo(28));
            Assert.That((int)Marshal.OffsetOf<TreeGpu>(nameof(TreeGpu.Pos)), Is.EqualTo(0));
            Assert.That((int)Marshal.OffsetOf<TreeGpu>(nameof(TreeGpu.Hr)), Is.EqualTo(12));
            Assert.That((int)Marshal.OffsetOf<TreeGpu>(nameof(TreeGpu.Bits)), Is.EqualTo(16));
            Assert.That((int)Marshal.OffsetOf<TreeGpu>(nameof(TreeGpu.Tint)), Is.EqualTo(20));
            Assert.That((int)Marshal.OffsetOf<TreeGpu>(nameof(TreeGpu.Trim)), Is.EqualTo(24));
            Assert.That((int)Marshal.OffsetOf<Float3>(nameof(Float3.Y)), Is.EqualTo(4), "x, y, z as the shader's float3");
        }

        [Test]
        public void StageDecodesAsTheShaderUnpacksIt()
        {
            var c = Cell();
            var g = TreeGpu.Stage(c);
            Assert.That(g, Has.Length.EqualTo(2));
            for (int i = 0; i < 2; i++)
            {
                var t = g[i];
                int o = i * 6;
                Assert.That(t.Pos, Is.EqualTo(WorldFrame.Point(c.Records[o], c.Records[o + 1], c.Records[o + 2] - 0.3)), "sunk 0.3 m, Unity's axes");
                Assert.That(Half(t.Hr & 0xFFFF), Is.EqualTo(c.Records[o + 3]).Within(c.Records[o + 3] / 1024), "height");
                Assert.That(Half(t.Hr >> 16 & 0x7FFF), Is.EqualTo(c.Crown[i]).Within(c.Crown[i] / 1024), "crown");
                Assert.That(t.Hr >> 31 != 0, Is.EqualTo(c.Lone[i]), "alone, in the crown's sign");
                double turns = -c.Yaw[i] / (2 * Math.PI);
                Assert.That((t.Bits & 1023) / 1024.0, Is.EqualTo(turns - Math.Floor(turns)).Within(0.5 / 1024), "yaw, flipped to Unity's z");
                Assert.That((t.Bits >> 10) & 15, Is.EqualTo(c.Species[i]));
                Assert.That((t.Bits >> 14) & 3, Is.EqualTo(c.Variant[i]));
                Assert.That(((t.Bits >> 16) & 255) / 256.0, Is.EqualTo(c.Thin[i]).Within(1 / 256.0), "thinning draw");
                Assert.That((t.Bits >> 24) / 16.0, Is.EqualTo(c.Grow[i]).Within(1 / 32.0), "crown growth");
                for (int k = 0; k < 3; k++)
                    Assert.That(0.85 + 0.3 / 255 * ((t.Tint >> (8 * k)) & 255), Is.EqualTo(c.Tint[i * 3 + k]).Within(0.3 / 510 + 1e-6), $"tint {k}");
                var trim = new float[4];
                TrimLean.StageTrim(c.Trim, c.Lean, i, c.Yaw[i], trim, 0);
                Assert.That((t.Trim & 255) * (3.0 / 255), Is.EqualTo(trim[0]).Within(1.5 / 255), "trim t + 2 bare");
                Assert.That(((t.Trim >> 8) & 255) * (2.55 / 255), Is.EqualTo(trim[1]).Within(1.275 / 255), "trim hs");
                Assert.That(((int)((t.Trim >> 16) & 255) - 128) * 0.02, Is.EqualTo(trim[2]).Within(0.01), "lean x");
                Assert.That(((int)(t.Trim >> 24) - 128) * 0.02, Is.EqualTo(-trim[3]).Within(0.01), "lean z, flipped");
            }
            Assert.That(g[1].Bits >> 16 & 255, Is.EqualTo(255), "a thinning draw near 1 stays in its byte");
        }

        /// <summary>
        /// A generated stem carries its handover draw in the tint's top byte (TreeKit.hlsl's t.stem); a detected crown and a
        /// hand-placed tree carry 0 there, so the shaders never hand them over
        /// </summary>
        [Test]
        public void StemsCarryTheirHandoverDrawAndCrownsNone()
        {
            var c = Cell();
            c.CrownCount = 1;
            var g = TreeGpu.Stage(c);
            Assert.That(g[0].Tint >> 24, Is.EqualTo(0), "the detected crown");
            uint stem = g[1].Tint >> 24;
            Assert.That(stem, Is.InRange(1, 255), "the stem");
            double want = TreeSpecies.Hash01(c.Records[6], c.Records[7], 41);
            Assert.That((stem - 0.5) / 255, Is.EqualTo(want).Within(0.5 / 255), "the centre of its draw's step");
            Assert.That(g[1].Tint & 0xFFFFFF, Is.EqualTo(TreeGpu.Stage(Cell())[1].Tint & 0xFFFFFF), "the tint itself unchanged");
            Assert.That(TreeGpu.Single(0, 0, 0, 10, 2, 0, 3, 1).Tint >> 24, Is.EqualTo(0), "a hand-placed tree");
        }

        /// <summary>every stem of a stand has a draw in 1..255, spread evenly, so the share kept is the handover's</summary>
        [Test]
        public void StemDrawsSpreadEvenly()
        {
            const int n = 20000;
            var rec = new float[n * 6];
            for (int i = 0; i < n; i++) { rec[i * 6] = i % 200 * 3.7f; rec[i * 6 + 1] = i / 200 * 4.1f; rec[i * 6 + 3] = 10; }
            var c = new TreeCell
            {
                Records = rec, Crown = new float[n], Lone = new bool[n], Yaw = new float[n], Species = new byte[n], Variant = new byte[n],
                Thin = new float[n], Grow = new float[n], Tint = new float[n * 3], Trim = new float[n * 3], Lean = new float[n * 2],
            };
            double sum = 0;
            foreach (var t in TreeGpu.Stage(c))
            {
                uint b = t.Tint >> 24;
                Assert.That(b, Is.InRange(1, 255));
                sum += (b - 0.5) / 255;
            }
            Assert.That(sum / n, Is.EqualTo(0.5).Within(0.01), "the mean draw");
        }

        [Test]
        public void AStagedCellKeepsWhatTheRiderTouches()
        {
            TreeCell c = Cell(), whole = Cell();
            c.DropDrawn();
            Assert.That(new object[] { c.Yaw, c.Tint, c.Thin, c.Grow, c.Variant }, Is.All.Null, "the instances have them");
            Assert.That((c.Records, c.Crown, c.Species), Is.EqualTo((whole.Records, whole.Crown, whole.Species)));
            Assert.That((c.Trim, c.Lean), Is.EqualTo((whole.Trim, whole.Lean)));
            Assert.That(c.Count, Is.EqualTo(2));
        }

        [Test]
        public void ExtraCarriesTheKitInTheThinningByte()
        {
            var pos = new Float3(1.5f, -2.25f, 3);
            var t = TreeGpu.Extra(pos, 0.8, 1.6, 1.25, 6, 21, 0x00ABCDEF, 0x12345678);
            Assert.That(t.Pos, Is.EqualTo(pos));
            Assert.That(Half(t.Hr & 0xFFFF), Is.EqualTo(0.8f).Within(0.001));
            Assert.That(Half(t.Hr >> 16), Is.EqualTo(1.6f).Within(0.002));
            Assert.That(t.Bits & 1023, Is.EqualTo(256), "a quarter turn past a whole one");
            Assert.That((t.Bits >> 10) & 15, Is.EqualTo(15), "TREE_EXTRA_SPECIES");
            Assert.That((t.Bits >> 14) & 3, Is.EqualTo(2), "the variant's low 2 bits");
            Assert.That(t.Bits >> 16, Is.EqualTo(21), "the kit's mesh");
            Assert.That((t.Tint, t.Trim), Is.EqualTo((0x00ABCDEFu, 0x12345678u)), "the kit's own");
        }
    }
}
