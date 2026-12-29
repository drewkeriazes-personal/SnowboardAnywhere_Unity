using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace SnowboardAnywhere.Sim
{
    /// <summary>A ghost pose (t, x, y, z, board yaw, lateral g, edge angle, flags: 1 onGround, 2 tuck, 4 crashed, 8 riding switch, 16 goofy).</summary>
    public class GhostSample
    {
        public double t, x, y, z, h, lg, e;
        public int f;

        /// <summary>FEAT-139: the flags for rider `r` now</summary>
        public static int flags(Rider r, bool tuck) =>
            (r.OnGround ? 1 : 0) | (tuck ? 2 : 0) | (r.Crashed > 0 ? 4 : 0) | (r.Switch ? 8 : 0) | (r.Goofy ? 16 : 0);
    }

    /// <summary>The best run on a course: time, splits, the 10 Hz ghost, the date (ISO) and the jump mode (BUG-055; null on old saves).</summary>
    public sealed class Best
    {
        public double time;
        public double[] splits = new double[0];
        public GhostSample[] samples = new GhostSample[0];
        public string date;
        public JumpMode? jumpMode;
        /// <summary>The line assist it was ridden with (LineAssistTune.Label); null unassisted, as every older save was</summary>
        public string lineAssist;
        /// <summary>the ghost style it was ridden against in Challenge; null in Speed, as every older save was</summary>
        public GhostStyle? challenge;
        /// <summary>enough samples to ride as a ghost: <see cref="TimeTrial.ghostAt"/> interpolates between two</summary>
        public bool hasGhost => samples != null && samples.Length >= 2;
    }

    public enum TrialState { idle, armed, running }
    public enum TrialEventKind { armed, start, split, finish, cancel }

    public sealed class TrialEvent
    {
        public TrialEventKind kind;
        public Course course;
        public Best best;
        /// <summary>at a start: Speed's best, riding as the ghost of a Challenge style that has none yet</summary>
        public Best lent;
        public int index;
        public double time;
        /// <summary>split against the best's, null without one</summary>
        public double? delta;
        public bool isBest;
        public string reason;
    }

    /// <summary>
    /// Time-trial state machine and ghost recording (sim/TimeTrial.ts).
    ///   idle -> (within 14 m of a start) armed -> (across a start line, on the ground) running
    ///   running -> (all checkpoints, reach the finish) finished | (outside the boundary 5 s, R, lift) cancelled
    /// Each course's line stands a little down from its start (<see cref="TrialStarts"/>); courses sharing a start fork,
    /// and the line crossed picks the course. The best run per course and jump mode is saved with its splits and ghost.
    ///
    /// BUG-187 (SnowboardAnywhere#893), fixed here rather than ported: TS samples the ghost on the first frame at or after
    /// 0.1 s and drops the remainder, so samples land 0.117 s apart at 60 fps and 0.133 s at 30. This port samples on the
    /// sim's fixed step instead: the driver calls `step` from Rider.OnStep, and every 12th 1/120 s step after the start is
    /// a sample stamped `n * 0.1` s, whatever the frame rate. `update` still runs once a frame. Old ghosts play as before,
    /// since ghostAt interpolates on each sample's own `t`.
    /// </summary>
    public sealed class TimeTrial
    {
        /// <summary>BUG-055: FEAT-311 merged then; every run before it was ridden on Arcade's pop</summary>
        internal const string REAL_SINCE = "2026-11-14T12:48:30Z";
        const double START_R = 14, CHECK_R = 35, FINISH_R = 25;
        public const double OFF_COURSE = 50, OFF_TIME = 5;
        /// <summary>fixed steps between ghost samples: 12 x 1/120 s = 0.1 s</summary>
        public const int SAMPLE_STEPS = 12;

        /// <summary>BUG-055: the jump mode of a best saved before bests were kept per mode</summary>
        public static JumpMode legacyMode(Best b) => b.jumpMode ?? (string.CompareOrdinal(b.date ?? "", REAL_SINCE) < 0 ? JumpMode.Arcade : JumpMode.Real);

        public TrialState state = TrialState.idle;
        public Course course;
        public double time;
        public Best best;
        /// <summary>Speed's best, lent as the ghost while Challenge has none of its own: never a time to beat</summary>
        Best lent;
        /// <summary>the run that rides as the ghost: <see cref="best"/>, or in Challenge without one Speed's</summary>
        public Best ghost => lent ?? best;
        int next;
        List<double> splits = new List<double>();
        List<GhostSample> samples = new List<GhostSample>();
        readonly StepSampler sampler = new StepSampler(SAMPLE_STEPS);
        double offFor;
        /// <summary>the start lines of the place the rider is armed at, left to right as they face; empty otherwise</summary>
        public List<StartLine> candidates = new List<StartLine>();
        /// <summary>the rider's last grounded position while armed: a crossing is measured from it</summary>
        double lastX, lastY;
        /// <summary>a longer move than this (m) between grounded frames is a teleport, never a crossing</summary>
        const double MaxCrossing = 60;
        List<StartGroup> starts;
        /// <summary>where the courses start, and each one's line</summary>
        public IReadOnlyList<StartGroup> Starts => starts ??= TrialStarts.Group(courses);
        public double outside => offFor;
        public double graceLeft => Math.Max(0, OFF_TIME - offFor);
        public Action<TrialEvent> onEvent;
        /// <summary>metres along the active course of the rider's closest point (armed or running)</summary>
        public double along;
        public double nextTarget => course == null ? 0 : next < course.checkpoints.Length ? course.checkpoints[next] : course.length;
        /// <summary>BUG-055: the Jump height setting; bests are loaded and saved for it (setMode)</summary>
        public JumpMode mode = JumpMode.Real;
        /// <summary>The line assist's label (LineAssistTune.Label), null off; bests are kept per assist as per jump mode</summary>
        public string assist;
        /// <summary>Challenge's ghost style, whose bests are its own; null in Speed</summary>
        public GhostStyle? challenge;

        readonly string packSlug;
        readonly List<Course> courses;
        readonly ISaveStore store;

        public TimeTrial(string packSlug, List<Course> courses, ISaveStore store)
        {
            this.packSlug = packSlug; this.courses = courses; this.store = store;
        }

        /// <summary>
        /// unassisted Speed bests keep the key they always had; an assisted one adds `:assist` (Arcade's) or its knobs, and
        /// a Challenge one `:challenge:` and its style
        /// </summary>
        string key(Course c, JumpMode m, string lineAssist = null, GhostStyle? style = null) =>
            $"ghost:{packSlug}:{c.id}:{WireText.Of(m)}"
            + (lineAssist == null ? "" : lineAssist == "on" ? ":assist" : $":assist:{lineAssist}")
            + (style == null ? "" : $":challenge:{WireText.Of(style.Value)}");

        /// <summary>the best on course `c` for jump mode `m` (default the current one), under the current line assist and Challenge style</summary>
        public Best loadBest(Course c, JumpMode? m = null)
        {
            migrate(c);
            return parse(JsonOut.read(store, key(c, m ?? mode, assist, challenge)));
        }

        /// <summary>the run that will ride as the ghost on course `c`, or null</summary>
        public Best loadGhost(Course c)
        {
            var own = loadBest(c);
            return loadLent(c, own) ?? own;
        }

        /// <summary>Speed's best on `c` when Challenge's `own` has no ghost to ride against, else null</summary>
        Best loadLent(Course c, Best own)
        {
            if (challenge == null || own?.hasGhost == true) return null;
            var speed = parse(JsonOut.read(store, key(c, mode, assist)));
            return speed?.hasGhost == true ? speed : null;
        }

        void loadBests(Course c)
        {
            best = loadBest(c);
            lent = loadLent(c, best);
        }

        void saveBest(Course c, Best b) => store?.setItem(key(c, b.jumpMode ?? mode, b.lineAssist, b.challenge), write(b));

        /// <summary>BUG-055: move a best saved before bests were per mode (`ghost:&lt;pack&gt;:&lt;course&gt;`) to its mode's key</summary>
        void migrate(Course c)
        {
            if (store == null) return;
            string old = $"ghost:{packSlug}:{c.id}";
            if (store.getItem(old) == null) return;
            var b = parse(JsonOut.read(store, old));
            if (b != null)
            {
                var m = legacyMode(b); string k = key(c, m);
                if (store.getItem(k) == null) { b.jumpMode = m; store.setItem(k, write(b)); }
            }
            store.removeItem(old);
        }

        static Best parse(object json)
        {
            if (!(json is Dictionary<string, object> o) || !(o.TryGetValue("time", out var tv) && tv is double)) return null;
            static IEnumerable<object> list(Dictionary<string, object> d, string k) => d.TryGetValue(k, out var v) && v is List<object> a ? a : Enumerable.Empty<object>();
            var b = new Best
            {
                time = (double)tv,
                splits = list(o, "splits").OfType<double>().ToArray(),
                samples = list(o, "samples").OfType<Dictionary<string, object>>().Select(s => new GhostSample
                {
                    t = JsonOut.numOr(s, "t", 0), x = JsonOut.numOr(s, "x", 0), y = JsonOut.numOr(s, "y", 0), z = JsonOut.numOr(s, "z", 0),
                    h = JsonOut.numOr(s, "h", 0), lg = JsonOut.numOr(s, "lg", 0), e = JsonOut.numOr(s, "e", 0), f = (int)JsonOut.numOr(s, "f", 0),
                }).ToArray(),
                date = o.TryGetValue("date", out var d) ? d as string : null,
            };
            if (o.TryGetValue("jumpMode", out var jm) && jm is string js && WireText.TryParse(js, out JumpMode saved)) b.jumpMode = saved;
            if (o.TryGetValue("lineAssist", out var la) && la is string las) b.lineAssist = las;
            if (o.TryGetValue("challenge", out var ch) && ch is string style) b.challenge = GhostStyles.Parse(style);
            return b;
        }

        static string write(Best b)
        {
            string N(double v) => JsonOut.num(v);
            var fields = new List<(string, string)>
            {
                ("time", N(b.time)), ("splits", JsonOut.arr(b.splits.Select(N))),
                ("samples", JsonOut.arr(b.samples.Select(s => JsonOut.obj(("t", N(s.t)), ("x", N(s.x)), ("y", N(s.y)), ("z", N(s.z)), ("h", N(s.h)), ("lg", N(s.lg)), ("e", N(s.e)), ("f", N(s.f)))))),
                ("date", JsonOut.str(b.date)),
            };
            if (b.jumpMode != null) fields.Add(("jumpMode", JsonOut.str(WireText.Of(b.jumpMode.Value))));
            if (b.lineAssist != null) fields.Add(("lineAssist", JsonOut.str(b.lineAssist)));
            if (b.challenge != null) fields.Add(("challenge", JsonOut.str(WireText.Of(b.challenge.Value))));
            return JsonOut.obj(fields.ToArray());
        }

        /// <summary>
        /// The Jump height, the line assist (its label, null off) or the mode (Challenge's ghost style, null in Speed)
        /// changed: a run in progress is cancelled, and the best shown is the new rules'
        /// </summary>
        public void setMode(JumpMode m, string lineAssist = null, GhostStyle? challengeStyle = null)
        {
            if (m == mode && lineAssist == assist && challengeStyle == challenge) return;
            string why = m != mode ? "Jump height changed"
                : lineAssist != assist ? "Line assist changed"
                : challenge == null || challengeStyle == null ? "Time trial mode changed" : "Ghost style changed";
            mode = m; assist = lineAssist; challenge = challengeStyle;
            if (state == TrialState.running) cancel(why);
            else if (course != null) loadBests(course);
        }

        /// <summary>All course starts within `maxDist` m.</summary>
        public List<Course> startsNear(double x, double y, double maxDist) =>
            courses.Where(c => Geom2D.Length(c.start[0] - x, c.start[1] - y) < maxDist).ToList();

        /// <summary>Nearest course start within `maxDist` m.</summary>
        public Course nearestStart(double x, double y, double maxDist = double.PositiveInfinity)
        {
            Course b = null; double bd = maxDist;
            foreach (var c in courses) { double d = Geom2D.Length(c.start[0] - x, c.start[1] - y); if (d < bd) { bd = d; b = c; } }
            return b;
        }

        public void cancel(string reason)
        {
            if (state == TrialState.idle) return;
            var was = state;
            state = TrialState.idle; course = null; candidates.Clear(); offFor = 0;
            if (was == TrialState.running) onEvent?.Invoke(new TrialEvent { kind = TrialEventKind.cancel, reason = reason });
        }

        /// <summary>BUG-187: one fixed sim step (hook to Rider.OnStep). Every SAMPLE_STEPS steps of a run is a ghost sample.</summary>
        public void step(Rider r, bool tuck)
        {
            if (state != TrialState.running) return;
            if (sampler.Step()) sample(r, tuck, sampler.Samples * 0.1);
        }

        static double fix(double v, int digits) => double.Parse(v.ToString("F" + digits, CultureInfo.InvariantCulture), CultureInfo.InvariantCulture);

        void sample(Rider r, bool tuck, double t) => samples.Add(new GhostSample
        {
            t = fix(t, 2), x = fix(r.X, 2), y = fix(r.Y, 2), z = fix(r.Z, 2), h = fix(r.BoardYaw, 3), lg = fix(r.LateralG, 2), e = fix(r.EdgeAngle, 2), f = GhostSample.flags(r, tuck),
        });

        /// <summary>Once a frame, after the rider's steps.</summary>
        public void update(Rider r, double dt, bool tuck)
        {
            if (state == TrialState.idle) { Arm(r); return; }
            if (state == TrialState.armed) { Armed(r, tuck); return; }
            // running
            var c0 = course;
            time += dt;
            var n = Courses.nearestOnCourse(c0, r.X, r.Y);
            along = n.along;
            offFor = n.dist > OFF_COURSE ? offFor + dt : 0;
            if (offFor > OFF_TIME) { cancel("Off course"); return; }
            while (next < c0.checkpoints.Length)
            {
                double cp = c0.checkpoints[next];
                if (n.along >= cp - 5 && n.dist < CHECK_R)
                {
                    splits.Add(time);
                    double? delta = best != null && next < best.splits.Length ? time - best.splits[next] : (double?)null;
                    onEvent?.Invoke(new TrialEvent { kind = TrialEventKind.split, index = next, time = time, delta = delta });
                    next++;
                }
                else break;
            }
            if (next >= c0.checkpoints.Length && Geom2D.Length(c0.finish[0] - r.X, c0.finish[1] - r.Y) < FINISH_R)
            {
                bool isBest = best == null || time < best.time;
                var rec = new Best { time = time, splits = splits.ToArray(), samples = samples.ToArray(), date = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ss.fffZ", CultureInfo.InvariantCulture), jumpMode = mode, lineAssist = assist, challenge = challenge };
                if (isBest) saveBest(c0, rec);
                var prev = best;
                state = TrialState.idle; course = null;
                onEvent?.Invoke(new TrialEvent { kind = TrialEventKind.finish, time = rec.time, best = isBest ? rec : prev, isBest = isBest });
            }
        }

        void Arm(Rider r)
        {
            var first = nearestStart(r.X, r.Y, START_R);
            if (first == null) return;
            state = TrialState.armed;
            candidates = Starts.First(g => g.Courses.Contains(first)).Lines.ToList();
            SortLeftToRight(r);
            // until the rider crosses a line, show the nearest start's course
            course = first; loadBests(first);
            next = 0; along = Courses.nearestOnCourse(first, r.X, r.Y).along;
            lastX = r.X; lastY = r.Y;
            onEvent?.Invoke(new TrialEvent { kind = TrialEventKind.armed, course = first, best = best });
        }

        /// <summary>
        /// Armed: a grounded move across a candidate's line starts its run. In the air nothing is decided, so a jump over the
        /// line starts on landing below it. Out of the arming circle and above no line, the trial disarms silently.
        /// </summary>
        void Armed(Rider r, bool tuck)
        {
            if (!r.OnGround) return;
            StartLine pick = null;
            double nearest = double.PositiveInfinity;
            if (Geom2D.Length(r.X - lastX, r.Y - lastY) <= MaxCrossing)
                foreach (var l in candidates)
                    if (l.Crossed(lastX, lastY, r.X, r.Y, out double off) && off < nearest) { nearest = off; pick = l; }
            lastX = r.X; lastY = r.Y;
            if (pick != null) { Start(pick.Course, r, tuck); return; }
            bool inGate = candidates.Any(l =>
                Geom2D.Length(l.Course.start[0] - r.X, l.Course.start[1] - r.Y) <= START_R || l.Above(r.X, r.Y));
            if (inGate)
                SortLeftToRight(r);
            else { state = TrialState.idle; course = null; candidates.Clear(); }
        }

        /// <summary>A frame the rider moved but the trial did not run (a replay holding them): no crossing is read from it.</summary>
        public void Hold(Rider r)
        {
            if (state == TrialState.armed && r.OnGround) { lastX = r.X; lastY = r.Y; }
        }

        void Start(Course c, Rider r, bool tuck)
        {
            course = c; loadBests(c);
            state = TrialState.running; time = 0; next = 0; offFor = 0;
            splits = new List<double>(); samples = new List<GhostSample>(); sampler.Restart();
            sample(r, tuck, 0); // the start pose; then one every SAMPLE_STEPS steps
            candidates.Clear();
            onEvent?.Invoke(new TrialEvent { kind = TrialEventKind.start, course = c, best = best, lent = lent });
        }

        /// <summary>leftmost first as the rider faces: their travel, or their heading when nearly still (stable)</summary>
        void SortLeftToRight(Rider r)
        {
            if (candidates.Count < 2) return;
            bool moving = r.Speed > 1;
            double fx = moving ? r.Vx : Math.Sin(r.Heading), fy = moving ? r.Vy : Math.Cos(r.Heading);
            double Left(StartLine l) => (l.X - r.X) * -fy + (l.Y - r.Y) * fx;
            for (int i = 1; i < candidates.Count; i++)
                for (int j = i; j > 0 && Left(candidates[j]) > Left(candidates[j - 1]); j--)
                    (candidates[j], candidates[j - 1]) = (candidates[j - 1], candidates[j]);
        }

        /// <summary>Ghost pose at the current run time (interpolated), or null.</summary>
        public GhostSample ghostAt(double t)
        {
            if (ghost?.hasGhost != true || state != TrialState.running) return null;
            var s = ghost.samples;
            if (t >= s[s.Length - 1].t) return s[s.Length - 1];
            int lo = 0, hi = s.Length - 1;
            while (hi - lo > 1) { int m = (lo + hi) >> 1; if (s[m].t <= t) lo = m; else hi = m; }
            GhostSample a = s[lo], b = s[hi];
            double k = (t - a.t) / Math.Max(1e-6, b.t - a.t);
            double dh = b.h - a.h; if (dh > Math.PI) dh -= 2 * Math.PI; if (dh < -Math.PI) dh += 2 * Math.PI;
            // FEAT-139: the heading turning round with the stance (riding switch) is a jump, not a spin: hold it with the flags
            double h = Math.Abs(dh) < 1 ? a.h + dh * k : k < 0.5 ? a.h : b.h;
            return new GhostSample { t = t, x = a.x + (b.x - a.x) * k, y = a.y + (b.y - a.y) * k, z = a.z + (b.z - a.z) * k, h = h, lg = a.lg + (b.lg - a.lg) * k, e = a.e + (b.e - a.e) * k, f = k < 0.5 ? a.f : b.f };
        }
    }
}
