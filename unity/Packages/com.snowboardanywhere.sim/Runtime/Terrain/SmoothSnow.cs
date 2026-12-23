using System;
using System.Collections.Generic;

namespace SnowboardAnywhere.Sim
{
    /// <summary>
    /// The hill with its bumps groomed out everywhere: what the parks are laid on, so every shape, speed and height is worked out
    /// for the snow that is ridden. <see cref="Groom"/> then keeps it in the lanes only, where the two are the same. The lift is
    /// worked out block by block as it is read, on one thread.
    /// </summary>
    public sealed class SmoothSnow : IGround
    {
        /// <summary>
        /// the Gaussian window's spread (m): takes out what is shorter than a cat is long and leaves the slope. 2 m leaves half as
        /// much bump again, 6 m takes out little more and moves the snow up to 0.7 m
        /// </summary>
        public const double Sigma = 3;
        const int Reach = (int)(3 * Sigma), Window = SnowBlocks.Row + 2 * Reach;

        readonly IGround _ground;
        readonly Func<double, double, double> _hill;
        readonly SnowBlocks _lift;
        readonly double _step = 1;
        readonly double[] _weights = new double[2 * Reach + 1];

        /// <summary>
        /// over `ground` with nothing built on it. A pack's is read without its moguls and tree wells, which change after the parks
        /// are laid, and at its height samples, so between them the bumps cancel too.
        /// </summary>
        public SmoothSnow(IGround ground)
        {
            _ground = ground;
            double x0 = 0, y0 = 0;
            if (ground is DemGround dem)
            {
                _hill = dem.bareHeight;
                if (dem.pack.Fine != null)
                {
                    var m = dem.pack.Fine.Meta;
                    x0 = m.MinX + m.Res / 2; y0 = m.MinY + m.Res / 2; _step = Math.Max(0.5, m.Res);
                }
            }
            else _hill = (x, y) => ground.groundHeight(x, y);
            double sum = 0;
            for (int i = -Reach; i <= Reach; i++) sum += _weights[i + Reach] = Math.Exp(-i * i / (2 * Sigma * Sigma));
            for (int i = 0; i < _weights.Length; i++) _weights[i] /= sum;
            _lift = new SnowBlocks(x0, y0, Block);
        }

        /// <summary>the smoothed snow kept in the lanes of `features`</summary>
        public LaneSnow Groom(IEnumerable<IParkFeature> features) => new LaneSnow(_lift, features);

        /// <summary>how far the window's mean lies over the hill on a block; 0 where the hill has no height in the window</summary>
        float[] Block(int bx, int by)
        {
            double x0 = _lift.X0 + bx * SnowBlocks.Side - Reach, y0 = _lift.Y0 + by * SnowBlocks.Side - Reach;
            double[] hill = new double[Window * Window], rows = new double[Window * SnowBlocks.Row];
            for (int j = 0; j < Window; j++)
                for (int i = 0; i < Window; i++) hill[j * Window + i] = _hill(x0 + i, y0 + j);
            for (int j = 0; j < Window; j++)
                for (int i = 0; i < SnowBlocks.Row; i++)
                    rows[j * SnowBlocks.Row + i] = Mean(hill, j * Window + i, 1);
            var lift = new float[SnowBlocks.Row * SnowBlocks.Row];
            for (int k = 0; k < lift.Length; k++)
            {
                int i = k % SnowBlocks.Row, j = k / SnowBlocks.Row;
                double up = Mean(rows, k, SnowBlocks.Row) - hill[(j + Reach) * Window + i + Reach];
                lift[k] = double.IsFinite(up) ? (float)up : 0;
            }
            return lift;
        }

        double Mean(double[] of, int from, int step)
        {
            double sum = 0;
            for (int i = 0; i < _weights.Length; i++) sum += _weights[i] * of[from + i * step];
            return sum;
        }

        public double groundHeight(double x, double y, double z = double.NaN) => _hill(x, y) + _lift.At(x, y);

        /// <summary>as <see cref="DemGround.groundNormal"/> takes it once the lanes are groomed</summary>
        public double[] groundNormal(double x, double y, double[] o = null, double z = double.NaN)
        {
            o ??= new double[3];
            double nx = (groundHeight(x - _step, y) - groundHeight(x + _step, y)) / (2 * _step);
            double ny = (groundHeight(x, y - _step) - groundHeight(x, y + _step)) / (2 * _step), len = Geom2D.Length(nx, ny, 1);
            o[0] = nx / len; o[1] = ny / len; o[2] = 1 / len;
            return o;
        }

        public double mogulAmp(double x, double y, bool render, double[] line) { line[0] = 0; return 0; }
        public double wornAt(double x, double y) => _ground.wornAt(x, y);
        public double[] maskSample(double x, double y, double[] o) => _ground.maskSample(x, y, o);
        public double[] exposureAt(double x, double y, double[] o) => _ground.exposureAt(x, y, o);
        public int coarseFallbacks => _ground.coarseFallbacks;
        public bool physicsSampling { get => _ground.physicsSampling; set => _ground.physicsSampling = value; }
    }
}
