using System;
using System.Collections.Generic;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.People
{
    /// <summary>What the player sees, for putting riders where he does not: his place, his eye and the way he looks</summary>
    public readonly struct CrowdEye
    {
        /// <summary>the camera over his snow, and a rider's head over his (m)</summary>
        const double EyeM = 3, HeadM = 1.9;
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
        readonly Dictionary<ParkRoute, CrowdLine> _waysOut = new Dictionary<ParkRoute, CrowdLine>();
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
                _waysOut[route] = WayOut(route);
            }
            return park;
        }

        /// <summary>
        /// past a route's last landing: down to where a run can be joined, or to the route's end
        /// </summary>
        CrowdLine WayOut(ParkRoute route)
        {
            const double every = 6;
            double from = route.Stops[route.Stops.Count - 1].End, to = from + every;
            var points = new List<double[]>();
            for (double s = from; s <= route.End; s += WayFinder.Step)
            {
                route.At(s, null, 0, out double x, out double y, out _, out _);
                points.Add(new[] { x, y });
                if (s < to) continue;
                to += every;
                if (Onward(null, x, y, ParkJoinR, ParkJoinRun, out _) != null) break;
            }
            return new CrowdLine(-1, Grade.Blue, points.ToArray());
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
            if (eye.Distance(x, y) > ActiveR || eye.Sees(x, y) || Taken(slot)) return false;
            var g = Make(slot);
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

        /// <summary>past his last jump: one of the runs' riders again, on the way out</summary>
        void LeavePark(CrowdRider g)
        {
            g.Line = _waysOut[g.Park.Route];
            g.S = g.Line.Nearest(g.X, g.Y, out _);
            g.Park = null;
            g.State = CrowdState.Ride;
            g.Aside = g.AsideTarget = 0;
        }

        /// <summary>
        /// The speed the end of his line leaves him: any, where another goes on from it; else he slows to a stop at a place of his own
        /// beside those who stand there
        /// </summary>
        double AtTheEnd(CrowdRider g, double dt)
        {
            const double look = 10, back = 3, apart = 2.6;
            const int abreast = 5, places = 20;
            double v2 = g.Speed * g.Speed;
            if (g.Line.Length - g.S > look + places / abreast * back + v2 / (2 * EndSlow)) return double.PositiveInfinity;
            if (g.Ending != g.Line)
            {
                g.Ending = g.Line;
                g.StopAt = double.NaN;
                if (JoinsOn(g, null, out _) != null) return double.PositiveInfinity;
                for (int place = 0; place < places; place++)
                {
                    g.StopAt = g.Line.Length - 1 - back * (place / abreast);
                    g.StopAside = apart * ((place % abreast + 1) / 2) * (place % 2 == 0 ? 1 : -1);
                    if (Free(g)) break;
                }
            }
            if (double.IsNaN(g.StopAt)) return double.PositiveInfinity;
            g.AsideTarget = g.StopAside;
            g.Spread = Math.Max(0, g.Spread - dt);
            return Math.Sqrt(2 * EndSlow * Math.Max(0, g.StopAt - g.S));
        }

        /// <summary>whether nobody else has the place he would stop at, and nothing stands there</summary>
        bool Free(CrowdRider g)
        {
            foreach (var o in _riders)
                if (o != g && o.Ending == g.Line && o.Line == g.Line && o.StopAt == g.StopAt && o.StopAside == g.StopAside) return false;
            if (_parks == null) return true;
            g.Line.Bend(g.StopAt, out double x, out double y, out double tx, out double ty);
            return _parks.Open(x + ty * g.StopAside, y - tx * g.StopAside);
        }

        /// <summary>at its line's end it takes the best line that goes on from there, and steers onto it. False: none.</summary>
        bool Join(CrowdRider g)
        {
            var line = JoinsOn(g, _rng, out double s);
            if (line == null) return false;
            g.Line = line; // it stays where it is and steers onto the new line
            g.S = s;
            return true;
        }

        CrowdLine JoinsOn(CrowdRider g, Rng chance, out double s)
        {
            bool park = g.Line.Run < 0;
            g.Line.At(g.Line.Length, out double x, out double y, out _, out _);
            return Onward(g, x, y, park ? ParkJoinR : JoinR, park ? ParkJoinRun : JoinRun, out s, chance);
        }

        /// <summary>
        /// The lines within `reach` of (x, y) that run on at least `run`, scored by how well the skill of `g` fits their grade,
        /// a little `chance`, and how busy they are: the best, and where on it (x, y) is. `chance` null: only whether there is one
        /// </summary>
        CrowdLine Onward(CrowdRider g, double x, double y, double reach, double run, out double bestS, Rng chance = null)
        {
            _lines.Near(x, y, reach + CrowdLines.SlotM, _slots);
            CrowdLine best = null;
            double bestScore = double.NegativeInfinity;
            bestS = 0;
            _seen.Clear();
            foreach (var slot in _slots)
            {
                var line = slot.Line;
                if (line == g?.Line || _seen.Contains(line)) continue;
                _seen.Add(line);
                double s = line.Nearest(x, y, out double dist);
                if (dist > reach || line.Length - s < run || !ClearTo(line, s, x, y)) continue;
                if (chance == null) return line;
                int on = 0;
                foreach (var o in _riders) if (o.Line == line) on++;
                double score = Fit(g.Skill, line.Grade) + 0.3 * chance.next() - 0.15 * on;
                if (score > bestScore) { bestScore = score; best = line; bestS = s; }
            }
            return best;
        }

        /// <summary>whether no jump or rail is on the way from (x, y) to where he would be on `line`, a little on from `s`</summary>
        bool ClearTo(CrowdLine line, double s, double x, double y)
        {
            if (_parks == null) return true;
            const int steps = 12;
            line.At(s + AimM + AimS * SpeedCap, out double tx, out double ty, out _, out _);
            for (int i = 1; i <= steps; i++)
                if (!_parks.Quiet(x + (tx - x) * i / steps, y + (ty - y) * i / steps)) return false;
            return true;
        }
    }
}
