using System;
using System.Collections.Generic;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;
using SimRider = SnowboardAnywhere.Sim.Rider;

namespace SnowboardAnywhere.Game.People
{
    /// <summary>Settings > Rider density: how many riders there are against the tuned crowd</summary>
    public enum CrowdDensity { Few, Normal, Busy }

    /// <summary>
    /// what a crowd rider is doing: riding its line, giving way to someone below it, stopped at a line's end, or in a park
    /// (<see cref="ParkRiders"/>) waiting to drop in or in the air
    /// </summary>
    public enum CrowdState { Ride, Yield, Stand, Wait, Air }

    /// <summary>One rider of the crowd: its line and how it rides it, and where it is this frame (pack metres).</summary>
    public sealed class CrowdRider
    {
        /// <summary>its own for as long as the crowd lives, whoever else comes and goes</summary>
        public int Id;
        public CrowdLine Line;
        public CrowdState State;
        /// <summary>distance along the line, speed now and the speed it rides at (m/s)</summary>
        public double S, Speed, Cruise;
        public bool Skis;
        /// <summary>which of <see cref="Wardrobe.All"/> he wears</summary>
        public int Outfit;
        /// <summary>his row of the wardrobe's colours, and his height against the player's</summary>
        public int Row => Wardrobe.Row(Outfit, Id);
        public double Height => Wardrobe.Height(Id);
        /// <summary>0 (first day) to 1 (expert)</summary>
        public double Skill;
        /// <summary>the most it leans into a turn (rad) and so the most sideways or braking pull its edges hold (m/s²)</summary>
        public double LeanMax, Grip;
        /// <summary>its turns: half their width (m), their length along the line (m) and where in a turn it is (rad)</summary>
        public double Amp, Wave, Phase;
        /// <summary>a green rider's slow drift across the run (m) and its phase</summary>
        public double Drift, DriftPhase;
        /// <summary>0..1 of its turn width it uses (narrowed near trees)</summary>
        public double Spread = 1;
        /// <summary>moved off its line to pass someone (m, + to its right), and where that is heading</summary>
        public double Aside, AsideTarget;
        public double StandLeft;
        /// <summary>its ride over the park's jumps; null on an ordinary run</summary>
        public ParkRide Park;
        /// <summary>the park route he comes down his run for, to wait at its top; null: none</summary>
        public ParkRoute Bound;
        /// <summary>the line whose end he has looked at, and the place he stops at there when no other goes on from it</summary>
        public CrowdLine Ending;
        /// <summary>beside a park he looks for a line to go on to well before the end of his: next from here (m along)</summary>
        public double LooksAt;
        public bool Stopping;
        public double StopX, StopY;
        /// <summary>he would stop, but there is nowhere free that he can get to</summary>
        public bool NoPlace => Stopping && double.IsNaN(StopX);
        public double X, Y, Z, Vx, Vy;
        /// <summary>
        /// the way it travels and faces (unit), how far it leans into the turn (rad, + to its right: its turn is
        /// G tan(Lean)), the snow's normal under it
        /// </summary>
        public double Hx, Hy, Lean, Nx, Ny, Nz = 1;

        /// <summary>
        /// how far round from the way it travels it faces (deg, + to its right; half way round it rides switch), how far over a flip has
        /// it (deg, + forward) and how far it is tipped to the left (deg)
        /// </summary>
        public double Turned, Flipped, Tipped;
        double _switchS;

        /// <summary>down from a turn of `spin` deg started at `from`: square on, facing ahead or riding switch</summary>
        public void LandTurned(double from, int spin)
        {
            bool round = Math.Abs(from) > 90 != (spin / 180 % 2 != 0);
            // to come round again it goes on the way it spun
            Turned = !round ? 0 : (spin != 0 ? spin : -from) > 0 ? -180 : 180;
            Flipped = Tipped = 0;
            _switchS = 0;
        }

        /// <summary>riding switch, it turns to face ahead again after a while, but not while it is `busy` with a jump</summary>
        public void ComeRound(double dt, bool busy)
        {
            const double rides = 1.6, turns = 0.7;
            if (Turned == 0 || (busy && _switchS <= rides)) return;
            _switchS += dt;
            double left = 1 - Geom2D.SmoothStep(_switchS, rides, rides + turns);
            Turned = left > 0 ? Math.Sign(Turned) * 180 * left : 0;
        }

        /// <summary>the ground under it is in (else it is not drawn this frame)</summary>
        public bool Grounded => !double.IsNaN(Z);
        /// <summary>moving on the snow: it marks it and is heard</summary>
        public bool OnSnow => Grounded && (State == CrowdState.Ride || State == CrowdState.Yield);
    }

    /// <summary>
    /// Other riders on the runs round the player: a crowd whose size follows the runs in reach (<see cref="CrowdLines"/>),
    /// spawned out of sight, each a light path follower down its line with turns, a forward look that gives way, and a
    /// soft bump. Engine-free; <see cref="CrowdView"/> draws it.
    /// </summary>
    public sealed partial class Crowd
    {
        /// <summary>the most riders at any density (Busy's cap)</summary>
        public const int Max = 80;
        /// <summary>
        /// riders live within ActiveR; they spawn at least SpawnMin away when hidden, or past HideR anywhere; dropped past DropR
        /// </summary>
        public const double ActiveR = 450, SpawnMin = 120, HideR = 300, DropR = 500;
        /// <summary>half the camera's cone that counts as in view (deg), and a step this long is a teleport (m)</summary>
        public const double ViewHalfDeg = 70, TeleportM = 150;
        /// <summary>
        /// the crowd's size is drawn again this often (s, about a rider's time in reach, so a quiet run stays quiet between
        /// draws) or once the player has moved RedrawM (m); the gap between spawns (s)
        /// </summary>
        public const double RedrawS = 60, RedrawM = 200, SpawnGapS = 0.25;
        /// <summary>perception and bumps only this near the player (m)</summary>
        public const double PerceiveR = 200;
        /// <summary>
        /// the look ahead (m plus s of travel), how near its line something must be to matter (m), the side step: its
        /// fastest drift across (m/s), the time it eases over (s) and the most (m)
        /// </summary>
        public const double LookM = 8, LookS = 1.2, ClearM = 3, AsideRate = 2.5, AsideEase = 0.6, AsideMax = 12;
        /// <summary>
        /// How a person turns. The rider steers by leaning, and a lean of φ holds a turn pulling G tan φ (the banking
        /// balance the player's edge model uses, EdgeModel.Balance). A first-day rider leans to LeanMin and an expert
        /// to MaxLean: 0.36 g to 0.84 g, under the player's 1.4 g ordinary carve (Tuning.FeelSki grip) and far under a
        /// racer's 2.6 g (Tuning.HardG). The lean rolls from one edge to the other at RollRate, a third of the player's
        /// (Tuning.FeelBoard and FeelSki Roll, 400 and 460 deg/s), so an edge change takes about 0.7 s and never snaps.
        /// No turn is tighter than MinRadius, a slalom racer's tightest measured turn (3.96 and 4.94 m on 10 and 13 m
        /// courses: "Alpine Ski Motion Characteristics in Slalom", 2020, PMC7739813).
        /// </summary>
        public const double LeanMin = 20 * Math.PI / 180, MaxLean = 40 * Math.PI / 180, RollRate = 140 * Math.PI / 180;
        public const double MinRadius = 5, G = 9.81;
        /// <summary>it closes this share of what it lacks to its speed in a second</summary>
        const double Ease = 1.5;
        /// <summary>its turns use at most this share of its grip, leaving the rest for the run's bends and a swerve</summary>
        public const double TurnUse = 0.6;
        /// <summary>it steers at the point this far ahead on its way (m plus s of travel): a pure-pursuit follower</summary>
        public const double AimM = 6, AimS = 1.0;
        /// <summary>the run's direction is read over this much either side (m), so a drawn corner is a bend</summary>
        public const double BendM = 10;
        /// <summary>
        /// Speed. Cruising speeds by grade are green 5, blue 9 and black 11 m/s, times 0.8 to 1.2 by skill: radar at 8 US
        /// areas measured skiers at 35.8 ± 13.8 km/h and snowboarders at 33.0 ± 13.2 km/h, faster with ability more than
        /// with the run's grade ("Skier and snowboarder speeds at US ski areas", JSAMS Plus 2023). Boards cruise at
        /// BoardPace of skis (33.0 / 35.8); one rider in FastShare is quick, times FastPace, and nobody tops SpeedCap
        /// (the measured mean plus one SD, 49.6 km/h). It gathers speed no faster than gravity down the slope under it,
        /// or SkateAcc on the flat (pushing along), and brakes no harder than its grip.
        /// </summary>
        public const double BoardPace = 0.92, FastShare = 0.1, FastPace = 1.25, SpeedCap = 13.8, SkateAcc = 0.5;
        /// <summary>two bodies touch at this distance (2 x Tuning.BodyR, about), within this height (m)</summary>
        public const double ContactM = 0.85, ContactDz = 1.5;
        /// <summary>a graze keeps this much of the speed along the rider (Collision.RideCollide's graze)</summary>
        public const double GrazeKeep = 0.85;
        /// <summary>a line's end joins another line within JoinR that runs on at least JoinRun (m)</summary>
        public const double JoinR = 30, JoinRun = 100;

        static readonly double ViewCos = Math.Cos(ViewHalfDeg * Math.PI / 180);

        readonly CrowdLines _lines;
        readonly IGround _ground;
        readonly Collider _collider;
        readonly Rng _rng;
        readonly List<CrowdRider> _riders = new List<CrowdRider>();
        readonly List<CrowdSlot> _slots = new List<CrowdSlot>();
        readonly List<CrowdLine> _seen = new List<CrowdLine>();
        readonly double[] _normal = new double[3];
        CrowdDensity _density = CrowdDensity.Normal;
        double _scale = 1;
        bool _enabled, _started;
        readonly ParkGround _parks;
        double _redrawIn, _spawnIn, _lastX, _lastY, _drawnX, _drawnY;
        int _target, _made;

        public IReadOnlyList<CrowdRider> Riders => _riders;
        /// <summary>the most riders it spawns to (by Density: 20, 40 or 80; lower to trade crowd for frame time)</summary>
        public int Cap { get; set; } = 40;
        /// <summary>
        /// Few halves the tuned crowd and its cap, Busy doubles both; a change draws the crowd's size again at once, and
        /// riders over a lower target ride on until they leave
        /// </summary>
        public CrowdDensity Density
        {
            get => _density;
            set
            {
                _density = value;
                _scale = value == CrowdDensity.Few ? 0.5 : value == CrowdDensity.Busy ? 2 : 1;
                Cap = (int)(40 * _scale);
                _redrawIn = 0;
            }
        }
        /// <summary>the Rider density's factor on the tuned crowd: Few 0.5, Normal 1, Busy 2</summary>
        public double DensityScale => _scale;
        public CrowdLines Lines => _lines;
        /// <summary>
        /// those of it who ride the parks; null where no jump is built. Their routes take a moment to plan: not before they are
        /// asked for
        /// </summary>
        public ParkRiders Park => _parks == null ? null : _park ??= PlanPark();
        ParkRiders _park;
        readonly uint _parkSeed;
        /// <summary>how many riders the crowd is filling to now</summary>
        public int Target => _target;
        /// <summary>where the player was at the last step (pack metres)</summary>
        public double PlayerX => _lastX;
        public double PlayerY => _lastY;

        /// <summary>off: every rider gone at once; on again: the crowd fills from scratch</summary>
        public bool Enabled
        {
            get => _enabled;
            set
            {
                if (value == _enabled) return;
                _enabled = value;
                if (value) _ = Park; // planned now, in the menu or at boot, and not on the first frame of the ride
                Clear();
            }
        }

        /// <param name="collider">the trunks, rocks and walls riders keep their turns clear of; null: none</param>
        /// <param name="parks">the parks as built, for riders on their jumps and to keep the rest off them; null: none</param>
        public Crowd(Features features, IGround ground, Collider collider, uint seed, ParkGround parks = null)
        {
            _lines = new CrowdLines(features, parks);
            _parks = parks;
            // its own chance: how the park is ridden does not hang on who came down the runs before
            _parkSeed = seed ^ 0x9e3779b9;
            _ground = ground;
            _collider = collider;
            _rng = new Rng(seed);
        }

        void Clear()
        {
            _riders.Clear();
            _started = false;
        }

        /// <summary>
        /// One frame: the crowd's size, spawns and drops round the player, every rider moved on, and (live) the player bumped
        /// softly by any it touches. <paramref name="viewX"/>, <paramref name="viewY"/> is the camera's forward on the map;
        /// not live (a replay, a rewind, the map, a lift) the crowd moves on but never touches the player.
        /// </summary>
        public void Step(double dt, SimRider player, double viewX, double viewY, bool live)
        {
            if (!_enabled) return;
            double px = player.X, py = player.Y;
            bool warm = !_started || Geom2D.Length(px - _lastX, py - _lastY) > TeleportM;
            if (warm)
            {
                _redrawIn = 0;
                _riders.RemoveAll(g => Geom2D.Length(g.X - px, g.Y - py) > DropR); // a teleport's old crowd, before the fill counts it
            }
            _started = true;
            _lastX = px;
            _lastY = py;
            _redrawIn -= dt;
            if (_redrawIn <= 0 || Geom2D.Length(px - _drawnX, py - _drawnY) > RedrawM)
            {
                _drawnX = px;
                _drawnY = py;
                _target = Math.Min(Cap, Poisson(_scale * _lines.Expected(px, py, ActiveR, _slots)));
                _redrawIn = RedrawS;
            }
            double vl = Geom2D.Length(viewX, viewY);
            double fx = vl > 0 ? viewX / vl : 0, fy = vl > 0 ? viewY / vl : 0;
            int wanted = Park == null ? 0 : StepPark(dt, new CrowdEye(_ground, px, py, player.Z, fx, fy), warm);
            int cap = Cap - wanted; // a full crowd leaves the park its share
            int onRuns = 0;
            foreach (var g in _riders) if (g.Park == null) onRuns++;
            if (warm) while (onRuns < _target && _riders.Count < cap && Spawn(px, py, fx, fy, true)) onRuns++;
            else
            {
                _spawnIn -= dt;
                if (_spawnIn <= 0 && onRuns < _target && _riders.Count < cap)
                {
                    Spawn(px, py, fx, fy, false);
                    _spawnIn = SpawnGapS;
                }
            }
            for (int i = _riders.Count - 1; i >= 0; i--)
            {
                var g = _riders[i];
                double d = Geom2D.Length(g.X - px, g.Y - py);
                bool near = d < PerceiveR;
                if (g.Park == null) Move(g, dt, near ? player : null);
                else if (!Park.Move(g, dt, near ? player : null, _riders)) LeavePark(g);
                if (g.State != CrowdState.Air) g.ComeRound(dt, g.Park != null && g.Park.Committed);
                if (near && live) Bump(g, player);
                d = Geom2D.Length(g.X - px, g.Y - py);
                bool done = g.NoPlace || (g.State == CrowdState.Stand && g.StandLeft <= 0);
                bool gone = d > DropR || (done && !InView(g.X - px, g.Y - py, fx, fy));
                if (gone) _riders.RemoveAt(i);
            }
        }

        /// <summary>the offset (dx, dy) from the player is in the camera's view: in its cone and nearer than HideR</summary>
        internal static bool InView(double dx, double dy, double fx, double fy)
        {
            double d = Geom2D.Length(dx, dy);
            if (d > HideR) return false;
            if (fx == 0 && fy == 0) return true; // no view direction: treat every near spot as seen
            return d < 1e-6 || (dx * fx + dy * fy) / d > ViewCos;
        }

        /// <summary>a draw of how many riders are about, Poisson with mean e (Knuth), so a quiet run is often empty</summary>
        int Poisson(double e)
        {
            double l = Math.Exp(-e), p = 1;
            int k = 0;
            do { k++; p *= _rng.next(); } while (p > l && k < 1000);
            return k - 1;
        }

        /// <summary>a new rider on a slot chosen by weight (warm: anywhere in reach, else out of sight); false when none fits</summary>
        bool Spawn(double px, double py, double fx, double fy, bool warm)
        {
            _lines.Near(px, py, ActiveR, _slots);
            double total = 0;
            for (int i = _slots.Count - 1; i >= 0; i--)
            {
                var s = _slots[i];
                double dx = s.X - px, dy = s.Y - py, d = Geom2D.Length(dx, dy);
                bool ok = s.Line.Length - s.S >= 60 && (warm ? d > 25 : d >= SpawnMin && !InView(dx, dy, fx, fy)) && !Taken(s);
                if (ok) total += s.Weight; else _slots.RemoveAt(i);
            }
            if (total <= 0) return false;
            double pick = _rng.next() * total;
            var slot = _slots[_slots.Count - 1];
            foreach (var s in _slots)
            {
                pick -= s.Weight;
                if (pick < 0) { slot = s; break; }
            }
            var rider = Make(slot);
            // his turns put him off the line, which can be into view
            if (!warm && InView(rider.X - px, rider.Y - py, fx, fy)) return false;
            _riders.Add(rider);
            return true;
        }

        /// <summary>a rider placed by hand on <paramref name="line"/> at <paramref name="s"/> (tools, tests), as a spawn makes it</summary>
        public CrowdRider Add(CrowdLine line, double s)
        {
            line.At(s, out double x, out double y, out _, out _);
            var g = Make(new CrowdSlot(line, s, x, y, 0));
            _riders.Add(g);
            return g;
        }

        bool Taken(CrowdSlot s)
        {
            foreach (var g in _riders) if (Geom2D.Length(g.X - s.X, g.Y - s.Y) < 20) return true;
            return false;
        }

        /// <summary>two in the same outfit this near each other would be seen together (m)</summary>
        const double TwinR = 150;

        bool WornNear(int outfit, CrowdSlot s)
        {
            foreach (var g in _riders) if (g.Outfit == outfit && Geom2D.Length(g.X - s.X, g.Y - s.Y) < TwinR) return true;
            return false;
        }

        /// <summary>skill by the grade it starts on, then the speed, turns and look that follow from it (taste: a holiday crowd)</summary>
        CrowdRider Make(CrowdSlot slot)
        {
            var grade = slot.Line.Grade;
            double r = _rng.next();
            double skill = grade == Grade.Green ? 0.5 * r : grade == Grade.Blue ? 0.3 + 0.5 * r : 0.65 + 0.35 * r;
            bool skis = _rng.next() >= 0.3; // about a third of riders on a board
            double baseSpeed = grade == Grade.Green ? 5 : grade == Grade.Blue ? 9 : 11;
            double amp = grade == Grade.Green ? 6 + 4 * _rng.next() : grade == Grade.Blue ? 5 + 3 * _rng.next() : 3 + 3 * _rng.next();
            double pace = (skis ? 1 : BoardPace) * (_rng.next() < FastShare ? FastPace : 1);
            double lean = LeanMin + (MaxLean - LeanMin) * skill;
            var g = new CrowdRider
            {
                Id = _made++,
                Line = slot.Line, S = slot.S, Skis = skis, Skill = skill, Outfit = (int)(_rng.next() * Wardrobe.All.Count),
                Cruise = Math.Min(SpeedCap, baseSpeed * (0.8 + 0.4 * skill) * pace), LeanMax = lean, Grip = G * Math.Tan(lean),
                Amp = amp, Phase = 2 * Math.PI * _rng.next(), Drift = grade == Grade.Green ? 4 : 0, DriftPhase = 2 * Math.PI * _rng.next(),
            };
            g.Outfit = Wardrobe.Unworn(g.Outfit, o => WornNear(o, slot));
            g.Wave = Wave(g.Amp, g.Cruise, g.Grip * TurnUse * (0.8 + 0.2 * _rng.next()));
            g.Speed = g.Cruise;
            Aim(g, g.S, out g.X, out g.Y);
            Aim(g, g.S + AimM + AimS * g.Speed, out double ax, out double ay);
            double al = Geom2D.Length(ax - g.X, ay - g.Y);
            g.Line.At(g.S, out _, out _, out double tx, out double ty);
            g.Hx = al > 1e-6 ? (ax - g.X) / al : tx;
            g.Hy = al > 1e-6 ? (ay - g.Y) / al : ty;
            g.Vx = g.Hx * g.Speed;
            g.Vy = g.Hy * g.Speed;
            Ground(g);
            return g;
        }

        /// <summary>
        /// the length of a sine turn of half-width <paramref name="amp"/> (m) whose sharpest point, at
        /// <paramref name="speed"/>, pulls <paramref name="pull"/> (m/s²) and is no tighter than MinRadius: the sine's
        /// tightest radius is wave² / (4π² amp)
        /// </summary>
        public static double Wave(double amp, double speed, double pull) =>
            2 * Math.PI * Math.Sqrt(amp * Math.Max(MinRadius, speed * speed / pull));

        /// <summary>one rider's frame; <paramref name="player"/> is set when it is near enough to look and to care</summary>
        void Move(CrowdRider g, double dt, SimRider player)
        {
            if (g.State == CrowdState.Stand)
            {
                g.StandLeft -= dt;
                g.Vx = g.Vy = 0;
                return;
            }
            double slow = player != null ? Look(g, player) : 1;
            if (player == null) g.AsideTarget = 0;
            g.State = slow < 1 || g.AsideTarget != 0 ? CrowdState.Yield : CrowdState.Ride;
            // toward its speed, gathering it no faster than the slope gives and braking no harder than its edges hold
            double gather = Math.Max(SkateAcc, G * Math.Sqrt(Math.Max(0, 1 - g.Nz * g.Nz)));
            double dv = (g.Cruise * slow - g.Speed) * Math.Min(1, dt * Ease);
            g.Speed = Math.Max(0, g.Speed + Math.Max(-g.Grip * dt, Math.Min(gather * dt, dv)));
            SlowForTheEnd(g, dt);
            double step = AsideRate * dt;
            g.Aside += Math.Max(-step, Math.Min(step, (g.AsideTarget - g.Aside) * Math.Min(1, dt / AsideEase)));
            if (player != null && _collider != null && !double.IsNaN(g.Z) && _collider.blocked(g.X, g.Y, g.Z, 1))
                g.Spread = Math.Max(0, g.Spread - 1.5 * dt);
            else g.Spread = Math.Min(1, g.Spread + 0.2 * dt);
            Steer(g, dt);
            g.X += g.Vx * dt;
            g.Y += g.Vy * dt;
            g.Line.At(g.S, out _, out _, out double tx, out double ty);
            double ds = Math.Max(0, g.Vx * tx + g.Vy * ty) * dt; // its progress down the line; never back up it
            g.S += ds;
            g.Phase += 2 * Math.PI * ds / g.Wave;
            // beside a jump the line's own room counts, so how far down it he is must not drift from where he is
            if (g.Line.Tight)
            {
                g.Line.At(g.S, out double lx, out double ly, out tx, out ty);
                g.S += Math.Max(-ds, ((g.X - lx) * tx + (g.Y - ly) * ty) * Math.Min(1, 2 * dt));
            }
            if (g.Stopping) { if (There(g)) Halt(g); }
            else if (g.S < g.Line.Length) ComeIn(g, g.S - ds);
            else if (!Join(g)) PickPlace(g);
            Ground(g);
        }

        void Halt(CrowdRider g)
        {
            g.State = CrowdState.Stand;
            g.StandLeft = 20 + 40 * _rng.next();
            g.Lean = g.Speed = 0;
            g.Vx = g.Vy = 0;
        }

        /// <summary>
        /// The turn: the lean that would carry it through the point AimM + AimS × speed ahead on its way (pure pursuit:
        /// curvature 2 sin α / distance), held to its LeanMax, rolled toward at RollRate, and never tighter than
        /// MinRadius. The heading turns at G tan(Lean) / speed, so its path never pulls more than its grip.
        /// </summary>
        void Steer(CrowdRider g, double dt)
        {
            double v = g.Speed;
            double ahead = g.Line.Ahead(g.S, v);
            Aim(g, g.S + ahead, out double ax, out double ay);
            if (g.Stopping && Geom2D.Length(g.StopX - g.X, g.StopY - g.Y) < TurnsFor(g)) (ax, ay) = (g.StopX, g.StopY);
            double dx = ax - g.X, dy = ay - g.Y;
            double want = Math.Atan(v * v * Curve(dx, dy, g.Hx, g.Hy, ahead) / G); // + to its right
            want = Math.Max(-g.LeanMax, Math.Min(g.LeanMax, want));
            double roll = RollRate * dt;
            g.Lean += Math.Max(-roll, Math.Min(roll, want - g.Lean));
            double pull = G * Math.Tan(g.Lean), tightest = v * v / MinRadius;
            if (Math.Abs(pull) > tightest)
            {
                pull = Math.Sign(pull) * tightest;
                g.Lean = Math.Atan(pull / G);
            }
            if (v > 1e-6)
            {
                double turn = pull / v * dt, c = Math.Cos(turn), s = Math.Sin(turn); // clockwise: to its right
                double hx = g.Hx * c + g.Hy * s, hy = g.Hy * c - g.Hx * s, hl = Geom2D.Length(hx, hy);
                g.Hx = hx / hl;
                g.Hy = hy / hl;
            }
            g.Vx = g.Hx * v;
            g.Vy = g.Hy * v;
        }

        /// <summary>
        /// The bend (1/m, + to the right) that takes a rider going (hx, hy) through a point (dx, dy) from him. One he left behind or far
        /// to a side, as after joining a line that runs another way, he turns for as if it were near
        /// </summary>
        static double Curve(double dx, double dy, double hx, double hy, double ahead)
        {
            double d = Geom2D.Length(dx, dy), right = dx * hy - dy * hx;
            if (d < 1e-6) return 0;
            if (dx * hx + dy * hy < 0) right = right < 0 ? -d : d;
            return 2 * right / d / Math.Min(d, 2 * ahead);
        }

        /// <summary>
        /// the point its turns, drift and side step put it at <paramref name="s"/> metres down its line (straight on past
        /// its end), off the run's direction read over BendM either side so a drawn corner is a bend
        /// </summary>
        static void Aim(CrowdRider g, double s, out double x, out double y)
        {
            var line = g.Line;
            line.At(s, out _, out _, out double ex, out double ey);
            line.Bend(s, out double lx, out double ly, out double tx, out double ty);
            double past = Math.Max(0, s - line.Length); // past its end: straight on, so the aim never folds back
            lx += ex * past;
            ly += ey * past;
            double phase = g.Phase + 2 * Math.PI * (s - g.S) / g.Wave;
            double off = line.Held(s, g.Amp * g.Spread * Math.Sin(phase) + g.Drift * Math.Sin(s / 60 + g.DriftPhase) + g.Aside);
            x = lx + ty * off; // (ty, -tx) is right of travel
            y = ly - tx * off;
        }

        /// <summary>the snow under it; NaN where the ground is not in (then it is not drawn)</summary>
        void Ground(CrowdRider g)
        {
            g.Z = _ground.groundHeight(g.X, g.Y);
            if (double.IsNaN(g.Z)) return;
            _ground.groundNormal(g.X, g.Y, _normal);
            g.Nx = _normal[0]; g.Ny = _normal[1]; g.Nz = _normal[2];
        }

        /// <summary>
        /// The forward look: the player or a rider ahead of it down its line and within ClearM of its way moves it aside and
        /// slows it (to 40% when close). Anyone behind (uphill) is not its to avoid: the downhill rider has the right of way.
        /// Returns the speed factor.
        /// </summary>
        double Look(CrowdRider g, SimRider player)
        {
            g.Line.At(g.S, out _, out _, out double tx, out double ty);
            double nx = ty, ny = -tx, look = LookM + LookS * g.Speed, slow = 1, push = 0;
            void See(double ox, double oy)
            {
                double dx = ox - g.X, dy = oy - g.Y, along = dx * tx + dy * ty;
                if (along <= 0 || along > look) return;
                double lat = dx * nx + dy * ny;
                if (Math.Abs(lat) >= ClearM) return;
                double p = (ClearM - Math.Abs(lat)) * (lat >= 0 ? -1 : 1);
                if (Math.Abs(p) > Math.Abs(push)) push = p;
                slow = Math.Min(slow, 0.4 + 0.6 * along / look);
            }
            See(player.X, player.Y);
            foreach (var o in _riders) if (o != g && o.State != CrowdState.Stand && o.State != CrowdState.Wait) See(o.X, o.Y);
            g.AsideTarget = push != 0 ? Math.Max(-AsideMax, Math.Min(AsideMax, g.Aside + push * 2)) : 0;
            return slow;
        }

        /// <summary>how well a skill suits a grade: greens suit the new, blues the middle, blacks the strong</summary>
        public static double Fit(double skill, Grade grade) =>
            grade == Grade.Green ? 1 - 0.6 * skill : grade == Grade.Blue ? 1 - Math.Abs(skill - 0.55) : 1.4 * skill - 0.5;

        /// <summary>
        /// The player touching a rider: put back at contact distance, the closing part of the speed between them taken out
        /// and the rest kept at GrazeKeep, as a graze off a trunk; never a crash. The rider slows and steps aside.
        /// </summary>
        public static bool Bump(CrowdRider g, SimRider player)
        {
            if (!g.Grounded) return false;
            double dx = player.X - g.X, dy = player.Y - g.Y, d = Geom2D.Length(dx, dy);
            if (d >= ContactM || Math.Abs(player.Z - g.Z) >= ContactDz) return false;
            double nx = d > 1e-4 ? dx / d : g.Hy, ny = d > 1e-4 ? dy / d : -g.Hx;
            player.X = g.X + nx * ContactM;
            player.Y = g.Y + ny * ContactM;
            double closing = (player.Vx - g.Vx) * nx + (player.Vy - g.Vy) * ny;
            if (closing < 0)
            {
                player.Vx -= closing * nx;
                player.Vy -= closing * ny;
                player.Vx *= GrazeKeep;
                player.Vy *= GrazeKeep;
                player.LastHit = "graze";
                player.HitSpeed = Math.Max(player.HitSpeed, -closing);
            }
            if (g.Park != null && g.Park.Committed) return true; // slowed on a run-in he would come down on the knuckle
            g.Speed *= 0.5;
            double side = nx * g.Hy - ny * g.Hx; // + when the player is on its right
            g.AsideTarget = Math.Max(-AsideMax, Math.Min(AsideMax, g.Aside - Math.Sign(side == 0 ? 1 : side) * 2));
            return true;
        }
    }
}
