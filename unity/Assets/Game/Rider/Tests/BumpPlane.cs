using System;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.RiderBody.Tests
{
    /// <summary>
    /// mogulcheck's bumpPack (TS game/tools/mogulcheck.mjs): a plane falling to -y at `deg` with a mogul field of `amp` that
    /// runs in from 10 to 15 m below the start, drawn on a 1 m grid from -5000; the ground the rider rides and the absorb reads.
    /// On TS's field (<see cref="MogulShape.Ported"/>), since mogulcheck's numbers are TS's.
    /// UnityEngine-free: the sim tests (dotnet) compile it too.
    /// </summary>
    public sealed class BumpPlane : IGround, IBumpGround
    {
        readonly double _sl, _amp;
        readonly DrawnGround _drawn;

        /// <summary>the groomed share the mask reports (0: off-piste, so a powder day's loose snow sets the board down)</summary>
        public double Groomed;

        public BumpPlane(double deg, double amp)
        {
            _sl = Math.Tan(deg * Math.PI / 180);
            _amp = amp;
            _drawn = new DrawnGround(BumpAt, (x, y) => groundHeight(x, y), (x, y) => 1, -5000, -5000);
        }

        static double RunIn(double y)
        {
            double t = Math.Min(1, Math.Max(0, (-10 - y) / 5));
            return t * t * (3 - 2 * t);
        }

        public double MogulAmp(double x, double y) => _amp * RunIn(y);
        public double BumpAt(double x, double y) => Moguls.mogulHeight(MogulShape.Ported, x, y, MogulAmp(x, y), 0, -_sl, 0);
        public double TerrainHeight(double x, double y) => _sl * y + BumpAt(x, y);
        public double BumpError(double x, double y) => _drawn.bumpError(x, y);

        public double groundHeight(double x, double y, double z = double.NaN) => TerrainHeight(x, y);

        public double[] groundNormal(double x, double y, double[] o = null, double z = double.NaN)
        {
            o ??= new double[3];
            const double e = 0.25;
            double dx = (TerrainHeight(x + e, y) - TerrainHeight(x - e, y)) / (2 * e);
            double dy = (TerrainHeight(x, y + e) - TerrainHeight(x, y - e)) / (2 * e);
            double l = DetMath.hypot(dx, dy, 1);
            o[0] = -dx / l; o[1] = -dy / l; o[2] = 1 / l;
            return o;
        }

        public double mogulAmp(double x, double y, bool render, double[] line)
        {
            line[0] = 0;
            return MogulAmp(x, y);
        }

        public double wornAt(double x, double y) => 0;

        public double[] maskSample(double x, double y, double[] o)
        {
            o[0] = o[1] = o[3] = 0;
            o[2] = Groomed;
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
