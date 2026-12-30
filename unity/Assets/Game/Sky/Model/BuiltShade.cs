using System;
using System.Collections.Generic;
using System.Numerics;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.Sky
{
    /// <summary>a thing that stands on the snow, as the shape that hides the sky: metres, pack x and y, heights over the snow</summary>
    public abstract class BuiltShape
    {
        /// <summary>how far a wall's shade is followed; it fades out over the last half (m)</summary>
        const double WallReach = 8;

        public double MinX { get; private set; } = double.PositiveInfinity;
        public double MinY { get; private set; } = double.PositiveInfinity;
        public double MaxX { get; private set; } = double.NegativeInfinity;
        public double MaxY { get; private set; } = double.NegativeInfinity;

        /// <summary>the share of the sky it hides from the snow at (x, y)</summary>
        public abstract double Share(double x, double y);

        void Cover(double x, double y, double reach)
        {
            (MinX, MinY) = (Math.Min(MinX, x - reach), Math.Min(MinY, y - reach));
            (MaxX, MaxY) = (Math.Max(MaxX, x + reach), Math.Max(MaxY, y + reach));
        }

        /// <summary>an upright post, pole or tower; null for one with nothing over the snow</summary>
        public static BuiltShape Post(double x, double y, double radius, double high) =>
            radius > 0 && high > 0 && Real(x, y, radius, high) ? new PostShape(x, y, radius, high) : null;

        /// <summary>
        /// walls round a closed plan (each corner once, either way round), <paramref name="high"/> over the snow at each corner; null
        /// for one with nothing over the snow
        /// </summary>
        public static BuiltShape Block(double[][] corners, double[] high)
        {
            double top = 0;
            for (int i = 0; i < corners.Length; i++)
            {
                if (!Real(corners[i][0], corners[i][1], high[i])) return null;
                top = Math.Max(top, high[i]);
            }
            return corners.Length > 2 && top > 0 ? new BlockShape(corners, high, Math.Min(WallReach, 4 * top)) : null;
        }

        /// <summary>a pipe over the snow, its middle's height at each end</summary>
        public static BuiltShape Pipe(double x0, double y0, double z0, double x1, double y1, double z1, double radius) =>
            radius > 0 && Real(x0, y0, z0, x1, y1, z1) ? new PipeShape(x0, y0, z0, x1, y1, z1, radius) : null;

        static bool Real(params double[] values)
        {
            foreach (double v in values) if (double.IsNaN(v) || double.IsInfinity(v)) return false;
            return true;
        }

        static double Fade(double at, double reach) => 1 - Geom2D.SmoothStep(at, reach / 2, reach);

        sealed class PostShape : BuiltShape
        {
            readonly double _x, _y, _radius, _high, _reach;

            public PostShape(double x, double y, double radius, double high)
            {
                (_x, _y, _radius, _high, _reach) = (x, y, radius, high, Math.Min(WallReach, 1 + 12 * radius));
                Cover(x, y, _reach);
            }

            public override double Share(double x, double y)
            {
                double off = Geom2D.Length(x - _x, y - _y);
                return off >= _reach ? 0 : SkyShade.Post(off, _radius, _high) * Fade(off, _reach);
            }
        }

        sealed class BlockShape : BuiltShape
        {
            readonly double[][] _corners;
            readonly double[] _high;
            readonly double _reach;

            public BlockShape(double[][] corners, double[] high, double reach)
            {
                double twice = 0;
                for (int i = 0; i < corners.Length; i++)
                {
                    double[] a = corners[i], b = corners[(i + 1) % corners.Length];
                    twice += a[0] * b[1] - b[0] * a[1];
                    Cover(a[0], a[1], reach);
                }
                (_corners, _high, _reach) = ((double[][])corners.Clone(), (double[])high.Clone(), reach);
                if (twice >= 0) return;
                Array.Reverse(_corners);
                Array.Reverse(_high);
            }

            public override double Share(double x, double y)
            {
                // under it: what the foot of a wall has, so the picture's texels leave no line along the wall
                if (Geom2D.PointInPolygon(_corners, x, y)) return 0.5;
                double sum = 0;
                for (int i = 0; i < _corners.Length; i++)
                {
                    int next = (i + 1) % _corners.Length;
                    double[] a = _corners[i], b = _corners[next];
                    double ex = b[0] - a[0], ey = b[1] - a[1], length = Geom2D.Length(ex, ey);
                    if (length < 1e-6) continue;
                    (ex, ey) = (ex / length, ey / length);
                    double off = (x - a[0]) * ey - (y - a[1]) * ex, along = (x - a[0]) * ex + (y - a[1]) * ey;
                    if (off <= 0) continue; // it faces the other way
                    double past = Math.Max(0, Math.Max(-along, along - length)), away = Geom2D.Length(off, past);
                    if (away >= _reach) continue;
                    sum += SkyShade.Wall(off, -along, length - along, (_high[i] + _high[next]) / 2) * Fade(away, _reach);
                }
                return Math.Min(1, sum);
            }
        }

        sealed class PipeShape : BuiltShape
        {
            readonly double _x, _y;
            readonly Vector3 _a, _b;
            readonly float _radius;

            public PipeShape(double x0, double y0, double z0, double x1, double y1, double z1, double radius)
            {
                (_x, _y) = (x0, y0); // floats from its own end: a pack is kilometres wide
                _a = new Vector3(0, (float)z0, 0);
                _b = new Vector3((float)(x1 - x0), (float)z1, (float)(y1 - y0));
                _radius = (float)radius;
                double reach = Math.Min(WallReach, 1 + 4 * Math.Max(z0, z1));
                Cover(x0, y0, reach);
                Cover(x1, y1, reach);
            }

            public override double Share(double x, double y) =>
                SkyShade.Limb(new Vector3((float)(x - _x), 0, (float)(y - _y)), Vector3.UnitY, _a, _b, _radius);
        }
    }

    /// <summary>
    /// A picture from above of the sky hidden by what is built round the camera: rails, boxes, towers, posts and buildings. Drawn
    /// on a worker when he has moved on or something came or went, and read by every snow shader (Shaders/SkyShade.hlsl).
    /// </summary>
    public sealed class BuiltShadeMap
    {
        /// <summary>texels a side, and one's size (m)</summary>
        public const int Size = 512;
        public const double Texel = 0.25, Width = Size * Texel;
        /// <summary>drawn again once he is this far from its middle (m)</summary>
        public const double MoveOn = 16;

        /// <summary>a drawn picture: its south-west corner (pack metres) and the square root of the share a texel, 0 to 255, rows from the south</summary>
        public sealed class Picture
        {
            public double X0, Y0;
            public byte[] Texels;
            public int Shapes;
        }

        readonly Action<Action> _run;
        readonly object _lock = new object();
        Picture _done;
        bool _drawing;
        double _x = double.NaN, _y;
        long _of;

        /// <param name="run">runs the drawing: on a worker, or at once in a test</param>
        public BuiltShadeMap(Action<Action> run) => _run = run;

        /// <summary>nothing is being drawn and nothing waits to be shown</summary>
        public bool Settled { get { lock (_lock) return !_drawing && _done == null; } }

        /// <summary>he is far enough from the last picture's middle for a new one</summary>
        public bool Moved(double x, double y) => double.IsNaN(_x) || Math.Max(Math.Abs(x - _x), Math.Abs(y - _y)) > MoveOn;

        /// <summary>a <see cref="Draw"/> now would start: he moved on or <paramref name="of"/> is new, and none is being drawn</summary>
        public bool Wants(double x, double y, long of)
        {
            lock (_lock) return !_drawing && (Moved(x, y) || of != _of);
        }

        /// <summary>
        /// A picture round (x, y) of <paramref name="shapes"/>, which <paramref name="of"/> stands for: the same shapes at the same
        /// place are not drawn twice. False when nothing was started: not needed, or one is being drawn.
        /// </summary>
        public bool Draw(double x, double y, IReadOnlyList<BuiltShape> shapes, long of)
        {
            if (!Wants(x, y, of)) return false;
            lock (_lock) _drawing = true;
            (_x, _y, _of) = (x, y, of);
            // on the texel grid, so nothing swims as he rides
            double x0 = Math.Floor((x - Width / 2) / Texel) * Texel, y0 = Math.Floor((y - Width / 2) / Texel) * Texel;
            _run(() =>
            {
                Picture made = null;
                try { made = Make(x0, y0, shapes); }
                finally
                {
                    lock (_lock)
                    {
                        _drawing = false;
                        if (made != null) _done = made; else _of = long.MinValue; // failed: the next look asks again
                    }
                }
            });
            return true;
        }

        /// <summary>the picture drawn since the last call, or null</summary>
        public Picture Take()
        {
            lock (_lock)
            {
                var p = _done;
                _done = null;
                return p;
            }
        }

        /// <summary>the picture with its south-west corner at (x0, y0)</summary>
        public static Picture Make(double x0, double y0, IReadOnlyList<BuiltShape> shapes)
        {
            var open = new float[Size * Size];
            foreach (var s in shapes)
            {
                int c0 = Math.Max(0, (int)Math.Floor((s.MinX - x0) / Texel)), c1 = Math.Min(Size - 1, (int)Math.Ceiling((s.MaxX - x0) / Texel));
                int r0 = Math.Max(0, (int)Math.Floor((s.MinY - y0) / Texel)), r1 = Math.Min(Size - 1, (int)Math.Ceiling((s.MaxY - y0) / Texel));
                for (int r = r0; r <= r1; r++)
                    for (int c = c0; c <= c1; c++)
                    {
                        // held as what is hidden from what is still open, so an untouched texel is 0
                        double share = s.Share(x0 + (c + 0.5) * Texel, y0 + (r + 0.5) * Texel);
                        open[r * Size + c] += (float)((1 - open[r * Size + c]) * share);
                    }
            }
            var texels = new byte[open.Length];
            for (int i = 0; i < open.Length; i++) texels[i] = Encode(open[i]);
            return new Picture { X0 = x0, Y0 = y0, Texels = texels, Shapes = shapes.Count };
        }

        /// <summary>the square root, so the faint end has fine steps in 8 bits</summary>
        public static byte Encode(double share) => (byte)Math.Round(255 * Math.Sqrt(Math.Clamp(share, 0, 1)));
        public static double Decode(byte texel) => texel / 255.0 * (texel / 255.0);
    }
}
