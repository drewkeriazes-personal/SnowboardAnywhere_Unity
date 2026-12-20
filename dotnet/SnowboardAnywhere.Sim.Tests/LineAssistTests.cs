using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Pack;

namespace SnowboardAnywhere.Sim.Tests
{
    /// <summary>
    /// FEAT-769: the soft line assist on a plane falling toward +y with baked lines laid on it. A rider off-centre is pulled
    /// in, steering out or crossing is never touched (the path is the unassisted one bit for bit), a trunk on the aim path
    /// stops the pull, an over-speed rider is slowed before a tight bend, Realistic rides unassisted, and a time trial
    /// keeps assisted bests apart.
    /// </summary>
    public class LineAssistTests
    {
        const double DT = 1.0 / 120, Deg = 8;
        const double HalfWidth = 1.0;

        /// <summary>a baked line through `pts` (x, y pairs), half-width 1 m, full strength; `drop` the points at strength 0</summary>
        static TreeLines Lines(IList<double[]> pts, params int[] drop)
        {
            var p = new List<double>();
            for (int i = 0; i < pts.Count; i++) { p.Add(pts[i][0]); p.Add(pts[i][1]); p.Add(HalfWidth); p.Add(drop.Contains(i) ? 0 : 1); }
            var baked = new BakedTreeLines { Step = 3, Lines = new[] { new BakedTreeLine { P = p.ToArray() } } };
            return new TreeLines(new List<RunFeature>(), baked);
        }

        /// <summary>a straight line down the fall line at x = 0, y -30 to 120, every 3 m; reversed: listed uphill</summary>
        static TreeLines Straight(bool reversed = false)
        {
            var pts = Enumerable.Range(0, 51).Select(i => new double[] { 0, -30 + 3 * i }).ToList();
            if (reversed) pts.Reverse();
            return Lines(pts);
        }

        /// <summary>straight down x = 0 to y = 30, then a 90 degree bend of radius `radius` toward +x, then straight on east</summary>
        static List<double[]> Bend(double radius)
        {
            var pts = new List<double[]>();
            for (double y = -40; y < 30; y += 3) pts.Add(new[] { 0, y });
            int n = (int)Math.Ceiling(radius * Math.PI / 2 / 3);
            for (int i = 0; i <= n; i++)
            {
                double a = Math.PI / 2 * i / n;
                pts.Add(new[] { radius - radius * Math.Cos(a), 30 + radius * Math.Sin(a) });
            }
            for (int i = 1; i < 15; i++) pts.Add(new[] { radius + 3 * i, 30 + radius });
            return pts;
        }

        static Rider NewRider(TreeLines lines, LineAssistTune tune, double x, double y, double heading, double speed, double deg = Deg, ICollider collider = null)
        {
            var r = new Rider(new PlaneGround(deg), collider) { Lines = lines, LineAssist = tune };
            r.Surface.Groomed = 1;
            r.Reset(x, y, heading);
            r.Vx = Math.Sin(heading) * speed; r.Vy = Math.Cos(heading) * speed;
            return r;
        }

        /// <summary>each step's (x, y, heading, speed, edge) riding `seconds` with a held steer</summary>
        static List<double[]> Path(Rider r, double seconds, double steer = 0)
        {
            var inp = new Input { Steer = steer };
            var path = new List<double[]>();
            for (int i = 0; i < (int)Math.Round(seconds / DT); i++)
            {
                r.Update(DT, inp);
                path.Add(new[] { r.X, r.Y, r.Heading, Geom2D.Length(r.Vx, r.Vy), r.Edge });
            }
            return path;
        }

        static void Same(List<double[]> a, List<double[]> b, string what)
        {
            Assert.That(a.Count, Is.EqualTo(b.Count));
            for (int i = 0; i < a.Count; i++) Assert.That(a[i], Is.EqualTo(b[i]), $"{what}: step {i}");
        }

        [Test]
        public void PullsAnOffCentreRiderIn()
        {
            var on = Path(NewRider(Straight(), LineAssistTune.Arcade, HalfWidth, 0, 0, 10), 1.5);
            var off = Path(NewRider(Straight(), LineAssistTune.Off, HalfWidth, 0, 0, 10), 1.5);
            double xOn = Math.Abs(on[on.Count - 1][0]), xOff = Math.Abs(off[off.Count - 1][0]);
            TestContext.WriteLine($"1 m off-centre at 10 m/s, 1.5 s on: {xOn:F2} m off assisted, {xOff:F2} m unassisted");
            Assert.That(xOn, Is.LessThan(0.5 * xOff), "the pull brings the rider toward the centreline");
            for (int i = 0; i < on.Count; i++)
            {
                Assert.That(on[i][4], Is.EqualTo(off[i][4]), $"step {i}: the edge follows the steer only");
                Assert.That(on[i][3], Is.LessThanOrEqualTo(off[i][3] + 1e-9), $"step {i}: the pull adds no speed");
            }
        }

        [Test]
        public void PullsEitherWayAlongTheLine()
        {
            // the same line listed uphill: the walk runs backwards along it, and the rider is pulled in the same
            var on = Path(NewRider(Straight(reversed: true), LineAssistTune.Arcade, HalfWidth, 0, 0, 10), 1.5);
            var off = Path(NewRider(Straight(reversed: true), LineAssistTune.Off, HalfWidth, 0, 0, 10), 1.5);
            Assert.That(Math.Abs(on[on.Count - 1][0]), Is.LessThan(0.5 * Math.Abs(off[off.Count - 1][0])));
        }

        [Test]
        public void SteeringOutIsNeverFought()
        {
            // steering right, away from the centreline at x = 0
            var on = Path(NewRider(Straight(), LineAssistTune.Arcade, HalfWidth, 0, 0, 10), 1, steer: 1);
            var off = Path(NewRider(Straight(), LineAssistTune.Off, HalfWidth, 0, 0, 10), 1, steer: 1);
            Same(on, off, "steering out");
            Assert.That(on[on.Count - 1][0], Is.GreaterThan(HalfWidth + 1.1), "out past the trench's rim within a second");
        }

        [Test]
        public void CrossingTheLineIsUntouched()
        {
            var on = Path(NewRider(Straight(), LineAssistTune.Arcade, -3, 0, Math.PI / 2, 10), 0.8);
            var off = Path(NewRider(Straight(), LineAssistTune.Off, -3, 0, Math.PI / 2, 10), 0.8);
            Assert.That(on[on.Count - 1][0], Is.GreaterThan(3), "crossed it");
            Same(on, off, "heading across");
        }

        [Test]
        public void NoPullPastTheRim()
        {
            double x = HalfWidth + 1.1 + 0.2;
            Same(Path(NewRider(Straight(), LineAssistTune.Arcade, x, 0, 0, 10), 1), Path(NewRider(Straight(), LineAssistTune.Off, x, 0, 0, 10), 1), "past the rim");
        }

        [Test]
        public void RealisticRidesUnassisted()
        {
            Assert.That(LineAssistTune.For(JumpMode.Real).IsOff, "Realistic's assist is off");
            Same(Path(NewRider(Straight(), LineAssistTune.For(JumpMode.Real), HalfWidth, 0, 0, 10), 1.5),
                Path(NewRider(Straight(), LineAssistTune.Off, HalfWidth, 0, 0, 10), 1.5), "realistic");
        }

        [Test]
        public void SlowRiderIsUntouched()
        {
            Same(Path(NewRider(Straight(), LineAssistTune.Arcade, HalfWidth, 0, 0, 1.5, deg: 0), 1),
                Path(NewRider(Straight(), LineAssistTune.Off, HalfWidth, 0, 0, 1.5, deg: 0), 1), "under 2 m/s");
        }

        [Test]
        public void NoPullThroughATrunk()
        {
            // a trunk on the way from the board (x 1) to the aim point on the centreline 6 m on
            var trees = new Collider();
            trees.add(0.5, 3, 0.2, -100, 100);
            var on = Path(NewRider(Straight(), LineAssistTune.Arcade, HalfWidth, 0, 0, 10, collider: trees), 0.2);
            var off = Path(NewRider(Straight(), LineAssistTune.Off, HalfWidth, 0, 0, 10, collider: trees), 0.2);
            Same(on, off, "the trunk blocks the pull");
            // the same 0.2 s with the trunk off the aim path is pulled
            var clear = new Collider();
            clear.add(5, 3, 0.2, -100, 100);
            var pulled = Path(NewRider(Straight(), LineAssistTune.Arcade, HalfWidth, 0, 0, 10, collider: clear), 0.2);
            Assert.That(pulled[pulled.Count - 1][2], Is.Not.EqualTo(off[off.Count - 1][2]), "pulled with the path clear");
        }

        /// <summary>the speed check's safe speed on an 8 degree slope for a turn of radius r (LineAssist.Step's rule, no margin)</summary>
        static double SafeSpeed(double r)
        {
            var F = Tuning.FeelBoard;
            return Math.Sqrt(r * Tuning.G * Math.Cos(Deg * Tuning.D2R) * Math.Tan(Math.Min(Tuning.PhiMax, F.PsiMax * (1 - F.Angulation))));
        }

        /// <summary>the speed as the rider reaches y (the first step at or past it)</summary>
        static double SpeedAt(List<double[]> path, double y) => path.First(p => p[1] >= y)[3];

        [Test]
        public void SlowsBeforeATightTurn()
        {
            const double R = 7;
            var lines = Lines(Bend(R));
            var on = Path(NewRider(lines, LineAssistTune.Arcade, 0, -20, 0, 15), 6);
            var off = Path(NewRider(lines, LineAssistTune.Off, 0, -20, 0, 15), 6);
            double safe = SafeSpeed(R), vOn = SpeedAt(on, 29), vOff = SpeedAt(off, 29);
            TestContext.WriteLine($"into a {R} m bend: safe {safe:F1} m/s, assisted {vOn:F1}, unassisted {vOff:F1}");
            Assert.That(vOff, Is.GreaterThan(1.05 * safe), "unassisted, the rider comes in too fast");
            Assert.That(vOn, Is.LessThanOrEqualTo(1.05 * safe), "the check slows the rider so the turn fits");
            Assert.That(vOn, Is.GreaterThan(0.75 * safe), "and no more than that");
        }

        [Test]
        public void NoCheckOnAStraight()
        {
            var on = Path(NewRider(Straight(), LineAssistTune.Arcade, 0, -20, 0, 15), 3);
            var off = Path(NewRider(Straight(), LineAssistTune.Off, 0, -20, 0, 15), 3);
            Assert.That(on[on.Count - 1][3], Is.EqualTo(off[off.Count - 1][3]).Within(1e-9), "the same speed down a straight line");
        }

        [Test]
        public void TheWalkAheadStopsAtAGap()
        {
            var pts = Bend(7);
            var o = new LineAhead();
            Assert.True(Lines(pts).ahead(0, 10, 0, 1, 6, 18, 9, o));
            Assert.That(o.Radius, Is.LessThan(10), "the bend is seen 20 m on");
            // a dropped point (strength 0) at y 20: the bend lies past the gap
            int gap = pts.FindIndex(p => p[1] >= 20);
            Assert.True(Lines(pts, gap).ahead(0, 10, 0, 1, 6, 18, 9, o));
            Assert.That(o.Radius, Is.EqualTo(double.PositiveInfinity), "the walk ends at the gap");
        }

        [Test]
        public void WalksAheadAgainstTheListing()
        {
            // the bend listed from its far end: heading north, the walk runs back along the listing and still sees it
            var pts = Bend(7);
            pts.Reverse();
            var o = new LineAhead();
            Assert.True(Lines(pts).ahead(0, 10, 0, 1, 6, 18, 9, o));
            Assert.That(o.Radius, Is.LessThan(10), "the bend ahead, walking against the listing");
            Assert.That(o.RadiusAt, Is.GreaterThan(10), "where the bend is, 20 m on");
            Assert.That(o.Py[o.Points - 1], Is.GreaterThan(25), "the walk heads up the line, toward the bend");
            Assert.That(o.Ty, Is.EqualTo(1).Within(1e-6), "the tangent points the way the rider heads");
        }

        [Test]
        public void ParsesTheKnobs()
        {
            Assert.That(LineAssistTune.Parse(null, JumpMode.Arcade).ToString(), Is.EqualTo(LineAssistTune.Arcade.ToString()));
            Assert.That(LineAssistTune.Parse("", JumpMode.Real).IsOff);
            Assert.That(LineAssistTune.Parse("on", JumpMode.Real).Label, Is.EqualTo("on"));
            Assert.That(LineAssistTune.Parse("off", JumpMode.Arcade).Label, Is.Null);
            var t = LineAssistTune.Parse("pull=0.5, speed=0.3,rate=1.2", JumpMode.Real);
            Assert.That((t.Pull, t.Speed, t.Rate, t.Aim), Is.EqualTo((0.5, 0.3, 1.2, LineAssistTune.Arcade.Aim)));
            Assert.That(t.Label, Is.EqualTo(t.ToString()), "a custom tune records every knob");
            foreach (var bad in new[] { "pull", "pull=x", "pull=NaN", "pull=Infinity", "pull=-1", "tug=1" })
                Assert.Throws<FormatException>(() => LineAssistTune.Parse(bad, JumpMode.Arcade), bad);
        }

        static Course Straight400()
        {
            var g = new PlaneGround(15);
            double[] a = { 0, 0, g.groundHeight(0, 0) }, b = { 0, 400, g.groundHeight(0, 400) };
            return new Course { id = "straight", name = "Straight", points = new[] { a, b }, cum = new double[] { 0, 400 }, length = 400, drop = a[2] - b[2], checkpoints = new double[] { 150, 300 }, start = a, finish = b, dir = new double[] { 0, 1 } };
        }

        /// <summary>a tucked run down the 400 m course under `assist`; the trial's finish</summary>
        static TrialEvent Ride(TimeTrial trial, string assist)
        {
            trial.setMode(JumpMode.Arcade, assist);
            var r = new Rider(new PlaneGround(15), null);
            r.Surface.Groomed = 1;
            r.Reset(0, -10, 0);
            r.Vy = 8;
            TrialEvent end = null;
            trial.onEvent = e => { if (e.kind == TrialEventKind.finish || e.kind == TrialEventKind.cancel) end = e; };
            var inp = new Input { Tuck = true };
            for (int i = 0; i < 120 * 120 && end == null; i++) { r.Update(DT, inp); trial.update(r, DT, true); }
            return end;
        }

        [Test]
        public void BestsKeepTheirAssist()
        {
            var store = new MemorySaveStore();
            var c = Straight400();
            var trial = new TimeTrial("plane", new List<Course> { c }, store);
            var won = Ride(trial, "on");
            Assert.That(won.kind, Is.EqualTo(TrialEventKind.finish));
            Assert.That(won.best.lineAssist, Is.EqualTo("on"), "the best records its assist");
            Assert.That(store.getItem("ghost:plane:straight:arcade:assist"), Does.Contain("\"lineAssist\":\"on\""), "under the assisted key");
            Assert.That(store.getItem("ghost:plane:straight:arcade"), Is.Null, "never the unassisted one");
            trial.setMode(JumpMode.Arcade, null);
            Assert.That(trial.loadBest(c), Is.Null, "an unassisted trial does not see it");
            trial.setMode(JumpMode.Arcade, "on");
            Assert.That(trial.loadBest(c).time, Is.EqualTo(won.best.time), "the assisted trial does");
        }

        [Test]
        public void ChangingTheAssistCancelsARun()
        {
            var trial = new TimeTrial("plane", new List<Course> { Straight400() }, new MemorySaveStore());
            string reason = null;
            trial.setMode(JumpMode.Arcade, "on");
            var r = new Rider(new PlaneGround(15), null);
            r.Surface.Groomed = 1;
            r.Reset(0, -10, 0);
            r.Vy = 8;
            trial.onEvent = e => { if (e.kind == TrialEventKind.cancel) reason = e.reason; };
            var inp = new Input { Tuck = true };
            for (int i = 0; i < 600 && trial.state != TrialState.running; i++) { r.Update(DT, inp); trial.update(r, DT, true); }
            Assert.That(trial.state, Is.EqualTo(TrialState.running));
            trial.setMode(JumpMode.Arcade, null);
            Assert.That(reason, Is.EqualTo("Line assist changed"));
        }
    }
}
