using System;
using NUnit.Framework;
using SnowboardAnywhere.Game.Terrain;

namespace SnowboardAnywhere.Terrain.Tests
{
    public class HorizonSweepTests
    {
        const int N = 200;
        const double Res = 32, Degree = Math.PI / 180;

        /// <summary>the horizon over an N x N ground given in metres from its middle</summary>
        static float[] Bake(Func<double, double, double> ground, double azimuth, int width = N, int height = N)
        {
            var z = new float[width * height];
            for (int row = 0; row < height; row++)
                for (int col = 0; col < width; col++)
                    z[row * width + col] = (float)ground((col - width / 2) * Res, (row - height / 2) * Res);
            var horizon = new float[z.Length];
            HorizonSweep.Bake(z, width, height, Res, Math.Sin(azimuth * Degree), Math.Cos(azimuth * Degree), horizon);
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

        [Test]
        public void MatchesAMarchTowardTheLightOnRoughGround(
            [Values(0, 30, 90, 160, 180, 236.2, 270, 315)] double azimuth, [Values(false, true)] bool wide)
        {
            int width = wide ? 240 : 120, height = wide ? 120 : 240;
            double Ground(double x, double y) => 300 * Math.Sin(x / 400) * Math.Cos(y / 550) + 90 * Math.Sin(x / 130 + y / 170);
            var horizon = Bake(Ground, azimuth, width, height);
            double east = Math.Sin(azimuth * Degree), north = Math.Cos(azimuth * Degree), worst = 0;
            // the outermost cells are left out: the march has no ground to cross there, and the map is eased to level
            for (int row = 4; row < height - 4; row += 3)
                for (int col = 4; col < width - 4; col += 3)
                {
                    double x = (col - width / 2) * Res, y = (row - height / 2) * Res, z = Ground(x, y), most = 0;
                    double step = Res / Math.Max(Math.Abs(east), Math.Abs(north));
                    for (double d = step; ; d += step)
                    {
                        double px = x + d * east, py = y + d * north;
                        if (Math.Abs(px + Res / 2) > (width - 1) * Res / 2 + 1e-6
                            || Math.Abs(py + Res / 2) > (height - 1) * Res / 2 + 1e-6) break;
                        most = Math.Max(most, Math.Atan((Ground(px, py) - z) / d));
                    }
                    worst = Math.Max(worst, Math.Abs(horizon[row * width + col] - most));
                }
            // along the grid a line passes through the cells and nothing is read between them
            Assert.Less(worst / Degree, azimuth % 90 == 0 ? 0.001 : 1.5, "degrees from the march");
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
