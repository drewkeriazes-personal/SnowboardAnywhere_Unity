using System;
using System.Collections.Generic;

namespace SnowboardAnywhere.Sim
{
    public enum JumpSize { Small, Medium, Large }

    /// <summary>A park jump's build numbers: lengths in metres along the line (horizontal), angles in degrees.</summary>
    public sealed class JumpSpec
    {
        public double Table, LipDeg, LandingDeg, Landing, Width, Transition, Face, Knuckle, RunOut;

        /// <summary>
        /// Tables in the card's bands (S 3 to 6 m, M 8 to 12, L 14 to 20) and lips of 20 to 35 deg (McNeil et al. 2012,
        /// docs/research/takeoff-physics.md); transitions of 6 to 14 m keep the pull at the lip near 2.5 g at the speed
        /// that lands each one.
        /// </summary>
        public static JumpSpec For(JumpSize size) => size switch
        {
            JumpSize.Small => new JumpSpec
            {
                Table = 5, LipDeg = 22, LandingDeg = 28, Landing = 8, Width = 4, Transition = 6, Face = 0.3, Knuckle = 3, RunOut = 15,
            },
            JumpSize.Medium => new JumpSpec
            {
                Table = 10, LipDeg = 27, LandingDeg = 31, Landing = 14, Width = 6, Transition = 10, Face = 0.5, Knuckle = 5, RunOut = 25,
            },
            _ => new JumpSpec
            {
                Table = 16, LipDeg = 32, LandingDeg = 34, Landing = 20, Width = 8, Transition = 14, Face = 0.8, Knuckle = 7, RunOut = 35,
            },
        };
    }

    /// <summary>
    /// A tabletop jump built on a hill of constant grade: the run-in curves up to the lip, a short face, a sharp lip, the
    /// table, the knuckle rolling over to a straight landing, and a run-out curving back to the hill, where the snow ends
    /// flush. The table falls no faster than the hill and no slower than level, as steep as it can while the landing keeps
    /// its length. Each piece's grade runs linearly along the line, so heights and slopes are exact (the lip check's
    /// profile). Across the line: a flat top of the jump's width and packed-snow sides at <see cref="SideDeg"/>.
    /// </summary>
    public sealed class JumpShape : IShadedEdit
    {
        public const double SideDeg = 35;
        /// <summary>the dye lines' width (m): sprayed bands a hand's width or two across, wide enough to read from the run-in</summary>
        public const double DyeWidth = 0.3;
        /// <summary>doubles <see cref="Pack"/> writes: nine rows of four, the terrain shader's layout (TerrainPark.hlsl)</summary>
        public const int PackedLength = 36;
        /// <summary>the shortest landing a jump may have, as a share of its spec's: below it the hill is too flat to build on</summary>
        public const double MinLandingShare = 0.75;
        const double G = 9.81, D2R = Math.PI / 180;

        public readonly JumpSize Size;
        public readonly JumpSpec Spec;
        /// <summary>where the run-in curve starts (pack metres) and the line's heading (radians clockwise from north)</summary>
        public readonly double X, Y, Heading;
        /// <summary>the hill's grade along the line, degrees downhill</summary>
        public readonly double HillDeg;
        /// <summary>distances along the line from (X, Y): the lip, the knuckle (table's end), the landing's top and foot, the end</summary>
        public readonly double LipS, KnuckleS, LandingS, RunOutS, EndS;
        /// <summary>the table's grade (degrees downhill), the lip's height over the hill, the straight landing's length</summary>
        public readonly double TableDeg, LipHeight, LandingLength;

        readonly double _ux, _uy, _tanHill, _tanSide, _halfWidth;
        double _reach;
        readonly double[] _start, _length, _z, _from, _to;
        public double MinX { get; private set; }
        public double MinY { get; private set; }
        public double MaxX { get; private set; }
        public double MaxY { get; private set; }

        JumpShape(JumpSize size, JumpSpec spec, double x, double y, double heading, double hillDeg, double tableDeg)
        {
            Size = size; Spec = spec; X = x; Y = y; Heading = heading; HillDeg = hillDeg; TableDeg = tableDeg;
            _ux = Math.Sin(heading); _uy = Math.Cos(heading);
            _tanHill = Math.Tan(hillDeg * D2R); _tanSide = Math.Tan(SideDeg * D2R); _halfWidth = spec.Width / 2;
            LandingLength = LandingFor(spec, hillDeg, tableDeg);
            double[] from = { -hillDeg, spec.LipDeg, -tableDeg, -tableDeg, -spec.LandingDeg, -spec.LandingDeg };
            double[] to = { spec.LipDeg, spec.LipDeg, -tableDeg, -spec.LandingDeg, -spec.LandingDeg, -hillDeg };
            double[] len =
            {
                Bend(spec.Transition, from[0], to[0]), spec.Face, spec.Table, Bend(spec.Knuckle, from[3], to[3]), LandingLength,
                Bend(spec.RunOut, from[5], to[5]),
            };
            int n = len.Length;
            _start = new double[n + 1]; _z = new double[n + 1]; _length = len;
            _from = Array.ConvertAll(from, d => d * D2R); _to = Array.ConvertAll(to, d => d * D2R);
            for (int i = 0; i < n; i++) { _start[i + 1] = _start[i] + len[i]; _z[i + 1] = _z[i] + Rise(i, len[i]); }
            LipS = _start[2]; KnuckleS = _start[3]; LandingS = _start[4]; RunOutS = _start[5]; EndS = _start[n];
            LipHeight = Profile(LipS, out _);
            Bounds();
        }

        /// <summary>
        /// The jump of `size` whose run-in starts at (x, y) heading `heading` on a hill of `hillDeg`, or null when the hill is
        /// too flat for its landing (under <see cref="MinLandingShare"/> of the spec's) or too steep for it (the hill as
        /// steep as the landing).
        /// </summary>
        public static JumpShape Build(JumpSize size, double x, double y, double heading, double hillDeg)
        {
            var spec = JumpSpec.For(size);
            if (!(hillDeg >= 0 && hillDeg < spec.LandingDeg)) return null;
            double lo = 0, hi = hillDeg;
            if (LandingFor(spec, hillDeg, hi) >= spec.Landing) lo = hi;
            else if (LandingFor(spec, hillDeg, lo) > spec.Landing)
                for (int i = 0; i < 50; i++)
                {
                    double m = (lo + hi) / 2;
                    if (LandingFor(spec, hillDeg, m) > spec.Landing) lo = m; else hi = m;
                }
            if (LandingFor(spec, hillDeg, lo) < MinLandingShare * spec.Landing) return null;
            return new JumpShape(size, spec, x, y, heading, hillDeg, lo);
        }

        /// <summary>
        /// The speed over the snow at the lip (horizontal m/s, what the rider's Speed reads) that lands a third of the way
        /// down the landing, the sweet spot: past the knuckle with room to spare, short of the run-out.
        /// </summary>
        public double ClearSpeed => LipSpeedTo(LandingS + LandingLength / 3);

        /// <summary>
        /// where the sweet spot ends, along the line: the landing's middle (the sweet spot runs from the knuckle to the
        /// landing's centre, REI terrain park etiquette), the third dye line across
        /// </summary>
        public double SweetEndS => LandingS + LandingLength / 2;

        /// <summary>
        /// The jump as the terrain shader draws it, into `dst` from `at` (<see cref="PackedLength"/> doubles): the line's
        /// start and direction; the hill's grade, the half width, the length and the reach across; each piece's start,
        /// height, grade and grade change per metre; and the dye lines (lip, knuckle, sweet spot's end, half the band).
        /// The shader evaluates <see cref="Offset"/>'s slope from it per pixel, so a lip's edge is sharp at any distance
        /// where the 1 m vertex normals would round it over two metres.
        /// </summary>
        public void Pack(double[] dst, int at)
        {
            double[] v =
            {
                X, Y, _ux, _uy,
                _tanHill, _halfWidth, EndS, _reach,
            };
            Array.Copy(v, 0, dst, at, v.Length);
            for (int i = 0; i < _length.Length; i++)
            {
                int k = at + 8 + 4 * i;
                dst[k] = _start[i]; dst[k + 1] = _z[i]; dst[k + 2] = _from[i];
                dst[k + 3] = _length[i] > 0 ? (_to[i] - _from[i]) / _length[i] : 0;
            }
            int d = at + 32;
            dst[d] = LipS; dst[d + 1] = KnuckleS; dst[d + 2] = SweetEndS; dst[d + 3] = DyeWidth / 2;
        }

        /// <summary>the point `s` metres along the line from the run-in's start</summary>
        public void PointAt(double s, out double x, out double y) { x = X + _ux * s; y = Y + _uy * s; }

        /// <summary>the built snow's height over the hill at `s` along the line (0 off the ends), its slope along the line</summary>
        public double Profile(double s, out double slope)
        {
            slope = 0;
            if (!(s > 0 && s < EndS)) return 0;
            int i = 0;
            while (i < _length.Length - 1 && s >= _start[i + 1]) i++;
            double u = s - _start[i];
            slope = Math.Tan(Grade(i, u)) + _tanHill;
            return _z[i] + Rise(i, u) + _tanHill * s;
        }

        public double Offset(double x, double y, out double gx, out double gy)
        {
            gx = 0; gy = 0;
            double dx = x - X, dy = y - Y, s = dx * _ux + dy * _uy, t = dx * _uy - dy * _ux;
            double p = Profile(s, out double slope), side = Math.Abs(t) - _halfWidth;
            double h = side > 0 ? p - side * _tanSide : p;
            if (h <= 0) return 0;
            gx = slope * _ux; gy = slope * _uy;
            if (side > 0) { double k = _tanSide * Math.Sign(t); gx -= k * _uy; gy += k * _ux; }
            return h;
        }

        /// <summary>
        /// The jumps among `edits` nearest (x, y), at most `max`, packed one after another into `dst` (<see cref="Pack"/>);
        /// the count packed. Nearest first, so a park bigger than the shader's table still draws its jumps round the rider.
        /// </summary>
        public static int PackNearest(IReadOnlyList<ITerrainEdit> edits, double x, double y, double[] dst, int max)
        {
            var jumps = new List<JumpShape>();
            foreach (var e in edits)
                if (e is JumpShape j) jumps.Add(j);
            double Dist(JumpShape j) => Geom2D.Length((j.MinX + j.MaxX) / 2 - x, (j.MinY + j.MaxY) / 2 - y);
            jumps.Sort((a, b) => Dist(a).CompareTo(Dist(b)));
            int n = Math.Min(max, jumps.Count);
            for (int i = 0; i < n; i++) jumps[i].Pack(dst, i * PackedLength);
            return n;
        }

        double Grade(int i, double u) => _length[i] > 0 ? _from[i] + (_to[i] - _from[i]) * u / _length[i] : _from[i];

        double Rise(int i, double u) => Rise(_from[i], _to[i], _length[i], u);

        /// <summary>height gained over `u` m of a piece `len` m long whose grade runs linearly from a to b (radians): exact</summary>
        static double Rise(double a, double b, double len, double u)
        {
            if (a == b) return Math.Tan(a) * u;
            double k = (b - a) / len;
            return (Math.Log(Math.Cos(a)) - Math.Log(Math.Cos(a + k * u))) / k;
        }

        /// <summary>the horizontal length of a curve of radius `r` turning from grade a to b (degrees)</summary>
        static double Bend(double r, double a, double b) => r * Math.Abs(Math.Sin(b * D2R) - Math.Sin(a * D2R));

        /// <summary>
        /// The straight landing's length for a table of `tableDeg`, so the run-out ends on the hill: the knuckle's height over
        /// the hill, less what the knuckle and run-out curves drop, over what the landing gains on the hill per metre.
        /// </summary>
        static double LandingFor(JumpSpec spec, double hillDeg, double tableDeg)
        {
            double th = Math.Tan(hillDeg * D2R);
            double Over(double r, double a, double b)
            {
                double l = Bend(r, a, b);
                return Rise(a * D2R, b * D2R, l, l) + th * l;
            }
            double lip = Over(spec.Transition, -hillDeg, spec.LipDeg) + (Math.Tan(spec.LipDeg * D2R) + th) * spec.Face;
            double knuckle = lip + (th - Math.Tan(tableDeg * D2R)) * spec.Table;
            double drop = Over(spec.Knuckle, -tableDeg, -spec.LandingDeg) + Over(spec.RunOut, -spec.LandingDeg, -hillDeg);
            return (knuckle + drop) / (Math.Tan(spec.LandingDeg * D2R) - th);
        }

        /// <summary>
        /// The horizontal speed at the lip that comes down at `s` along the line (projectile physics from the lip at its
        /// angle; NaN when no speed reaches it): what speed check marks on the run-in read
        /// </summary>
        public double LipSpeedTo(double s)
        {
            double dx = s - LipS, dz = (Profile(s, out _) - _tanHill * s) - (LipHeight - _tanHill * LipS);
            double lift = dx * Math.Tan(Spec.LipDeg * D2R) - dz;
            return lift > 0 ? Math.Sqrt(G * dx * dx / (2 * lift)) : double.NaN;
        }

        void Bounds()
        {
            double top = 0;
            for (double s = 0; s <= EndS; s += 0.25) top = Math.Max(top, Profile(s, out _));
            double reach = _reach = _halfWidth + top / _tanSide;
            MinX = MinY = double.PositiveInfinity; MaxX = MaxY = double.NegativeInfinity;
            foreach (double s in new[] { 0, EndS })
                foreach (double t in new[] { -reach, reach })
                {
                    double x = X + _ux * s + _uy * t, y = Y + _uy * s - _ux * t;
                    MinX = Math.Min(MinX, x); MaxX = Math.Max(MaxX, x); MinY = Math.Min(MinY, y); MaxY = Math.Max(MaxY, y);
                }
        }
    }
}
