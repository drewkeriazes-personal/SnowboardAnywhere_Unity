using System;
using System.IO;
using NUnit.Framework;

namespace SnowboardAnywhere.Pack.Tests
{
    /// <summary>A cover level's full pixels are there for the textures made from them, then go; what the game reads stays.</summary>
    public sealed class CoverPixelsTests
    {
        const int N = 4;
        string _dir;

        [SetUp]
        public void Folder()
        {
            _dir = Path.Combine(Path.GetTempPath(), "sba-cover-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_dir);
            byte[] cover = new byte[N * N * 4], stands = new byte[N * N * 4];
            for (int i = 0; i < N * N; i++)
            {
                (cover[i * 4], cover[i * 4 + 1], cover[i * 4 + 3]) = ((byte)(10 + i), 200, 255);
                (stands[i * 4], stands[i * 4 + 1], stands[i * 4 + 3]) = (90, (byte)(100 + i), 255);
            }
            File.WriteAllBytes(Path.Combine(_dir, "cover.png"), TestPng.Make(N, N, 6, 4, cover));
            File.WriteAllBytes(Path.Combine(_dir, "stands.png"), TestPng.Make(N, N, 6, 4, stands));
        }

        [TearDown] public void Clean() => Directory.Delete(_dir, true);

        CoverSet Set(bool crowns = true) => new CoverSet(_dir, new CoverMeta
        {
            HeightMax = 40,
            Levels = new[] { new CoverLevelMeta { File = "cover.png", Stands = "stands.png", Crowns = crowns, Res = 4, W = N, H = N } },
        });

        [Test]
        public void ThePixelsGoWithTheLastHolderAndTheSharesStay()
        {
            var set = Set();
            var level = set.Levels[0];
            set.HoldPixels();
            set.HoldPixels();
            set.LoadAll();
            double[] before = new double[4], after = new double[4];
            set.Sample(8, 8, before);
            set.ReleasePixels();
            Assert.IsNotNull(level.Pixels, "the trees' texture is still to be made");
            set.ReleasePixels();
            Assert.IsNull(level.Pixels);
            Assert.IsNull(level.StandsPixels);
            Assert.True(level.Loaded && level.HasTrees);
            Assert.AreEqual((100, 100 + N * N - 1), (level.Shares[0], level.Shares[N * N - 1]), "the drawn trees' share");
            set.Sample(8, 8, after);
            CollectionAssert.AreEqual(before, after);
        }

        [Test]
        public void ALateLoaderDoesNotBringThePixelsBackButANewHolderDoes()
        {
            var set = Set();
            set.HoldPixels();
            set.LoadAll();
            set.ReleasePixels();
            set.LoadAll(); // the tree lines ask on their first gated read
            Assert.IsNull(set.Levels[0].Pixels);
            set.HoldPixels(); // the forest is made again on the same pack
            set.LoadAll();
            Assert.IsNotNull(set.Levels[0].Pixels);
            Assert.IsNotNull(set.Levels[0].StandsPixels);
        }

        [Test]
        public void WithoutCrownsTheShareIsTheForests()
        {
            var set = Set(crowns: false);
            set.LoadAll();
            Assert.False(set.Levels[0].HasTrees);
            Assert.AreEqual((10, 10 + N * N - 1), (set.Levels[0].Shares[0], set.Levels[0].Shares[N * N - 1]));
        }
    }
}
