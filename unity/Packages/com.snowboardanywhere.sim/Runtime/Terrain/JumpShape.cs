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
        /// how many times the speed the snow carried a rider over the lip with he leaves it with: a kicker costs the speed it
        /// climbs, and this gives the air back evenly, whatever the line. Set so a straight run at any speed flies as far as
        /// it would keeping its speed over the map, the air the packs' park lines are spaced for
        /// </summary>
        public double LipBoost;
        /// <summary>
        /// the deck's and the landing's width: a resort tabletop pushes a narrow kicker out of a broad mound, and the landing
        /// is wider than the takeoff (Wikimedia Commons: Wintersports terrain park P1391, BEO 2008 Slopestyle course)
        /// </summary>
        public double LandingWidth;
        /// <summary>
        /// the radius (m) the deck's and the landing's edges roll over before their skirts: cat-pushed snow has no corner
        /// there (Commons: Wintersports terrain park P1391); the kicker's cut edges keep <see cref="JumpShape.KickerShoulder"/>
        /// </summary>
        public double Shoulder;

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
                LandingWidth = 7, Shoulder = 2.5, LipBoost = 1.04,
            },
            JumpSize.Medium => new JumpSpec
            {
                Table = 10, LipDeg = 27, LandingDeg = 31, Landing = 14, Width = 6, Transition = 10, Face = 0.5, Knuckle = 5, RunOut = 25,
                LandingWidth = 11, Shoulder = 3.5, LipBoost = 1.1,
            },
            _ => new JumpSpec
            {
                Table = 16, LipDeg = 32, LandingDeg = 34, Landing = 20, Width = 8, Transition = 14, Face = 0.8, Knuckle = 7, RunOut = 35,
                LandingWidth = 15, Shoulder = 4, LipBoost = 1.16,
            },
        };
    }

    /// <summary>
    /// A tabletop jump built on a hill of constant grade: the run-in curves up to the lip, a short face, a sharp lip, the
    /// table, the knuckle rolling over to a straight landing, and a run-out curving back to the hill, where the snow ends
    /// flush. The table falls no faster than the hill and no slower than level, as steep as it can while the landing keeps
    /// its length. Each piece's grade runs linearly along the line, so heights and slopes are exact (the lip check's
    /// profile). Across the line: a flat top whose edge rolls over a <see cref="JumpSpec.Shoulder"/> into packed-snow
    /// sides. The kicker is <see cref="JumpSpec.Width"/> wide with walls cut at <see cref="KickerSideDeg"/>; past the lip
    /// the mound flares over <see cref="FlareShare"/> of the table to <see cref="JumpSpec.LandingWidth"/>, its sides
    /// easing to <see cref="DeckSideDeg"/> so the deck and the landing blend into the run.
    /// </summary>
    public sealed class JumpShape : IShadedEdit, IParkFeature
    {
        /// <summary>the kicker's walls: cut steep, so the takeoff stands out of the mound (Commons: Jesper-tjader-are-2013)</summary>
        public const double KickerSideDeg = 55;
        /// <summary>the deck and landing skirts: pushed snow at a cat's grade (Commons: Wintersports terrain park P1391)</summary>
        public const double DeckSideDeg = 30;
        /// <summary>the kicker's edge radius (m): shovel-cut, crisp enough to read its width (Commons: Jesper-tjader-are-2013)</summary>
        public const double KickerShoulder = 0.5;
        /// <summary>the share of the table over which the kicker's width and walls flare to the deck's: all of it, so the mound
        /// reads as one smooth teardrop from above rather than a kicker set on a box</summary>
        public const double FlareShare = 1;
        /// <summary>
        /// how fast the landing widens down the hill past the knuckle (m of half width per m along): landings fan out toward
        /// the run-out, where a rider who drifted in the air still finds groomed snow (Commons: BEO 2008 Slopestyle course,
        /// SnowboardPark); TerrainPark.hlsl's PARK_FAN
        /// </summary>
        public const double LandingFan = 0.12;
        /// <summary>the dye lines' width (m): sprayed bands a hand's width or two across, wide enough to read from the run-in</summary>
        public const double DyeWidth = 0.3;
        /// <summary>the groomed lane: how far it reaches past a jump's sides and its run-out's end (m)</summary>
        public const double LaneSide = 4, LaneTail = 15;
        /// <summary>the in-run lane's bounds (m along the line before the run-in): a rider needs room to reach the clear speed</summary>
        public const double MinLead = 15, MaxLead = 60;
        /// <summary>the longest gap (m) a lane is groomed across to join the jump above it in a line</summary>
        public const double MaxJoin = 120;
        /// <summary>doubles <see cref="Pack"/> writes: twelve rows of four, the terrain shader's layout (TerrainPark.hlsl)</summary>
        public const int PackedLength = 48;
        /// <summary>where the groomed lane's row and the marks' row start in it, the same for every <see cref="IParkFeature"/></summary>
        public const int LaneRow = 40, MarkRow = 44;
        /// <summary>
        /// how far the lip's dye turns up the hill at each corner (m): crews spray an L there (mountaincreek.com/terrain-park)
        /// </summary>
        public const double DyeCorner = 1.2;
        /// <summary>the packed drop-in mark of a feature with none: past any lane</summary>
        public const double NoMark = 1e6;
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

        readonly double _ux, _uy, _tanHill, _kickerHalf, _deckHalf, _kickerTan, _deckTan, _flare;
        double _reach;
        readonly double[] _start, _length, _z, _from, _to;
        /// <summary>
        /// The speed check mark (m up the line from the run-in's start; NaN: none): where a rider who drops in from a stop and
        /// glides straight down groomed snow reaches <see cref="ClearSpeed"/> at the lip.
        /// </summary>
        public double DropMark { get; private set; }
        /// <summary>how far before the run-in its groomed lane starts (m): its <see cref="Lead"/>, or up to the jump above</summary>
        public double LaneLead { get; private set; }
        public double MinX { get; private set; }
        public double MinY { get; private set; }
        public double MaxX { get; private set; }
        public double MaxY { get; private set; }

        JumpShape(JumpSize size, JumpSpec spec, double x, double y, double heading, double hillDeg, double tableDeg)
        {
            Size = size; Spec = spec; X = x; Y = y; Heading = heading; HillDeg = hillDeg; TableDeg = tableDeg;
            _ux = Math.Sin(heading); _uy = Math.Cos(heading);
            _tanHill = Math.Tan(hillDeg * D2R);
            _kickerHalf = spec.Width / 2; _deckHalf = spec.LandingWidth / 2;
            _kickerTan = Math.Tan(KickerSideDeg * D2R); _deckTan = Math.Tan(DeckSideDeg * D2R); _flare = FlareShare * spec.Table;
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
            LaneLead = Lead;
            DropMark = GlideTo(ClearSpeed);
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
        /// The speed over the snow at the lip (horizontal m/s, what the rider's Speed reads just before it) that lands a
        /// third of the way down the landing, the sweet spot: past the knuckle with room to spare, short of the run-out.
        /// </summary>
        public double ClearSpeed => LipSpeedTo(LandingS + LandingLength / 3);

        /// <summary>
        /// The in-run lane's length before the run-in (m): what a rider needs from a standstill to reach the clear speed on
        /// this hill (a 0.05 glide), within <see cref="MinLead"/> and <see cref="MaxLead"/>
        /// </summary>
        public double Lead
        {
            get
            {
                // the run-in takes about the speed the launch leaves with: the lip gives back what the kicker costs
                double a = G * (Math.Sin(HillDeg * D2R) - 0.05 * Math.Cos(HillDeg * D2R)), v = ClearSpeed * Spec.LipBoost;
                return a > 0 && v > 0 ? Math.Min(MaxLead, Math.Max(MinLead, v * v / (2 * a))) : MaxLead;
            }
        }

        /// <summary>
        /// Groom this jump's lane up to the end of `above`'s, the feature before it in the same line, so the line reads as one
        /// groomed lane (a park's lines are groomed end to end: Commons: Wintersports terrain park P1391). A gap past
        /// <see cref="MaxJoin"/> or a feature not above this one keeps the lane to its own in-run.
        /// </summary>
        public void JoinLane(IParkFeature above)
        {
            above.LaneEnd(out double ex, out double ey);
            double gap = -((ex - X) * _ux + (ey - Y) * _uy);
            if (gap > Lead && gap <= MaxJoin) LaneLead = gap;
            if (gap <= DropMark) DropMark = double.NaN; // he comes off the one above, not from a stop
        }

        /// <summary>no <see cref="DropMark"/> where it would lie on another feature's snow (a line may start under another's end)</summary>
        public void KeepMarkOff(IEnumerable<ITerrainEdit> features)
        {
            if (double.IsNaN(DropMark)) return;
            PointAt(-DropMark, out double x, out double y);
            foreach (var f in features)
                if (f.Offset(x, y, out _, out _) > 0) { DropMark = double.NaN; return; }
        }

        /// <summary>
        /// The straight glide (m of plan distance above the run-in) that brings a standing rider to `lip` m/s over the ground
        /// at the lip, by the ride's own groomed snow and upright air drag: down the hill v^2 = (a / k)(1 - e^(-2kd)), then
        /// what the kicker costs, its climb and its drag. NaN when this hill never gets him there.
        /// </summary>
        double GlideTo(double lip)
        {
            double hill = HillDeg * D2R, snow = new SnowState().drag0, k = Tuning.FeelBoard.Aero;
            double a = G * Math.Sin(hill) * Math.Cos(hill) - snow, climb = LipHeight - _tanHill * LipS;
            double atLip = lip / Math.Cos(Spec.LipDeg * D2R); // the rider's Speed is over the ground, the climb slows him along the snow
            double v = Math.Sqrt((atLip * atLip + 2 * (G * climb + snow * LipS)) * Math.Exp(2 * k * LipS)) * Math.Cos(hill);
            double share = v * v * k / a;
            return a > 0 && share < 1 ? -Math.Log(1 - share) / (2 * k) : double.NaN;
        }

        /// <summary>where the jump's run-out ends: the next feature's lane joins here</summary>
        public void LaneEnd(out double x, out double y) => PointAt(EndS, out x, out y);

        /// <summary>
        /// The jump as the terrain shader draws it, into `dst` from `at` (<see cref="PackedLength"/> doubles): the line's
        /// start and direction; the hill's grade, the kicker's half width, the length and the reach across; each piece's
        /// start, height, grade and grade change per metre; the dye (the lip, the knuckle, half the band, the corner's length); the deck's half width,
        /// the kicker's and the deck's wall slopes, the shoulder; the flare's length and the groomed lane (half width, from,
        /// to); the marks (a jib's run-up strokes from and to, the speed check mark, the end line's half width). The shader evaluates <see cref="Offset"/>'s slope from it per
        /// pixel, so a lip's edge is sharp at any distance where the 1 m vertex normals would round it over two metres.
        /// </summary>
        public void Pack(double[] dst, int at)
        {
            double[] v =
            {
                X, Y, _ux, _uy,
                _tanHill, _kickerHalf, EndS, _reach,
            };
            Array.Copy(v, 0, dst, at, v.Length);
            for (int i = 0; i < _length.Length; i++)
            {
                int k = at + 8 + 4 * i;
                dst[k] = _start[i]; dst[k + 1] = _z[i]; dst[k + 2] = _from[i];
                dst[k + 3] = _length[i] > 0 ? (_to[i] - _from[i]) / _length[i] : 0;
            }
            double[] tail =
            {
                LipS, KnuckleS, DyeWidth / 2, DyeCorner,
                _deckHalf, _kickerTan, _deckTan, Spec.Shoulder,
                _flare, _reach + LaneSide, -LaneLead, EndS + LaneTail,
                0, 0, double.IsNaN(DropMark) ? NoMark : -DropMark, 0,
            };
            Array.Copy(tail, 0, dst, at + 32, tail.Length);
        }

        /// <summary>
        /// The launch's factor on the speed of a rider leaving the kicker's face at (px, py) for (x, y): all of
        /// <see cref="JumpSpec.LipBoost"/> over the lip, easing in up the run-in for a pop on the face (the same point
        /// twice), and 1 off the walls or anywhere else.
        /// </summary>
        public double BoostFrom(double px, double py, double x, double y)
        {
            Local(px, py, out double s, out double t);
            if (!(s > 0 && s <= LipS && Math.Abs(t) <= _kickerHalf + KickerShoulder * _kickerTan)) return 1;
            bool popped = px == x && py == y, over = (x - X) * _ux + (y - Y) * _uy > LipS;
            return popped || over ? 1 + (Spec.LipBoost - 1) * Smooth(s / LipS, out _) : 1;
        }

        /// <summary>the point `s` metres along the line from the run-in's start</summary>
        public void PointAt(double s, out double x, out double y) => Point(s, 0, out x, out y);

        /// <summary>the point `s` metres along the line and `t` to its right (pack metres)</summary>
        public void Point(double s, double t, out double x, out double y) { x = X + _ux * s + _uy * t; y = Y + _uy * s - _ux * t; }

        /// <summary>how far along the line and to its right a point lies</summary>
        public void Local(double x, double y, out double s, out double t)
        {
            double dx = x - X, dy = y - Y;
            s = dx * _ux + dy * _uy; t = dx * _uy - dy * _ux;
        }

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
            Local(x, y, out double s, out double t);
            double p = Profile(s, out double slope);
            if (p <= 0) return 0;
            double b = Smooth((s - LipS) / _flare, out double db);
            db /= _flare;
            double fan = s > KnuckleS ? LandingFan : 0;
            double half = _kickerHalf + (_deckHalf - _kickerHalf) * b + fan * (s - KnuckleS);
            double tan = _kickerTan + (_deckTan - _kickerTan) * b;
            double r = KickerShoulder + (Spec.Shoulder - KickerShoulder) * b;
            double drop = Side(Math.Abs(t) - half, tan, r, out double dd, out double dk, out double dr);
            double h = p - drop;
            if (h <= 0) return 0;
            // the drop's change along the line: the half width, the wall's slope and the shoulder all flare past the lip, and
            // the landing fans
            double hs = slope + dd * ((_deckHalf - _kickerHalf) * db + fan) - dk * (_deckTan - _kickerTan) * db
                - dr * (Spec.Shoulder - KickerShoulder) * db;
            double ht = -dd * Math.Sign(t);
            gx = hs * _ux + ht * _uy; gy = hs * _uy - ht * _ux;
            return h;
        }

        /// <summary>
        /// How far the snow drops `d` m out past the top's edge: a roll of radius `r` until it is as steep as the wall `tan`,
        /// then the wall. Its change with d, with tan and with r, all continuous, so the slope is smooth over the shoulder.
        /// </summary>
        static double Side(double d, double tan, double r, out double dd, out double dt, out double dr)
        {
            dd = 0; dt = 0; dr = 0;
            if (d <= 0) return 0;
            if (d < r * tan) { dd = d / r; dr = -d * d / (2 * r * r); return d * d / (2 * r); }
            dd = tan; dt = d - r * tan; dr = -tan * tan / 2;
            return d * tan - r * tan * tan / 2;
        }

        /// <summary>smoothstep of u over 0..1 and its derivative</summary>
        static double Smooth(double u, out double du)
        {
            if (u <= 0) { du = 0; return 0; }
            if (u >= 1) { du = 0; return 1; }
            du = 6 * u * (1 - u);
            return u * u * (3 - 2 * u);
        }

        /// <summary>
        /// The park features (<see cref="IParkFeature"/>) among `edits` nearest (x, y), at most `max`, packed one after another
        /// into `dst`; the count packed. Nearest first, so a park bigger than the shader's table still draws round the rider.
        /// </summary>
        public static int PackNearest(IReadOnlyList<ITerrainEdit> edits, double x, double y, double[] dst, int max)
        {
            var jumps = new List<IParkFeature>();
            foreach (var e in edits)
                if (e is IParkFeature j) jumps.Add(j);
            double Dist(IParkFeature j) => Geom2D.Length((j.MinX + j.MaxX) / 2 - x, (j.MinY + j.MaxY) / 2 - y);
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
        /// The horizontal speed on the snow at the lip that comes down at `s` along the line (projectile physics from the lip
        /// at its angle, the launch leaving with <see cref="JumpSpec.LipBoost"/> times it; NaN when no speed reaches it): what
        /// speed check marks on the run-in read
        /// </summary>
        public double LipSpeedTo(double s)
        {
            double dx = s - LipS, dz = (Profile(s, out _) - _tanHill * s) - (LipHeight - _tanHill * LipS);
            double lift = dx * Math.Tan(Spec.LipDeg * D2R) - dz;
            return lift > 0 ? Math.Sqrt(G * dx * dx / (2 * lift)) / Spec.LipBoost : double.NaN;
        }

        void Bounds()
        {
            double top = 0;
            for (double s = 0; s <= EndS; s += 0.25) top = Math.Max(top, Profile(s, out _));
            // the widest the snow can reach: the landing's fanned half width, then the gentler wall down from the highest top
            double tan = Math.Min(_kickerTan, _deckTan), r = Spec.Shoulder;
            double reach = _reach = Math.Max(_kickerHalf, _deckHalf) + LandingFan * (EndS - KnuckleS)
                + (top < r * tan * tan / 2 ? Math.Sqrt(2 * r * top) : top / tan + r * tan / 2);
            MinX = MinY = double.PositiveInfinity; MaxX = MaxY = double.NegativeInfinity;
            foreach (double s in new[] { 0, EndS })
                foreach (double t in new[] { -reach, reach })
                {
                    Point(s, t, out double x, out double y);
                    MinX = Math.Min(MinX, x); MaxX = Math.Max(MaxX, x); MinY = Math.Min(MinY, y); MaxY = Math.Max(MaxY, y);
                }
        }
    }
}
