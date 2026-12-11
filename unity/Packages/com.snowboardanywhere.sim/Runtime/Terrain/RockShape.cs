using System;
using System.Collections.Generic;
using static SnowboardAnywhere.Sim.Tuning;

namespace SnowboardAnywhere.Sim
{
    /// <summary>The collider fit to one placed rock: a vertical cylinder round the part standing above the snow.</summary>
    public struct RockFit
    {
        /// <summary>the centre (pack m)</summary>
        public double X, Y;
        public double Radius;
        /// <summary>the highest point drawn, and 1 m under the lowest snow beneath it (absolute z, m)</summary>
        public double Top, Base;
        /// <summary>the snow at the centre: the foot of the dome a Realistic rider rides over</summary>
        public double Ground;
        /// <summary>too tall or too steep at its rim to ride over in either jump mode</summary>
        public bool Wall;
    }

    /// <summary>One rock variant's mesh at unit size (about 1 m across), in the three.js frame (y up, z south).</summary>
    public sealed class RockMesh
    {
        /// <summary>triangle soup, 3 floats a vertex, 3 vertices a face (faceted: no shared vertices)</summary>
        public float[] Positions;
        /// <summary>per vertex: the crevice and underside shade multiplied into the rock albedo</summary>
        public float[] Shade;
        /// <summary>the distinct vertex positions, for fitting a collider</summary>
        public float[] Points;
    }

    /// <summary>
    /// Port of game/src/world/Rocks.ts (makeRock, placeRock, rockCollider): the four rock variants, where a rock of a
    /// type and size sits on a slope, and the collider fit to what is drawn of it above the snow. Rocks are sunk deep and
    /// tilted halfway to the slope, so on flat snow most barely show and on a slope the downhill side stands; the renderer
    /// draws these same vertices through the same placement, which is what keeps the collider on the rock.
    /// Types: 0 outcrop, 1 boulder, 2 talus (anything else is talus).
    /// </summary>
    public static class RockShape
    {
        public const int Variants = 4;
        /// <summary>a rock showing less than this above the snow (m) is ridden over as snow: no collider</summary>
        public const double MinTop = 0.15;
        /// <summary>a rock standing more than this above the snow (m) is a wall in either jump mode</summary>
        public const double WallTop = 1.5;
        /// <summary>
        /// the share of the farthest visible point the collider's radius reaches: a circle round an oblong rock overhangs
        /// its narrow sides, so it stops short of the long tips
        /// </summary>
        const double FitReach = 0.9;
        /// <summary>points under this much above the snow (m) are not part of what shows</summary>
        const double Showing = 0.05;

        /// <summary>per type: how far the rock's centre is sunk below the snow, times its size</summary>
        static readonly double[] Sink = { 0.55, 0.35, 0.5 };
        /// <summary>per type: the scale along the rock's x, y (up) and z, times its size</summary>
        static readonly double[][] Scales = { new[] { 2.0, 1.4, 1.6 }, new[] { 1.1, 1.0, 1.0 }, new[] { 1.6, 0.6, 1.3 } };

        static int TypeOf(double type) => type == 0 ? 0 : type == 1 ? 1 : 2;

        public static double SinkOf(double type) => Sink[TypeOf(type)];
        public static double[] ScaleOf(double type) => Scales[TypeOf(type)];

        /// <summary>the noise seed of variant v</summary>
        public static double Seed(int v) => v * 7.31 + 1.7;

        static readonly RockMesh[] Meshes = new RockMesh[Variants];

        /// <summary>variant v's mesh, built once</summary>
        public static RockMesh Variant(int v)
        {
            lock (Meshes) return Meshes[v] ??= Make(Seed(v));
        }

        // ---------------------------------------------------------------- the mesh

        static readonly double T = (1 + Math.Sqrt(5)) / 2;
        static readonly double[] IcoVertices =
        {
            -1, T, 0, 1, T, 0, -1, -T, 0, 1, -T, 0, 0, -1, T, 0, 1, T,
            0, -1, -T, 0, 1, -T, T, 0, -1, T, 0, 1, -T, 0, -1, -T, 0, 1,
        };
        static readonly int[] IcoFaces =
        {
            0, 11, 5, 0, 5, 1, 0, 1, 7, 0, 7, 10, 0, 10, 11, 1, 5, 9, 5, 11, 4, 11, 10, 2, 10, 7, 6, 7, 1, 8,
            3, 9, 4, 3, 4, 2, 3, 2, 6, 3, 6, 8, 3, 8, 9, 4, 9, 5, 2, 4, 11, 6, 2, 10, 8, 6, 7, 9, 8, 1,
        };
        /// <summary>each icosahedron edge is cut in this many: 9 faces a face, 180 in all</summary>
        const int Cuts = 3;
        const double IcoRadius = 0.5;

        /// <summary>three.js IcosahedronGeometry(0.5, 2): each face cut into a grid along its edges, then pushed out to the sphere</summary>
        static float[] Icosphere()
        {
            var o = new List<float>();
            var a = new double[3]; var b = new double[3]; var c = new double[3];
            var rows = new double[Cuts + 1][][];
            void Push(double[] p)
            {
                double l = Math.Sqrt(p[0] * p[0] + p[1] * p[1] + p[2] * p[2]), k = IcoRadius / l;
                o.Add((float)(p[0] * k)); o.Add((float)(p[1] * k)); o.Add((float)(p[2] * k));
            }
            for (int f = 0; f < IcoFaces.Length; f += 3)
            {
                Array.Copy(IcoVertices, IcoFaces[f] * 3, a, 0, 3);
                Array.Copy(IcoVertices, IcoFaces[f + 1] * 3, b, 0, 3);
                Array.Copy(IcoVertices, IcoFaces[f + 2] * 3, c, 0, 3);
                for (int i = 0; i <= Cuts; i++)
                {
                    double[] aj = Lerp(a, c, (double)i / Cuts), bj = Lerp(b, c, (double)i / Cuts);
                    int n = Cuts - i;
                    rows[i] = new double[n + 1][];
                    for (int j = 0; j <= n; j++) rows[i][j] = j == 0 && i == Cuts ? aj : Lerp(aj, bj, (double)j / n);
                }
                for (int i = 0; i < Cuts; i++)
                    for (int j = 0; j < 2 * (Cuts - i) - 1; j++)
                    {
                        int k = j / 2;
                        if (j % 2 == 0) { Push(rows[i][k + 1]); Push(rows[i + 1][k]); Push(rows[i][k]); }
                        else { Push(rows[i][k + 1]); Push(rows[i + 1][k + 1]); Push(rows[i + 1][k]); }
                    }
            }
            return o.ToArray();
        }

        static double[] Lerp(double[] p, double[] q, double t) => new[] { p[0] + (q[0] - p[0]) * t, p[1] + (q[1] - p[1]) * t, p[2] + (q[2] - p[2]) * t };

        /// <summary>
        /// A rock: the icosphere with two octaves of noise pushed along its normals, flattened a little, each vertex shaded
        /// darker low down and on faces that look down (the snow cap is the shader's).
        /// </summary>
        public static RockMesh Make(double seed)
        {
            var pos = Icosphere();
            // a cheap smooth noise: a product of sines at unrelated rates
            double Noise(double x, double y, double z, double f) =>
                0.5 + 0.5 * Math.Sin(x * f * 1.7 + seed) * Math.Sin(y * f * 2.3 + seed * 0.7) * Math.Sin(z * f * 1.9 + seed * 1.3);
            double squash = 0.75 + 0.2 * (0.5 + 0.5 * Math.Sin(seed * 3.1));
            for (int i = 0; i < pos.Length; i += 3)
            {
                double x = pos[i], y = pos[i + 1], z = pos[i + 2], d = Math.Sqrt(x * x + y * y + z * z);
                double r = d * (0.78 + 0.32 * Noise(x, y, z, 3.0) + 0.12 * Noise(x, y, z, 7.5)), inv = 1 / d;
                pos[i] = (float)(x * inv * r); pos[i + 1] = (float)(y * inv * r * squash); pos[i + 2] = (float)(z * inv * r);
            }
            var shade = new float[pos.Length / 3];
            for (int i = 0; i < pos.Length; i += 9)
            {
                // the face's normal: (c - b) x (a - b)
                double ux = pos[i + 6] - pos[i + 3], uy = pos[i + 7] - pos[i + 4], uz = pos[i + 8] - pos[i + 5];
                double vx = pos[i] - pos[i + 3], vy = pos[i + 1] - pos[i + 4], vz = pos[i + 2] - pos[i + 5];
                double nx = uy * vz - uz * vy, ny = uz * vx - ux * vz, nz = ux * vy - uy * vx, l = Math.Sqrt(nx * nx + ny * ny + nz * nz);
                float up = l > 0 ? (float)(ny / l) : 0;
                for (int k = 0; k < 3; k++)
                    shade[i / 3 + k] = (float)(0.72 + 0.28 * Math.Max(0, up) - 0.12 * Math.Max(0, -pos[i + k * 3 + 1] * 2));
            }
            return new RockMesh { Positions = pos, Shade = shade, Points = Distinct(pos) };
        }

        /// <summary>
        /// The distinct positions, told apart at 4 decimals as TS's rockPoints does with toFixed(4). A value just under
        /// zero prints "-0.0000" there, so it stays a point of its own here too: the fit's centre is a mean over the points.
        /// </summary>
        static float[] Distinct(float[] pos)
        {
            var seen = new HashSet<(long, long, long)>();
            var o = new List<float>();
            long Key(float v) { long r = (long)Math.Round(Math.Abs((double)v) * 1e4, MidpointRounding.AwayFromZero); return v < 0 ? -r - 1 : r; }
            for (int i = 0; i < pos.Length; i += 3)
                if (seen.Add((Key(pos[i]), Key(pos[i + 1]), Key(pos[i + 2])))) { o.Add(pos[i]); o.Add(pos[i + 1]); o.Add(pos[i + 2]); }
            return o.ToArray();
        }

        // ---------------------------------------------------------------- placement

        /// <summary>
        /// The rock's up axis (three.js frame, unit): halfway between the ground normal (pack x, y, z) and upright, so the
        /// uphill side is buried and the downhill side stands.
        /// </summary>
        public static void HalfTilt(double[] normal, out double x, out double y, out double z)
        {
            x = normal[0]; y = normal[2] + 1; z = -normal[1];
            double l = Math.Sqrt(x * x + y * y + z * z);
            x /= l; y /= l; z /= l;
        }

        /// <summary>
        /// A rock's instance matrix (three.js frame, column-major 4 x 4 into <paramref name="m"/>) for a record at pack
        /// (x, y) on ground z with this normal: tilted by <see cref="HalfTilt"/>, spun by yaw about its own up, sunk and
        /// scaled by type.
        /// </summary>
        public static double[] Place(double[] m, double x, double y, double z, double size, double yaw, double type, double[] normal)
        {
            HalfTilt(normal, out double tx, out double ty, out double tz);
            // the shortest turn from upright to the tilt, then the yaw about upright (quaternions, the tilt applied last)
            double ax = tz, az = -tx, aw = 1 + ty, al = Math.Sqrt(ax * ax + az * az + aw * aw);
            ax /= al; az /= al; aw /= al;
            double by = Math.Sin(yaw / 2), bw = Math.Cos(yaw / 2);
            double qx = ax * bw - az * by, qy = aw * by, qz = az * bw + ax * by, qw = aw * bw;
            var s = ScaleOf(type);
            double sx = size * s[0], sy = size * s[1], sz = size * s[2];
            double x2 = qx + qx, y2 = qy + qy, z2 = qz + qz;
            double xx = qx * x2, xy = qx * y2, xz = qx * z2, yy = qy * y2, yz = qy * z2, zz = qz * z2, wx = qw * x2, wy = qw * y2, wz = qw * z2;
            m[0] = (1 - (yy + zz)) * sx; m[1] = (xy + wz) * sx; m[2] = (xz - wy) * sx; m[3] = 0;
            m[4] = (xy - wz) * sy; m[5] = (1 - (xx + zz)) * sy; m[6] = (yz + wx) * sy; m[7] = 0;
            m[8] = (xz + wy) * sz; m[9] = (yz - wx) * sz; m[10] = (1 - (xx + yy)) * sz; m[11] = 0;
            m[12] = x; m[13] = z - size * SinkOf(type); m[14] = -y; m[15] = 1;
            return m;
        }

        // ---------------------------------------------------------------- the collider

        /// <summary>
        /// The collider for a rock placed by <paramref name="m"/> (<see cref="Place"/>) on ground at (gx, gy, gz) with this
        /// normal (pack frame), the snow taken as the plane through that point: a cylinder round the points standing above
        /// the snow, its top the highest of them, its base 1 m under the lowest snow beneath them. False when less than
        /// <see cref="MinTop"/> shows.
        /// </summary>
        public static bool Fit(float[] points, double[] m, double gx, double gy, double gz, double[] normal, out RockFit fit)
        {
            fit = default;
            double nz = Math.Max(0.2, normal[2]);
            double SnowAt(double px, double py) => gz - (normal[0] * (px - gx) + normal[1] * (py - gy)) / nz;
            int n = 0;
            double sx = 0, sy = 0, top = double.NegativeInfinity, low = double.PositiveInfinity, most = 0;
            var shown = new List<double>();
            for (int i = 0; i < points.Length; i += 3)
            {
                double a = points[i], b = points[i + 1], c = points[i + 2];
                double px = m[0] * a + m[4] * b + m[8] * c + m[12];
                double pz = m[1] * a + m[5] * b + m[9] * c + m[13];
                double py = -(m[2] * a + m[6] * b + m[10] * c + m[14]);
                double snow = SnowAt(px, py), above = pz - snow;
                if (above < Showing) continue;
                shown.Add(px); shown.Add(py); n++; sx += px; sy += py;
                top = Math.Max(top, pz); low = Math.Min(low, snow); most = Math.Max(most, above);
            }
            if (n == 0 || most < MinTop) return false;
            double cx = sx / n, cy = sy / n, r = 0;
            for (int i = 0; i < shown.Count; i += 2) r = Math.Max(r, Geom2D.Length(shown[i] - cx, shown[i + 1] - cy));
            fit.X = cx; fit.Y = cy; fit.Radius = Math.Max(0.2, r * FitReach); fit.Top = top; fit.Base = low - 1;
            fit.Ground = SnowAt(cx, cy);
            double height = top - fit.Ground;
            // a rock whose dome would be too steep at its rim is a wall, like one that stands too tall
            fit.Wall = height > WallTop || 2 * height / Math.Max(fit.Radius, RockSpan) > RockSteepest;
            return true;
        }
    }
}
