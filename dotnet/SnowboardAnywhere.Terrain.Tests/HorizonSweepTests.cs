using System;
using System.Collections.Generic;
using NUnit.Framework;
using SnowboardAnywhere.Game.Terrain;

namespace SnowboardAnywhere.Terrain.Tests
{
    public class HorizonSweepTests
    {
        const int N = 200;
        const double Res = 32, Degree = Math.PI / 180;

        /// <summary>the horizon over an N x N ground given in metres from its middle</summary>
        static float[] Bake(Func<double, double, double> ground, double azimuth)
        {
            var z = new float[N * N];
            for (int row = 0; row < N; row++)
                for (int col = 0; col < N; col++) z[row * N + col] = (float)ground((col - N / 2) * Res, (row - N / 2) * Res);
            var horizon = new float[z.Length];
            HorizonSweep.Bake(z, N, N, Res, Math.Sin(azimuth * Degree), Math.Cos(azimuth * Degree), horizon);
            return horizon;
        }

        static double At(float[] horizon, double x, double y)
            => horizon[((int)Math.Round(y / Res) + N / 2) * N + (int)Math.Round(x / Res) + N / 2];

        [Test]
        public void ARidgeShadesAsFarAsItsHeightOverTheLightsSlope(
            [Values(0, 45, 90, 135, 180, 225, 270, 315)] double azimuth, [Values(5, 15)] double elevation)
        {
            double east = Math.Sin(azimuth * Degree), north = Math.Cos(azimuth * Degree), high = 100;
            double reach = high / Math.Tan(elevation * Degree);
            // a wall across the light, through the middle
            var horizon = Bake((x, y) => Math.Abs(x * east + y * north) < Res * 0.75 ? high : 0, azimuth);
            double Away(double d) => At(horizon, -d * east, -d * north);

            Assert.Greater(Away(reach - 2 * Res), elevation * Degree, "in the shade short of its end");
            Assert.Less(Away(reach + 2 * Res), elevation * Degree, "in the light past its end");
            Assert.AreEqual(0, Away(-10 * Res), 1e-6, "the side facing the light");
        }

        /// <summary>
        /// Each cell's distance in degrees, sorted, from a march toward the light over the ground's own formula, on rough ground
        /// 120 x 240 cells of 32 m (or 240 x 120). <paramref name="split"/> cuts the cells finer; the cells within
        /// <paramref name="rim"/> of the border are left out.
        /// </summary>
        static double[] ErrorsAgainstAMarch(double azimuth, bool wide, int split, double rim)
        {
            int width = (wide ? 240 : 120) * split, height = (wide ? 120 : 240) * split, skip = (int)(rim / Res) * split;
            double res = Res / split, east = Math.Sin(azimuth * Degree), north = Math.Cos(azimuth * Degree);
            double step = res / Math.Max(Math.Abs(east), Math.Abs(north));
            double halfX = (width - 1) * res / 2, halfY = (height - 1) * res / 2;
            double Ground(double x, double y) => 300 * Math.Sin(x / 400) * Math.Cos(y / 550) + 90 * Math.Sin(x / 130 + y / 170);
            var z = new float[width * height];
            for (int row = 0; row < height; row++)
                for (int col = 0; col < width; col++) z[row * width + col] = (float)Ground(col * res - halfX, row * res - halfY);
            var horizon = new float[z.Length];
            HorizonSweep.Bake(z, width, height, res, east, north, horizon);

            var errors = new List<double>();
            for (int row = skip; row < height - skip; row += 3)
                for (int col = skip; col < width - skip; col += 3)
                {
                    double x = col * res - halfX, y = row * res - halfY, most = 0;
                    for (double d = step; Math.Abs(x + d * east) <= halfX + 1e-6 && Math.Abs(y + d * north) <= halfY + 1e-6; d += step)
                        most = Math.Max(most, Math.Atan((Ground(x + d * east, y + d * north) - Ground(x, y)) / d));
                    errors.Add(Math.Abs(horizon[row * width + col] - most) / Degree);
                }
            errors.Sort();
            return errors.ToArray();
        }

        [Test]
        public void MatchesAMarchTowardTheLightAlongTheGrid([Values(0, 90, 180, 270)] double azimuth, [Values(false, true)] bool wide)
            => Assert.Less(ErrorsAgainstAMarch(azimuth, wide, 1, rim: 4 * Res)[^1], 0.001, "degrees, the worst cell");

        /// <summary>
        /// Off the grid the sweep reads between cells, so a lone cell on rough ground can be degrees out. A true reading error
        /// shrinks with the cells; a wrong direction or a lost skyline does not. The rim is what the map fades out: there a march
        /// and a sweep that end one cell apart see different last ridges, at any cell size.
        /// </summary>
        [Test]
        public void MatchesAMarchAcrossTheGridAndCloserWithSmallerCells(
            [Values(30, 45, 160, 236.2, 315)] double azimuth, [Values(false, true)] bool wide)
        {
            double Percentile95(int split)
            {
                var errors = ErrorsAgainstAMarch(azimuth, wide, split, HorizonMap.EdgeM);
                double p95 = errors[errors.Length * 95 / 100];
                TestContext.Out.WriteLine($"{Res / split} m: 95% within {p95:F2}, worst {errors[^1]:F2} degrees");
                return p95;
            }

            double coarse = Percentile95(1), fine = Percentile95(2);
            Assert.Less(coarse, 0.8, "degrees");
            Assert.LessOrEqual(fine, coarse * 0.65 + 0.001, "half the cell, about half the error");
        }

        [Test]
        public void FlatGroundAndASlopeFacingTheLightStayLit([Values(0, 73, 200, 315)] double azimuth)
        {
            double east = Math.Sin(azimuth * Degree), north = Math.Cos(azimuth * Degree);
            Assert.That(Bake((x, y) => 2500, azimuth), Is.All.Zero, "flat");
            Assert.That(Bake((x, y) => -0.4 * (x * east + y * north), azimuth), Is.All.EqualTo(0).Within(1e-4), "facing the light");
        }

        [Test]
        public void ASlopeFacingAwayStandsAsHighAsItIsSteep()
        {
            var horizon = Bake((x, y) => 0.4 * y, 0);
            Assert.AreEqual(Math.Atan(0.4), At(horizon, 0, 0), 1e-4);
        }

        [Test]
        public void AHoleNeitherShadesNorIsShaded([Values(0, 45, 100)] double azimuth)
        {
            double east = Math.Sin(azimuth * Degree), north = Math.Cos(azimuth * Degree);
            // a wall, a hole behind it, and ground past the hole
            var horizon = Bake((x, y) =>
            {
                double d = -(x * east + y * north);
                return Math.Abs(d) < Res ? 100 : d > 5 * Res && d < 9 * Res ? double.NaN : 0;
            }, azimuth);
            Assert.That(horizon, Has.None.NaN);
            Assert.AreEqual(0, At(horizon, -7 * Res * east, -7 * Res * north), "in the hole");
            Assert.AreEqual(Math.Atan(100 / (14 * Res)), At(horizon, -14 * Res * east, -14 * Res * north), 0.03, "past it");
        }
    }
}
