using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;

namespace SnowboardAnywhere.Game.Trees.Tests
{
    /// <summary>
    /// The tree shade map's pass on the GPU (TreeShade, Resources/TreeShade.shader): a tree's shadow lands away from the sun,
    /// north up as the terrain reads it, and where shadows overlap the darker one wins.
    /// </summary>
    public sealed class TreeShadeGpuTests
    {
        const int Size = 2048; // the game's: 0.5 m texels on the 512 m layer, finer than a 20 m spruce's shadow

        static float[] Tree(float x, float y, float h, float crown, int species) =>
            new float[] { x, y, h, crown, species, 0, 0, 0 };

        /// <summary>layer 0 drawn with the sun 30 degrees up from the pack direction <paramref name="sunFrom"/>, read back</summary>
        static byte[] Draw(Vector2 sunFrom, params float[][] trees)
        {
            if (!SystemInfo.supportsComputeShaders) Assert.Ignore("no structured buffers (batchmode -nographics?)");
            var shade = new TreeShade(Size, Resources.Load<Shader>("TreeShade"));
            try
            {
                var all = new float[trees.Length * TreeShadeLayers.Floats];
                for (int i = 0; i < trees.Length; i++) trees[i].CopyTo(all, i * TreeShadeLayers.Floats);
                shade.Add((0, 0), -500, -500, 1000, all);
                var d = sunFrom.normalized * Mathf.Cos(30 * Mathf.Deg2Rad);
                shade.Update(0, 0, new Vector3(d.x, d.y, 0.5f));
                Assert.IsTrue(shade.Layers.Layers[0].Drawn, "the first tick draws the finest layer");
                var req = AsyncGPUReadback.Request(shade.Target, 0, 0, Size, 0, Size, 0, 1);
                req.WaitForCompletion();
                Assert.IsFalse(req.hasError, "readback");
                return req.GetData<byte>(0).ToArray();
            }
            finally { shade.Dispose(); }
        }

        /// <summary>the texel under pack (x, y) m, as the terrain reads layer 0 centred on the origin: v = 0.5 + y / 1024</summary>
        static int At(byte[] map, float x, float y)
        {
            int i = Mathf.FloorToInt((x / 1024f + 0.5f) * Size), j = Mathf.FloorToInt((y / 1024f + 0.5f) * Size);
            return map[j * Size + i];
        }

        [Test]
        public void TheShadowFallsAwayFromTheSun()
        {
            // a 20 m spruce, the sun from the south: its shadow runs about 35 m north of the trunk
            var map = Draw(new Vector2(0, -1), Tree(0, 0, 20, 3, 0));
            Assert.Greater(At(map, 0, 20), 200, "north of the trunk, in the shadow");
            Assert.Less(At(map, 0, -20), 10, "south, toward the sun: lit");
            Assert.Less(At(map, 0, 60), 10, "past the tip: lit");
            map = Draw(new Vector2(1, 0), Tree(0, 0, 20, 3, 0));
            Assert.Greater(At(map, -20, 0), 200, "the sun from the east: west of the trunk");
            Assert.Less(At(map, 20, 0), 10, "and east of it lit");
        }

        [Test]
        public void TheDarkerShadowWins()
        {
            // a bare aspen (0.35 of the sun) alone, then under a spruce's shadow
            int aspen = At(Draw(new Vector2(0, -1), Tree(0, 0, 20, 3, 1)), 0, 24);
            Assert.That(aspen, Is.InRange(70, 110), "an aspen takes about 0.35 of the sun");
            int both = At(Draw(new Vector2(0, -1), Tree(0, 0, 20, 3, 1), Tree(0, 0, 20, 3, 0)), 0, 24);
            Assert.Greater(both, 200, "the spruce's darker shadow, not the sum or the last drawn");
        }
    }
}
