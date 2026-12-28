using System;
using System.Collections.Generic;

namespace SnowboardAnywhere.Sim
{
    /// <summary>
    /// A park jump built into the snow: its <see cref="JumpProfile"/> down the line, and across it a flat top with crisp edges
    /// and cut sides. The takeoff is <see cref="JumpSpec.Width"/> wide down to the foot of its back; from there the deck
    /// widens over <see cref="FlareShare"/> of its length to the landing's width, so from above the two stand apart.
    /// </summary>
    public sealed class JumpShape : IShadedEdit, IParkFeature
    {
        /// <summary>the kicker's walls: cut steep, so the takeoff stands out (Commons: Jesper-tjader-are-2013)</summary>
        public const double KickerSideDeg = 55;
        /// <summary>the deck's and the landing's sides: straight and steep under a flat top, as at Vail's Golden Peak</summary>
        public const double DeckSideDeg = 45;
        /// <summary>the radius (m) the kicker's and the landing's edges roll over: shovel-cut, crisp enough to read the width</summary>
        public const double KickerShoulder = 0.5, DeckShoulder = 0.8;
        /// <summary>the share of the deck over which the takeoff's width and walls become the landing's</summary>
        public const double FlareShare = 0.6;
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
        /// <summary>doubles <see cref="Pack"/> writes: fifteen rows of four, the terrain shader's layout (TerrainPark.hlsl)</summary>
        public const int PackedLength = 60;
        /// <summary>where the groomed lane's row and the marks' row start in it, the same for every <see cref="IParkFeature"/></summary>
        public const int LaneRow = 52, MarkRow = 56;
        const int PieceRow = 8, DyeRow = PieceRow + 4 * JumpProfile.Pieces;
        /// <summary>
        /// how far the lip's dye turns up the hill at each corner (m): crews spray an L there (mountaincreek.com/terrain-park)
        /// </summary>
        public const double DyeCorner = 1.2;
        /// <summary>the packed drop-in mark of a feature with none: past any lane</summary>
        public const double NoMark = 1e6;
        /// <summary>
        /// the coarsest vertex spacing <see cref="Snap"/> moves (m), and how high a top must stand, in cells, for its edge to
        /// be worth folding the mesh along
        /// </summary>
        const double SnapRes = 2, EdgeRise = 0.5;
        const double G = 9.81, D2R = Math.PI / 180;

        public readonly JumpSize Size;
        public readonly JumpSpec Spec;
        /// <summary>where the run-in curve starts (pack metres) and the line's heading (radians clockwise from north)</summary>
        public readonly double X, Y, Heading;
        /// <summary>the hill's grade along the line, degrees downhill</summary>
        public readonly double HillDeg;
        /// <summary>
        /// distances along the line from (X, Y): the lip, the deck's start at the foot of the takeoff's back, the knuckle at the
        /// landing's crown, the straight landing's top and foot, the end
        /// </summary>
        public double LipS => _profile.LipS;
        public double FloorS => _profile.FloorS;
        public double KnuckleS => _profile.KnuckleS;
        public double LandingS => _profile.LandingS;
        public double RunOutS => _profile.RunOutS;
        public double EndS => _profile.EndS;
        /// <summary>the straight landing's length</summary>
        public double LandingLength => RunOutS - LandingS;
        /// <summary>the lip's height over the hill</summary>
        public readonly double LipHeight;

        readonly JumpProfile _profile;
        readonly double _ux, _uy, _tanHill, _kickerHalf, _deckHalf, _kickerTan, _deckTan, _flare;
        double _reach;
        const double StrayStep = 0.5;
        /// <summary>the ground's <see cref="Stray"/> every <see cref="StrayStep"/> m down the line; null on an even hill</summary>
        double[] _stray;
        double _lipTilt;
        /// <summary>
        /// The speed check mark (m up the line from the run-in's start; NaN: none): where a rider who drops in from a stop and
        /// glides straight down groomed snow, pumping as he does by himself, reaches <see cref="ClearSpeed"/> at the lip.
        /// </summary>
        public double DropMark { get; private set; }
        /// <summary>
        /// how far before the run-in its groomed lane starts (m): up to the feature above; else its <see cref="Lead"/>, or its
        /// <see cref="DropMark"/> when that is further up, whose glide is one on groomed snow
        /// </summary>
        public double LaneLead => !double.IsNaN(_joined) ? _joined : double.IsNaN(DropMark) ? Lead : Math.Max(Lead, DropMark + TerrainEdits.LaneEdge);
        double _joined = double.NaN;
        /// <summary>half the groomed lane's width (m)</summary>
        public double LaneHalf => _reach + LaneSide;
        public double MinX { get; private set; }
        public double MinY { get; private set; }
        public double MaxX { get; private set; }
        public double MaxY { get; private set; }

        JumpShape(JumpSize size, JumpSpec spec, JumpProfile profile, double x, double y, double heading, double hillDeg)
        {
            Size = size; Spec = spec; X = x; Y = y; Heading = heading; HillDeg = hillDeg;
            _profile = profile;
            _ux = Math.Sin(heading); _uy = Math.Cos(heading);
            _tanHill = Math.Tan(hillDeg * D2R);
            _kickerHalf = spec.Width / 2; _deckHalf = spec.LandingWidth / 2;
            _kickerTan = Math.Tan(KickerSideDeg * D2R); _deckTan = Math.Tan(DeckSideDeg * D2R);
            _flare = FlareShare * (KnuckleS - FloorS);
            LipHeight = Profile(LipS, out _);
            SetSpeeds(s => -_tanHill * s);
            Bounds();
        }

        /// <summary>
        /// The jump of `size` whose run-in starts at (x, y) heading `heading` on a hill of `hillDeg`, or null when the hill is
        /// too flat or too steep for it (<see cref="JumpProfile.Build"/>).
        /// </summary>
        public static JumpShape Build(JumpSize size, double x, double y, double heading, double hillDeg) =>
            Build(size, JumpSpec.For(size), x, y, heading, hillDeg);

        /// <summary>as above to other build numbers than the size's own</summary>
        public static JumpShape Build(JumpSize size, JumpSpec spec, double x, double y, double heading, double hillDeg)
        {
            var profile = JumpProfile.Build(spec, hillDeg);
            return profile != null ? new JumpShape(size, spec, profile, x, y, heading, hillDeg) : null;
        }

        /// <summary>
        /// The clear speed and the speed check mark for the ground this jump really stands on. The built snow follows every
        /// rise and dip of it, so where the lip or the landing lies off the even hill, or the ground tips the lip, another
        /// speed clears it.
        /// </summary>
        internal void MeetGround(IGround ground)
        {
            double Ground(double s) { PointAt(s, out double x, out double y); return ground.groundHeight(x, y); }
            double top = Ground(0);
            _stray = new double[(int)Math.Ceiling(EndS / StrayStep) + 2];
            for (int i = 0; i < _stray.Length; i++) _stray[i] = Ground(i * StrayStep) - top + _tanHill * i * StrayStep;
            PointAt(LipS, out double lx, out double ly);
            var n = ground.groundNormal(lx, ly);
            _lipTilt = _tanHill - (n[0] * _ux + n[1] * _uy) / n[2];
            SetSpeeds(Ground);
            PumpMark(Ground);
        }

        /// <summary>the speeds on the ground whose height at `s` along the line is `ground`</summary>
        void SetSpeeds(Func<double, double> ground)
        {
            ClearSpeed = SpeedToClear();
            DropMark = GlideTo(RunInSquare(ClearSpeed), ground);
        }

        /// <summary>
        /// The mark brought down the hill for what he pumps on the way from it, which the glide back up the hill can't know: he is
        /// sent down from it, and the glide up starts with that much less
        /// </summary>
        void PumpMark(Func<double, double> ground)
        {
            double want = RunInSquare(ClearSpeed);
            var pump = new PumpGlide();
            for (int pass = 0; pass < 2 && !double.IsNaN(DropMark); pass++)
            {
                pump.Start(-DropMark, 0, PumpTune.Real);
                for (int i = 0; i < pump.Count; i++) pump[i] = ground(pump.Along(i));
                DropMark = GlideTo(want - (Down(true) - Down(false)), ground);
            }

            double Down(bool pumps)
            {
                double v2 = 0;
                for (double s = -DropMark, step; s < 0; s += step)
                {
                    step = Math.Min(1, -s);
                    v2 = JumpGlide.Over(v2, (ground(s) - ground(s + step)) / step, step);
                    if (pumps) v2 = pump.Over(v2, s, step);
                }
                return v2;
            }
        }

        /// <summary>how far the ground at `s` along the line lies over the even hill the jump was shaped for (m)</summary>
        double Stray(double s)
        {
            if (_stray == null) return 0;
            double at = Math.Max(0, Math.Min(_stray.Length - 1.001, s / StrayStep));
            int i = (int)at;
            return _stray[i] + (_stray[i + 1] - _stray[i]) * (at - i);
        }

        /// <summary>the lip's slope: its built angle and what the ground's own normal there tips it by</summary>
        double LipSlope => Math.Tan(Spec.LipDeg * D2R) + _lipTilt;

        /// <summary>the clear speed comes down at least this far (m) past the landing's top, however short the landing</summary>
        const double LandPast = 1.5;

        /// <summary>
        /// the room the clear speed's arc keeps over the knuckle's roll, as a share of the flight: air drag and leaving a step past
        /// the lip bring the ride down to 2% of the flight under the arc
        /// </summary>
        const double RollRoom = 0.025;

        /// <summary>
        /// The speed over the snow at the lip (horizontal m/s, what the rider's Speed reads just before it) that lands a
        /// third of the way down the landing, the sweet spot: past the knuckle with room to spare, short of the run-out. On a
        /// gentle hill, whose landing is short, it is what clears the roll, and comes down further along. Never past the middle
        /// of the speeds that land on the straight, which uneven ground can leave a narrow band of.
        /// </summary>
        public double ClearSpeed { get; private set; }
        /// <summary>
        /// the slowest and the fastest speed at the lip, as <see cref="ClearSpeed"/>, that comes down on the straight landing: what a
        /// rider has to be between
        /// </summary>
        public double LeastSpeed { get; private set; }
        public double MostSpeed { get; private set; }

        /// <summary>
        /// the speeds that land in whole km/h or mph, as its sign and the HUD's gauge both say them: every whole number between them
        /// lands
        /// </summary>
        public (int from, int to) Lands(bool metric)
        {
            double per = metric ? 3.6 : 2.23694;
            int from = (int)Math.Ceiling(LeastSpeed * per), to = (int)Math.Floor(MostSpeed * per);
            if (from <= to) return (from, to);
            int clear = (int)Math.Round(ClearSpeed * per); // a band with no whole number in it
            return (clear, clear);
        }

        double SpeedToClear()
        {
            double v = LipSpeedTo(LandingS + Math.Max(LandingLength / 3, LandPast)), room = RollRoom * (LandingS - LipS);
            for (int i = 0; i <= 20; i++) v = Math.Max(v, LipSpeedTo(KnuckleS + (LandingS - KnuckleS) * i / 20, room));
            double least = 0, most = 0;
            for (int i = 0; i <= 20; i++)
            {
                least = Math.Max(least, RideSpeedTo(KnuckleS + (LandingS - KnuckleS) * i / 20));
                most = Math.Max(most, RideSpeedTo(LandingS + LandingLength * i / 20));
            }
            LeastSpeed = least; MostSpeed = most;
            return Math.Min(v, (least + most) / 2);
        }

        /// <summary>
        /// <see cref="LipSpeedTo"/> for the flight as it is ridden, a little under the ideal arc: the step that leaves the lip
        /// goes on level, and gravity is added a step early
        /// </summary>
        double RideSpeedTo(double s)
        {
            double v = LipSpeedTo(s), time = (s - LipS) / (v * Spec.LipBoost);
            return LipSpeedTo(s, Tuning.Step * (v * LipSlope + 1.5 * G * time));
        }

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
            if (gap > Lead && gap <= MaxJoin) _joined = gap;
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

        /// <summary>the squared speed at the run-in that has `lip` m/s at the lip: what the kicker costs, its climb and its drag</summary>
        double RunInSquare(double lip) => JumpGlide.FromLip(lip, HillDeg, Spec.LipDeg, LipRise, LipS);

        /// <summary>the furthest up the line a speed check mark is looked for (m)</summary>
        const double MaxMark = 250;

        /// <summary>
        /// The straight glide (m of plan distance above the run-in) that brings a standing rider to the run-in at `v2` (squared,
        /// over the map), by the ride's own groomed snow and upright air drag: back up the `ground` (its height at `s` along the
        /// line) a metre at a time until no speed is left. NaN when this hill never gets him there.
        /// </summary>
        static double GlideTo(double v2, Func<double, double> ground)
        {
            double below = ground(0);
            for (int d = 0; d < MaxMark; d++)
            {
                double here = ground(-d - 1), before = JumpGlide.Up(v2, here - below);
                if (before <= 0) return d + v2 / (v2 - before);
                v2 = before; below = here;
            }
            return double.NaN;
        }

        /// <summary>
        /// The speed at the lip (m/s, as <see cref="ClearSpeed"/>) of a rider who comes down the line pointing it, from a stand above it or
        /// off the jump before, pumping as he does by himself; NaN on a jump built for no run-in
        /// </summary>
        public double FlowSpeed { get; private set; } = double.NaN;
        /// <summary>as <see cref="FlowSpeed"/>, with every pump on the way well timed by the player too</summary>
        public double TimedSpeed { get; private set; } = double.NaN;
        double _end2, _timedEnd2;
        /// <summary>the squared speed over the map that rider has where the jump ends, `timed` as <see cref="TimedSpeed"/></summary>
        internal double EndSquare(bool timed) => timed ? _timedEnd2 : _end2;

        /// <summary>rides it pointed from `start` m/s over the map at the run-in's start, and from `timed` with every pump timed</summary>
        internal void Flow(double start, double timed)
        {
            FlowSpeed = JumpGlide.ToLip(start, HillDeg, Spec.LipDeg, LipRise, LipS);
            TimedSpeed = JumpGlide.ToLip(timed, HillDeg, Spec.LipDeg, LipRise, LipS);
            _end2 = End(FlowSpeed, false);
            _timedEnd2 = End(TimedSpeed, true);
        }

        /// <summary>the squared speed over the map where the jump ends, for `lip` m/s at the lip and a clean landing</summary>
        double End(double lip, bool timed)
        {
            double vx = lip * Spec.LipBoost, up = vx * LipSlope, s = LipS, z = LipRise, t = 0;
            if (!(vx > 0)) return 0;
            const double ahead = 0.1;
            while (z >= Level(s) && t < 10) { s += ahead; t = (s - LipS) / vx; z = LipRise + up * t - G * t * t / 2; }
            double slope = (Level(s + ahead) - Level(s)) / ahead, vz = up - G * t, square = 1 + slope * slope;
            double along = (vx + vz * slope) / square, into = Math.Max(0, vx * slope - vz) / Math.Sqrt(square);
            double v = along * Math.Max(0, 1 - Tricks.CleanCost - into * Tricks.CleanCostPerImpact), v2 = v * v;
            var pump = new PumpGlide();
            pump.Start(s, EndS, PumpTune.Real, timed);
            for (int i = 0; i < pump.Count; i++) pump[i] = Level(pump.Along(i));
            for (; s < EndS; s++) v2 = pump.Over(JumpGlide.Down(v2, Level(s) - Level(s + 1)), s, 1);
            return v2;
        }

        /// <summary>
        /// The speed at the lip (m/s, as <see cref="ClearSpeed"/>) of a rider `s` m along the line, on the snow before the lip, who
        /// glides on straight from `v2`, his squared speed: over the map above the run-in, along the snow on it. 0 when he never
        /// gets there. `snow` is the drag of what he rides on (m/s²); `pump`, started from `s` with his legs, what he pumps on the way.
        /// </summary>
        internal double GlideFrom(double s, double v2, IGround ground, double snow, PumpGlide pump)
        {
            if (s >= 0) return JumpGlide.UpFace(v2, Spec.LipDeg, LipRise - Level(s), LipS - s, snow);
            for (int i = 0; i < pump.Count; i++)
            {
                PointAt(pump.Along(i), out double px, out double py);
                pump[i] = ground.groundHeight(px, py);
            }
            PointAt(s, out double x, out double y);
            double here = ground.groundHeight(x, y);
            while (s < 0 && v2 > 0)
            {
                double step = Math.Min(1, -s);
                PointAt(s += step, out x, out y);
                double below = ground.groundHeight(x, y);
                v2 = pump.Over(JumpGlide.Down(v2, (here - below) / step, snow, step), s - step, step);
                here = below;
            }
            return v2 > 0 ? JumpGlide.ToLip(Math.Sqrt(v2), HillDeg, Spec.LipDeg, LipRise, LipS, snow) : 0;
        }

        /// <summary>the snow's height at `s` over the run-in's start, and the lip's own</summary>
        double Level(double s) => Profile(s, out _) - _tanHill * s + Stray(s);
        double LipRise => LipHeight - _tanHill * LipS + Stray(LipS);

        /// <summary>where the jump's run-out ends: the next feature's lane joins here</summary>
        public void LaneEnd(out double x, out double y) => PointAt(EndS, out x, out y);

        /// <summary>
        /// The jump as the terrain shader draws it, into `dst` from `at` (<see cref="PackedLength"/> doubles): the line's
        /// start and direction; the hill's grade, the kicker's half width, the length and the reach across; each piece's
        /// start, height, grade and grade change per metre; the dye (the lip, the knuckle, half the band, the corner's length); the
        /// deck's half width, the kicker's and the deck's wall slopes; the flare's length and the groomed lane (half width, from,
        /// to); the marks (a jib's run-up strokes from and to, the speed check mark, the end line's half width). The shader
        /// evaluates <see cref="Offset"/>'s slope from it per pixel, so a lip's edge is sharp at any distance
        /// where the vertex normals would round it over two metres.
        /// </summary>
        public void Pack(double[] dst, int at)
        {
            double[] v =
            {
                X, Y, _ux, _uy,
                _tanHill, _kickerHalf, EndS, _reach,
            };
            Array.Copy(v, 0, dst, at, v.Length);
            _profile.Pack(dst, at + PieceRow);
            double[] tail =
            {
                LipS, KnuckleS, DyeWidth / 2, DyeCorner,
                _deckHalf, _kickerTan, _deckTan, 0,
                _flare, LaneHalf, -LaneLead, EndS + LaneTail,
                0, 0, double.IsNaN(DropMark) ? NoMark : -DropMark, 0,
            };
            Array.Copy(tail, 0, dst, at + DyeRow, tail.Length);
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
        public double Profile(double s, out double slope) => _profile.Height(s, out slope);

        /// <summary>the top's half width at `s` along the line: the takeoff's, flaring over the deck, then the landing's fan</summary>
        double Half(double s) =>
            _kickerHalf + (_deckHalf - _kickerHalf) * Smooth((s - FloorS) / _flare, out _) + LandingFan * Math.Max(0, s - KnuckleS);

        /// <summary>how far out from the line the sides meet the hill at `s`: <see cref="Side"/> drops the whole height there</summary>
        double Foot(double s)
        {
            double b = Smooth((s - FloorS) / _flare, out _);
            double top = Math.Max(0, Profile(s, out _)); // an open gap's floor rounds to just under the hill
            double tan = _kickerTan + (_deckTan - _kickerTan) * b, r = KickerShoulder + (DeckShoulder - KickerShoulder) * b;
            return Half(s) + (top < r * tan * tan / 2 ? Math.Sqrt(2 * r * top) : top / tan + r * tan / 2);
        }

        /// <summary>
        /// Moves a grid vertex of `res` m within half a cell of the lip, a top's edge or a side's foot onto it, so the
        /// mesh folds along the edge instead of stepping past it. Every such vertex moves, so the edge is unbroken; a spacing past
        /// <see cref="SnapRes"/> is too coarse to hold two edges apart and keeps its grid.
        /// </summary>
        public bool Snap(double res, ref double x, ref double y)
        {
            if (res > SnapRes) return false;
            Local(x, y, out double s, out double t);
            double near = 0.5 * res * (Math.Abs(_ux) + Math.Abs(_uy));
            if (!(s > -near && s < RunOutS && Math.Abs(t) < _reach)) return false;
            double along = LipS - s; // the lip runs across the takeoff and its walls, not the hill beside them
            bool moved = Math.Abs(along) <= near && Math.Abs(t) < _kickerHalf + LipHeight / _kickerTan;
            if (moved) s += along;
            double toEdge = Half(s) - Math.Abs(t), toFoot = Foot(s) - Math.Abs(t);
            double across = Math.Abs(toEdge) <= Math.Abs(toFoot) ? toEdge : toFoot;
            if (Math.Abs(across) <= near && Profile(s, out _) > res * EdgeRise) { t += Math.Sign(t) * across; moved = true; }
            if (moved) Point(s, t, out x, out y);
            return moved;
        }

        /// <summary>whether the built snow's rectangle meets the box (pack metres): no side of either parts them</summary>
        public bool Meets(double minX, double minY, double maxX, double maxY)
        {
            if (!(minX < MaxX && maxX > MinX && minY < MaxY && maxY > MinY)) return false;
            Local((minX + maxX) / 2, (minY + maxY) / 2, out double s, out double t);
            double hx = (maxX - minX) / 2, hy = (maxY - minY) / 2;
            double hs = hx * Math.Abs(_ux) + hy * Math.Abs(_uy), ht = hx * Math.Abs(_uy) + hy * Math.Abs(_ux);
            return s > -hs && s < EndS + hs && Math.Abs(t) < _reach + ht;
        }

        public double Offset(double x, double y, out double gx, out double gy)
        {
            gx = 0; gy = 0;
            Local(x, y, out double s, out double t);
            double p = Profile(s, out double slope);
            if (p <= 0) return 0;
            double b = Smooth((s - FloorS) / _flare, out double db);
            db /= _flare;
            double fan = s > KnuckleS ? LandingFan : 0;
            double half = _kickerHalf + (_deckHalf - _kickerHalf) * b + fan * (s - KnuckleS);
            double tan = _kickerTan + (_deckTan - _kickerTan) * b;
            double r = KickerShoulder + (DeckShoulder - KickerShoulder) * b;
            double drop = Side(Math.Abs(t) - half, tan, r, out double dd, out double dk, out double dr);
            double h = p - drop;
            if (h <= 0) return 0;
            // the drop's change along the line: the half width, the wall's slope and the shoulder all flare past the lip, and
            // the landing fans
            double hs = slope + dd * ((_deckHalf - _kickerHalf) * db + fan) - dk * (_deckTan - _kickerTan) * db
                - dr * (DeckShoulder - KickerShoulder) * db;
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

        /// <summary>
        /// The horizontal speed on the snow at the lip that passes `over` m above the snow at `s` along the line, 0 to come down
        /// there (projectile physics from the lip at its angle, the launch leaving with <see cref="JumpSpec.LipBoost"/> times
        /// it; NaN when no speed reaches it): what speed check marks on the run-in read
        /// </summary>
        public double LipSpeedTo(double s, double over = 0) =>
            JumpGlide.LipSpeed(s - LipS, Level(s) - LipRise + over, LipSlope, Spec.LipBoost);

        const double BoundsStep = 0.25;

        void Bounds()
        {
            for (double s = 0; s <= EndS; s += BoundsStep) _reach = Math.Max(_reach, Foot(s));
            _reach += BoundsStep; // what the snow can gain between two of the steps
            double reach = _reach;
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
