using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using System.Text.RegularExpressions;
using NUnit.Framework;
using SnowboardAnywhere.Game.UI;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Hud.Tests
{
    /// <summary>
    /// U-73's done-when: the run card fields and the snow condition lines match TS. fixtures/hud/hud-run.json was printed
    /// by the TS HUD in Node (the generator is in FEAT-456's PR) for a scripted run of a real rider down a 20 degree plane
    /// in bands (groomed, off-piste, trees, a mogul field), imperial and metric: the HUD line every 15th frame (conditions
    /// with their 0.5 s hold, SWITCH, AIR, the run so far), the run's summary and its card, three more cards (PBs,
    /// off-piste, one run), the time trial panel and split lines, the Outrun panel and card, and the toasts.
    /// </summary>
    public class HudTests
    {
        static JsonElement fixture, debugFixture;

        [OneTimeSetUp]
        public void Load()
        {
            for (var d = new DirectoryInfo(TestContext.CurrentContext.TestDirectory); d != null; d = d.Parent)
            {
                string p = Path.Combine(d.FullName, "fixtures", "hud", "hud-run.json");
                if (!File.Exists(p)) continue;
                fixture = JsonDocument.Parse(File.ReadAllText(p)).RootElement;
                debugFixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(d.FullName, "fixtures", "hud", "hud-debug.json"))).RootElement;
                return;
            }
            throw new FileNotFoundException("no fixtures/hud/hud-run.json above the test directory");
        }

        /// <summary>rich text as the text a player reads, normalised as the generator's `text` does</summary>
        static string Plain(string rich) => Regex.Replace(Regex.Replace(rich, "<[^>]*>", "").Replace(' ', ' '), @"[ \t]*\n\s*", "\n").Trim();

        /// <summary>TS's line without the speed it starts with: the speed readout shows that here</summary>
        static string AfterSpeed(string ts) => Regex.Replace(ts, @"^\d+ (mph|km/h)\s+", "");

        // ---------------------------------------------------------------- the scripted run (gen.mjs `ride`)

        sealed class BandGround : IGround
        {
            static readonly double T = Math.Tan(20 * Math.PI / 180), K = 1 / DetMath.hypot(T, 1);
            static int band(double y) => y < 120 ? 0 : y < 220 ? 1 : y < 300 ? 2 : y < 400 ? 3 : 0;
            public double groundHeight(double x, double y, double z = double.NaN) => -T * y;
            public double[] groundNormal(double x, double y, double[] o = null, double z = double.NaN) { o ??= new double[3]; o[0] = 0; o[1] = T * K; o[2] = K; return o; }
            public double mogulAmp(double x, double y, bool render, double[] line) => band(y) == 3 ? 1 : 0;
            public double wornAt(double x, double y) => 0;
            public double[] maskSample(double x, double y, double[] o) { int b = band(y); o[0] = 0; o[1] = 0; o[2] = b == 1 || b == 2 ? 0 : 1; o[3] = b == 2 ? 0.6 : 0; return o; }
            public double[] exposureAt(double x, double y, double[] o) { o[0] = 0; o[1] = 0; return o; }
            public int coarseFallbacks => 0;
            public bool physicsSampling { get; set; }
        }

        static Features runs()
        {
            var f = new Features();
            f.Runs.Add(new RunFeature { Name = "Upper Way", Points = new[] { new[] { 0.0, -20 }, new[] { 20.0, 200 } } });
            f.Runs.Add(new RunFeature { Name = "Lower Way & Back", Points = new[] { new[] { 20.0, 200 }, new[] { 40.0, 900 } } });
            return f;
        }

        static readonly HudStats stats = new HudStats { fps = 60, chunks = 12, triangles = 345678, trees = 0, camMode = "chase" };

        static (List<(int i, string line)> frames, RunSummary summary) Ride(bool metric, bool debug = false)
        {
            var st = stats;
            st.debug = debug;
            const double DT = 1.0 / 60;
            // the words are what is tested: TS's ride has the first landing rules
            var r = new Rider(new BandGround(), null) { LandKnobs = LandTune.Off };
            r.Reset(0, 0, 0);
            var rs = new RunStats(runs(), new MemorySaveStore());
            RunSummary summary = null;
            rs.onRunEnd = s => summary = s;
            var inp = new Input();
            var cond = new Conditions();
            var frames = new List<(int, string)>();
            bool prevJump = false;
            for (int i = 0; i < 60 * 40; i++)
            {
                double s = i * DT;
                inp.Steer = s < 2 || s >= 26 ? 0 : Math.Floor(s / 1.6) % 2 != 0 ? 0.7 : -0.7;
                inp.Tuck = s >= 10 && s < 14;
                inp.Brake = s >= 26;
                inp.JumpHeld = s >= 6 && s < 6.4;
                if (prevJump && !inp.JumpHeld) inp.JumpReleased = true;
                prevJump = inp.JumpHeld;
                r.Update(DT, inp);
                rs.update(DT, r, false);
                string line = HudText.Line(r, rs, metric, cond, 100 + s, st);
                if (i % 15 == 14) frames.Add((i, Plain(line)));
            }
            if (summary == null) rs.end();
            return (frames, summary);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void HudLineAndConditions(bool metric)
        {
            var want = fixture.GetProperty("frames").GetProperty(metric ? "metric" : "imperial").EnumerateArray().ToList();
            var (got, _) = Ride(metric);
            Assert.That(got.Count, Is.EqualTo(want.Count));
            int bad = 0;
            var seen = new SortedSet<string>(StringComparer.Ordinal);
            for (int k = 0; k < got.Count; k++)
            {
                string w = AfterSpeed(want[k].GetProperty("line").GetString());
                Assert.That(got[k].i, Is.EqualTo(want[k].GetProperty("i").GetInt32()));
                if (got[k].line != w && bad++ < 5) TestContext.WriteLine($"frame {got[k].i}:\n  TS   {w}\n  Unity {got[k].line}");
                seen.Add(Regex.Replace(got[k].line.Split('\n')[0], @"^.*slope \d+°\s*", ""));
            }
            TestContext.WriteLine($"{got.Count} lines, {got.Count - bad} identical; first-line tails: {string.Join(" | ", seen)}");
            Assert.That(bad, Is.Zero);
            // the run reaches every band
            foreach (var s in metric ? new[] { "Powder 15 cm · floating", "Powder 30 cm · floating, in the trees", "Moguls 0.6 m · Groomed", "AIR" } : new[] { "Powder 6 in · floating", "Powder 12 in · floating, in the trees", "Moguls 2 ft · Groomed", "AIR" })
                Assert.That(seen.Any(t => t.Contains(s)), s);
        }

        /// <summary>
        /// -debug: the same run with TS's tuning rows (fixtures/hud/hud-debug.json, printed by the same generator with
        /// `debug: true`), every row identical
        /// </summary>
        [TestCase(false)]
        [TestCase(true)]
        public void HudLineWithDebug(bool metric)
        {
            var want = debugFixture.GetProperty("frames").GetProperty(metric ? "metric" : "imperial").EnumerateArray().ToList();
            var (got, _) = Ride(metric, debug: true);
            Assert.That(got.Count, Is.EqualTo(want.Count));
            int bad = 0;
            bool brake = false, straight = false;
            for (int k = 0; k < got.Count; k++)
            {
                string w = AfterSpeed(want[k].GetProperty("line").GetString());
                if (got[k].line != w && bad++ < 5) TestContext.WriteLine($"frame {got[k].i}:\n  TS   {w}\n  Unity {got[k].line}");
                brake |= w.Contains(" brake Ψ"); straight |= w.Contains(" R ∞ ");
            }
            Assert.That(bad, Is.Zero);
            Assert.That((brake, straight), Is.EqualTo((true, true)), "the run shows the brake and a straight line");
            // the run never carves hard: TS's hard-carve part (HudLine.ts:41), and no tuning rows without -debug
            var r = new Rider(new BandGround(), null);
            r.Reset(0, 0, 0);
            r.HardCarve = 0.5; r.CarveShort = 0.25; r.Washout = 0.125;
            var on = stats; on.debug = true;
            var rs = new RunStats(runs(), new MemorySaveStore());
            Assert.That(Plain(HudText.Line(r, rs, metric, new Conditions(), 0, on)), Does.Contain(" · hard 0.50 short 0.25 g wash 0.13 · fall "));
            Assert.That(HudText.Line(r, rs, metric, new Conditions(), 0, stats), Does.Not.Contain("edge "));
        }

        [TestCase(false, "ON FOOT")]
        [TestCase(true, "SCRAMBLING")]
        public void OnFootTheLineEndsWithWhatHeIsDoing(bool crawling, string state)
        {
            var r = new Rider(new BandGround(), null);
            r.Reset(0, 0, 0);
            r.IsOnFoot = true; r.Crawling = crawling;
            string line = Plain(HudText.Line(r, new RunStats(runs(), new MemorySaveStore()), true, new Conditions(), 0, stats));
            Assert.That(line.Split('\n')[0].TrimEnd(), Does.EndWith(state), "no sprint bars after it");
        }

        /// <summary>Other riders on: a row under the stats with the crowd's riders about, its size now and riders drawn</summary>
        [Test]
        public void TheStatsRowShowsTheCrowdOnlyWhenItIsOn()
        {
            var r = new Rider(new BandGround(), null);
            r.Reset(0, 0, 0);
            var rs = new RunStats(runs(), new MemorySaveStore());
            var on = stats;
            on.crowdOn = true; on.crowdTarget = 6; on.crowdLive = 4; on.crowdDrawn = 3;
            Assert.That(Plain(HudText.Line(r, rs, true, new Conditions(), 0, on)), Does.EndWith("pos 0, 0\nriders 4/6 drawn 3"),
                "on its own row, so a stats row cut off at the screen's edge never hides it");
            Assert.That(HudText.Line(r, rs, true, new Conditions(), 0, stats), Does.Not.Contain("riders"));
        }

        /// <summary>the quiet HUD: the height, the snow and the run as they were, and no stats rows unless -debug asks for them</summary>
        [Test]
        public void TheQuietLineHasNoStatsRowsWithoutDebug()
        {
            var r = new Rider(new BandGround(), null);
            r.Reset(0, 0, 0);
            var rs = new RunStats(runs(), new MemorySaveStore()) { active = true, current = "Upper Way" };
            string Line(HudStats st) => Plain(HudText.Line(r, rs, true, new Conditions(), 0, st));
            var on = stats;
            on.crowdOn = true;
            string full = Line(on);
            on.quiet = true;
            string quiet = Line(on);
            Assert.That(quiet.Split('\n').Length, Is.EqualTo(2));
            Assert.That(full, Does.StartWith(quiet + "\n60 fps"));
            on.debug = true;
            Assert.That(Line(on), Does.StartWith(full + "\n").And.Contain("edge "));
        }

        // ---------------------------------------------------------------- the run card

        static RunSummary Summary(JsonElement j) => new RunSummary
        {
            names = j.GetProperty("names").EnumerateArray().Select(n => n.GetString()).ToList(),
            time = j.GetProperty("time").GetDouble(), topSpeed = j.GetProperty("topSpeed").GetDouble(), distance = j.GetProperty("distance").GetDouble(),
            vertical = j.GetProperty("vertical").GetDouble(), maxAir = j.GetProperty("maxAir").GetDouble(), maxDrop = j.GetProperty("maxDrop").GetDouble(),
            maxG = j.GetProperty("maxG").GetDouble(), pbTime = j.GetProperty("pbTime").GetBoolean(), pbSpeed = j.GetProperty("pbSpeed").GetBoolean(),
            day = new DayTotals { vertical = j.GetProperty("day").GetProperty("vertical").GetDouble(), runs = j.GetProperty("day").GetProperty("runs").GetInt32(), lifts = j.GetProperty("day").GetProperty("lifts").GetInt32() },
        };

        static string Card(RunCardFields c) => $"{c.name}\n{string.Join("\n", c.rows.Select(r => $"{r.k}: {r.v}{(r.pb ? " PB" : "")}"))}\n{c.today}";
        static string Card(JsonElement j) => $"{j.GetProperty("name").GetString()}\n{string.Join("\n", j.GetProperty("rows").EnumerateArray().Select(r => $"{r.GetProperty("k").GetString()}: {r.GetProperty("v").GetString()}{(r.GetProperty("pb").GetBoolean() ? " PB" : "")}"))}\n{j.GetProperty("today").GetString()}";

        [Test]
        public void RunCardFields()
        {
            var sums = fixture.GetProperty("summaries").EnumerateArray().ToList();
            var cards = fixture.GetProperty("runCards").EnumerateArray().ToList();
            // the scripted run's own summary, from the C# RunStats
            var (_, mine) = Ride(false);
            Assert.That(mine, Is.Not.Null);
            var ts = Summary(sums[0]);
            Assert.That(mine.names, Is.EqualTo(ts.names));
            Assert.That(mine.time, Is.EqualTo(ts.time).Within(1e-9));
            Assert.That(mine.topSpeed, Is.EqualTo(ts.topSpeed).Within(1e-9));
            Assert.That(mine.distance, Is.EqualTo(ts.distance).Within(1e-9));
            Assert.That(mine.vertical, Is.EqualTo(ts.vertical).Within(1e-9));
            Assert.That(mine.maxAir, Is.EqualTo(ts.maxAir).Within(1e-9));
            Assert.That(mine.maxDrop, Is.EqualTo(ts.maxDrop).Within(1e-9));
            Assert.That(mine.maxG, Is.EqualTo(ts.maxG).Within(1e-9));
            Assert.That((mine.day.runs, mine.day.lifts), Is.EqualTo((ts.day.runs, ts.day.lifts)));
            var summaries = new[] { mine }.Concat(sums.Skip(1).Select(Summary)).ToList();
            int k = 0;
            foreach (var s in summaries)
                foreach (bool metric in new[] { false, true })
                {
                    var want = Card(cards[k++]);
                    var got = Card(HudText.RunCard(s, metric));
                    TestContext.WriteLine(got.Replace("\n", " | "));
                    Assert.That(got, Is.EqualTo(want));
                }
            Assert.That(k, Is.EqualTo(cards.Count));
        }

        // ---------------------------------------------------------------- time trial, Outrun, toasts

        /// <summary>a 100 m course due south, for a start line</summary>
        static Course Straight(string name) => new Course
        {
            name = name, points = new[] { new[] { 0.0, 0, 0 }, new[] { 0.0, -100, 0 } }, cum = new[] { 0.0, 100 }, length = 100,
            start = new[] { 0.0, 0, 0 }, finish = new[] { 0.0, -100 }, dir = new[] { 0.0, -1 },
        };

        static Course course(string name, double length) => new Course { name = name, length = length, finish = new[] { 0.0, -100 } };

        static void setOff(TimeTrial t, double outside)
        {
            var f = typeof(TimeTrial).GetField("offFor", BindingFlags.NonPublic | BindingFlags.Instance);
            Assert.That(f, Is.Not.Null, "TimeTrial.offFor");
            f.SetValue(t, outside);
        }

        static TimeTrial Trial(JsonElement st)
        {
            var t = new TimeTrial("hud", new List<Course>(), null);
            t.state = Enum.Parse<TrialState>(st.GetProperty("state").GetString());
            var c = st.GetProperty("course");
            t.course = c.ValueKind == JsonValueKind.Null ? null : course(c.GetProperty("name").GetString(), c.GetProperty("length").GetDouble());
            t.time = st.GetProperty("time").GetDouble();
            var b = st.GetProperty("best");
            t.best = b.ValueKind == JsonValueKind.Null ? null : new Best { time = b.GetProperty("time").GetDouble() };
            t.along = st.GetProperty("along").GetDouble();
            foreach (var n in st.GetProperty("candidates").EnumerateArray()) t.candidates.Add(new StartLine(Straight(n.GetString()), TrialStarts.LineAt));
            setOff(t, st.GetProperty("outside").GetDouble());
            return t;
        }

        /// <summary>
        /// TS's panel, but armed at a shared start the top line names the choice left to right (BUG-246) where TS lists the
        /// courses: the row's candidates are in that order
        /// </summary>
        static string Forked(JsonElement row, string ts)
        {
            if (row.GetProperty("what").GetString() != "state") return ts;
            var st = row.GetProperty("st");
            var names = st.GetProperty("candidates").EnumerateArray().Select(n => n.GetString()).ToList();
            if (st.GetProperty("state").GetString() != "armed" || names.Count < 2) return ts;
            string listed = string.Join(" · ", names.Take(4));
            Assert.That(ts, Does.StartWith(listed), "TS's top line lists the candidates");
            return HudText.ForkHint(names) + ts.Substring(listed.Length);
        }

        [Test]
        public void ForkHintNamesTheChoice()
        {
            Assert.AreEqual("2 courses: keep left for Born Free, right for Practice Parkway", HudText.ForkHint(new[] { "Born Free", "Practice Parkway" }));
            Assert.AreEqual("5 courses, left to right: A · B · C · D", HudText.ForkHint(new[] { "A", "B", "C", "D", "E" }));
        }

        static string Panel(PanelText p) => p.shown ? Plain(p.top + "\n" + p.bottom) : "";

        [Test]
        public void TrialPanel()
        {
            var rows = fixture.GetProperty("trial").EnumerateArray().ToList();
            var huds = new Dictionary<bool, TrialText> { [false] = new TrialText(), [true] = new TrialText() };
            JsonElement running = default;
            int n = 0;
            foreach (var row in rows)
            {
                bool metric = row.GetProperty("metric").GetBoolean();
                var hud = huds[metric];
                string got;
                if (row.GetProperty("what").GetString() == "state")
                {
                    if (row.GetProperty("st").GetProperty("state").GetString() == "running" && running.ValueKind == JsonValueKind.Undefined) running = row.GetProperty("st");
                    hud.Clear();
                    got = Panel(hud.Update(0, Trial(row.GetProperty("st")), metric));
                }
                else
                {
                    var e = row.GetProperty("e");
                    var ev = new TrialEvent { kind = Enum.Parse<TrialEventKind>(e.GetProperty("kind").GetString()) };
                    if (e.TryGetProperty("best", out var b) && b.ValueKind != JsonValueKind.Null) ev.best = new Best { time = b.GetProperty("time").GetDouble() };
                    if (e.TryGetProperty("index", out var i)) ev.index = i.GetInt32();
                    if (e.TryGetProperty("time", out var t)) ev.time = t.GetDouble();
                    if (e.TryGetProperty("delta", out var d)) ev.delta = d.ValueKind == JsonValueKind.Null ? (double?)null : d.GetDouble();
                    if (e.TryGetProperty("isBest", out var ib)) ev.isBest = ib.GetBoolean();
                    if (e.TryGetProperty("reason", out var r)) ev.reason = r.GetString();
                    hud.OnEvent(ev, row.GetProperty("candidates").GetInt32());
                    got = Panel(hud.Update(0.01, Trial(running), metric));
                }
                Assert.That(got, Is.EqualTo(Forked(row, row.GetProperty("text").GetString())), $"row {n}");
                n++;
            }
            TestContext.WriteLine($"{n} trial panels identical");
        }

        static Best BestOf(double time, GhostStyle? challenge = null) => new Best { time = time, challenge = challenge };

        /// <summary>the armed line and the finish name Challenge and its style; Speed's say nothing new</summary>
        [Test]
        public void ChallengeIsNamedArmedAndAtTheFinish()
        {
            const string Fire = "Challenge · Fire ghost";
            var trial = new TimeTrial("hud", new List<Course>(), null) { state = TrialState.armed };
            var hud = new TrialText();
            hud.OnEvent(new TrialEvent { kind = TrialEventKind.armed }, 1);
            string Shown() => Panel(hud.Update(0.01, trial, true));
            Assert.AreEqual("Ride through the gate to start", Shown());
            trial.setMode(JumpMode.Real, null, GhostStyle.Fire);
            Assert.AreEqual($"{Fire}\nRide through the gate to start", Shown(), "switched while armed: named at once");

            trial.state = TrialState.idle;
            var best = BestOf(42.17, GhostStyle.Fire);
            hud.OnEvent(new TrialEvent { kind = TrialEventKind.finish, time = 42.17, best = best, isBest = true }, 0);
            Assert.AreEqual($"{Fire}\nNew best 42.17", Shown());
            trial.setMode(JumpMode.Real);
            Assert.AreEqual($"{Fire}\nNew best 42.17", Shown(), "back in Speed, the time is still a Challenge one");
            hud.OnEvent(new TrialEvent { kind = TrialEventKind.finish, time = 50, best = best }, 0);
            Assert.AreEqual($"{Fire}\nFinished 50.00 (best 42.17)", Shown());
            hud.OnEvent(new TrialEvent { kind = TrialEventKind.finish, time = 40, best = BestOf(40), isBest = true }, 0);
            Assert.AreEqual("New best 40.00", Shown(), "Speed's finish as before");
        }

        [Test]
        public void TheStartSaysWhoseGhostRides()
        {
            var trial = new TimeTrial("hud", new List<Course>(), null);
            var hud = new TrialText();
            string Start(Best best, Best lent)
            {
                hud.OnEvent(new TrialEvent { kind = TrialEventKind.start, best = best, lent = lent }, 0);
                return Panel(hud.Update(0.01, trial, true));
            }
            Assert.AreEqual("Racing your Speed ghost: 42.17", Start(null, BestOf(42.17)));
            Assert.AreEqual("Ghost: 42.17", Start(BestOf(42.17, GhostStyle.Fire), null));
            Assert.AreEqual("No ghost yet: set the time", Start(null, null));
        }

        static Outrun OutrunOf(JsonElement o)
        {
            var u = new Outrun(new PlaneGround(10), new Features(), "hud", null, null);
            u.phase = Enum.Parse<OutrunPhase>(o.GetProperty("phase").GetString());
            u.t = o.GetProperty("t").GetDouble();
            var cfg = o.GetProperty("cfg");
            u.cfg = new OutrunConfig { difficulty = Enum.Parse<OutrunDifficulty>(cfg.GetProperty("difficulty").GetString()), escape = cfg.GetProperty("escape").GetString() == "base" ? Escape.@base : Escape.endless };
            u.@base = o.GetProperty("base").ValueKind == JsonValueKind.Null ? null : new[] { 0.0, 0 };
            u.baseMissing = o.GetProperty("baseMissing").GetBoolean();
            u.dist = o.GetProperty("dist").ValueKind == JsonValueKind.Null ? double.PositiveInfinity : o.GetProperty("dist").GetDouble();
            for (int i = 0; i < o.GetProperty("monsters").GetInt32(); i++) u.monsters.Add(new MonsterState());
            u.boostT = o.GetProperty("boosting").GetBoolean() ? 1 : 0;
            u.adrenaline = o.GetProperty("adrenaline").GetDouble();
            u.time = o.GetProperty("time").GetDouble();
            u.score = o.GetProperty("score").GetDouble();
            u.closeCalls = o.GetProperty("closeCalls").GetInt32();
            u.best = o.GetProperty("best").ValueKind == JsonValueKind.Null ? null : new OutrunBest { score = o.GetProperty("best").GetProperty("score").GetDouble() };
            u.descended = o.GetProperty("descended").GetDouble();
            u.isBest = o.GetProperty("isBest").GetBoolean();
            Assert.That(u.headStart, Is.EqualTo(o.GetProperty("headStart").GetDouble()));
            return u;
        }

        [Test]
        public void OutrunPanelAndCard()
        {
            int n = 0;
            foreach (var row in fixture.GetProperty("outrun").EnumerateArray())
            {
                var o = OutrunOf(row.GetProperty("o"));
                string got;
                if (row.GetProperty("what").GetString() == "panel") got = Panel(OutrunText.Panel(o, row.GetProperty("metric").GetBoolean(), "B", out _));
                else
                {
                    var c = OutrunText.Card(o, row.GetProperty("kind").GetString() == "eaten");
                    got = $"{c.title}\n{c.sub}\n{string.Join("\n", c.rows.Select((r, i) => $"{r.k}: {r.v}{(i == c.rows.Count - 1 && c.isBest ? " new!" : "")}"))}\nRetry\nExit Outrun";
                }
                Assert.That(got, Is.EqualTo(Forked(row, row.GetProperty("text").GetString())), $"row {n}");
                n++;
            }
            TestContext.WriteLine($"{n} Outrun panels and cards identical");
        }

        [Test]
        public void Toasts()
        {
            var want = fixture.GetProperty("toasts").EnumerateArray().Select(t => (t.GetProperty("units").GetString(), t.GetProperty("text").GetString(), t.GetProperty("ms").GetInt32())).ToList();
            var got = new List<(string, string, int)>();
            foreach (var units in new[] { "imperial", "metric" })
            {
                bool metric = units == "metric";
                var store = new MemorySaveStore();
                void toast(string t, int ms) => got.Add((units, t, ms));
                toast("Backside 360", HudText.TrickMs);
                toast(HudText.Washout(1), HudText.TrickMs); toast(HudText.Washout(-1), HudText.TrickMs);
                toast(HudText.PressToast(PressEnd.Clean, 1, 1.84, 12.3, false, "", metric, store, "hud"), HudText.PressMs);
                toast(HudText.PressToast(PressEnd.Flat, -1, 1.2, 8, true, "", metric, store, "hud"), HudText.PressMs);
                toast(HudText.PressToast(PressEnd.Slam, 1, 2.56, 520, false, "Frontside 180", metric, store, "hud"), HudText.PressMs);
                toast(HudText.PressToast(PressEnd.Stall, -1, 0.9, 3.3, false, "", metric, store, "hud"), HudText.PressMs);
                toast("Two Elk Lodge", HudText.LandmarkMs);
                toast("♫ Powder Day", HudText.ToastMs);
                toast(HudText.Second, HudText.SecondMs);
            }
            Assert.That(got, Is.EqualTo(want));
        }
    }
}
