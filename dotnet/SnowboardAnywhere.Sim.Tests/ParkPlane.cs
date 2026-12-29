using System;

namespace SnowboardAnywhere.Sim.Tests
{
    /// <summary>
    /// The in-memory ground for the park checks: a natural surface from a height and slope function, optional mogul
    /// amplitude, and <see cref="TerrainEdits"/> on top the way DemGround adds them (height plus offset, normal tilted).
    /// </summary>
    sealed class ParkPlane : IGround, IBuiltGround, IStandGround
    {
        readonly Func<double, double, double> _h;
        readonly Func<double, double, (double gx, double gy)> _grad;
        public Func<double, double, double> Moguls = (x, y) => 0;
        public TerrainEdits Edits;
        public TerrainEdits Built => Edits;
        /// <summary>the canopy score over all of it</summary>
        public double Stand;
        public double StandAt(double x, double y) => Stand;

        public ParkPlane(Func<double, double, double> height, Func<double, double, (double gx, double gy)> grad)
        {
            _h = height; _grad = grad;
        }

        /// <summary>a plane falling toward +y (north) at `deg`, as PlaneGround</summary>
        public static ParkPlane Falling(double deg)
        {
            double t = Math.Tan(deg * Math.PI / 180);
            return new ParkPlane((x, y) => -t * y, (x, y) => (0, -t));
        }

        public double groundHeight(double x, double y, double z = double.NaN) => _h(x, y) + (Edits?.At(x, y) ?? 0);

        public double[] groundNormal(double x, double y, double[] o = null, double z = double.NaN)
        {
            o ??= new double[3];
            var (gx, gy) = _grad(x, y);
            double l = Geom2D.Length(gx, gy, 1);
            o[0] = -gx / l; o[1] = -gy / l; o[2] = 1 / l;
            return Edits != null ? Edits.Tilt(x, y, o) : o;
        }

        public double mogulAmp(double x, double y, bool render, double[] line) { line[0] = 0; return Moguls(x, y); }
        public double wornAt(double x, double y) => 0;
        public double[] maskSample(double x, double y, double[] o) => null;
        public double[] exposureAt(double x, double y, double[] o) => o;
        public int coarseFallbacks => 0;
        public bool physicsSampling { get; set; }
    }
}
