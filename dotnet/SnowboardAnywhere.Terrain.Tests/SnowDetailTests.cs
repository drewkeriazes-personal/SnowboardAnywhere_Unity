using System;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Game.Terrain;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Terrain.Tests
{
    /// <summary>the snow's close-up relief maps, and the ice drawn against the ice ridden</summary>
    public class SnowDetailTests
    {
        const int N = SnowDetail.Size;

        static double At(byte[] t, int x, int y, int c) => (t[((y & N - 1) * N + (x & N - 1)) * 4 + c] - 128) / 127.0;

        [Test]
        public void EachMapTilesAndLiesLevel([Values] SnowDetail.Layer layer)
        {
            var t = SnowDetail.Make(layer);
            var column = new double[N]; // the mean step from each column to the next, the last over the tile's edge
            double meanX = 0, meanY = 0, spread = 0;
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    column[x] += Math.Abs(At(t, x + 1, y, 2) - At(t, x, y, 2)) / N;
                    meanX += At(t, x, y, 0) / (N * N);
                    meanY += At(t, x, y, 1) / (N * N);
                    spread += Math.Abs(At(t, x, y, 0)) / (N * N);
                }
            Assert.That(column[N - 1], Is.LessThan(1.1 * column[..(N - 1)].Max()), "no step where the tile meets itself");
            Assert.That(Math.Abs(meanX) + Math.Abs(meanY), Is.LessThan(0.02), "a mip of the whole tile is flat snow");
            Assert.That(spread, Is.GreaterThan(0.1), "it has relief");
        }

        [Test]
        public void TheIceDrawnIsTheIceRidden()
        {
            var rng = new Random(5);
            var s = new SnowState();
            int icy = 0;
            for (int i = 0; i < 4000; i++)
            {
                var w = new SnowWorld
                {
                    hour = 7 + 10 * rng.NextDouble(), storm = i % 5 == 0 ? rng.NextDouble() : 0,
                    newSnow = i % 3 == 0 ? rng.NextDouble() : 0,
                    day = (SnowDay)(i % 3), zLow = 2475, zHigh = 3500,
                };
                double east = rng.NextDouble() - 0.5, north = rng.NextDouble() - 0.5, z = 2400 + 1200 * rng.NextDouble();
                var ground = new SurfaceInfo { Groomed = i % 2 == 0 ? rng.NextDouble() : 0, Canopy = i % 4 == 0 ? rng.NextDouble() : 0,
                    Stand = i % 7 < 3 ? rng.NextDouble() : 0 };
                SnowConditions.snowAt(ground, new[] { east, north, Math.Sqrt(1 - east * east - north * north) }, z, w, s);
                Assert.That(new SnowIce(w).Share(z, east, north, ground.Canopy, ground.Groomed, ground.Stand),
                    Is.EqualTo(s.ice).Within(1e-9), $"draw {i}");
                if (s.ice > 0.2) icy++;
            }
            Assert.That(icy, Is.GreaterThan(200), "the draws reach icy snow");
        }
    }
}
