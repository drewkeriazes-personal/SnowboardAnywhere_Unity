using System;
using System.Collections.Generic;

namespace SnowboardAnywhere.Sim
{
    /// <summary>
    /// What a snowcat did to the hill in the parks' lanes: how far it moved the snow to take the bumps out
    /// (<see cref="SmoothSnow"/>), all of it across a lane and fading out over <see cref="Fade"/> m round it. Worked out once as
    /// the parks are laid; the ride and the drawn snow read this one object, from any thread.
    /// </summary>
    public sealed class LaneSnow
    {
        /// <summary>
        /// how far past a lane's edges its groomed snow eases into the hill (m): a 10 cm bump gone over it is a slope of 1.5 deg
        /// </summary>
        public const double Fade = 6;

        readonly SnowBlocks _lift, _share;

        /// <summary>the box round the snow it moved (no lanes: +inf to -inf)</summary>
        public double MinX { get; } = double.PositiveInfinity;
        public double MinY { get; } = double.PositiveInfinity;
        public double MaxX { get; } = double.NegativeInfinity;
        public double MaxY { get; } = double.NegativeInfinity;

        /// <summary>the `smooth` hill's lift (m) kept where the lanes of `features` are, as they are now: join a line's first</summary>
        internal LaneSnow(SnowBlocks smooth, IEnumerable<IParkFeature> features)
        {
            _lift = new SnowBlocks(smooth.X0, smooth.Y0);
            _share = new SnowBlocks(smooth.X0, smooth.Y0);
            var left = new Dictionary<(int, int), float[]>(); // the share no lane took
            foreach (var f in features)
            {
                var lane = new ParkLane(f);
                double x0 = double.PositiveInfinity, y0 = x0, x1 = double.NegativeInfinity, y1 = x1;
                lane.Grow(ref x0, ref y0, ref x1, ref y1);
                x0 -= Fade; y0 -= Fade; x1 += Fade; y1 += Fade;
                MinX = Math.Min(MinX, x0); MinY = Math.Min(MinY, y0);
                MaxX = Math.Max(MaxX, x1); MaxY = Math.Max(MaxY, y1);
                for (int by = SnowBlocks.Of(y0 - smooth.Y0); by <= SnowBlocks.Of(y1 - smooth.Y0); by++)
                    for (int bx = SnowBlocks.Of(x0 - smooth.X0); bx <= SnowBlocks.Of(x1 - smooth.X0); bx++) Take(left, lane, bx, by);
            }
            foreach (var pair in left)
            {
                var (bx, by) = pair.Key;
                float[] share = pair.Value, lift = (float[])smooth.Block(bx, by).Clone();
                for (int k = 0; k < lift.Length; k++) lift[k] *= share[k] = 1 - share[k];
                _lift.Add(bx, by, lift);
                _share.Add(bx, by, share);
            }
        }

        /// <summary>takes `lane`'s share off a block; two lanes' shares join without a crease between them</summary>
        void Take(Dictionary<(int, int), float[]> left, in ParkLane lane, int bx, int by)
        {
            bool had = left.TryGetValue((bx, by), out var block);
            for (int j = 0; j < SnowBlocks.Row; j++)
                for (int i = 0; i < SnowBlocks.Row; i++)
                {
                    double x = _lift.X0 + bx * SnowBlocks.Side + i, y = _lift.Y0 + by * SnowBlocks.Side + j;
                    double share = Geom2D.SmoothStep(lane.Inside(x, y), -Fade, 0);
                    if (share <= 0) continue;
                    if (block == null) Array.Fill(block = new float[SnowBlocks.Row * SnowBlocks.Row], 1f);
                    block[j * SnowBlocks.Row + i] *= (float)(1 - share);
                }
            if (!had && block != null) left.Add((bx, by), block);
        }

        /// <summary>how far the snow was moved here (m), 0 away from the lanes and at NaN</summary>
        public double Lift(double x, double y) => In(x, y) ? _lift.At(x, y) : 0;

        /// <summary>how much of the hill's own shape is gone here (0..1): its moguls go by the same share</summary>
        public double Share(double x, double y) => In(x, y) ? _share.At(x, y) : 0;

        bool In(double x, double y) => x >= MinX && x <= MaxX && y >= MinY && y <= MaxY;
    }
}
