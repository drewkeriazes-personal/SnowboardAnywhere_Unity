using System;
using System.Collections.Generic;
using System.Linq;
using SnowboardAnywhere.Pack;

namespace SnowboardAnywhere.Sim
{
    public sealed class DayTotals { public string date; public double vertical; public int runs, lifts; }

    public sealed class RunSummary
    {
        public List<string> names;
        public double time, topSpeed, distance, vertical, maxAir, maxDrop, maxG;
        /// <summary>crashes, washouts and edge catches</summary>
        public int falls;
        /// <summary>landings that were not clean, and what was wrong with most of them</summary>
        public int roughLandings;
        public LandingFault habit;
        /// <summary>distance over time (m/s), and the turns' carve share weighted by their time (0..1, 0 with no turns)</summary>
        public double avgSpeed, carve;
        /// <summary>the line, pack x / y every couple of seconds</summary>
        public List<double[]> line;
        /// <summary>new personal bests on the first named run</summary>
        public bool pbTime, pbSpeed;
        /// <summary>today's totals after this run</summary>
        public DayTotals day;
    }

    /// <summary>
    /// FEAT-055: what you just rode (sim/RunStats.ts). Per run: time, top speed, distance, vertical, longest air, biggest
    /// drop, max lateral g, the named runs ridden and the line. A run starts when the rider gets going on the board and
    /// ends on boarding a lift or stopping for a few seconds after a real descent; the summary goes to `onRunEnd`. Day
    /// totals (`session-day`, local date) and personal bests per named run (`run-pbs`) are kept in the save store. Falls
    /// and turns come from the events of the rider it is updated with.
    /// </summary>
    public sealed class RunStats
    {
        const double MIN_VERT = 60, STOP_END = 4, RUN_NEAR = 25;
        const string DAY_KEY = "session-day", PB_KEY = "run-pbs";

        sealed class RunLine { public string name; public double[][] pts; public double x0, y0, x1, y1; }

        public bool active;
        public double time, topSpeed, distance, vertical, maxAir, maxDrop, maxG;
        /// <summary>the named run under the rider right now ('' off-piste)</summary>
        public string current = "";
        List<string> names = new List<string>();
        List<double[]> line = new List<double[]>();
        double lineT, nameT, stillT;
        double lastX = double.NaN, lastY = double.NaN, lastZ = double.NaN, takeoffZ;
        bool wasGround = true, wasLift;
        int falls;
        readonly int[] faults = new int[Enum.GetValues(typeof(LandingFault)).Length];
        double turnTime, carveTime;
        Rider rider;
        readonly List<RunLine> runs = new List<RunLine>();
        readonly ISaveStore store;
        readonly Func<DateTime> now;
        public DayTotals day;
        public Action<RunSummary> onRunEnd;

        /// <summary>`now`: the local time, whose date is the day the totals belong to (a test sets it)</summary>
        public RunStats(Features features, ISaveStore store, Func<DateTime> now = null)
        {
            this.store = store;
            this.now = now ?? (() => DateTime.Now);
            foreach (var r in features.Runs)
            {
                if (string.IsNullOrEmpty(r.Name) || r.Points.Length < 2) continue;
                double x0 = double.PositiveInfinity, y0 = double.PositiveInfinity, x1 = double.NegativeInfinity, y1 = double.NegativeInfinity;
                foreach (var p in r.Points) { x0 = Math.Min(x0, p[0]); y0 = Math.Min(y0, p[1]); x1 = Math.Max(x1, p[0]); y1 = Math.Max(y1, p[1]); }
                runs.Add(new RunLine { name = r.Name, pts = r.Points, x0 = x0 - RUN_NEAR, y0 = y0 - RUN_NEAR, x1 = x1 + RUN_NEAR, y1 = y1 + RUN_NEAR });
            }
            day = loadDay();
        }

        /// <summary>FEAT-128, the pause menu's title: the run you are on, else "Near &lt;run&gt;" within `far` m, else ''.</summary>
        public string placeAt(double x, double y, double far = 400)
        {
            string on = runAt(x, y);
            if (on != "") return on;
            string near = runAt(x, y, far);
            return near != "" ? $"Near {near}" : "";
        }

        /// <summary>The named run line nearest (x, y) within `within` m (RUN_NEAR), or ''.</summary>
        public string runAt(double x, double y, double within = RUN_NEAR)
        {
            double best = within * within; string name = "";
            double pad = within - RUN_NEAR; // the boxes are padded by RUN_NEAR
            foreach (var r in runs)
            {
                if (x < r.x0 - pad || x > r.x1 + pad || y < r.y0 - pad || y > r.y1 + pad) continue;
                var p = r.pts;
                for (int i = 1; i < p.Length; i++)
                {
                    double ax = p[i - 1][0], ay = p[i - 1][1], dx = p[i][0] - ax, dy = p[i][1] - ay;
                    double d2 = dx * dx + dy * dy, l2 = d2 > 0 ? d2 : 1, t = Math.Max(0, Math.Min(1, ((x - ax) * dx + (y - ay) * dy) / l2));
                    double ex = ax + dx * t - x, ey = ay + dy * t - y, d = ex * ex + ey * ey;
                    if (d < best) { best = d; name = r.name; }
                }
            }
            return name;
        }

        /// <summary>Call once a frame after the sim. `onLift`: riding a lift this frame.</summary>
        public void update(double dt, Rider r, bool onLift)
        {
            follow(r);
            if (onLift && !wasLift)
            {
                if (day.date != today()) day = loadDay(); // past midnight the lift is the new day's
                day.lifts++; saveDay(day);
                if (active) end();
            }
            wasLift = onLift;
            if (onLift || r.IsOnFoot) { lastZ = r.Z; wasGround = true; return; }
            double spd = Geom2D.Length(r.Vx, r.Vy);
            if (!active)
            {
                if (spd > 3 && r.OnGround) start(r);
                else { lastZ = r.Z; return; }
            }
            time += dt;
            topSpeed = Math.Max(topSpeed, spd);
            distance += spd * dt;
            if (!double.IsNaN(lastZ) && !double.IsInfinity(lastZ) && r.Z < lastZ && lastZ - r.Z < 20) vertical += lastZ - r.Z; // a reset or teleport is not vertical
            lastZ = r.Z;
            if (r.OnGround) maxG = Math.Max(maxG, Math.Abs(r.LateralG));
            if (wasGround && !r.OnGround) takeoffZ = r.Z;
            if (!r.OnGround) maxAir = Math.Max(maxAir, r.AirTime);
            if (!wasGround && r.OnGround) maxDrop = Math.Max(maxDrop, takeoffZ - r.Z);
            wasGround = r.OnGround;
            lastX = r.X; lastY = r.Y;
            lineT -= dt;
            if (lineT <= 0) { lineT = 2; line.Add(new[] { r.X, r.Y }); }
            nameT -= dt;
            if (nameT <= 0)
            {
                nameT = 0.5;
                current = runAt(r.X, r.Y);
                // each run name is listed once, so a revisit (A, B, A) shows as "A -> B"
                if (current != "" && !names.Contains(current)) names.Add(current);
            }
            stillT = spd < 0.5 ? stillT + dt : 0;
            if (stillT > STOP_END) { if (vertical >= MIN_VERT) end(); else reset(); }
        }

        void follow(Rider r)
        {
            if (r == rider) return;
            if (rider != null) { rider.Fell -= onFell; rider.Landed -= onLanded; rider.TurnEnded -= onTurnEnded; }
            rider = r;
            r.Fell += onFell; r.Landed += onLanded; r.TurnEnded += onTurnEnded;
        }

        void onFell(FallReason why) { if (active) falls++; }

        void onLanded(Landing l) { if (active && rider.LandTune.On && l.Fault != LandingFault.None) faults[(int)l.Fault]++; }

        void onTurnEnded(TurnEnded t)
        {
            if (!active) return;
            turnTime += t.Time; carveTime += t.Carve * t.Time;
        }

        void start(Rider r)
        {
            reset();
            active = true; lastZ = r.Z; wasGround = r.OnGround;
            lastX = r.X; lastY = r.Y;
            line.Add(new[] { r.X, r.Y });
        }

        void reset()
        {
            active = false; time = 0; topSpeed = 0; distance = 0; vertical = 0;
            maxAir = 0; maxDrop = 0; maxG = 0; names = new List<string>(); line = new List<double[]>(); lineT = 0; nameT = 0; stillT = 0;
            falls = 0; Array.Clear(faults, 0, faults.Length); turnTime = 0; carveTime = 0;
            lastX = double.NaN; lastY = double.NaN;
        }

        /// <summary>Close the run (a restart counts only if it was a real run).</summary>
        public void end()
        {
            if (!active) return;
            if (vertical < MIN_VERT) { reset(); return; }
            day = loadDay();
            day.vertical += vertical; day.runs++;
            saveDay(day);
            bool pbTime = false, pbSpeed = false;
            string first = names.Count > 0 ? names[0] : null;
            if (first != null)
            {
                var pbs = loadPbs();
                bool had = pbs.TryGetValue(first, out var pb);
                pbTime = had && time < pb[0]; pbSpeed = had && topSpeed > pb[1];
                pbs[first] = had ? new[] { Math.Min(pb[0], time), Math.Max(pb[1], topSpeed) } : new[] { time, topSpeed };
                savePbs(pbs);
            }
            // the line is sampled every 2 s: close it at the last position so the end dot is where the run ended
            var tail = line.Count > 0 ? line[line.Count - 1] : null;
            if (!double.IsNaN(lastX) && !double.IsInfinity(lastX) && (tail == null || tail[0] != lastX || tail[1] != lastY)) line.Add(new[] { lastX, lastY });
            var s = new RunSummary
            {
                names = new List<string>(names), time = time, topSpeed = topSpeed, distance = distance, vertical = vertical, maxAir = maxAir, maxDrop = maxDrop, maxG = maxG,
                falls = falls, roughLandings = faults.Sum(), habit = (LandingFault)Array.IndexOf(faults, faults.Max()),
                avgSpeed = time > 0 ? distance / time : 0, carve = turnTime > 0 ? carveTime / turnTime : 0,
                line = new List<double[]>(line), pbTime = pbTime, pbSpeed = pbSpeed, day = new DayTotals { date = day.date, vertical = day.vertical, runs = day.runs, lifts = day.lifts },
            };
            reset();
            onRunEnd?.Invoke(s);
        }

        string today() { var d = now(); return $"{d.Year}-{d.Month}-{d.Day}"; }

        DayTotals loadDay()
        {
            string date = today(); // read once, so a midnight in here can't put the old totals under the new date
            if (JsonOut.read(store, DAY_KEY) is Dictionary<string, object> o && o.TryGetValue("date", out var d) && d as string == date)
                return new DayTotals
                {
                    date = date, vertical = JsonOut.numOr(o, "vertical", 0),
                    runs = (int)JsonOut.numOr(o, "runs", 0), lifts = (int)JsonOut.numOr(o, "lifts", 0),
                };
            return new DayTotals { date = date };
        }

        void saveDay(DayTotals d) => store?.setItem(DAY_KEY, JsonOut.obj(("date", JsonOut.str(d.date)), ("vertical", JsonOut.num(d.vertical)), ("runs", JsonOut.num(d.runs)), ("lifts", JsonOut.num(d.lifts))));

        /// <summary>run name -> [fastest time, top speed], in save order</summary>
        Dictionary<string, double[]> loadPbs()
        {
            var pbs = new Dictionary<string, double[]>();
            if (JsonOut.read(store, PB_KEY) is Dictionary<string, object> o)
                foreach (var kv in o)
                    if (kv.Value is Dictionary<string, object> v) pbs[kv.Key] = new[] { JsonOut.numOr(v, "time", 0), JsonOut.numOr(v, "speed", 0) };
            return pbs;
        }

        void savePbs(Dictionary<string, double[]> p) =>
            store?.setItem(PB_KEY, JsonOut.obj(p.Select(kv => (kv.Key, JsonOut.obj(("time", JsonOut.num(kv.Value[0])), ("speed", JsonOut.num(kv.Value[1]))))).ToArray()));
    }
}
