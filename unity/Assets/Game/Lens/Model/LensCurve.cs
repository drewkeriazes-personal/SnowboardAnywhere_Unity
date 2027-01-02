using System;

namespace SnowboardAnywhere.Game.Lens
{
    /// <summary>
    /// A small wide lens's curve on a flat picture. The camera draws a flat one (a point at angle t off the middle falls at
    /// tan t); the lens shows it at tan(k t) / k, which bends straight lines outward toward the edges as k falls from 1 (flat)
    /// to 0.5 (stereographic). The picture's corners stay its corners, so the lens never looks past what was drawn, at any
    /// shape of window. Exact both ways: GoggleLens.shader draws with <see cref="ToSource"/>'s formula and the HUD places its
    /// markers with <see cref="ToSeen"/>. Places in the picture are -1 to 1 from its middle, x right and y up.
    /// </summary>
    public readonly struct LensCurve
    {
        /// <summary>the widest angle off the middle the formulas are asked for (rad): a marker beside the camera</summary>
        const double MaxAngle = 89.9 * Math.PI / 180;
        /// <summary>nearer the middle than this the formulas are at their limit there</summary>
        const double Middle = 1e-6;

        readonly double _k, _aspect, _tanHalf;
        /// <summary>of the corner's angle t: tan t, and tan(k t)</summary>
        readonly double _flat, _bent;

        /// <summary>the lens bends the picture; false (and for the default) leaves it as drawn</summary>
        public bool Bends => _k > 0;

        /// <param name="curve">0 flat to 1 stereographic</param>
        /// <param name="degrees">the camera's vertical field of view</param>
        /// <param name="aspect">the picture's width over its height</param>
        public LensCurve(double curve, double degrees, double aspect)
        {
            this = default;
            if (!(curve > 0 && degrees > 0 && degrees < 180 && aspect > 0 && aspect < double.PositiveInfinity)) return; // and for a NaN
            _k = 1 - Math.Min(1, curve) / 2;
            _aspect = aspect;
            _tanHalf = Math.Tan(degrees * Math.PI / 360);
            _flat = _tanHalf * Math.Sqrt(1 + aspect * aspect);
            _bent = Math.Tan(_k * Math.Atan(_flat));
        }

        /// <summary>the vertical degrees of a flat lens that sees <paramref name="diagonal"/> degrees corner to corner at 16:9</summary>
        public static double Vertical(double diagonal) =>
            Math.Atan(Math.Tan(diagonal * Math.PI / 360) * 9 / Math.Sqrt(16 * 16 + 9 * 9)) * 360 / Math.PI;

        /// <summary>where the camera drew what the lens shows at (<paramref name="x"/>, <paramref name="y"/>)</summary>
        public (double x, double y) ToSource(double x, double y)
        {
            if (!Bends) return (x, y);
            var (ax, ay, k, gain) = Uniform;
            double r = Math.Sqrt(x * ax * (x * ax) + y * ay * (y * ay));
            double m = gain * (r < Middle ? k : Math.Tan(Math.Atan(r) * k) / r);
            return (x * m, y * m);
        }

        /// <summary>where the lens shows what the camera drew at (<paramref name="x"/>, <paramref name="y"/>)</summary>
        public (double x, double y) ToSeen(double x, double y)
        {
            double m = Zoom(x, y);
            return (x * m, y * m);
        }

        /// <summary>how much larger the lens shows a thing the camera drew at (<paramref name="x"/>, <paramref name="y"/>)</summary>
        public double Zoom(double x, double y)
        {
            if (!Bends) return 1;
            double across = x * _aspect * _tanHalf, up = y * _tanHalf, r = Math.Sqrt(across * across + up * up);
            double bent = r < Middle ? _k : Math.Tan(_k * Math.Min(MaxAngle, Math.Atan(r))) / r;
            return bent * _flat / _bent;
        }

        /// <summary>
        /// the numbers the shader looks a shown place up with, q = place * (ax, ay): the camera drew it at place * gain *
        /// tan(atan|q| * k) / |q|. All 0 when flat
        /// </summary>
        public (double ax, double ay, double k, double gain) Uniform
        {
            get
            {
                if (!Bends) return default;
                double ay = _bent / Math.Sqrt(1 + _aspect * _aspect);
                return (ay * _aspect, ay, 1 / _k, _bent / _flat);
            }
        }
    }
}
