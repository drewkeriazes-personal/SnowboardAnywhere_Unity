using NUnit.Framework;
using SnowboardAnywhere.Game.Sky;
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

        /// <summary>layer 0 drawn with the sun 30 degrees up (or <c>sunUp</c>, its sine) from <paramref name="sunFrom"/> (pack), read back</summary>
        static byte[] Draw(Vector2 sunFrom, params float[][] trees) => Draw(sunFrom, 0.5f, trees);

        static byte[] Draw(Vector2 sunFrom, float sunUp, params float[][] trees)
        {
            if (!SystemInfo.supportsComputeShaders) Assert.Ignore("no structured buffers (batchmode -nographics?)");
            var shade = new TreeShade(Size, Resources.Load<Shader>("TreeShade"));
            try
            {
                var all = new float[trees.Length * TreeShadeLayers.Floats];
                for (int i = 0; i < trees.Length; i++) trees[i].CopyTo(all, i * TreeShadeLayers.Floats);
                shade.Add((0, 0), -500, -500, 1000, all);
                var d = sunFrom.normalized * Mathf.Sqrt(1 - sunUp * sunUp);
                shade.Update(0, 0, new Vector3(d.x, d.y, sunUp));
                Assert.IsTrue(shade.Layers.Layers[0].Drawn, "the first tick draws the finest layer");
                var req = AsyncGPUReadback.Request(shade.Target, 0, 0, Size, 0, Size, 0, 1);
                req.WaitForCompletion();
                Assert.IsFalse(req.hasError, "readback");
                return req.GetData<byte>(0).ToArray();
            }
            finally { shade.Dispose(); }
        }

        /// <summary>
        /// the texel under pack (x, y) m, as the terrain reads layer 0 centred on the origin: v = 0.5 + y / 1024. Channel 0 is the
        /// sun's shadow, 1 the root of the sky the crown hides
        /// </summary>
        static int At(byte[] map, float x, float y, int channel = 0)
        {
            int i = Mathf.FloorToInt((x / 1024f + 0.5f) * Size), j = Mathf.FloorToInt((y / 1024f + 0.5f) * Size);
            return map[(j * Size + i) * 2 + channel];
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

        [Test]
        public void TheSkyShadeIsTheModelsRoundEveryTreeWithTheSunUpOrDown()
        {
            const float High = 20, Crown = 3; // a spruce, its crown from 2 % of its height
            double bottom = TreeSpecies.All[0].CrownBase * High;
            foreach (float sunUp in new[] { 0.5f, 0f })
            {
                var map = Draw(new Vector2(0, -1), sunUp, Tree(0, 0, High, Crown, 0));
                foreach (float at in new[] { 1.25f, 4.25f, 5.75f })
                {
                    double share = SkyShade.CrownDark * SkyShade.Tree(new Vector2(at, 0.25f).magnitude, Crown, bottom, High);
                    foreach (var (x, y) in new[] { (at, 0.25f), (-at, 0.25f), (0.25f, at), (0.25f, -at) })
                        Assert.AreEqual(share, System.Math.Pow(At(map, x, y, 1) / 255.0, 2), 0.02, $"{x}, {y} with the sun at {sunUp}");
                }
                Assert.AreEqual(0, At(map, 0, 13, 1), "nothing past its reach");
                if (sunUp == 0) Assert.AreEqual(0, At(map, 0, 20), "and no shadow without a sun");
            }
            var north = Draw(new Vector2(0, -1), 0, Tree(0, 40, High, Crown, 0));
            Assert.Greater(At(north, 0, 40, 1), 100, "north up, as the terrain reads it");
            Assert.AreEqual(0, At(north, 0, -40, 1));
        }

        [Test]
        public void ABareCrownHidesLessSkyAndAStandNoMoreThanItsDarkest()
        {
            int spruce = At(Draw(Vector2.up, Tree(0, 0, 20, 3, 0)), 1, 1, 1), aspen = At(Draw(Vector2.up, Tree(0, 0, 20, 3, 1)), 1, 1, 1);
            Assert.That(aspen, Is.InRange(1, spruce / 2), "a bare aspen, its crown high up");
            int both = At(Draw(Vector2.up, Tree(0, 0, 20, 3, 0), Tree(0.5f, 0, 20, 3, 1)), 1, 1, 1);
            Assert.AreEqual(spruce, both, 1, "the darkest, not the sum");
        }
    }
}
