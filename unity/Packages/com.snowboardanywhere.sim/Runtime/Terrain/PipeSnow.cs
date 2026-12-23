using System;

namespace SnowboardAnywhere.Sim
{
    /// <summary>
    /// The snow shaped round a <see cref="PipeShape"/>: under its walls and a deck along each lip the hill is moved to the
    /// pipe's own shape, bumps and all; past the decks it is cut or filled only where it lies outside a bank up or down from
    /// the deck's edge, so a pipe in a trench keeps the trench's sides; and past both ends, which are open at the flat, what
    /// it adds fades out. As drawn the snow is the same outside <see cref="Edge"/> and <see cref="Run"/>, and sunk
    /// under the pipe's own mesh inside them, where 1 m terrain would poke through.
    /// </summary>
    public sealed class PipeSnow : IParkFeature
    {
        /// <summary>the deck along each lip (m; FIS: 8 at least), and the grade of the banks</summary>
        public const double Deck = 8, Bank = 0.9;
        /// <summary>
        /// how far inside the decks' outer edge the pipe's mesh ends, and inside the mesh's edge the drawn snow starts to sink
        /// (m): over a 1 m cell's diagonal, so no sunk corner opens a gap
        /// </summary>
        const double Overlap = 1.5;
        /// <summary>how far the drawn snow lies under the lower of the hill and the flat (m)</summary>
        const double Sunk = 0.5;
        /// <summary>the banks reach at most this many times as far as on an even hill, and ease into the hill over the last (m)</summary>
        const double BankReach = 1.5, Ease = 8;
        /// <summary>the share of the run past an end that rounds off its top, and its foot</summary>
        const double Round = 0.25;
        /// <summary>the groomed lane above the pipe, the way in (m)</summary>
        const double LaneLead = 40;

        readonly PipeShape _pipe;
        readonly bool _drawn;
        readonly double _deckEdge, _half, _planLength, _tan;
        // the snow before this, sampled once on the whole metres: chunks read an edit from worker threads, and the ground
        // it goes into would read itself
        readonly double[] _natural;
        readonly int _x0, _y0, _nx;

        public double MinX { get; }
        public double MinY { get; }
        public double MaxX { get; }
        public double MaxY { get; }

        /// <summary>where the pipe's mesh ends: plan metres either side of its centre, and past the end of each height's wall</summary>
        public double Edge => _deckEdge - Overlap;
        public double Run { get; }

        /// <summary>false when the ground has no height somewhere under it</summary>
        public bool Whole => Array.TrueForAll(_natural, double.IsFinite);

        /// <summary>on `natural`, the ground before this is built; `drawn` for the terrain's chunks, else for the ridden ground</summary>
        public PipeSnow(PipeShape pipe, Func<double, double, double> natural, bool drawn = false)
        {
            _pipe = pipe; _drawn = drawn;
            _deckEdge = pipe.HalfWidth + Deck;
            _half = _deckEdge + BankReach * pipe.Spec.Wall / Bank + Ease;
            _tan = pipe.SinPitch / pipe.CosPitch;
            Run = pipe.Spec.Wall / pipe.CosPitch / Bank / (1 - Round); // rounded, and no steeper than a bank
            _planLength = pipe.Length * pipe.CosPitch;
            MinX = MinY = double.PositiveInfinity; MaxX = MaxY = double.NegativeInfinity;
            // a lip leans down the hill, so its end is further down than the flat's
            foreach (double along in new[] { -Run, _planLength + pipe.Spec.Wall * pipe.SinPitch + Run })
                foreach (double across in new[] { -_half, _half })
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
            gx = gy = 0;
            if (x < MinX || x > MaxX || y < MinY || y > MaxY) return 0;
            _pipe.Plan(x, y, out double along, out double across);
            if (Math.Abs(across) >= _deckEdge)
            {
                gx = (Banked(x + e, y) - Banked(x - e, y)) / (2 * e);
                gy = (Banked(x, y + e) - Banked(x, y - e)) / (2 * e);
                return Banked(x, y);
            }
            double offset = Shaped(along, across, out double slopeAlong, out double slopeAcross);
            _pipe.FromPlan(slopeAlong, slopeAcross, out gx, out gy);
            if (!_drawn) return offset;
            // the slope stays the ridden snow's: where the two differ the mesh covers it
            double sunk = Math.Min(0, Plane(along) - Natural(x, y)) - Sunk;
            return offset + (sunk - offset) * Covered(along, across);
        }

        /// <summary>the snow with this built (pack metres), as ridden or as drawn</summary>
        public double Height(double x, double y) => Natural(x, y) + Offset(x, y, out _, out _);

        /// <summary>whether (x, y) is on the pipe, its decks and ends, or where the hill beside them was moved</summary>
        public bool Covers(double x, double y)
        {
            _pipe.Plan(x, y, out double along, out double across);
            return Math.Abs(across) < _deckEdge && Past(along, 0, out _) < Run || Offset(x, y, out _, out _) != 0;
        }

        /// <summary>the pipe's flat drawn out to a plane</summary>
        double Plane(double along) => _pipe.Z - along * _tan;

        /// <summary>
        /// what the pipe and its decks add to the hill (m), and its slope along and across the pipe's line. Past an end it is
        /// what they add at that end, fading out: the hill's own bends go on under it, so where it levels off below the pipe
        /// there is no dip and no kicker.
        /// </summary>
        double Shaped(double along, double across, out double slopeAlong, out double slopeAcross)
        {
            const double e = 0.5; // half the natural samples' spacing
            var c = _pipe.Under(across, out _);
            double rise = Math.Abs(across) < _pipe.HalfWidth ? Math.Tan(c.Wall) : 0;
            double past = Past(along, c.Height, out int end), at = along + end * past;
            double add = Plane(at) + c.Height / _pipe.CosPitch - NaturalAt(at, across), left = Fade(past / Run, out double fall);
            double hillAlong = (NaturalAt(at + e, across) - NaturalAt(at - e, across)) / (2 * e);
            double hillAcross = (NaturalAt(at, across + e) - NaturalAt(at, across - e)) / (2 * e);
            double lean = end == 0 ? 0 : rise * _pipe.SinPitch; // how fast the end moves down the hill across the wall
            fall *= add / Run;
            slopeAlong = end == 0 ? -_tan - hillAlong : -end * fall;
            slopeAcross = left * (rise / _pipe.CosPitch - hillAcross - lean * (_tan + hillAlong)) + end * lean * fall;
            return left * add;
        }

        /// <summary>what the banks past the decks add to the hill (m); past an end as <see cref="Shaped"/></summary>
        double Banked(double x, double y)
        {
            _pipe.Plan(x, y, out double along, out double across);
            double beyond = Math.Abs(across) - _deckEdge;
            if (beyond < 0) return Shaped(along, across, out _, out _);
            double height = Math.Max(0, (BankAt(along, across, beyond) - Plane(along)) * _pipe.CosPitch);
            double past = Past(along, height, out int end), at = along + end * past;
            return (BankAt(at, across, beyond) - NaturalAt(at, across)) * Fade(past / Run, out _)
                * Geom2D.SmoothStep(_half - Math.Abs(across), 0, Ease);
        }

        /// <summary>the hill cut and filled to within a bank's slope of the deck's edge, `beyond` m past it</summary>
        double BankAt(double along, double across, double beyond)
        {
            double deck = Plane(along) + _pipe.Spec.Wall / _pipe.CosPitch, reach = beyond * Bank / _pipe.CosPitch;
            return Math.Clamp(NaturalAt(along, across), deck - reach, deck + reach);
        }

        /// <summary>
        /// plan metres past the pipe's end at `height`, 0 between them; `end` 1 past the uphill one, -1 past the downhill one.
        /// The ends lean with the pipe, square to it, so a higher place on the wall ends further down the hill. Each height
        /// comes down over the same run, so off the middle the foot of the wall is a rise to roll in over, not a kicker.
        /// </summary>
        double Past(double along, double height, out int end)
        {
            double lean = height * _pipe.SinPitch, up = lean - along, down = along - lean - _planLength;
            end = up > 0 ? 1 : down > 0 ? -1 : 0;
            return Math.Max(0, Math.Max(up, down));
        }

        /// <summary>1 at 0 down to 0 at 1, straight but for its rounded ends; its slope into `d`</summary>
        static double Fade(double at, out double d)
        {
            const double steep = 1 / (1 - Round);
            d = 0;
            if (at <= 0) return 1;
            if (at >= 1) return 0;
            double near = Math.Min(at, 1 - at), part = Math.Min(1, near / Round);
            d = -steep * part;
            double gone = near < Round ? near * part * steep / 2 : steep * (near - Round / 2);
            return at < 0.5 ? 1 - gone : gone;
        }

        /// <summary>0 to 1 over <see cref="Overlap"/> m from as far inside the mesh's edge</summary>
        double Covered(double along, double across)
        {
            double inside = Math.Min(Edge - Math.Abs(across), Run - Past(along, _pipe.Under(across, out _).Height, out _));
            return Geom2D.SmoothStep(inside, Overlap, 2 * Overlap);
        }

        double NaturalAt(double along, double across)
        {
            _pipe.FromPlan(along, across, out double dx, out double dy);
            return Natural(_pipe.X + dx, _pipe.Y + dy);
        }

        double Natural(double x, double y)
        {
            double fx = x - _x0, fy = y - _y0;
            int i = (int)fx, j = (int)fy, k = j * _nx + i;
            fx -= i; fy -= j;
            double Row(int at) => _natural[at] + (_natural[at + 1] - _natural[at]) * fx;
            return Row(k) + (Row(k + _nx) - Row(k)) * fy;
        }

        public void LaneEnd(out double x, out double y)
        {
            _pipe.FromPlan(_planLength + Run, 0, out double dx, out double dy);
            x = _pipe.X + dx; y = _pipe.Y + dy;
        }

        /// <summary>its lane stands alone: a pipe is no part of a park's lines</summary>
        public void JoinLane(IParkFeature above) { }

        /// <summary>
        /// a record for the shader's park table: the groomed lane from the way in to the way out, as wide as the decks and their
        /// banks, and no length, so the shader leaves the shape to the chunks (rows as <see cref="JumpShape.Pack"/>)
        /// </summary>
        public void Pack(double[] dst, int at)
        {
            Array.Clear(dst, at, JumpShape.PackedLength);
            _pipe.FromPlan(1, 0, out double ux, out double uy);
            dst[at] = _pipe.X; dst[at + 1] = _pipe.Y; dst[at + 2] = ux; dst[at + 3] = uy; dst[at + 4] = _tan;
            int lane = at + JumpShape.LaneRow;
            dst[lane] = 1; dst[lane + 1] = _half - Ease; dst[lane + 2] = -LaneLead; dst[lane + 3] = _planLength + Run + JumpShape.LaneTail;
            dst[at + JumpShape.MarkRow + 2] = JumpShape.NoMark;
        }
    }
}
