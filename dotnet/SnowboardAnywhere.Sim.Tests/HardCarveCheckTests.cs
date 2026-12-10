using System;
using NUnit.Framework;
using static SnowboardAnywhere.Sim.Tests.Plane;

namespace SnowboardAnywhere.Sim.Tests
{
    /// <summary>
    /// Port of the TS hard carve check (game/tools/hardcarvecheck.mjs, FEAT-148) on exact planes: the squat held while
    /// steering carves much tighter; committed it bites clean, pressed from flat at speed it skids and bleeds speed, and
    /// overdone (45 mph on a groomer or in chop, 34 mph on ice) it washes out onto the inside; deep powder planes; the
    /// squat alone is just a squat. Same rides and pass criteria.
    /// </summary>
    public class HardCarveCheckTests
    {
        enum Mode { normal, committed, flat }
        enum Snow { groomed, ice, powder, offpiste }

        struct Arc { public double R, T, lost, skid, g, washed, crashSide, edge; public SnowKind snowKind; }

        /// <summary>
        /// Turn 90 degrees of travel on flat ground from `v` m/s heading north: steer only, steer 0.35 s onto the edge then
        /// press, or press and steer at once. 'offpiste' is tracked-out snow high up at 1 pm.
        /// </summary>
        static Arc arc(double v, Mode mode, Snow snow = Snow.groomed, double steer = 1)
        {
            var r = new Rider(new PlaneGround(0), null);
            r.Surface.Groomed = snow == Snow.powder ? 0 : 1;
            if (snow == Snow.ice) { r.SnowWorld.day = SnowDay.spring; r.SnowWorld.hour = 7; }
            if (snow == Snow.powder) { r.SnowWorld.day = SnowDay.fresh; r.SnowWorld.newSnow = 1; }
            if (snow == Snow.offpiste) { r.Surface.Groomed = 0; r.SnowWorld.zLow = -2500; r.SnowWorld.zHigh = 500; }
            r.Reset(0, 0, 0); r.Vy = v;
            double washed = 0; r.WashedOut += s => washed = s;
            var inp = input(); inp.Steer = steer;
            double t = 0;
            if (mode == Mode.committed) while (t < 0.35) { r.Update(DT, inp); t += DT; }
            double v0 = Math.Max(v, r.Speed);
            double turned = 0, dist = 0, T = 0, skid = 0, g = 0, prev = Math.Atan2(r.Vx, r.Vy);
            while (turned < 90 * D && T < 4 && r.Crashed <= 0)
            {
                inp.Squat = mode != Mode.normal;
                r.Update(DT, inp); T += DT;
                double d = Math.Atan2(r.Vx, r.Vy);
                turned += Math.Abs(wrap(d - prev)); dist += r.Speed * DT; prev = d;
                skid = Math.Max(skid, r.Skid); g = Math.Max(g, Math.Abs(r.LateralG));
            }
            return new Arc { R = dist / turned, T = T, lost = 1 - r.Speed / v0, skid = skid, g = g, washed = washed, crashSide = r.CrashSide, snowKind = r.Snow.kind, edge = Math.Abs(r.Edge) / D };
        }

        static void show(string label, Arc o) =>
            TestContext.WriteLine($"  {label,-30} R {f(o.R, 1)} m, 90 deg in {f(o.T)} s, {f(100 * o.lost, 0)}% speed lost, skid {f(o.skid)}, {f(o.g)} g{(o.washed != 0 ? $", WASHOUT {(o.washed > 0 ? "toeside" : "heelside")}" : "")}");

        static string held(Arc o) => o.washed != 0 ? "washed out" : "held";

        [Test]
        public void TenAndFifteenOnAGroomer()
        {
            TestContext.WriteLine("10 m/s on a groomer:");
            Arc n10 = arc(10, Mode.normal), c10 = arc(10, Mode.committed), f10 = arc(10, Mode.flat);
            show("normal steering", n10); show("hard carve, committed", c10); show("hard carve, pressed from flat", f10);
            check("a hard carve is much tighter than normal steering (under 0.7x the radius)", c10.R < 0.7 * n10.R && f10.R < 0.8 * n10.R, $"{f(c10.R, 1)} m committed, {f(f10.R, 1)} m from flat vs {f(n10.R, 1)} m");
            check("it pulls about 2.5 g, a lean of about 68 deg", c10.g > 2.2 && c10.g < 2.8, $"{f(c10.g)} g, lean {f(Math.Atan(c10.g) / D, 0)} deg");
            check("committed it bites clean (little skid), no washout", c10.skid < 0.2 && c10.washed == 0, $"skid {f(c10.skid)}");
            check("pressed from flat at 10 m/s it still holds", f10.washed == 0, held(f10));
            check("a hard carve slows you more than normal steering", c10.lost > n10.lost, $"{f(100 * c10.lost, 0)}% vs {f(100 * n10.lost, 0)}% per 90 deg");

            TestContext.WriteLine("15 m/s on a groomer:");
            Arc n15 = arc(15, Mode.normal), c15 = arc(15, Mode.committed), f15 = arc(15, Mode.flat);
            show("normal steering", n15); show("hard carve, committed", c15); show("hard carve, pressed from flat", f15);
            check("committed at 15 m/s: tighter than normal and no washout", c15.R < 0.8 * n15.R && c15.washed == 0, $"{f(c15.R, 1)} m vs {f(n15.R, 1)} m");
            check("pressed from flat the edge lags: it skids (far more than committed) and comes round wider", f15.skid > 2 * c15.skid && f15.skid > 0.4 && f15.R > c15.R, $"skid {f(f15.skid)} vs {f(c15.skid)}, R {f(f15.R, 1)} vs {f(c15.R, 1)} m");
            check("the skidded one bleeds more speed than the clean one", f15.lost > c15.lost, $"{f(100 * f15.lost, 0)}% vs {f(100 * c15.lost, 0)}%");
            check("but survives at 15 m/s on a groomer", f15.washed == 0, held(f15));
        }

        [Test]
        public void Overdone()
        {
            TestContext.WriteLine("overdone:");
            Arc f25 = arc(20, Mode.flat), f25l = arc(20, Mode.flat, steer: -1), i20 = arc(15, Mode.flat, Snow.ice), ic20 = arc(20, Mode.committed, Snow.ice), c25 = arc(25, Mode.committed);
            show("20 m/s (45 mph) groomer, from flat, right", f25); show("20 m/s (45 mph) groomer, from flat, left", f25l); show("25 m/s groomer, committed", c25);
            show($"15 m/s (34 mph) {i20.snowKind}, from flat", i20); show($"20 m/s {ic20.snowKind}, committed", ic20);
            check("pressed from flat at 20 m/s (45 mph) it washes out", f25.washed != 0 && f25l.washed != 0, $"{f25.washed} / {f25l.washed}");
            check("a washout goes down on the inside: toeside onto the hip turning right, heelside onto the butt turning left (regular)", f25.washed == 1 && f25.crashSide == 1 && f25l.washed == -1 && f25l.crashSide == -1, $"right {f25.washed} side {f25.crashSide}, left {f25l.washed} side {f25l.crashSide}");
            check("committed at 25 m/s on a groomer still holds", c25.washed == 0, c25.washed != 0 ? "washed out" : $"R {f(c25.R, 1)} m");
            check("ice washes out easily from flat, at 15 m/s (34 mph)", i20.snowKind == SnowKind.ice && i20.washed != 0, $"{i20.washed}");
            check("committed on ice at 20 m/s holds but skids hard (far more than on a groomer)", ic20.washed == 0 && ic20.skid > 0.6 && ic20.skid > 2 * c25.skid, $"{held(ic20)}, skid {f(ic20.skid)} vs {f(c25.skid)}");

            TestContext.WriteLine("tracked-out off-piste (powder, chop and some ice, 10 cm deep; only deep powder planes):");
            Arc o15 = arc(15, Mode.flat, Snow.offpiste), o20 = arc(20, Mode.flat, Snow.offpiste), oc20 = arc(20, Mode.committed, Snow.offpiste);
            show($"15 m/s (34 mph) {o15.snowKind}, from flat", o15); show($"20 m/s (45 mph) {o20.snowKind}, from flat", o20); show($"20 m/s (45 mph) {oc20.snowKind}, committed", oc20);
            check("off-piste chop washes out from flat at 20 m/s (45 mph) but not at 15 m/s", o20.washed != 0 && o15.washed == 0, $"{(o20.washed != 0 ? "washout" : "held")} / {(o15.washed != 0 ? "washout" : "held")}");
            check("committed in off-piste chop holds", oc20.washed == 0, oc20.washed != 0 ? "washed out" : $"skid {f(oc20.skid)}");

            TestContext.WriteLine("deep powder:");
            var p25 = arc(25, Mode.flat, Snow.powder);
            show($"25 m/s {p25.snowKind}, from flat", p25);
            check("in deep powder the board planes: a surfy turn, no washout", p25.snowKind == SnowKind.powder && p25.washed == 0 && p25.edge < 70, $"edge {f(p25.edge, 0)} deg");
        }

        [Test]
        public void SquatAloneIsJustASquat()
        {
            var r = new Rider(new PlaneGround(10), null);
            r.Surface.Groomed = 1; r.Reset(0, 0, 0); r.Vy = 12;
            var inp = input(); inp.Squat = true;
            double worst = 0;
            for (int i = 0; i < 120; i++) { r.Update(DT, inp); worst = Math.Max(worst, r.HardCarve); }
            inp.Steer = 0.2;
            for (int i = 0; i < 60; i++) { r.Update(DT, inp); worst = Math.Max(worst, r.HardCarve); }
            check("squat with no steer (or a light one) is just a squat", worst == 0, $"hardCarve {f(worst)}");
        }

        /// <summary>
        /// Linked turns down a 15 deg groomer from 15 m/s for 12 s, a turn every 0.4 s at full steer; `hard` presses 0.12 s
        /// into each turn and lets go 0.08 s before the edge change. The mean speed after 2 s and the washouts.
        /// </summary>
        static (double mean, int washed) linked(bool hard)
        {
            var r = new Rider(new PlaneGround(15), null);
            r.Surface.Groomed = 1; r.Reset(0, 0, 0); r.Vy = 15;
            int washed = 0; r.WashedOut += _ => washed++;
            var inp = input();
            double side = -1, t = 0, sum = 0;
            int n = 0;
            for (int i = 0; i < 12 * 120; i++)
            {
                double phase = t % 0.4;
                if (phase < DT) side = -side;
                inp.Steer = t < 0.35 ? 0.5 * side : side; inp.Squat = hard && phase > 0.12 && phase < 0.32;
                r.Update(DT, inp); t += DT;
                if (t > 2) { sum += r.Speed; n++; }
            }
            return (sum / n, washed);
        }

        [Test]
        public void LinkedHardCarves()
        {
            var ln = linked(false); var lh = linked(true);
            TestContext.WriteLine($"linked turns on a 15 deg groomer from 15 m/s for 12 s: normal {f(ln.mean, 1)} m/s mean, hard carves {f(lh.mean, 1)} m/s mean, {lh.washed} washouts");
            check("linked committed hard carves never wash out", lh.washed == 0, $"{lh.washed} washouts");
            check("and hold a lower speed than the same turns steered normally", lh.mean < ln.mean, $"{f(lh.mean, 1)} vs {f(ln.mean, 1)} m/s");
        }
    }
}
