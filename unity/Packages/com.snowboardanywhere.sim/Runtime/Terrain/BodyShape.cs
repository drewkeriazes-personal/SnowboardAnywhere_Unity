using System;

namespace SnowboardAnywhere.Sim
{
    /// <summary>
    /// The snow's shape along a line as a body feels it, from heights a metre apart: a fit over 3 m each way, so bumps
    /// smaller than he is and the noise in the map average out, and nothing gentler than a 33 m radius counts.
    /// </summary>
    internal sealed class BodyShape
    {
        /// <summary>heights behind him and ahead; the last is for <see cref="Next"/></summary>
        public const int Behind = 3, Ahead = 4, Count = Behind + 1 + Ahead;
        const int Fit = 2 * Behind + 1;
        /// <summary>the least curve that counts (1/m)</summary>
        const double Least = 0.03;
        /// <summary>
        /// snow falling away by this much slope within a metre is an edge he leaves the snow at, as a kicker's lip, not a crest he
        /// folds over: past it the line goes on straight
        /// </summary>
        const double Edge = 0.35;

        public readonly double[] Heights = new double[Count];
        /// <summary>the slope under him, up +</summary>
        public double Slope { get; private set; }
        /// <summary>how the snow curves under him and a metre on (1/m, a dip +)</summary>
        public double Curve { get; private set; }
        public double Next { get; private set; }

        /// <summary>the ground at (x, y) along the unit direction (ux, uy); `z` his height, for the decks</summary>
        public void Read(IGround ground, double x, double y, double z, double ux, double uy)
        {
            for (int i = 0; i < Count; i++)
                Heights[i] = ground.groundHeight(x + ux * (i - Behind), y + uy * (i - Behind), z);
            Read();
        }

        /// <summary>the shape of <see cref="Heights"/>; a height that is no number makes it flat</summary>
        public void Read()
        {
            var h = Heights;
            for (int i = Behind; i < Count - 1; i++)
                if (Bend(i) < -Edge) { for (int j = i + 1; j < Count; j++) h[j] = 2 * h[j - 1] - h[j - 2]; break; }
            for (int i = Behind - 1; i > 0; i--)
                if (Bend(i) < -Edge) { for (int j = i - 1; j >= 0; j--) h[j] = 2 * h[j + 1] - h[j + 2]; break; }
            Next = At(1, out _);
            Curve = At(0, out double slope);
            Slope = double.IsFinite(slope) ? slope : 0;
        }

        double Bend(int i) => Heights[i + 1] - 2 * Heights[i] + Heights[i - 1];

        /// <summary>the least-squares parabola through the heights from `from` on: its curve, and its slope in the middle</summary>
        double At(int from, out double slope)
        {
            // the sums of s^2 and of (s^2 - mean)^2 over s = -3..3
            const double squares = 28, spread = 84, mean = 4;
            double line = 0, bow = 0;
            for (int i = 0; i < Fit; i++)
            {
                double s = i - Behind, h = Heights[from + i];
                line += s * h; bow += (s * s - mean) * h;
            }
            slope = line / squares;
            double curve = 2 * bow / spread / Math.Pow(1 + slope * slope, 1.5);
            return Math.Abs(curve) > Least ? curve - Math.Sign(curve) * Least : 0; // NaN fails the test
        }
    }
}
