using System;

namespace SnowboardAnywhere.Sim.Tests
{
    /// <summary>
    /// trace_record.mjs's mogulPlane (mogulcheck's bump run): a plane falling toward -y at `deg` with a mogul field of
    /// `amp` that starts 10 to 15 m below the start, normals by central differences 0.25 m apart, an all-zero mask, and
    /// the exposure TS ExposureSampler falls back to on a stub pack (the mask's weights alone), the field of `shape`.
    /// </summary>
    sealed class MogulPlane : IGround
    {
        readonly double sl;
        readonly MogulShape shape;
        /// <summary>the field strength; mogulcheck sets it mid-ride (a tile loading late)</summary>
        public double amp;

        public MogulPlane(double deg, double amp, MogulShape shape)
        {
            sl = Math.Tan(deg * (Math.PI / 180));
            this.amp = amp;
            this.shape = shape;
        }

        static double runIn(double y)
        {
            double t = Math.Min(1, Math.Max(0, (-10 - y) / 5));
            return t * t * (3 - 2 * t);
        }

        public double groundHeight(double x, double y, double z = double.NaN) =>
            sl * y + Moguls.mogulHeight(shape, x, y, amp * runIn(y), 0, -sl, 0);

        public double[] groundNormal(double x, double y, double[] o = null, double z = double.NaN)
        {
            o ??= new double[3];
            const double e = 0.25;
            double dx = (groundHeight(x + e, y) - groundHeight(x - e, y)) / (2 * e), dy = (groundHeight(x, y + e) - groundHeight(x, y - e)) / (2 * e), l = DetMath.hypot(dx, dy, 1);
            o[0] = -dx / l; o[1] = -dy / l; o[2] = 1 / l;
            return o;
        }

        public double mogulAmp(double x, double y, bool render, double[] line) => amp;
        public double wornAt(double x, double y) => 0;

        public double[] maskSample(double x, double y, double[] o)
        {
            o[0] = o[1] = o[2] = o[3] = 0;
            return o;
        }

        public double[] exposureAt(double x, double y, double[] o)
        {
            o[0] = 0; o[1] = 0;
            return o;
        }

        public int coarseFallbacks => 0;
        public bool physicsSampling { get; set; }
    }
}
