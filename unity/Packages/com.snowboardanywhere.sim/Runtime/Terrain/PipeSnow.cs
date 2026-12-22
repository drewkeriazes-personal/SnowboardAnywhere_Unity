using System;

namespace SnowboardAnywhere.Sim
{
    /// <summary>
    /// The snow built up round a <see cref="PipeShape"/>: the hill levelled to the pipe's pitch, bumps and all, the walls, a
    /// deck along each lip, and banks down to the hill outside and at both ends, which are open at the flat. As drawn it is
    /// only the levelled hill, lowered under the pipe's own mesh, which 1 m terrain would poke through.
    /// </summary>
    public sealed class PipeSnow : ITerrainEdit
    {
        /// <summary>the deck along each lip (m; FIS: 8 at least), and the grade of the banks</summary>
        public const double Deck = 8, Bank = 0.9;
        /// <summary>past the banks the levelled hill eases back to the natural snow over this (m)</summary>
        const double Ease = 8;
        /// <summary>how far the drawn snow lies under the mesh, and how far inside the mesh's edge it gets there (m)</summary>
        const double Sunk = 0.5, SunkOver = 2;

        readonly PipeShape _pipe;
        readonly bool _drawn;
        readonly double _half, _endBank, _planLength;
        // the snow before this, sampled once on the whole metres: chunks read an edit from worker threads, and the ground
        // it goes into would read itself
        readonly double[] _natural;
        readonly int _x0, _y0, _nx;

        public double MinX { get; }
        public double MinY { get; }
        public double MaxX { get; }
        public double MaxY { get; }

        /// <summary>on `natural`, the ground before this is built; `drawn` for the terrain's chunks, else for the ridden ground</summary>
        public PipeSnow(PipeShape pipe, Func<double, double, double> natural, bool drawn = false)
        {
            _pipe = pipe; _drawn = drawn;
            _half = pipe.HalfWidth + Deck + pipe.Spec.Wall / Bank;
            _endBank = pipe.Spec.Wall / pipe.CosPitch / Bank;
            _planLength = pipe.Length * pipe.CosPitch + pipe.Spec.Wall * pipe.SinPitch;
            MinX = MinY = double.PositiveInfinity; MaxX = MaxY = double.NegativeInfinity;
            foreach (double along in new[] { -_endBank - Ease, _planLength + _endBank + Ease })
                foreach (double across in new[] { -_half - Ease, _half + Ease })
                {
                    pipe.FromPlan(along, across, out double dx, out double dy);
                    MinX = Math.Min(MinX, pipe.X + dx); MaxX = Math.Max(MaxX, pipe.X + dx);
                    MinY = Math.Min(MinY, pipe.Y + dy); MaxY = Math.Max(MaxY, pipe.Y + dy);
                }
            _x0 = (int)Math.Floor(MinX) - 1; _y0 = (int)Math.Floor(MinY) - 1;
            _nx = (int)Math.Ceiling(MaxX) + 3 - _x0;
            int ny = (int)Math.Ceiling(MaxY) + 3 - _y0;
            _natural = new double[_nx * ny];
            for (int k = 0; k < _natural.Length; k++) _natural[k] = natural(_x0 + k % _nx, _y0 + k / _nx);
        }

        public double Offset(double x, double y, out double gx, out double gy)
        {
            const double e = 0.5; // half the natural samples' spacing
            _pipe.Plan(x, y, out double along, out double across);
            double along1 = 0, across1 = 0;
            double fill = _drawn ? -Sunk * Inside(along, across, SunkOver) : Fill(along, across, out along1, out across1);
            _pipe.FromPlan(along1, across1, out gx, out gy);
            gx += (Level(x + e, y) - Level(x - e, y)) / (2 * e);
            gy += (Level(x, y + e) - Level(x, y - e)) / (2 * e);
            return Level(x, y) + fill;
        }

        /// <summary>the walls, decks and banks over the levelled hill (m), and their slope along and across the pipe's line</summary>
        double Fill(double along, double across, out double slopeAlong, out double slopeAcross)
        {
            slopeAlong = slopeAcross = 0;
            double out1 = Math.Abs(across) - _pipe.HalfWidth - Deck;
            double h, rise; // the cross-section, square to the hill
            if (out1 > 0) { h = _pipe.Spec.Wall - out1 * Bank; rise = -Bank * Math.Sign(across); }
            else
            {
                var c = _pipe.Under(across, out _);
                h = c.Height; rise = Math.Abs(across) < _pipe.HalfWidth ? Math.Tan(c.Wall) : 0;
            }
            if (h <= 0) return 0;
            // the ends lean with the pipe, square to it, so a higher place on the wall ends further down the hill. Each height
            // comes down over the same run, so off the middle the foot of the wall is a rise to roll in over, not a kicker
            double up = h * _pipe.SinPitch - along, down = along - h * _pipe.SinPitch - _pipe.Length * _pipe.CosPitch;
            double past = Math.Max(0, Math.Max(up, down)), end = past > 0 ? (up > 0 ? 1 : -1) : 0;
            double full = h / _pipe.CosPitch, left = 1 - past / _endBank;
            if (left <= 0) return 0;
            slopeAlong = end * full / _endBank;
            slopeAcross = rise * (left / _pipe.CosPitch - end * _pipe.SinPitch * full / _endBank);
            return full * left;
        }

        /// <summary>the hill from the natural snow to the pipe's own plane (m), all of it inside the banks' feet</summary>
        double Level(double x, double y)
        {
            _pipe.Plan(x, y, out double along, out double across);
            double w = Inside(along, across, -Ease);
            return w > 0 ? w * (_pipe.Z - along * _pipe.SinPitch / _pipe.CosPitch - Natural(x, y)) : 0;
        }

        /// <summary>0 at the banks' feet to 1 `over` m inside them; a negative `over`: 1 at the feet, 0 that far outside</summary>
        double Inside(double along, double across, double over)
        {
            // at the ends the drawn hill comes up to meet the flat, which has no bank there
            double ends = over > 0
                ? Math.Min(along, _pipe.Length * _pipe.CosPitch - along)
                : Math.Min(along, _planLength - along) + _endBank;
            double d = Math.Min(ends, _half - Math.Abs(across));
            return over > 0 ? Geom2D.SmoothStep(d, 0, over) : Geom2D.SmoothStep(d, over, 0);
        }

        double Natural(double x, double y)
        {
            double fx = x - _x0, fy = y - _y0;
            int i = (int)fx, j = (int)fy, k = j * _nx + i;
            fx -= i; fy -= j;
            double Row(int at) => _natural[at] + (_natural[at + 1] - _natural[at]) * fx;
            return Row(k) + (Row(k + _nx) - Row(k)) * fy;
        }
    }
}
