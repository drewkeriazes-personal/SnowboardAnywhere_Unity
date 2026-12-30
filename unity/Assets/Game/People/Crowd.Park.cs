using System;
using System.Collections.Generic;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.People
{
    /// <summary>What the player sees, for putting riders where he does not: his place, his eye and the way he looks</summary>
    public readonly struct CrowdEye
    {
        /// <summary>the camera over his snow, and a rider's head over his, with a little to spare (m)</summary>
        const double EyeM = 3, HeadM = 2.5;
        /// <summary>nobody appears nearer than this, seen or not (m)</summary>
        const double Near = 25;

        readonly IGround _ground;
        readonly double _x, _y, _z, _fx, _fy;

        public CrowdEye(IGround ground, double x, double y, double z, double fx, double fy)
        {
            _ground = ground; _x = x; _y = y; _z = z; _fx = fx; _fy = fy;
        }

        public double Distance(double x, double y) => Geom2D.Length(x - _x, y - _y);

        /// <summary>whether he would see somebody appear at (x, y): in his view, near enough, and no hill between</summary>
        public bool Sees(double x, double y)
        {
            if (Distance(x, y) < Near) return true;
            if (!Crowd.InView(x - _x, y - _y, _fx, _fy)) return false;
            double z = _ground.groundHeight(x, y);
            return double.IsNaN(z) || Sight.Clear(_ground, _x, _y, _z + EyeM, x, y, z + HeadM, 0);
        }
    }

    /// <summary>
    /// The crowd round the parks: who comes to wait at a line's top, off a run or out of sight, and where they go past the last jump
    /// and at the end of any line.
    /// </summary>
    public sealed partial class Crowd
    {
        /// <summary>off a park's last landing he goes this far to a run, and one with this little left will do (m)</summary>
        const double ParkJoinR = 60, ParkJoinRun = 20;
        /// <summary>
        /// a run this near a route's top brings riders in (m), who leave it this far above; new ones start down it this far up at most
        /// </summary>
        const double ComeInR = 115, LeaveAbove = 45, FromAbove = 300;
        /// <summary>a rider passing a park's top turns in this often, when it wants one</summary>
        const double TurnsIn = 0.5;
        /// <summary>at a line's end with no other to go on to he slows at this (m/s²)</summary>
        const double EndSlow = 2;

        /// <summary>a place on a run where riders turn off to a route's top</summary>
        sealed class WayIn
        {
            public ParkRoute Route;
            public CrowdLine Line;
            public double At;
        }

        readonly List<WayIn> _waysIn = new List<WayIn>();
        double _parkIn;
        int _parkWants;

        ParkRiders PlanPark()
        {
            var park = new ParkRiders(_parks, _parkSeed);
            foreach (var route in park.Routes.All)
            {
                route.At(route.Start, null, 0, out double x, out double y, out _, out _);
                foreach (var line in _lines.Lines)
                {
                    double at = line.Nearest(x, y, out double off) - LeaveAbove;
                    if (off < ComeInR && at > LeaveAbove) _waysIn.Add(new WayIn { Route = route, Line = line, At = at });
                }
            }
            return park;
        }

        /// <summary>
        /// New riders for the parks round the player: all at once when he has just come here, else one at a time where he does not see
        /// them. Returns how many are wanted still.
        /// </summary>
        int StepPark(double dt, in CrowdEye eye, bool warm)
        {
            _parkIn -= dt;
            if (!warm && _parkIn > 0) return _parkWants;
            _parkIn = SpawnGapS;
            while ((_parkWants = Park.Wanted(_riders, _density, _lastX, _lastY)) > 0)
            {
                var route = Park.Next(_riders, _lastX, _lastY);
                if (route == null || (_riders.Count >= Cap && !MakeRoom(eye))) break;
                var g = Park.Spawn(route, _riders, eye, warm);
                if (g != null)
                {
                    g.Id = _made++;
                    _riders.Add(g);
                }
                else if (warm || !SendDown(route, eye)) break;
                if (!warm) break;
            }
            return _parkWants;
        }

        /// <summary>the crowd is full: somebody on the runs nobody sees goes</summary>
        bool MakeRoom(in CrowdEye eye)
        {
            for (int i = 0; i < _riders.Count; i++)
            {
                var g = _riders[i];
                if (g.Park != null || g.Bound != null || eye.Distance(g.X, g.Y) < SpawnMin || eye.Sees(g.X, g.Y)) continue;
                _riders.RemoveAt(i);
                return true;
            }
            return false;
        }

        /// <summary>a rider out of sight up a run that passes the top of `route`, on his way there; false: nowhere this time</summary>
        bool SendDown(ParkRoute route, in CrowdEye eye)
        {
            const double least = 20;
            int ways = 0;
            foreach (var way in _waysIn) if (way.Route == route) ways++;
            if (ways == 0) return false;
            int pick = (int)(_rng.next() * ways);
            var chosen = _waysIn.Find(way => way.Route == route && pick-- == 0);
            double s = chosen.At - least - _rng.next() * (Math.Min(FromAbove, chosen.At) - least);
            chosen.Line.At(s, out double x, out double y, out _, out _);
            var slot = new CrowdSlot(chosen.Line, s, x, y, 0);
            if (eye.Distance(x, y) > ActiveR || Taken(slot)) return false;
            var g = Make(slot);
            if (eye.Sees(g.X, g.Y)) return false; // his turns put him beside the line
            g.Outfit %= ParkRiders.Outfits;
            g.Skill = Math.Max(g.Skill, ParkRiders.Asks(route));
            g.Bound = route;
            _riders.Add(g);
            return true;
        }

        /// <summary>a rider of the runs who has just passed a park's top, `was` m down his line before: on his way in, or tempted</summary>
        void ComeIn(CrowdRider g, double was)
        {
            foreach (var way in _waysIn)
            {
                if (g.Line != way.Line || was >= way.At || g.S < way.At || (g.Bound != null && g.Bound != way.Route)) continue;
                bool comes = g.Bound != null || (_parkWants > 0 && g.Outfit < ParkRiders.Outfits && _rng.next() < TurnsIn);
                g.Bound = null;
                if (comes && Park.TakeIn(g, way.Route, _riders)) return;
            }
        }

        /// <summary>
        /// past his last jump: on to a run, or a little further down the route to look again; where that ends, to a stop
        /// </summary>
        void LeavePark(CrowdRider g)
        {
            const double every = 6, slowing = 45;
            var ride = g.Park;
            var route = ride.Route;
            var line = Onward(g, g.X, g.Y, g.Hx, g.Hy, ParkJoinR, ParkJoinRun, out double s, _rng);
            if (line == null && g.S < route.End - slowing) { ride.LooksAt = g.S + every; return; }
            if (line == null)
            {
                var points = new List<double[]>();
                for (double at = g.S; at < route.End + WayFinder.Step; at += WayFinder.Step)
                {
                    route.At(at, ride.Round, 0, out double x, out double y, out _, out _);
                    points.Add(new[] { x, y });
                }
                line = new CrowdLine(-1, Grade.Blue, points.ToArray());
            }
            g.Line = line;
            g.S = s;
            g.Park = null;
            g.State = CrowdState.Ride;
            g.Aside = g.AsideTarget = g.Spread = 0; // his turns come back as he goes
        }

        /// <summary>
        /// Near his line's end he sees whether another goes on from it. None: he picks a place of his own there and brakes
        /// to be still at it
        /// </summary>
        void SlowForTheEnd(CrowdRider g, double dt)
        {
            const double look = 10 + Rows * Back, every = 6;
            if (g.Ending != g.Line)
            {
                if (double.IsNaN(g.Line.Ends)) LookAtTheEnd(g.Line);
                double end = g.Line.Ends;
                g.Line.At(end, out double x, out double y, out double tx, out double ty);
                double window = look + g.Speed * g.Speed / (2 * EndSlow);
                // with a jump below its end he never counts on a line he can't reach yet
                if (g.Line.Hemmed && end - g.S < 2 * window && g.S >= g.LooksAt)
                {
                    g.LooksAt = g.S + every;
                    if (Join(g)) { g.LooksAt = 0; return; }
                }
                if (end - g.S > window && (end - g.S > 2 * window || Geom2D.Length(x - g.X, y - g.Y) > window)) return;
                g.Ending = g.Line;
                bool park = g.Line.Run < 0;
                double reach = park ? ParkJoinR : JoinR, run = park ? ParkJoinRun : JoinRun;
                g.Stopping = g.Line.Hemmed || Onward(g, x, y, tx, ty, reach, run, out _) == null;
                if (g.Stopping) PickPlace(g);
            }
            if (!g.Stopping) return;
            double dx = g.StopX - g.X, dy = g.StopY - g.Y;
            if (!(dx * g.Hx + dy * g.Hy > 0) && !There(g))
            {
                PickPlace(g); // he missed it, or there was none
                (dx, dy) = (g.StopX - g.X, g.StopY - g.Y);
            }
            double want = g.NoPlace ? Creep : Math.Sqrt(2 * EndSlow * Geom2D.Length(dx, dy));
            g.Speed = Math.Max(g.Speed - g.Grip * dt, Math.Min(g.Speed, want));
            g.Spread = Math.Max(0, g.Spread - dt);
        }

        /// <summary>how far down `line` one can stop out of the jump riders' way, and whether the parks leave him less room there</summary>
        void LookAtTheEnd(CrowdLine line)
        {
            const double above = 12, beyond = 40, aside = 8;
            line.Ends = line.Length;
            line.Hemmed = line.Tight;
            if (_parks == null) return;
            double x, y;
            for (; line.Ends > 0; line.Ends -= Back)
            {
                line.At(line.Ends, out x, out y, out _, out _);
                if (_parks.Quiet(x, y)) break;
            }
            line.At(line.Length, out x, out y, out double tx, out double ty);
            for (double s = -above; s < beyond; s += Back)
                for (double off = -aside; off <= aside; off += aside / 2)
                    line.Hemmed |= !_parks.Quiet(x + tx * s + ty * off, y + ty * s - tx * off);
        }

        /// <summary>places to stop at a line's end: this many rows and this many abreast, so far apart (m)</summary>
        const int Rows = 8, Abreast = 5;
        const double Back = 3, Apart = 2.6;
        /// <summary>as near a place as counts as at it (m), and how fast he goes on while he has none (m/s)</summary>
        const double Missed = 0.6, Creep = 1.5;

        /// <summary>places abreast, from the middle out: the second one right, the first left</summary>
        static double Beside(int place) => Apart * ((place + 1) / 2) * (place % 2 == 0 ? 1 : -1);

        /// <summary>
        /// A place to stop at that he can get to: at his line's end, or else ahead of him. With none he creeps on and looks again, and is
        /// gone once nobody sees him
        /// </summary>
        void PickPlace(CrowdRider g)
        {
            g.Ending = g.Line;
            g.Stopping = true;
            for (int place = 0; place < Rows * Abreast; place++)
            {
                double s = g.Line.Ends - 1 - Back * (place / Abreast);
                if (s <= g.S) break;
                g.Line.Bend(s, out double x, out double y, out double tx, out double ty);
                if (Take(g, x, y, tx, ty, Beside(place % Abreast), true)) return;
            }
            double needs = g.Speed * g.Speed / (2 * EndSlow);
            for (int place = 0; place < Rows * Abreast; place++)
            {
                double on = needs + Back * (place / Abreast);
                if (Take(g, g.X + g.Hx * on, g.Y + g.Hy * on, g.Hx, g.Hy, Beside(place % Abreast), false)) return;
            }
            g.StopX = g.StopY = double.NaN;
        }

        /// <summary>
        /// he stops `aside` right of (x, y) on a way that goes (tx, ty), when that is free and he can get there; `down`: it is further
        /// down his line, which takes him most of the way
        /// </summary>
        bool Take(CrowdRider g, double x, double y, double tx, double ty, double aside, bool down)
        {
            (g.StopX, g.StopY) = (x + ty * aside, y - tx * aside);
            return Free(g) && ((down && Geom2D.Length(g.StopX - g.X, g.StopY - g.Y) > 2 * TurnsFor(g)) || Reaches(g));
        }

        /// <summary>whether nobody else has the place he would stop at, and he is in no jump rider's way there</summary>
        bool Free(CrowdRider g)
        {
            const double room = 2;
            foreach (var o in _riders)
                if (o != g && o.Stopping && Geom2D.Length(o.StopX - g.StopX, o.StopY - g.StopY) < room) return false;
            if (_parks == null) return true;
            for (int side = -1; side <= 1; side += 2) // he may end up `Missed` from it
                if (!_parks.Quiet(g.StopX + side * Missed, g.StopY) || !_parks.Quiet(g.StopX, g.StopY + side * Missed)) return false;
            return _parks.Stands(g.StopX, g.StopY);
        }

        /// <summary>this near the place he stops at he leaves his line for it (m)</summary>
        static double TurnsFor(CrowdRider g) => AimM + AimS * g.Speed;

        /// <summary>whether he can brake and steer from here to the place he would stop at, with no jump in between</summary>
        bool Reaches(CrowdRider g)
        {
            double dx = g.StopX - g.X, dy = g.StopY - g.Y, l = Geom2D.Length(dx, dy), v2 = g.Speed * g.Speed;
            double along = dx * g.Hx + dy * g.Hy, right = Math.Abs(dx * g.Hy - dy * g.Hx), tightest = Math.Max(MinRadius, v2 / g.Grip);
            if (along <= 0 || l < v2 / (2 * g.Grip) || Geom2D.Length(along, right - tightest) < tightest) return false;
            for (double on = 1; _parks != null && on < l; on++)
                if (!_parks.Quiet(g.X + dx * on / l, g.Y + dy * on / l)) return false;
            return true;
        }

        /// <summary>at his place, or just past it and all but still</summary>
        static bool There(CrowdRider g)
        {
            const double at = 0.4, still = 1.5;
            double dx = g.StopX - g.X, dy = g.StopY - g.Y, off = Geom2D.Length(dx, dy);
            return off < at || (off < Missed && dx * g.Hx + dy * g.Hy <= 0 && g.Speed < still);
        }

        /// <summary>at its line's end it takes the best line that goes on from there, and steers onto it. False: none.</summary>
        bool Join(CrowdRider g)
        {
            var line = Onward(g, g.X, g.Y, g.Hx, g.Hy, JoinR, JoinRun, out double s, _rng);
            if (line == null) return false;
            g.Line = line; // it stays where it is and steers onto the new line
            g.S = s;
            return true;
        }

        /// <summary>
        /// The lines within `reach` of (x, y) that run on at least `run`, scored by how well the skill of `g` fits their grade, a little
        /// `chance`, and how busy they are: the best he can ride to from there, going (hx, hy), and where on it that is. `chance` null:
        /// only whether there is one
        /// </summary>
        CrowdLine Onward(CrowdRider g, double x, double y, double hx, double hy, double reach, double run, out double bestS,
            Rng chance = null)
        {
            _lines.Near(x, y, reach + CrowdLines.SlotM, _slots);
            CrowdLine best = null;
            double bestScore = double.NegativeInfinity;
            bestS = 0;
            _seen.Clear();
            foreach (var slot in _slots)
            {
                var line = slot.Line;
                if (line == g.Line || _seen.Contains(line)) continue;
                _seen.Add(line);
                double s = line.Nearest(x, y, out double dist);
                if (dist > reach || line.Length - s < run || !ClearTo(line, s, x, y, hx, hy, g)) continue;
                if (chance == null) return line;
                int on = 0;
                foreach (var o in _riders) if (o.Line == line) on++;
                double score = Fit(g.Skill, line.Grade) + 0.3 * chance.next() - 0.15 * on;
                if (line.Length - s < JoinRun) score--; // it soon ends: only where nothing else is near
                if (score > bestScore) { bestScore = score; best = line; bestS = s; }
            }
            return best;
        }

        /// <summary>
        /// whether the way he would steer from (x, y), going (hx, hy), until he is on `line` near `s` is clear of what is built and of jump
        /// riders' ways
        /// </summary>
        bool ClearTo(CrowdLine line, double s, double x, double y, double hx, double hy, CrowdRider g)
        {
            if (_parks == null) return true;
            const double spare = 1.5; // he leans into a turn later than this has him do (m)
            const double most = 40, on = 1, dt = 0.1; // s: a line that runs the other way is met only after a wide turn
            double v = g.Speed;
            for (double t = 0; t < most; t += dt)
            {
                if (!_parks.Quiet(x + hy * spare, y - hx * spare) || !_parks.Quiet(x - hy * spare, y + hx * spare)) return false;
                line.At(s, out double lx, out double ly, out double tx, out double ty);
                if (Geom2D.Length(x - lx, y - ly) < on && hx * tx + hy * ty > 0.9) return true;
                v += Math.Max(-g.Grip, (g.Cruise - v) * Ease) * dt;
                line.Bend(s + line.Ahead(s, v), out double ax, out double ay, out _, out _);
                double bend = Curve(ax - x, ay - y, hx, hy, line.Ahead(s, v)), tightest = 1 / Math.Max(MinRadius, v * v / g.Grip);
                double turn = Math.Max(-tightest, Math.Min(tightest, bend)) * v * dt, c = Math.Cos(turn), sin = Math.Sin(turn);
                (hx, hy) = (hx * c + hy * sin, hy * c - hx * sin);
                x += hx * v * dt;
                y += hy * v * dt;
                s += Math.Max(0, (x - lx) * tx + (y - ly) * ty);
            }
            return true;
        }
    }
}
