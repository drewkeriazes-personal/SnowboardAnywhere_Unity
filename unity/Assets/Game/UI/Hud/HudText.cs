using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.UI
{
    /// <summary>TS ui/Units.ts: the HUD's and the run card's units. Input is always metres or m/s (imperial is the TS default).</summary>
    public static class Units
    {
        static readonly CultureInfo inv = CultureInfo.InvariantCulture;

        /// <summary>
        /// JS toFixed: the exact value rounded half away from zero (15.25 is "15.3"; .NET's "F1" gives "15.2"), and a
        /// negative that rounds to zero keeps its sign ("-0").
        /// </summary>
        public static string F(double v, int digits = 2)
        {
            if (double.IsNaN(v) || double.IsInfinity(v)) return double.IsNaN(v) ? "NaN" : v > 0 ? "Infinity" : "-Infinity";
            string e = Math.Abs(v).ToString("F" + (digits + 40), inv); // the exact digits, far enough to tell a tie
            int dot = e.IndexOf('.');
            var keep = e.Substring(0, digits > 0 ? dot + 1 + digits : dot).ToCharArray();
            if (e[dot + 1 + digits] >= '5')
                for (int i = keep.Length - 1; ; i--)
                {
                    if (i < 0) { keep = ("1" + new string(keep)).ToCharArray(); break; }
                    if (keep[i] == '.') continue;
                    if (keep[i] < '9') { keep[i]++; break; }
                    keep[i] = '0';
                }
            return (v < 0 ? "-" : "") + new string(keep);
        }

        public static string Speed(double ms, bool metric) => metric ? F(ms * 3.6, 0) + " km/h" : F(ms * 2.23694, 0) + " mph";

        /// <summary>heights and altitudes (feet with a thousands comma, as toLocaleString en-US)</summary>
        public static string Height(double m, bool metric) => metric ? F(m, 0) + " m" : Grouped(F(m * 3.28084, 0)) + " ft";

        static string Grouped(string n)
        {
            int start = n.StartsWith("-") ? 1 : 0;
            for (int i = n.Length - 3; i > start; i -= 3) n = n.Insert(i, ",");
            return n;
        }

        /// <summary>distances: km or m, mi or ft</summary>
        public static string Distance(double m, bool metric) =>
            metric ? (m >= 1000 ? F(m / 1000) + " km" : F(m, 0) + " m") : (m >= 1609 * 0.25 ? F(m / 1609.34) + " mi" : F(m * 3.28084, 0) + " ft");

        /// <summary>a JS number as `${n}` prints it, for whole numbers and short decimals</summary>
        public static string Num(double n) => n.ToString("R", inv);
    }

    /// <summary>the numbers the HUD line's last row reports (TS HudState's)</summary>
    public struct HudStats
    {
        public double fps;
        public int chunks, triangles, trees;
        public string camMode;
        /// <summary>
        /// Settings > Other riders on: a row under the stats with the crowd's size now, riders about and riders drawn (a playtest
        /// tells a crowd that never spawns from one that never shows)
        /// </summary>
        public bool crowdOn;
        public int crowdTarget, crowdLive, crowdDrawn;
        /// <summary>-debug (not on a release build): two more rows, the edge model's and the snow's numbers</summary>
        public bool debug;
        /// <summary>the quiet HUD: no frame rate, position or crowd rows unless `debug`</summary>
        public bool quiet;
        /// <summary>height, slope and snow have their own readout (<see cref="SnowReadout"/>): the line leaves them out</summary>
        public bool snowApart;
        /// <summary>the frame rate has its own setting and label, so the stats row leaves it out</summary>
        public bool fpsApart;
    }

    /// <summary>one run card row: the label, the value, a new personal best</summary>
    public struct CardRow
    {
        public string k, v;
        public bool pb;
        public CardRow(string k, string v, bool pb = false) { this.k = k; this.v = v; this.pb = pb; }
    }

    /// <summary>the run card's fields (TS RunCard.show)</summary>
    public sealed class RunCardFields
    {
        public string name, today;
        public List<CardRow> rows;
    }

    /// <summary>the Outrun end card's fields (TS OutrunUI.showCard)</summary>
    public sealed class OutrunCardFields
    {
        public string title, sub;
        /// <summary>the last row's value gets the " new!" badge when `isBest`</summary>
        public List<CardRow> rows;
        public bool isBest;
    }

    /// <summary>a top-of-screen panel: rich text above and below an optional bar (0..1, NaN for none)</summary>
    public struct PanelText
    {
        public bool shown;
        public string top, bottom;
        public double bar;
        public bool red;
    }

    /// <summary>
    /// FEAT-456 (U-73): the HUD's words, as the TS HUD writes them (ui/HudLine.ts, RunCard.ts, TrialHud.ts, OutrunUI.ts,
    /// HudEvents.ts), in UI Toolkit rich text instead of HTML: the same numbers, units and order, so the strings match TS
    /// once the tags are stripped (HudTests). Plain C#, no UnityEngine, so dotnet tests it.
    /// </summary>
    public static class HudText
    {
        /// <summary>TS `&amp;nbsp; `: the gap between readouts</summary>
        public const string Gap = "   ";
        const string Dot = " · ";

        /// <summary>the HUD line's small dim text (TS #hud .dim: 12px at .75)</summary>
        static string Dim(string s) => $"<size=12><color=#FFFFFFBF>{s}</color></size>";
        /// <summary>text shown as is inside rich text (a name with a &lt; in it is not read as a tag); null and "" give ""</summary>
        public static string Raw(string s) => string.IsNullOrEmpty(s) ? "" : $"<noparse>{s}</noparse>";

        /// <summary>
        /// TS hudLine without its speed, which <see cref="SpeedReadout"/> shows: height, slope and the snow (the
        /// conditions readout with its hold, `now` in seconds), the run so far, then (not on the quiet HUD) the frame rate and
        /// position, and with `st.debug` the tuning rows. `conditions` keeps the hold, one per HUD.
        /// </summary>
        public static string Line(Rider r, RunStats stats, bool metric, Conditions conditions, double now, HudStats st)
        {
            var s = new System.Text.StringBuilder();
            if (!st.snowApart) s.Append(Units.Height(r.Z, metric)).Append(Gap).Append($"slope {Units.F(r.SlopeDeg, 0)}°");
            // FEAT-053: what the snow is here; on foot, how deep the boots sink in it. FEAT-221: on the board, what it is doing to you
            if (r.IsOnFoot)
                s.Append(Gap).Append(Dim("snow")).Append(' ').Append(Conditions.snowLabel(r.Snow.kind).ToLowerInvariant()).Append(Dot).Append(Dim("sink")).Append(' ')
                    .Append(metric ? Units.F(r.Sink * 100, 0) + " cm" : Units.F(r.Sink * 39.37, 0) + " in");
            else if (r.OnGround && !r.Unstrapped && !st.snowApart)
                s.Append(Gap).Append(Dim(Raw(conditions.conditionsText(r, metric, now))));
            if (r.IsOnFoot)
                s.Append(Gap).Append(r.Crawling ? "SCRAMBLING" : "ON FOOT");
            if (r.Switch && !r.Unstrapped) s.Append(Gap).Append("SWITCH"); // FEAT-139
            if (!(r.OnGround || r.IsOnFoot)) s.Append(Gap).Append($"AIR {Units.F(r.AirTime, 1)}s");
            if (r.Crashed > 0) s.Append(Gap).Append("CRASH");
            if (st.snowApart) s.Remove(0, Math.Min(s.Length, Gap.Length)); // what came first is gone
            // FEAT-055: the run so far
            if (stats.active)
                NewRow(s).Append(Dim((stats.current != "" ? Raw(stats.current) + Dot : "") +
                    $"top {Units.Speed(stats.topSpeed, metric)}{Dot}{Units.Height(stats.vertical, metric)} vert{Dot}{Units.Distance(stats.distance, metric)}"));
            if (st.quiet && !st.debug) return s.ToString();
            string fps = st.fpsApart && !st.debug ? "" : $"{Units.F(st.fps, 0)} fps{Dot}";
            NewRow(s).Append(Dim($"{fps}{st.chunks} chunks{Dot}{Units.F(st.triangles / 1000.0, 0)}k tris{Dot}trees {st.trees}" +
                $"{Dot}cam {st.camMode}{Dot}pos {Units.F(r.X, 0)}, {Units.F(r.Y, 0)}"));
            // its own row: the stats row already runs past a narrow screen's edge
            if (st.crowdOn) s.Append('\n').Append(Dim($"riders {st.crowdLive}/{st.crowdTarget} drawn {st.crowdDrawn}"));
            if (st.debug) s.Append('\n').Append(Dim(EdgeLine(r))).Append('\n').Append(Dim(SnowLine(r)));
            return s.ToString();
        }

        static System.Text.StringBuilder NewRow(System.Text.StringBuilder s) => s.Length > 0 ? s.Append('\n') : s;

        /// <summary>
        /// BUG-053 -debug: the edge model's numbers for tuning (edge angle, the lateral acceleration it balances, turn radius
        /// and rate, the brake's cut and swing)
        /// </summary>
        static string EdgeLine(Rider r)
        {
            const double Deg = 180 / Math.PI;
            var s = new System.Text.StringBuilder();
            s.Append($"edge {Units.F(r.Edge * Deg, 0)}°{Dot}aLat {Units.F(r.CarveAcc, 1)} m/s² ({Units.F(r.LateralG)} g){Dot}R ")
                .Append(double.IsInfinity(r.TurnRadius) || double.IsNaN(r.TurnRadius) ? "∞" : Units.F(r.TurnRadius, 0) + " m")
                .Append($"{Dot}{Units.F(r.TurnRate * Deg, 0)}°/s");
            if (r.HardCarve > 0) s.Append($"{Dot}hard {Units.F(r.HardCarve)} short {Units.F(r.CarveShort)} g wash {Units.F(r.Washout)}"); // FEAT-148
            // FEAT-134: the heading's angle off the fall line, the slope, and the edge catch's chance per second
            double off = Math.Atan2(r.Normal[0], r.Normal[1]) - r.Heading;
            s.Append($"{Dot}fall {Units.F(Math.Abs(Math.Atan2(Math.Sin(off), Math.Cos(off))) * Deg, 0)}° of {Units.F(r.SlopeDeg, 0)}°{Dot}catch {Units.F(r.CatchRisk, 1)}/s");
            if (r.BrakeAmt > 0)
                s.Append($"{Dot}brake Ψ {Units.F(r.BrakePsi * Deg, 0)}° γ {Units.F(Math.Abs(r.Slip) * Deg, 0)}° {Units.F(r.BrakeAcc, 1)} m/s² mod {Units.F(r.BrakeMod)}");
            return s.ToString();
        }

        /// <summary>FEAT-053 -debug: the snow weights and what they set</summary>
        static string SnowLine(Rider r)
        {
            var n = r.Snow;
            return $"snow groomed {Units.F(n.groomed)} powder {Units.F(n.powder)} chop {Units.F(n.chop)} ice {Units.F(n.ice)} slush {Units.F(n.slush)} rock {Units.F(n.rock)}" +
                $"{Dot}depth {Units.F(n.depth * 100, 0)} cm{Dot}grip x{Units.F(n.grip)}{Dot}turn x{Units.F(n.turn)}{Dot}drag {Units.F(n.drag0)} + {Units.F(n.drag1, 4)}v" +
                $"{Dot}chop {Units.F(r.Chop)}{Dot}sink {Units.F(r.NoseSink)}";
        }

        // ---------------------------------------------------------------- the run card (FEAT-055)

        /// <summary>the after-run card's name line, stats and today's totals</summary>
        public static RunCardFields RunCard(RunSummary s, bool metric)
        {
            string ht(double m) => Units.Height(m, metric);
            string tm(double t) => $"{Math.Floor(t / 60)}:{Math.Floor(t % 60).ToString("00", CultureInfo.InvariantCulture)}";
            var card = new RunCardFields
            {
                name = s.names.Count > 0 ? string.Join(" → ", s.names) : "Off-piste",
                rows = new List<CardRow>
                {
                    new CardRow("Time", tm(s.time), s.pbTime),
                    new CardRow("Top speed", Units.Speed(s.topSpeed, metric), s.pbSpeed),
                    new CardRow("Distance", Units.Distance(s.distance, metric)),
                    new CardRow("Vertical", ht(s.vertical)),
                    new CardRow("Longest air", $"{Units.F(s.maxAir, 1)} s"),
                    new CardRow("Biggest drop", ht(Math.Max(0, s.maxDrop))),
                    new CardRow("Max g", Units.F(s.maxG, 1)),
                },
                today = $"Today: {s.day.runs} run{(s.day.runs == 1 ? "" : "s")}{Dot}{ht(s.day.vertical)}{Dot}{s.day.lifts} lift{(s.day.lifts == 1 ? "" : "s")}",
            };
            if (s.roughLandings > 0) card.rows.Add(new CardRow("Rough landings", Habit(s.roughLandings, s.habit)));
            return card;
        }

        /// <summary>the run card's row: how many, and what went wrong most</summary>
        static string Habit(int rough, LandingFault most)
        {
            string what = most switch
            {
                LandingFault.Hard => "too hard",
                LandingFault.LateGrab => "late grab",
                LandingFault.UnderRotated => "under-rotated",
                LandingFault.OverRotated => "over-rotated",
                LandingFault.Across => "across",
                LandingFault.Flip => "flip not round",
                LandingFault.Rail => "off a rail",
                _ => "",
            };
            return what == "" ? $"{rough}" : rough == 1 ? $"1, {what}" : $"{rough}, mostly {what}";
        }

        // ---------------------------------------------------------------- toasts (HudEvents)

        /// <summary>how long each toast shows (ms), as TS HudEvents</summary>
        public const int ToastMs = 4000, TrickMs = 1800, PressMs = 2600, LandmarkMs = 3000, SecondMs = 2500;
        /// <summary>Outrun's second monster</summary>
        public const string Second = "Another one.";

        public static string Washout(double side) => side > 0 ? "Washed out onto the hip" : "Washed out onto the butt";

        static string PressHow(PressEnd how) => how == PressEnd.Flat ? " · dropped flat" : how == PressEnd.Slam ? " · slammed" : how == PressEnd.Stall ? " · stalled" : "";

        /// <summary>FEAT-140: the toast when a press ends, with the resort's best press kept under `pressBest:&lt;slug&gt;`</summary>
        public static string PressToast(PressEnd how, double dir, double t, double dist, bool sw, string from, bool metric, ISaveStore store, string slug)
        {
            string key = $"pressBest:{slug}";
            double best = 0;
            if (store?.getItem(key) is string v && double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out var b) && !double.IsNaN(b)) best = b;
            bool isBest = t > best;
            if (isBest) store?.setItem(key, Units.F(t));
            string press = Tricks.SwitchName(dir > 0 ? "Nose press" : "Tail press", sw);
            string name = !string.IsNullOrEmpty(from) ? $"{from} to {char.ToLowerInvariant(press[0])}{press.Substring(1)}" : press; // landed into it from a trick
            string tail = isBest ? (best > 0 ? " · new best!" : "") : $" · best {Units.F(best, 1)} s";
            return $"{name} {Units.F(t, 1)} s, {Units.Distance(dist, metric)}{PressHow(how)}{tail}";
        }

        // ---------------------------------------------------------------- the time trial (TrialHud)

        /// <summary>a trial time: 42.17, or 1:02.50 past a minute</summary>
        public static string TrialTime(double t)
        {
            double m = Math.Floor(t / 60), sec = t - m * 60;
            return m > 0 ? $"{m}:{Units.F(sec).PadLeft(5, '0')}" : Units.F(sec);
        }

        /// <summary>TrialHud's own distances (its mile threshold is a whole mile, not Units' quarter)</summary>
        public static string TrialDist(double m, bool metric) =>
            metric ? (m >= 1000 ? Units.F(m / 1000) + " km" : Units.F(m, 0) + " m") : (m >= 1609 ? Units.F(m / 1609.34) + " mi" : Units.F(m * 3.28084, 0) + " ft");

        /// <summary>the time trial's mode as the panel names it in Challenge</summary>
        public static string Challenge(GhostStyle style) => $"Challenge · {style} ghost";

        /// <summary>a shared start's choice, its courses' names left to right as the rider faces (the first 4 of more)</summary>
        public static string ForkHint(IReadOnlyList<string> names) => names.Count == 2
            ? $"2 courses: keep left for {names[0]}, right for {names[1]}"
            : $"{names.Count} courses, left to right: {string.Join(" · ", names.Take(4))}";

        public const string Ahead = "#4ade80", Behind = "#f87171";

        /// <summary>the marker over the ghost: the distance gap along the course (+ while it leads) and its speed</summary>
        public static string GhostMarker(GhostRace race, bool metric)
        {
            double g = race.DistanceGap;
            string gap = (g > 0 ? "+" : g < 0 ? "-" : "") + TrialDist(Math.Abs(g), metric);
            return $"{gap} · {(race.GhostFinished ? "finished" : Units.Speed(race.GhostSpeed, metric))}";
        }

        /// <summary>
        /// the trial panel's live gap: the time gap at your distance along the course (+ behind, as a split), with an arrow
        /// up while it opens and down while it closes, green while you gain on the ghost and red while you lose
        /// </summary>
        public static string GhostGap(GhostRace race)
        {
            double g = race.TimeGap;
            string text = $"Ghost {(g > 0 ? "+" : "")}{Units.F(g)}";
            if (race.Trend == GapTrend.Steady) return $"<color={(g > 0 ? Behind : Ahead)}>{text}</color>";
            bool gaining = (race.Trend == GapTrend.Closing) == (g > 0);
            string arrow = race.Trend == GapTrend.Opening ? "↑" : "↓";
            return $"<color={(g > 0 ? Behind : Ahead)}>{text}</color> <color={(gaining ? Ahead : Behind)}>{arrow}</color>";
        }
        /// <summary>the panels' dim text (TS #trial .dim and #outrun .dim: 13px at .7)</summary>
        internal static string PanelDim(string s) => $"<size=13><color=#FFFFFFB3>{s}</color></size>";
    }

    /// <summary>
    /// TS TrialHud's text: the split line a trial event leaves for a few seconds, and the panel (course, clock, distance
    /// to go and its bar, out of bounds, best, the split line).
    /// </summary>
    public sealed class TrialText
    {
        string splitMsg = "";
        double splitTimer;

        static string Dim(string s) => HudText.PanelDim(s);
        static string Col(string c, string s) => $"<color={c}>{s}</color>";

        /// <summary>the split line for a trial event; `candidates` is how many courses start at the armed gate</summary>
        public void OnEvent(TrialEvent e, int candidates)
        {
            Func<double, string> fmt = HudText.TrialTime;
            switch (e.kind)
            {
                case TrialEventKind.armed:
                    splitMsg = Dim(candidates > 1 ? $"{candidates} courses start here: follow the one you want" : "Ride through the gate to start");
                    splitTimer = 99; break;
                case TrialEventKind.start:
                    splitMsg = e.lent != null ? $"Racing your Speed ghost: {fmt(e.lent.time)}"
                        : e.best != null ? $"Ghost: {fmt(e.best.time)}" : "No ghost yet: set the time";
                    splitTimer = 3; break;
                case TrialEventKind.split:
                    splitMsg = e.delta == null ? $"Split {e.index + 1}: {fmt(e.time)}" : Col(e.delta <= 0 ? HudText.Ahead : HudText.Behind, $"{(e.delta <= 0 ? "" : "+")}{Units.F(e.delta.Value)}");
                    splitTimer = 3; break;
                case TrialEventKind.finish:
                    splitMsg = e.isBest ? Col(HudText.Ahead, $"New best {fmt(e.time)}") : $"Finished {fmt(e.time)} {Dim($"(best {fmt(e.best.time)})")}";
                    // the run's own mode, not the setting's now: a Challenge time never reads as a Speed one
                    if (e.best?.challenge is { } ridden) splitMsg = $"{Dim(HudText.Challenge(ridden))}\n{splitMsg}";
                    splitTimer = 6; break;
                case TrialEventKind.cancel: splitMsg = Col(HudText.Behind, e.reason); splitTimer = 3; break;
            }
        }

        /// <summary>the panel this frame (`dt` runs the split line's clock down)</summary>
        public PanelText Update(double dt, TimeTrial trial, bool metric, GhostRace race = null)
        {
            splitTimer -= dt;
            bool running = trial.state == TrialState.running;
            if (!(running || trial.state == TrialState.armed || splitTimer > 0)) return new PanelText { bar = double.NaN };
            var c = trial.course;
            var top = new List<string>();
            if (trial.state == TrialState.armed && trial.candidates.Count > 1)
                top.Add($"<size=14><noparse>{HudText.ForkHint(trial.candidates.Select(l => l.Course.name).ToList())}</noparse></size>");
            else if (c != null) top.Add($"<size=14><noparse>{c.name}</noparse></size>");
            if (running) top.Add($"<size=30><b>{HudText.TrialTime(trial.time)}</b></size>");
            double bar = double.NaN;
            if (running && c != null)
            {
                top.Add($"<size=13>{HudText.TrialDist(Math.Max(0, c.length - trial.along), metric)} to the finish</size>");
                bar = Math.Min(1, trial.along / c.length);
            }
            var bottom = new List<string>();
            if (running && trial.outside > 0) bottom.Add($"<size=18>{Col(HudText.Behind, $"Out of bounds: back in {Units.F(trial.graceLeft, 1)} s")}</size>");
            if (c != null && trial.best != null) bottom.Add(Dim($"Best {HudText.TrialTime(trial.best.time)}"));
            if (running && race != null && race.Live) bottom.Add($"<size=18>{HudText.GhostGap(race)}</size>");
            if (trial.state == TrialState.armed && trial.challenge is { } style) bottom.Add(Dim(HudText.Challenge(style)));
            if (splitTimer > 0) bottom.Add($"<size=18>{splitMsg}</size>");
            return new PanelText { shown = true, top = string.Join("\n", top), bottom = string.Join("\n", bottom), bar = bar };
        }

        public void Clear() { splitMsg = ""; splitTimer = 0; }
    }

    /// <summary>TS OutrunUI's text: the countdown, head start and chase panel, and the EATEN / ESCAPED card.</summary>
    public static class OutrunText
    {
        static string Dim(string s) => HudText.PanelDim(s);

        static string Fmt(double t, string unit = "")
        {
            double m = Math.Floor(t / 60), s = t - m * 60;
            return m > 0 ? $"{m}:{Units.F(s, 1).PadLeft(4, '0')}" : Units.F(s, 1) + unit;
        }

        /// <summary>the panel; `vignette` 0..1 the frost from the screen edges (red inside 60 m)</summary>
        public static PanelText Panel(Outrun o, bool metric, string boostKey, out double vignette)
        {
            vignette = 0;
            var none = new PanelText { bar = double.NaN };
            if (!o.active || o.phase == OutrunPhase.caught || o.phase == OutrunPhase.escaped) return none;
            string dist(double m) => metric ? Units.F(m, 0) + " m" : Units.F(m * 3.28084, 0) + " ft";
            string big(string s) => $"<size=30><b>{s}</b></size>";
            string name(string s) => $"<size=15><b>{s}</b></size>";
            if (o.phase == OutrunPhase.countdown)
            {
                double n = Math.Max(1, Math.Ceiling(3 - o.t));
                string goal = o.cfg.escape == Escape.@base && o.@base != null ? "reach the base" : o.baseMissing ? "no base on this pack: endless" : "survive";
                return new PanelText { shown = true, top = $"{name($"Outrun · {o.cfg.difficulty}")}\n{big(Units.Num(n))}\n{Dim(goal)}", bottom = "", bar = double.NaN };
            }
            if (o.phase == OutrunPhase.headstart)
            {
                double left = Math.Max(0, o.headStart - o.t);
                return new PanelText { shown = true, top = $"{name("Head start")}\n{big(left < 5 ? $"It wakes in {Math.Ceiling(left)}..." : Fmt(left))}\n{Dim("ride")}", bottom = "", bar = double.NaN };
            }
            double d = o.dist;
            bool finite = !double.IsInfinity(d) && !double.IsNaN(d);
            double near = finite ? Math.Max(0, Math.Min(1, 1 - d / 300)) : 0;
            bool red = finite && d < 60;
            string head = (finite ? (d > 400 ? "far behind" : dist(d)) : "behind you") + (o.monsters.Count > 1 ? $" · {o.monsters.Count} of them" : "");
            string close = o.closeCalls > 0 ? $" · {o.closeCalls} close" : "";
            string best = o.best != null ? " · " + Dim($"best {Units.Num(o.best.score)}") : "";
            string stats = $"<size=13>{Fmt(o.time)} · {Math.Floor(o.score + 0.5)} pts{close}{best}</size>";
            string boost = o.boosting ? "<color=#fbbf24><b><size=13>BOOST</size></b></color>"
                : o.adrenaline >= Outrun.BOOST_COST ? $"<size=12><color=#fde68a><b><color=#fbbf24>{boostKey}</color></b> boost</color></size>" : "";
            if (o.phase == OutrunPhase.chase) vignette = finite ? Math.Max(0, Math.Min(1, (120 - d) / 110)) : 0;
            return new PanelText { shown = true, top = name(head), bar = near, red = red, bottom = stats + (boost != "" ? "\n" + boost : "") };
        }

        /// <summary>the end card</summary>
        public static OutrunCardFields Card(Outrun o, bool eaten) => new OutrunCardFields
        {
            title = eaten ? "EATEN" : "ESCAPED",
            sub = eaten ? "Burp." : "It gave up at the treeline.",
            isBest = o.isBest,
            rows = new List<CardRow>
            {
                new CardRow("Survived", Fmt(o.time, " s")),
                new CardRow("Descended", Units.F(o.descended, 0) + " m"),
                new CardRow("Close calls", o.closeCalls.ToString(CultureInfo.InvariantCulture)),
                new CardRow("Score", Math.Floor(o.score + 0.5).ToString(CultureInfo.InvariantCulture), true),
                new CardRow($"Best ({o.cfg.difficulty}, {(o.cfg.escape == Escape.@base ? "base" : "endless")})", o.best != null ? Units.Num(o.best.score) : "-"),
            },
        };
    }
}
