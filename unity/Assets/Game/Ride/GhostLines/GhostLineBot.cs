using System;
using System.Collections.Generic;
using SnowboardAnywhere.Sim;
using T = SnowboardAnywhere.Game.Ride.GhostLineTuning;

namespace SnowboardAnywhere.Game.Ride
{
    /// <summary>A point of a line on the ground (pack metres) and its distance from the shot's eye.</summary>
    public struct LinePoint
    {
        public double X, Y, Z, D;
        public LinePoint(double x, double y, double z, double d) { X = x; Y = y; Z = z; D = d; }
    }

    /// <summary>One bot ride down a line: the 20 Hz replay samples and what the report prints.</summary>
    public sealed class LeadRide
    {
        public List<ReplaySample> Samples = new List<ReplaySample>();
        /// <summary>it set off at a crest beyond the far limit (so it fades in far out)</summary>
        public bool Crest;
        public int Crashes, Skipped, Reached, Waypoints;
        public double Duration, InView;
        /// <summary>the last thing the rider hit before a crash ("" for none)</summary>
        public string LastHit = "";
    }

    /// <summary>
    /// The steering bot that rides the menu's generated ghosts: the game's rider down a line in linked turns whose width
    /// holds the speed the distance from the camera wants, through <see cref="RideSession"/> (the ground streamed round
    /// the rider, the tree colliders unless the session has none). Port of waypoints and sim in TS
    /// game/tools/ghost_lines/page.mjs ride.
    /// </summary>
    public sealed class GhostLineBot
    {
        const double Dt = 1.0 / 60, SampleDt = Replay.SAMPLE_STEPS * Tuning.Step;

        readonly RideSession _session;
        readonly ShotView _view;
        readonly double[] _line = new double[1];

        public GhostLineBot(RideSession session, ShotView view) { _session = session; _view = view; }

        /// <summary>the line's waypoints from its high end, each lower than the last, spaced by the distance from the camera</summary>
        public static List<LinePoint> Waypoints(IReadOnlyList<LinePoint> line)
        {
            var p = new List<LinePoint>(line);
            if (p[0].Z < p[p.Count - 1].Z) p.Reverse();
            var kept = new List<LinePoint> { p[0] };
            for (int i = 1; i < p.Count; i++)
            {
                var q = p[i];
                var last = kept[kept.Count - 1];
                double d = Dist(q, last);
                if (d < Math.Max(T.WaypointMinM, Math.Min(T.WaypointMaxM, T.WaypointSpacingFrac * q.D))) continue;
                if (q.Z > last.Z - Math.Max(0.3, 0.04 * d)) continue;
                kept.Add(q);
            }
            var end = p[p.Count - 1];
            if (Dist(end, kept[kept.Count - 1]) > 6 && end.Z < kept[kept.Count - 1].Z) kept.Add(end);
            return kept;
        }

        /// <summary>
        /// ride <paramref name="w"/> (waypoints; only X, Y and D read), its turns starting at <paramref name="phase"/>
        /// (0..1), in the stance the take will name
        /// </summary>
        public LeadRide Ride(List<LinePoint> w, double phase, bool goofy)
        {
            if (w.Count < 2)
            {
                var (fx, fy) = FallDir(w[0].X, w[0].Y);
                w = new List<LinePoint> { w[0], new LinePoint(w[0].X + fx * 20, w[0].Y + fy * 20, double.NaN, 300) };
            }
            var res = new LeadRide { Waypoints = w.Count };
            var (sx, sy, ux, uy) = StartBehind(w, res);
            var path = Path(w);

            var r = _session.Rider;
            r.Discipline = Discipline.Board;
            r.Goofy = goofy;
            r.FallLine = 0; // the Realistic fall line's edge catches crash a bot on traverses
            _session.Place(sx, sy, Math.Atan2(ux, uy), false);
            r.Vx = ux * T.StartSpeed; r.Vy = uy * T.StartSpeed;

            var input = new Input();
            var replay = new Replay();
            Action record = () => replay.step(r, input.Tuck);
            r.OnStep += record;
            try { Steer(path, phase, input, replay, res); }
            finally { r.OnStep -= record; }
            res.Samples = replay.samples;
            res.Duration = res.Samples.Count > 0 ? res.Samples[res.Samples.Count - 1].t - res.Samples[0].t : 0;
            int seen = 0;
            foreach (var s in res.Samples) if (_view.Sees(s.x, s.y, s.z)) seen++;
            res.InView = seen * SampleDt;
            return res;
        }

        /// <summary>
        /// the start: backed up the line's own direction (over its first 40 m or quarter: a first leg can point sideways)
        /// until out of sight, or to a crest beyond CrestBeyondM; the way it sets off
        /// </summary>
        (double x, double y, double ux, double uy) StartBehind(List<LinePoint> w, LeadRide res)
        {
            double total = 0;
            for (int i = 1; i < w.Count; i++) total += Dist(w[i], w[i - 1]);
            double along = 0;
            int ai = 1;
            for (; ai < w.Count - 1; ai++) { along += Dist(w[ai], w[ai - 1]); if (along >= Math.Min(40, total / 4)) break; }
            double l0 = Dist(w[0], w[ai]);
            if (l0 == 0) l0 = 1;
            double ux = (w[ai].X - w[0].X) / l0, uy = (w[ai].Y - w[0].Y) / l0;
            double sx = w[0].X, sy = w[0].Y, hiddenFor = 0;
            for (int s = 2; s < 300; s += 2)
            {
                double bx = w[0].X - ux * s, by = w[0].Y - uy * s, bz = _view.Ground(bx, by);
                if (_view.Distance(bx, by, bz) > T.CrestBeyondM && bz < _view.Ground(sx, sy) + 0.1) { res.Crest = true; break; }
                sx = bx; sy = by;
                if (!_view.Sees(sx, sy, _view.Ground(sx, sy))) { hiddenFor += 2; if (hiddenFor > 4) break; }
                else hiddenFor = 0;
            }
            return (sx, sy, ux, uy);
        }

        /// <summary>
        /// the waypoints every 1 m, smoothed over a stretch that grows with the distance from the camera (close up the
        /// line's wiggles are the turns; far out they are noise): (x, y, distance, waypoint index)
        /// </summary>
        static List<(double X, double Y, double D, int Wp)> Path(List<LinePoint> w)
        {
            var raw = new List<(double X, double Y, double D, int Wp)>();
            for (int i = 0; i < w.Count - 1; i++)
            {
                var a = w[i];
                var b = w[i + 1];
                int n = Math.Max(1, (int)Math.Round(Dist(a, b), MidpointRounding.AwayFromZero));
                for (int k = 0; k < n; k++) raw.Add((a.X + (b.X - a.X) * k / n, a.Y + (b.Y - a.Y) * k / n, a.D + (b.D - a.D) * k / n, i));
            }
            var e = w[w.Count - 1];
            raw.Add((e.X, e.Y, e.D, w.Count - 1));
            var path = new List<(double X, double Y, double D, int Wp)>(raw.Count);
            for (int i = 0; i < raw.Count; i++)
            {
                int h = (int)Math.Round(Math.Max(1, Math.Min(T.SmoothMaxM, T.SmoothFrac * raw[i].D)), MidpointRounding.AwayFromZero);
                double x = 0, y = 0;
                int n = 0;
                for (int k = Math.Max(0, i - h); k <= Math.Min(raw.Count - 1, i + h); k++) { x += raw[k].X; y += raw[k].Y; n++; }
                path.Add((x / n, y / n, raw[i].D, raw[i].Wp));
            }
            return path;
        }

        void Steer(List<(double X, double Y, double D, int Wp)> path, double phase, Input input, Replay replay, LeadRide res)
        {
            var r = _session.Rider;
            int si = 0, sampled = 0;
            double stall = 0, hidden = 0, tail = 0, amp = -1, turnPhase = phase * 2 * Math.PI;
            bool done = false, everSeen = false, wasCrashed = false, braking = false;
            for (int step = 0; step < 60 * T.MaxS; step++)
            {
                double sp = Geom2D.Length(r.Vx, r.Vy);
                // progress: the nearest point a little ahead, never back
                int best = si;
                double bd = double.PositiveInfinity;
                for (int k = si; k < Math.Min(path.Count, si + 40); k++)
                {
                    double dx = path[k].X - r.X, dy = path[k].Y - r.Y, d = dx * dx + dy * dy;
                    if (d < bd) { bd = d; best = k; }
                }
                si = best;
                stall = sp < T.StallSpeed ? stall + Dt : 0;
                if (stall > T.StallS && !done) { si = Math.Min(path.Count - 1, si + 10); stall = 0; res.Skipped++; }
                if (si >= path.Count - 2) done = true;

                double cd = _view.Distance(r.X, r.Y, r.Z);
                // the speed this stretch wants: slower close to the camera and in moguls (soak the bumps up)
                double bumps = _session.RiderGround.mogulAmp(r.X, r.Y, false, _line);
                double cap = Math.Min(T.BrakeOver, Math.Max(T.BrakeMin, T.BrakeFrac * cd));
                if (bumps > T.MogulAmpM) cap = Math.Min(cap, T.MogulOver);
                double look = Math.Max(T.LookMinM, Math.Min(T.LookMaxM, T.LookFrac * sp));
                double bx, by, nx, ny, d0;
                if (!done)
                {
                    int ti = Math.Min(path.Count - 1, si + (int)Math.Round(look, MidpointRounding.AwayFromZero));
                    var q = path[ti];
                    var q0 = path[Math.Max(0, ti - 2)];
                    var q1 = path[Math.Min(path.Count - 1, ti + 2)];
                    double l = Geom2D.Length(q1.X - q0.X, q1.Y - q0.Y);
                    if (l == 0) l = 1;
                    bx = q.X; by = q.Y; nx = (q1.Y - q0.Y) / l; ny = -(q1.X - q0.X) / l; d0 = q.D;
                }
                else
                {
                    // past the line: on down the fall line, still turning
                    var (fx, fy) = FallDir(r.X, r.Y);
                    bx = r.X + fx * look; by = r.Y + fy * look; nx = fy; ny = -fx; d0 = cd;
                }
                double wave = Math.Max(T.TurnMinM, Math.Min(T.TurnMaxM, T.TurnBaseM + T.TurnFrac * d0));
                // the turns' width grows when too fast and shrinks when slow, and stays narrower close to the camera
                double near = Math.Max(T.TurnNearShare, Math.Min(1, (d0 - T.SwingNearM) / (T.SwingFullM - T.SwingNearM)));
                if (amp < 0) amp = T.TurnStartShare * wave;
                amp = Math.Max(T.TurnMinShare * wave, Math.Min(T.TurnMaxShare * wave, amp + T.TurnGain * (sp - cap) * Dt));
                turnPhase += 2 * Math.PI * sp * Dt / wave;
                double off = near * amp * Math.Sin(turnPhase + 2 * Math.PI * look / wave);
                double err = Math.Atan2(bx + nx * off - r.X, by + ny * off - r.Y) - r.Heading;
                err = Math.Atan2(Math.Sin(err), Math.Cos(err));
                // eased in: a rider rolls from edge to edge, never snaps
                double cmd = Math.Max(-T.SteerCap, Math.Min(T.SteerCap, err * T.SteerGain));
                input.Steer += (cmd - input.Steer) * Math.Min(1, Dt / T.SteerEaseS);
                // in the air: hands off the steering, and a grab (a crooked landing without one crashes)
                input.Grab = !r.OnGround;
                if (!r.OnGround) input.Steer = 0;
                // the brake only as a backstop: the turns check the speed
                if (!braking && sp > cap + T.BrakeBand) braking = true;
                else if (braking && sp < cap) braking = false;
                input.Brake = r.OnGround && braking;
                input.Tuck = r.OnGround && !braking && sp < T.TuckUnder && bumps <= T.MogulAmpM && Math.Abs(err) < 0.15;

                _session.Tick(Dt, input);
                bool crashed = r.Crashed > 0;
                if (crashed && !wasCrashed) { res.Crashes++; res.LastHit = r.LastHit; }
                wasCrashed = crashed;

                // the end tests run on the frames a sample lands
                if (replay.samples.Count == sampled) continue;
                sampled = replay.samples.Count;
                if (_view.Sees(r.X, r.Y, r.Z)) { everSeen = true; hidden = 0; }
                else hidden += SampleDt;
                if (everSeen && hidden > T.EndAfterS && (done || si >= path.Count - 10)) break;
                if (done && hidden > T.EndAfterS) break;
                // a view that sees all the way down the valley: end TailS after the line (the menu fades it out)
                if (done && (tail += SampleDt) > T.TailS) break;
            }
            res.Reached = Math.Min(res.Waypoints, path[Math.Min(si, path.Count - 1)].Wp + (done ? 1 : 0));
        }

        /// <summary>straight down the slope at (x, y), from the heights 3 m either side</summary>
        (double x, double y) FallDir(double x, double y)
        {
            const double e = 3;
            double gx = _view.Ground(x + e, y) - _view.Ground(x - e, y), gy = _view.Ground(x, y + e) - _view.Ground(x, y - e);
            double l = Geom2D.Length(gx, gy);
            if (l == 0) l = 1;
            return (-gx / l, -gy / l);
        }

        static double Dist(LinePoint a, LinePoint b) => Geom2D.Length(a.X - b.X, a.Y - b.Y);
    }
}
