using System;

namespace SnowboardAnywhere.Sim.Tests
{
    /// <summary>
    /// The riding checks' fake packs (fallcheck, presscheck): a height and a normal function, a mogul flag, and an
    /// optional constant surface mask (rock, scree, groomed, canopy). With a mask the exposure is the mask's own rock and
    /// scree weights, as TS ExposureSampler falls back to on a stub pack.
    /// </summary>
    sealed class RideGround : IGround
    {
        readonly Func<double, double, double> h;
        readonly Action<double, double, double[]> n;
        public Func<double, double, double> amp = (x, y) => 0;
        /// <summary>null: no mask (the surface stays as set)</summary>
        public double[] mask;

        public RideGround(Func<double, double, double> height, Action<double, double, double[]> normal) { h = height; n = normal; }

        /// <summary>fallcheck's plane(deg, moguls): falling toward +y at `deg`, the exact normal</summary>
        public static RideGround Incline(double deg, double moguls = 0)
        {
            double t = Math.Tan(deg * Plane.D), k = 1 / DetMath.hypot(t, 1);
            return new RideGround((x, y) => -t * y, (x, y, o) => { o[0] = 0; o[1] = t * k; o[2] = k; }) { amp = (x, y) => moguls };
        }

        /// <summary>presscheck's and mogulcheck's grounds: the normal by central differences 0.25 m apart</summary>
        public static RideGround Central(Func<double, double, double> g) =>
            new RideGround(g, (x, y, o) =>
            {
                const double e = 0.25;
                double dx = (g(x + e, y) - g(x - e, y)) / (2 * e), dy = (g(x, y + e) - g(x, y - e)) / (2 * e), l = DetMath.hypot(dx, dy, 1);
                o[0] = -dx / l; o[1] = -dy / l; o[2] = 1 / l;
            });

        public double groundHeight(double x, double y, double z = double.NaN) => h(x, y);
        public double[] groundNormal(double x, double y, double[] o = null, double z = double.NaN) { o ??= new double[3]; n(x, y, o); return o; }
        public double mogulAmp(double x, double y, bool render, double[] line) => amp(x, y);
        public double wornAt(double x, double y) => 0;

        public double[] maskSample(double x, double y, double[] o)
        {
            if (mask == null) return null;
            Array.Copy(mask, o, 4);
            return o;
        }

        public double[] exposureAt(double x, double y, double[] o)
        {
            o[0] = mask[0]; o[1] = mask[1];
            return o;
        }

        public int coarseFallbacks => 0;
        public bool physicsSampling { get; set; }
    }
}
