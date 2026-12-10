using System;

namespace SnowboardAnywhere.Sim.Tests
{
    /// <summary>The TS checks' fake packs: a height function and a normal function (no moguls, no mask).</summary>
    sealed class FnGround : IGround
    {
        readonly Func<double, double, double> h;
        readonly Action<double, double, double[]> n;

        public FnGround(Func<double, double, double> height, Action<double, double, double[]> normal) { h = height; n = normal; }

        /// <summary>lipcheck's pack(height, grad): the normal from the gradient [dz/dx, dz/dy]</summary>
        public static FnGround FromGrad(Func<double, double, double> height, Func<double, double, (double gx, double gy)> grad) =>
            new FnGround(height, (x, y, o) => { var (gx, gy) = grad(x, y); double l = DetMath.hypot(gx, gy, 1); o[0] = -gx / l; o[1] = -gy / l; o[2] = 1 / l; });

        /// <summary>wellcheck's ground: the normal by central differences over +-d</summary>
        public static FnGround Central(Func<double, double, double> g, double d) =>
            new FnGround(g, (x, y, o) =>
            {
                double nx = -(g(x + d, y) - g(x - d, y)) / (2 * d), ny = -(g(x, y + d) - g(x, y - d)) / (2 * d);
                double l = DetMath.hypot(nx, ny, 1);
                o[0] = nx / l; o[1] = ny / l; o[2] = 1 / l;
            });

        public double groundHeight(double x, double y, double z = double.NaN) => h(x, y);
        public double[] groundNormal(double x, double y, double[] o = null, double z = double.NaN) { o ??= new double[3]; n(x, y, o); return o; }
        public double mogulAmp(double x, double y, bool render, double[] line) => 0;
        public double wornAt(double x, double y) => 0;
        public double[] maskSample(double x, double y, double[] o) => null;
        public double[] exposureAt(double x, double y, double[] o) => o;
        public int coarseFallbacks => 0;
        public bool physicsSampling { get; set; }
    }
}
