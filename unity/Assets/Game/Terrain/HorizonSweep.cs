using System;

namespace SnowboardAnywhere.Game.Terrain
{
    /// <summary>
    /// How high the ground stands toward a distant light, for every cell of a height grid (horizon mapping). Walks parallel
    /// lines away from the light, one per cell of the minor axis, each keeping the convex hull of the ground it has passed:
    /// only a hull point can be a later cell's skyline, so the cost is linear and a shadow has no longest length.
    /// </summary>
    public static class HorizonSweep
    {
        /// <summary>
        /// Writes each cell's horizon in radians above level, 0 where nothing stands above it. Row 0 is the south row; a NaN
        /// height is a hole, which neither shades nor is shaded. (lightX, lightY) points toward the light, east and north,
        /// at any length but 0.
        /// </summary>
        public static void Bake(float[] heights, int width, int height, double res, double lightX, double lightY, float[] horizon)
        {
            Array.Clear(horizon, 0, horizon.Length);
            bool alongY = Math.Abs(lightY) >= Math.Abs(lightX);
            int majors = alongY ? height : width, minors = alongY ? width : height;
            int majorStride = alongY ? width : 1, minorStride = alongY ? 1 : width;
            double lightMajor = alongY ? lightY : lightX, slope = (alongY ? lightX : lightY) / lightMajor;
            double step = res * Math.Sqrt(1 + slope * slope);
            int first = lightMajor > 0 ? majors - 1 : 0, away = lightMajor > 0 ? -1 : 1;

            // a line crosses major row m at minor position line + slope * m
            double drift = slope * (majors - 1);
            int firstLine = (int)Math.Floor(-Math.Max(0, drift)), lastLine = (int)Math.Ceiling(minors - 1 - Math.Min(0, drift));
            var hullD = new double[majors];
            var hullZ = new double[majors];
            for (int line = firstLine; line <= lastLine; line++)
            {
                int hull = 0;
                for (int k = 0; k < majors; k++)
                {
                    int m = first + away * k;
                    double at = line + slope * m;
                    int cell = (int)Math.Floor(at);
                    if (cell < -1 || cell >= minors) continue;
                    double share = at - cell;
                    int row = m * majorStride;
                    int a = row + Math.Max(cell, 0) * minorStride, b = row + Math.Min(cell + 1, minors - 1) * minorStride;
                    double z = share == 0 ? heights[a] : heights[a] + (heights[b] - heights[a]) * share;
                    if (double.IsNaN(z)) continue;

                    double d = k * step;
                    // a point under the line from its neighbour to this cell can't be this cell's skyline, nor any later one's
                    while (hull >= 2
                        && (hullZ[hull - 1] - z) * (d - hullD[hull - 2]) <= (hullZ[hull - 2] - z) * (d - hullD[hull - 1])) hull--;
                    double angle = hull == 0 ? 0 : Math.Atan(Math.Max(0, (hullZ[hull - 1] - z) / (d - hullD[hull - 1])));
                    hullD[hull] = d; hullZ[hull++] = z;

                    // a cell takes the lines either side of it by how near they pass
                    if (cell >= 0) horizon[a] += (float)(angle * (1 - share));
                    if (cell + 1 < minors) horizon[b] += (float)(angle * share);
                }
            }
        }
    }
}
