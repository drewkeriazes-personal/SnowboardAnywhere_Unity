using System;
using static SnowboardAnywhere.Sim.Tuning;

namespace SnowboardAnywhere.Sim
{
    /// <summary>
    /// A place on a pipe's cross-section: metres right of the centre, height square to the hill, the wall's angle (rad, + on
    /// the right wall) and its curvature (1/m)
    /// </summary>
    public readonly struct PipeSection
    {
        public readonly double Across, Height, Wall, Curve;

        public PipeSection(double across, double height, double wall, double curve)
        {
            Across = across; Height = height; Wall = wall; Curve = curve;
        }
    }

    /// <summary>
    /// A halfpipe: one curve (a flat, then a quarter ellipse each side cut off at the lip's angle) pulled straight down a hill
    /// of constant pitch. It unrolls without stretching into a flat sheet, S metres down the pipe and U metres across the
    /// curve from its centre, + to the right looking down. Its flat lies at the hill's level; <see cref="PipeSnow"/> is the
    /// snow built up round it.
    /// </summary>
    public sealed class PipeShape
    {
        /// <summary>degrees: the steepest hill it goes on, and lip (nearer vertical a yaw no longer says where the board points)</summary>
        public const double HillMax = 30, LipMax = 85;
        /// <summary>the arc length table's cells: a place on the wall is exact to about 0.01 mm</summary>
        const int Cells = 512;

        public readonly PipeSpec Spec;
        /// <summary>the flat's centre at the uphill end (pack metres), and the heading down the pipe (rad)</summary>
        public readonly double X, Y, Z, Heading;
        public readonly double SinPitch, CosPitch;
        /// <summary>the hill it is built down (degrees)</summary>
        public double HillDeg => Math.Asin(SinPitch) / D2R;
        /// <summary>half the width lip to lip, and the lip's U (metres along the curve)</summary>
        public readonly double HalfWidth, LipU;
        public double Length => Spec.Length;

        readonly double _sinH, _cosH, _halfFlat, _a, _b, _lipAt;
        readonly double[] _arc = new double[Cells + 1];

        PipeShape(PipeSpec spec, double x, double y, double z, double heading, double pitch, double lipAt)
        {
            Spec = spec; X = x; Y = y; Z = z; Heading = heading;
            _sinH = Math.Sin(heading); _cosH = Math.Cos(heading); SinPitch = Math.Sin(pitch); CosPitch = Math.Cos(pitch);
            HalfWidth = spec.Width / 2; _halfFlat = spec.Flat / 2; _lipAt = lipAt;
            _a = (HalfWidth - _halfFlat) / Math.Sin(lipAt); _b = spec.Wall / (1 - Math.Cos(lipAt));
            double cell = lipAt / Cells;
            for (int i = 0; i < Cells; i++) // Simpson's rule over each cell
                _arc[i + 1] = _arc[i] + (Rate(i * cell) + 4 * Rate((i + 0.5) * cell) + Rate((i + 1) * cell)) * cell / 6;
            LipU = _halfFlat + _arc[Cells];
        }

        /// <summary>
        /// The pipe of `spec` with its uphill end at (x, y, z), down `heading` (radians clockwise from north) on a hill of
        /// `hillDeg`; null on a hill or a size it cannot be built with (no ellipse is that steep at the lip for so high a wall
        /// in so little width).
        /// </summary>
        public static PipeShape Build(PipeSpec spec, double x, double y, double z, double heading, double hillDeg)
        {
            double reach = (spec.Width - spec.Flat) / 2;
            // the ellipse ends where its slope is the lip's: with t the tangent of half its angle there, 2 / (1 - t^2) = k
            double k = Math.Tan(spec.Lip * D2R) * reach / spec.Wall;
            bool fits = hillDeg >= 0 && hillDeg <= HillMax && spec.Lip > 0 && spec.Lip <= LipMax && spec.Wall > 0 && spec.Length > 0
                && reach > 0 && k > 2 && double.IsFinite(k) && double.IsFinite(x + y + z + heading);
            return fits ? new PipeShape(spec, x, y, z, heading, hillDeg * D2R, 2 * Math.Atan(Math.Sqrt(1 - 2 / k))) : null;
        }

        /// <summary>the curve's length per radian of the ellipse's angle</summary>
        double Rate(double angle) => Geom2D.Length(_a * Math.Cos(angle), _b * Math.Sin(angle));

        /// <summary>the cross-section `u` metres along the curve (past a lip: the lip's)</summary>
        public PipeSection At(double u)
        {
            double arc = Math.Abs(u) - _halfFlat;
            return arc > 0 ? OnWall(Geom2D.Sign(u), AngleAt(arc)) : new PipeSection(u, 0, 0, 0);
        }

        /// <summary>the cross-section `across` metres right of the centre (past a lip: the lip's), and its U</summary>
        public PipeSection Under(double across, out double u)
        {
            u = across;
            double wall = Math.Abs(across) - _halfFlat;
            if (!(wall > 0)) return new PipeSection(across, 0, 0, 0);
            double angle = Math.Min(_lipAt, Math.Asin(Math.Min(1, wall / _a))), cell = angle / _lipAt * Cells;
            int i = Math.Min(Cells - 1, (int)cell);
            u = Geom2D.Sign(across) * (_halfFlat + _arc[i] + (_arc[i + 1] - _arc[i]) * (cell - i));
            return OnWall(Geom2D.Sign(across), angle);
        }

        PipeSection OnWall(int side, double angle)
        {
            double s = Math.Sin(angle), c = Math.Cos(angle), rate = Rate(angle);
            double wall = Math.Atan2(_b * s, _a * c), curve = _a * _b / (rate * rate * rate);
            return new PipeSection(side * (_halfFlat + _a * s), _b * (1 - c), side * wall, curve);
        }

        double AngleAt(double arc)
        {
            if (arc >= _arc[Cells]) return _lipAt;
            int i = Array.BinarySearch(_arc, arc);
            if (i < 0) i = ~i - 1;
            return (i + (arc - _arc[i]) / (_arc[i + 1] - _arc[i])) * _lipAt / Cells;
        }

        /// <summary>plan metres down the pipe's line from its uphill end, and right of it</summary>
        public void Plan(double x, double y, out double along, out double across)
        {
            double dx = x - X, dy = y - Y;
            along = dx * _sinH + dy * _cosH; across = dx * _cosH - dy * _sinH;
        }

        /// <summary>a plan vector (or a slope) along and across the pipe's line, in pack x and y</summary>
        public void FromPlan(double along, double across, out double x, out double y)
        {
            x = along * _sinH + across * _cosH; y = along * _cosH - across * _sinH;
        }

        /// <summary>the place on the sheet at pack (x, y); false outside the pipe's ends and lips</summary>
        public bool SheetAt(double x, double y, out double s, out double u)
        {
            Plan(x, y, out double along, out double across);
            var c = Under(across, out u);
            s = (along - c.Height * SinPitch) / CosPitch;
            return s >= 0 && s <= Length && Math.Abs(across) <= HalfWidth;
        }

        /// <summary>the pack point `down` metres down the pipe, `across` right of its centre and `height` square off the hill</summary>
        public void Point(double down, double across, double height, out double x, out double y, out double z)
        {
            FromPlan(down * CosPitch + height * SinPitch, across, out double dx, out double dy);
            x = X + dx; y = Y + dy; z = Z - down * SinPitch + height * CosPitch;
        }

        /// <summary>a pack point as <see cref="Point"/> takes it: down the pipe, right of its centre, and square off the hill</summary>
        public void Section(double x, double y, double z, out double down, out double across, out double height)
        {
            Plan(x, y, out double along, out across);
            double dz = z - Z;
            down = along * CosPitch - dz * SinPitch; height = along * SinPitch + dz * CosPitch;
        }

        /// <summary>how far from the centre the wall is (m) at a height above the flat, up to the lip's</summary>
        public double WallAt(double height) =>
            _halfFlat + _a * Math.Sin(Math.Acos(1 - Math.Clamp(height, 0, Spec.Wall) / _b));

        public PipeFrame FrameAt(in PipeSection c) => new PipeFrame(_sinH, _cosH, SinPitch, CosPitch, c.Wall);
    }
}
