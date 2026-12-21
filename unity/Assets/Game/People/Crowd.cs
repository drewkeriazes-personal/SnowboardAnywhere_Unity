using System;
using System.Collections.Generic;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;
using SimRider = SnowboardAnywhere.Sim.Rider;

namespace SnowboardAnywhere.Game.People
{
    /// <summary>what a crowd rider is doing: riding its line, giving way to someone below it, or stopped at a line's end</summary>
    public enum CrowdState { Ride, Yield, Stand }

    /// <summary>One rider of the crowd: its line and how it rides it, and where it is this frame (pack metres).</summary>
    public sealed class CrowdRider
    {
        public CrowdLine Line;
        public CrowdState State;
        /// <summary>distance along the line, speed now and the speed it rides at (m/s)</summary>
        public double S, Speed, Cruise;
        public bool Skis;
        public int Outfit;
        /// <summary>0 (first day) to 1 (expert)</summary>
        public double Skill;
        /// <summary>its turns: half their width (m), their length along the line (m) and where in a turn it is (rad)</summary>
        public double Amp, Wave, Phase;
        /// <summary>a green rider's slow drift across the run (m) and its phase</summary>
        public double Drift, DriftPhase;
        /// <summary>0..1 of its turn width it uses (narrowed near trees)</summary>
        public double Spread = 1;
        /// <summary>moved off its line to pass someone (m, + to its right), and where that is heading</summary>
        public double Aside, AsideTarget;
        /// <summary>a joined line's jump, eased out so it never pops (m)</summary>
        public double CarryX, CarryY;
        public double StandLeft;
        public double X, Y, Z, Vx, Vy;
        /// <summary>the way it faces (unit), how far it leans into the turn (rad, + to its right), the snow's normal under it</summary>
        public double Hx, Hy, Lean, Nx, Ny, Nz = 1;

        /// <summary>the ground under it is in (else it is not drawn this frame)</summary>
        public bool Grounded => !double.IsNaN(Z);
    }

    /// <summary>
    /// Other riders on the runs round the player: a crowd whose size follows the runs in reach (<see cref="CrowdLines"/>),
    /// spawned out of sight, each a light path follower down its line with turns, a forward look that gives way, and a
    /// soft bump. Engine-free; <see cref="CrowdView"/> draws it.
    /// </summary>
    public sealed class Crowd
    {
        public const int Max = 40;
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
        /// <summary>the look ahead (m plus s of travel), how near its line something must be to matter (m), the side step rate</summary>
        public const double LookM = 8, LookS = 1.2, ClearM = 3, AsideRate = 2.5, AsideMax = 12;
        /// <summary>two bodies touch at this distance (2 x Tuning.BodyR, about), within this height (m)</summary>
        public const double ContactM = 0.85, ContactDz = 1.5;
        /// <summary>a graze keeps this much of the speed along the rider (Collision.RideCollide's graze)</summary>
        public const double GrazeKeep = 0.85;
        /// <summary>a line's end joins another line within JoinR that runs on at least JoinRun (m)</summary>
        public const double JoinR = 30, JoinRun = 100;
        public const double MaxLean = 40 * Math.PI / 180, G = 9.81;

        static readonly double ViewCos = Math.Cos(ViewHalfDeg * Math.PI / 180);

        readonly CrowdLines _lines;
        readonly IGround _ground;
        readonly Collider _collider;
        readonly Rng _rng;
        readonly List<CrowdRider> _riders = new List<CrowdRider>();
        readonly List<CrowdSlot> _slots = new List<CrowdSlot>();
        readonly List<CrowdLine> _seen = new List<CrowdLine>();
        readonly double[] _normal = new double[3];
        bool _enabled, _started;
        double _redrawIn, _spawnIn, _lastX, _lastY, _drawnX, _drawnY;
        int _target;

        public IReadOnlyList<CrowdRider> Riders => _riders;
        /// <summary>the most riders it spawns to (Max by default; lower to trade crowd for frame time)</summary>
        public int Cap { get; set; } = Max;
        public CrowdLines Lines => _lines;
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
                Clear();
            }
        }

        /// <param name="collider">the trunks, rocks and walls riders keep their turns clear of; null: none</param>
        public Crowd(Features features, IGround ground, Collider collider, uint seed)
        {
            _lines = new CrowdLines(features);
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
            if (warm) _redrawIn = 0; // a teleport leaves the old crowd past DropR, dropped below
            _started = true;
            _lastX = px;
            _lastY = py;
            _redrawIn -= dt;
            if (_redrawIn <= 0 || Geom2D.Length(px - _drawnX, py - _drawnY) > RedrawM)
            {
                _drawnX = px;
                _drawnY = py;
                _target = Math.Min(Cap, Poisson(_lines.Expected(px, py, ActiveR, _slots)));
                _redrawIn = RedrawS;
            }
            double vl = Geom2D.Length(viewX, viewY);
            double fx = vl > 0 ? viewX / vl : 0, fy = vl > 0 ? viewY / vl : 0;
            if (warm) while (_riders.Count < _target && Spawn(px, py, fx, fy, true)) { }
            else
            {
                _spawnIn -= dt;
                if (_spawnIn <= 0 && _riders.Count < _target)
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
                Move(g, dt, near ? player : null);
                if (near && live) Bump(g, player);
                d = Geom2D.Length(g.X - px, g.Y - py);
                bool gone = d > DropR || (g.State == CrowdState.Stand && g.StandLeft <= 0 && !InView(g.X - px, g.Y - py, fx, fy));
                if (gone) _riders.RemoveAt(i);
            }
        }

        /// <summary>the offset (dx, dy) from the player is in the camera's view: in its cone and nearer than HideR</summary>
        static bool InView(double dx, double dy, double fx, double fy)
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
            _riders.Add(Make(slot));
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

        /// <summary>skill by the grade it starts on, then the speed, turns and look that follow from it (taste: a holiday crowd)</summary>
        CrowdRider Make(CrowdSlot slot)
        {
            var grade = slot.Line.Grade;
            double r = _rng.next();
            double skill = grade == Grade.Green ? 0.5 * r : grade == Grade.Blue ? 0.3 + 0.5 * r : 0.65 + 0.35 * r;
            bool skis = _rng.next() >= 0.3; // about a third of riders on a board
            double baseSpeed = grade == Grade.Green ? 5 : grade == Grade.Blue ? 9 : 11;
            double amp = grade == Grade.Green ? 6 + 4 * _rng.next() : grade == Grade.Blue ? 5 + 3 * _rng.next() : 3 + 3 * _rng.next();
            var g = new CrowdRider
            {
                Line = slot.Line, S = slot.S, Skis = skis, Skill = skill, Outfit = (int)(_rng.next() * StaticPeople.OUTFITS.Length),
                Cruise = baseSpeed * (0.8 + 0.4 * skill), Amp = amp, Wave = skis ? 18 + 8 * _rng.next() : 24 + 10 * _rng.next(),
                Phase = 2 * Math.PI * _rng.next(), Drift = grade == Grade.Green ? 4 : 0, DriftPhase = 2 * Math.PI * _rng.next(),
            };
            g.Speed = g.Cruise;
            Place(g, 0);
            return g;
        }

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
            g.Speed += (g.Cruise * slow - g.Speed) * Math.Min(1, dt * 1.5);
            g.S += g.Speed * dt;
            if (g.S >= g.Line.Length && !Join(g))
            {
                g.S = g.Line.Length;
                g.State = CrowdState.Stand;
                g.StandLeft = 20 + 40 * _rng.next();
                g.Lean = 0;
                g.Vx = g.Vy = 0;
                return;
            }
            g.Phase += 2 * Math.PI * g.Speed * dt / g.Wave;
            double step = AsideRate * dt;
            g.Aside += Math.Max(-step, Math.Min(step, g.AsideTarget - g.Aside));
            if (player != null && _collider != null && !double.IsNaN(g.Z) && _collider.blocked(g.X, g.Y, g.Z, 1))
                g.Spread = Math.Max(0, g.Spread - 1.5 * dt);
            else g.Spread = Math.Min(1, g.Spread + 0.2 * dt);
            double ease = Math.Exp(-dt / 0.8);
            g.CarryX *= ease;
            g.CarryY *= ease;
            Place(g, dt);
        }

        /// <summary>where it is on its line now, its velocity, facing and lean (from the turn's sideways pull), and the snow</summary>
        void Place(CrowdRider g, double dt)
        {
            g.Line.At(g.S, out double lx, out double ly, out double tx, out double ty);
            double nx = ty, ny = -tx; // right of travel
            double amp = g.Amp * g.Spread;
            double off = amp * Math.Sin(g.Phase) + g.Drift * Math.Sin(g.S / 60 + g.DriftPhase) + g.Aside;
            double x = lx + nx * off + g.CarryX, y = ly + ny * off + g.CarryY;
            if (dt > 0) { g.Vx = (x - g.X) / dt; g.Vy = (y - g.Y) / dt; }
            else { g.Vx = tx * g.Speed; g.Vy = ty * g.Speed; }
            double sp = Geom2D.Length(g.Vx, g.Vy);
            if (sp > 0.3) { g.Hx = g.Vx / sp; g.Hy = g.Vy / sp; }
            else { g.Hx = tx; g.Hy = ty; }
            double w = 2 * Math.PI * g.Speed / g.Wave;
            double pull = -amp * w * w * Math.Sin(g.Phase); // sideways acceleration toward its right
            g.Lean = Math.Max(-MaxLean, Math.Min(MaxLean, Math.Atan(pull / G)));
            g.X = x;
            g.Y = y;
            g.Z = _ground.groundHeight(x, y);
            if (double.IsNaN(g.Z)) return;
            _ground.groundNormal(x, y, _normal);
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
            foreach (var o in _riders) if (o != g && o.State != CrowdState.Stand) See(o.X, o.Y);
            g.AsideTarget = push != 0 ? Math.Max(-AsideMax, Math.Min(AsideMax, g.Aside + push * 2)) : 0;
            return slow;
        }

        /// <summary>
        /// At its line's end: the lines starting or passing within JoinR that run on at least JoinRun, scored by how well its
        /// skill fits their grade, a little chance, and how busy they are; it takes the best, its jump eased out. False: none.
        /// </summary>
        bool Join(CrowdRider g)
        {
            g.Line.At(g.Line.Length, out double ex, out double ey, out _, out _);
            _lines.Near(ex, ey, JoinR + CrowdLines.SlotM, _slots);
            CrowdLine best = null;
            double bestScore = double.NegativeInfinity, bestS = 0;
            _seen.Clear();
            foreach (var slot in _slots)
            {
                var line = slot.Line;
                if (line == g.Line || _seen.Contains(line)) continue;
                _seen.Add(line);
                double s = line.Nearest(ex, ey, out double dist);
                if (dist > JoinR || line.Length - s < JoinRun) continue;
                int on = 0;
                foreach (var o in _riders) if (o.Line == line) on++;
                double score = Fit(g.Skill, line.Grade) + 0.3 * _rng.next() - 0.15 * on;
                if (score > bestScore) { bestScore = score; best = line; bestS = s; }
            }
            if (best == null) return false;
            double ox = g.X, oy = g.Y;
            g.Line = best;
            g.S = bestS;
            g.CarryX = g.CarryY = 0;
            Place(g, 0);
            g.CarryX = ox - g.X;
            g.CarryY = oy - g.Y;
            g.X = ox;
            g.Y = oy;
            return true;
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
            g.Speed *= 0.5;
            double side = nx * g.Hy - ny * g.Hx; // + when the player is on its right
            g.AsideTarget = Math.Max(-AsideMax, Math.Min(AsideMax, g.Aside - Math.Sign(side == 0 ? 1 : side) * 2));
            return true;
        }
    }
}
