using System;
using System.Collections.Generic;

namespace SnowboardAnywhere.Sim
{
    /// <summary>a park jib: a round steel rail or a wide box</summary>
    public enum JibType { Rail, Box }

    /// <summary>a jib's line from its uphill end, relative to gravity (the park's names: Wikipedia, Terrain park)</summary>
    public enum JibProfile { Flat, Down, FlatDown, DownFlatDown, Kinked, Rainbow, UpDown, UpFlatDown }

    /// <summary>
    /// what a rail is made of: a round pipe, a flat steel bar, two pipes side by side, or one fat pipe lying in the snow
    /// </summary>
    public enum RailTop { Round, FlatBar, Double, Tube }

    /// <summary>
    /// A rail or box set in the snow: its grind line, straight in plan down <see cref="Heading"/> from its uphill end at
    /// (<see cref="X"/>, <see cref="Y"/>), and the snow built round it as a terrain edit. Along the line the snow is a ramp
    /// up to the uphill end (buried <see cref="Buried"/> under the top, so a rider can ride straight on, as park crews bury
    /// the ends), a deck <see cref="Stand"/> under the top along the feature (built up under a level part on a pitch), and an
    /// outrun: the deck on <see cref="OutPad"/> past the end, then a run-out back to the hill; across it a flat shoulder each side, then packed-snow sides at <see cref="SideDeg"/>. The
    /// entry height is the least that keeps the deck on or above the hill, so the edit only ever fills.
    /// </summary>
    public sealed class JibShape : IParkFeature
    {
        /// <summary>the top's height over the snow at the buried uphill end, and the stretch it rises to the full stand over (m)</summary>
        public const double Buried = 0.08, StandIn = 1.5;
        /// <summary>the flat shoulder beside the feature (m), the sides' angle, the ramp's extra grade over the hill and the run-out's</summary>
        public const double Shoulder = 1.2, SideDeg = 35, RampDeg = 10, RunOutDeg = 12;
        /// <summary>the outrun: the deck runs on at the end's height this far (m) before the run-out, a pad to drop onto</summary>
        public const double OutPad = 3;
        /// <summary>
        /// the groomed lane: half its width (one groomer pass: a PistenBully 600's tiller is 6.4 m), its in-run before the
        /// uphill end (a jib is ridden on slower than a jump, so shorter than <see cref="JumpShape.MinLead"/> allows), and how
        /// far it runs past the run-out (m)
        /// </summary>
        public const double LaneHalf = 3.2, LaneLeadMin = 12, LaneTail = 8;
        /// <summary>a down part's grade: the hill's, held to this range (deg)</summary>
        public const double DownMin = 5, DownMax = 30;
        /// <summary>
        /// the most a hill may climb under a jib (deg): a park bench the elevation model puts a few degrees uphill is one
        /// the cat built level, so the deck fills it; past this the feature is in the wrong place
        /// </summary>
        public const double UpMax = 6;
        /// <summary>
        /// the sprayed strokes on the run-up, in line with the feature (m before its uphill end), and how far the line across
        /// that end reaches past the top's sides: from the feature above the top is edge-on, the paint on the snow is not
        /// </summary>
        public const double MarkRunUp = 9, MarkGap = 1, MarkOver = 0.7;
        /// <summary>a rainbow's arch over its chord (m), and an up part's grade (deg over level)</summary>
        public const double Arch = 0.5, UpDeg = 8;
        /// <summary>
        /// the top a type has when the pack gives no width (m): an 80 mm rail (park rails in photos run 2.5 to 4 inch pipe and
        /// bar) and a 45 cm box; a 10 cm flat bar, two pipes 20 cm across, a 40 cm tube; and the widths that are taken
        /// </summary>
        public const double RailWidth = 0.08, BoxWidth = 0.45, BarWidth = 0.1, DoubleWidth = 0.2, TubeWidth = 0.4,
            MinWidth = 0.05, MaxWidth = 3;
        /// <summary>how much of a tube stands out of the snow</summary>
        const double TubeOut = 0.8;
        const double D2R = Math.PI / 180;

        public readonly JibType Type;
        public readonly JibProfile Profile;
        /// <summary>a rail's make; Round on a box</summary>
        public readonly RailTop Top;
        /// <summary>the uphill end (pack metres) and the way down the line (radians clockwise from north)</summary>
        public readonly double X, Y, Heading;
        /// <summary>the feature's length along itself (m) and its length in plan</summary>
        public readonly double Length, PlanLength;
        /// <summary>the hill's grade under it (degrees downhill) and the natural snow's height at the uphill end</summary>
        public readonly double HillDeg, Z0;
        /// <summary>
        /// the top's height over the deck along the feature (m), and half the top's width a board rides on
        /// </summary>
        public readonly double Stand, HalfTop;
        /// <summary>
        /// how far off the middle a board still lies flat on the top with nothing to pull it either way (m), and how fast the
        /// balance runs on it: a box wider than <see cref="BoxWidth"/> holds him where he lands and tips him slower
        /// </summary>
        public readonly double FlatHalf, Calm;
        /// <summary>the top's height over the hill at the uphill end (m)</summary>
        public readonly double Entry;
        /// <summary>plan distances of the top's vertices from the uphill end: its kinks, and the rainbow's arch points</summary>
        public IReadOnlyList<double> Breaks => _s;
        public double MinX { get; }
        public double MinY { get; }
        public double MaxX { get; }
        public double MaxY { get; }

        /// <summary>how far before the uphill end its groomed lane starts (m): <see cref="LaneLeadMin"/>, or up to the feature above</summary>
        public double LaneLead { get; private set; } = LaneLeadMin;

        readonly double _ux, _uy, _tanHill, _tanSide, _halfDeck, _ramp, _runOut, _o0, _oL;
        /// <summary>the top's vertices: plan distance from the uphill end, and height over the uphill end's top</summary>
        readonly double[] _s, _z;

        JibShape(JibType type, JibProfile profile, double length, double x, double y, double heading, double hillDeg, double z0,
            double width, RailTop top)
        {
            Type = type; Profile = profile; Length = length; X = x; Y = y; Heading = heading; HillDeg = hillDeg; Z0 = z0;
            Top = type == JibType.Rail ? top : RailTop.Round;
            HalfTop = (width >= MinWidth && width <= MaxWidth ? width : UsualWidth(type, Top)) / 2;
            Stand = type == JibType.Box ? 0.4 : Top == RailTop.Tube ? 2 * HalfTop * TubeOut : 0.55;
            bool wide = type == JibType.Box && 2 * HalfTop > BoxWidth;
            FlatHalf = wide ? HalfTop - BoxWidth / 2 : 0;
            Calm = wide ? BoxWidth / (2 * HalfTop) : 1;
            _ux = Math.Sin(heading); _uy = Math.Cos(heading);
            _tanHill = Math.Tan(hillDeg * D2R); _tanSide = Math.Tan(SideDeg * D2R);
            _halfDeck = HalfTop + Shoulder;
            (_s, _z) = Vertices(profile, length, hillDeg);
            PlanLength = _s[_s.Length - 1];
            double entry = 0;
            for (double s = 0; s <= PlanLength + 1e-9; s += 0.05)
                entry = Math.Max(entry, StandAt(s) - TopRise(s) - s * _tanHill);
            Entry = entry;
            _o0 = Entry - Buried;
            _oL = Deck(PlanLength);
            _ramp = Math.Max(2, Math.Min(10, _o0 / Math.Tan(RampDeg * D2R)));
            _runOut = Math.Max(3, Math.Min(20, _oL / Math.Tan(RunOutDeg * D2R) + 2)) + OutPad;
            double oMax = Math.Max(_o0, _oL);
            for (double s = 0; s <= PlanLength; s += 0.25) oMax = Math.Max(oMax, Deck(s));
            double half = _halfDeck + oMax / _tanSide;
            double minX = double.PositiveInfinity, minY = double.PositiveInfinity, maxX = double.NegativeInfinity, maxY = double.NegativeInfinity;
            foreach (double s in new[] { -_ramp, PlanLength + _runOut })
                foreach (double t in new[] { -half, half })
                {
                    double px = x + _ux * s + _uy * t, py = y + _uy * s - _ux * t;
                    minX = Math.Min(minX, px); minY = Math.Min(minY, py); maxX = Math.Max(maxX, px); maxY = Math.Max(maxY, py);
                }
            MinX = minX; MinY = minY; MaxX = maxX; MaxY = maxY;
        }

        /// <summary>
        /// The jib of `type` and `profile`, `length` m along itself, from its uphill end at (x, y) heading `heading`
        /// (radians clockwise from north) on a hill of `hillDeg` whose natural snow there is at `z0`; null for a length
        /// that is not positive and finite, or a hill steeper than <see cref="DownMax"/> or climbing more than <see cref="UpMax"/>.
        /// `width` is the top's (m), a rail's `top` its make; a width of none or no real one is the type's usual.
        /// </summary>
        public static JibShape Build(JibType type, JibProfile profile, double length, double x, double y, double heading,
            double hillDeg, double z0, double width = 0, RailTop top = RailTop.Round)
        {
            if (!(length > 0 && length < 100) || !(hillDeg >= -UpMax && hillDeg <= DownMax) || double.IsNaN(z0)) return null;
            return new JibShape(type, profile, length, x, y, heading, hillDeg, z0, width, top);
        }

        static double UsualWidth(JibType type, RailTop top) => type == JibType.Box ? BoxWidth : top switch
        {
            RailTop.FlatBar => BarWidth,
            RailTop.Double => DoubleWidth,
            RailTop.Tube => TubeWidth,
            _ => RailWidth,
        };

        /// <summary>the parts of each profile: share of the length and whether it is level (0), runs down (-1) or up (+1)</summary>
        static (double share, int way)[] Parts(JibProfile p) => p switch
        {
            JibProfile.Flat => new[] { (1.0, 0) },
            JibProfile.Down => new[] { (1.0, -1) },
            JibProfile.FlatDown => new[] { (0.4, 0), (0.6, -1) },
            JibProfile.DownFlatDown => new[] { (1 / 3.0, -1), (1 / 3.0, 0), (1 / 3.0, -1) },
            JibProfile.Kinked => new[] { (0.25, 0), (0.5, -1), (0.25, 0) },
            JibProfile.UpDown => new[] { (0.5, 1), (0.5, -1) },
            JibProfile.UpFlatDown => new[] { (1 / 3.0, 1), (1 / 3.0, 0), (1 / 3.0, -1) },
            _ => null,
        };

        static (double[] s, double[] z) Vertices(JibProfile profile, double length, double hillDeg)
        {
            var s = new List<double> { 0 };
            var z = new List<double> { 0 };
            if (profile == JibProfile.Rainbow)
            {
                const int n = 12; // a level chord with a circular-ish arch, near enough as a parabola over 12 segments
                for (int i = 1; i <= n; i++)
                {
                    double u = (double)i / n;
                    s.Add(length * u); z.Add(4 * Arch * u * (1 - u));
                }
                return (s.ToArray(), z.ToArray());
            }
            double tanDown = Math.Tan(Math.Max(DownMin, Math.Min(DownMax, hillDeg)) * D2R), tanUp = Math.Tan(UpDeg * D2R);
            foreach (var (share, way) in Parts(profile))
            {
                double grade = way < 0 ? -tanDown : way > 0 ? tanUp : 0, plan = share * length * (1 / Math.Sqrt(1 + grade * grade));
                s.Add(s[s.Count - 1] + plan);
                z.Add(z[z.Count - 1] + plan * grade);
            }
            return (s.ToArray(), z.ToArray());
        }

        /// <summary>the top over the uphill end's top at plan distance `s` (clamped to the feature), its grade into `slope`</summary>
        public double TopRise(double s, out double slope)
        {
            int i = 1;
            while (i < _s.Length - 1 && _s[i] < s) i++;
            double ds = _s[i] - _s[i - 1];
            slope = (_z[i] - _z[i - 1]) / ds;
            double f = Math.Max(0, Math.Min(1, (s - _s[i - 1]) / ds));
            return _z[i - 1] + (_z[i] - _z[i - 1]) * f;
        }

        double TopRise(double s) => TopRise(s, out _);

        /// <summary>the top's height (pack metres) at plan distance `s`, its grade (dz per plan metre) into `slope`</summary>
        public double TopAt(double s, out double slope) => Z0 + Entry + TopRise(s, out slope);

        /// <summary>the plan distance `s` down the line and `t` to its right of (x, y)</summary>
        public void Local(double x, double y, out double s, out double t)
        {
            double dx = x - X, dy = y - Y;
            s = dx * _ux + dy * _uy;
            t = dx * _uy - dy * _ux;
        }

        /// <summary>the point on the line at plan distance `s` and `t` to its right</summary>
        public void Point(double s, double t, out double x, out double y)
        {
            x = X + _ux * s + _uy * t;
            y = Y + _uy * s - _ux * t;
        }

        /// <summary>the top's height over the deck under it at plan distance `s`: buried at the uphill end, full after StandIn</summary>
        public double StandAt(double s) => Buried + (Stand - Buried) * Smooth(s / StandIn, out _);

        /// <summary>the deck's height over the hill along the feature</summary>
        double Deck(double s) => Entry + TopRise(s) - StandAt(s) + s * _tanHill;

        /// <summary>the snow's height over the hill along the line, and its grade into `d`</summary>
        double Along(double s, out double d)
        {
            d = 0;
            if (s <= -_ramp || s >= PlanLength + _runOut) return 0;
            if (s < 0)
            {
                double v = Smooth((s + _ramp) / _ramp, out double dv);
                d = _o0 * dv / _ramp;
                return _o0 * v;
            }
            if (s > PlanLength)
            {
                double fall = _runOut - OutPad, v = Smooth((s - PlanLength - OutPad) / fall, out double dv);
                d = -_oL * dv / fall;
                return _oL * (1 - v);
            }
            double rise = TopRise(s, out double slope);
            Smooth(s / StandIn, out double ds);
            d = slope - (Stand - Buried) * ds / StandIn + _tanHill;
            return Entry + rise - StandAt(s) + s * _tanHill;
        }

        public void LaneEnd(out double x, out double y) => Point(PlanLength + _runOut, 0, out x, out y);

        public void JoinLane(IParkFeature above)
        {
            above.LaneEnd(out double ex, out double ey);
            Local(ex, ey, out double s, out _);
            if (-s > LaneLeadMin && -s <= JumpShape.MaxJoin) LaneLead = -s;
        }

        /// <summary>
        /// a record for the shader's park table: its line, its lane and its run-up's spray, with no length, so the shader draws the
        /// corduroy and the paint and leaves the shape to the chunks' heights and normals (rows as <see cref="JumpShape.Pack"/>)
        /// </summary>
        public void Pack(double[] dst, int at)
        {
            Array.Clear(dst, at, JumpShape.PackedLength);
            dst[at] = X; dst[at + 1] = Y; dst[at + 2] = _ux; dst[at + 3] = _uy;
            dst[at + 4] = _tanHill;
            int lane = at + JumpShape.LaneRow, mark = at + JumpShape.MarkRow;
            dst[lane] = 1; dst[lane + 1] = LaneHalf; dst[lane + 2] = -LaneLead; dst[lane + 3] = PlanLength + _runOut + LaneTail;
            dst[mark] = -MarkRunUp; dst[mark + 1] = -MarkGap; dst[mark + 2] = JumpShape.NoMark; dst[mark + 3] = HalfTop + MarkOver;
        }

        /// <summary>smoothstep of u clamped to 0..1, its derivative into `d`</summary>
        static double Smooth(double u, out double d)
        {
            if (u <= 0 || u >= 1) { d = 0; return u <= 0 ? 0 : 1; }
            d = 6 * u * (1 - u);
            return u * u * (3 - 2 * u);
        }

        public double Offset(double x, double y, out double gx, out double gy)
        {
            gx = 0; gy = 0;
            if (!(x >= MinX && x <= MaxX && y >= MinY && y <= MaxY)) return 0;
            Local(x, y, out double s, out double t);
            double o = Along(s, out double ds);
            if (o <= 0) return 0;
            double out_ = Math.Abs(t) - _halfDeck, dt = 0;
            if (out_ > 0)
            {
                o -= out_ * _tanSide;
                if (o <= 0) return 0;
                dt = -_tanSide * Math.Sign(t);
            }
            gx = ds * _ux + dt * _uy;
            gy = ds * _uy - dt * _ux;
            return o;
        }
    }
}
