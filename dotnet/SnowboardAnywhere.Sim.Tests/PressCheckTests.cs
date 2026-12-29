using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using static SnowboardAnywhere.Sim.Tests.Plane;

namespace SnowboardAnywhere.Sim.Tests
{
    /// <summary>
    /// Port of the TS press balance check (game/tools/presscheck.mjs, FEAT-140, FEAT-152) on exact planes: Off holds the
    /// press as long as the key; On, with no correction it is lost within a few seconds (a slam off the loaded end or a
    /// drop flat), and W / S played like a person holds it longer; speed and bumps make it harder, Easy easier; slow
    /// over-presses stall; ollies and short hops; a quick player never loses one; landing into a press from a trick; and
    /// nose and tail presses in deep powder. Same rides, seeds and pass criteria.
    /// </summary>
    public class PressCheckTests
    {
        const double S = 1.0 / 60;

        /// <summary>a plane falling away to -y at `deg`, optionally with moguls (amplitude m, wavelength m); groomed or off-piste</summary>
        static RideGround ground(double deg, double mogul = 0, double wave = 6, double groomed = 1)
        {
            double SL = Math.Tan(deg * Math.PI / 180), k = 2 * Math.PI / wave;
            var g = RideGround.Central((x, y) => SL * y + mogul * Math.Sin(k * x) * Math.Sin(k * y));
            g.mask = new double[] { 0, 0, groomed, 0 };
            // flagged as a mogul field, as the game does wherever it draws bumps (FEAT-059); unflagged, bumps this size
            // are lips to FEAT-277 and throw a stiff rider off every crest
            g.amp = (x, y) => mogul > 0 ? 1 : 0;
            return g;
        }

        static Input inp(double lean = 0, double balance = 0, double steer = 0, bool jumpHeld = false, bool jumpReleased = false) =>
            new Input { Lean = lean, Balance = balance, Steer = steer, JumpHeld = jumpHeld, JumpReleased = jumpReleased };

        static double median(IEnumerable<double> a) { var s = a.OrderBy(x => x).ToArray(); return s[s.Length / 2]; }

        /// <summary>a player: W / S toward the centre once the needle is past `band`, seen `delay` s late, let go near the centre</summary>
        static Func<Rider, double> player(double band, double delay)
        {
            var hist = new List<double>();
            double held = 0;
            return r =>
            {
                hist.Add(r.Pressing ? r.PressBalance : 0);
                double b = hist[(int)Math.Max(0, hist.Count - 1 - DetMath.round(delay * 60))];
                if (b > band) held = -1; else if (b < -band) held = 1; else if (Math.Abs(b) < 0.05) held = 0;
                return held;
            };
        }

        sealed class Report { public PressEnd how; public double d, t, dist; public string from; public override string ToString() => from != null ? $"{{how {how}, from {from}}}" : $"{{how {how}, d {d}, t {f(t)}, dist {f(dist)}}}"; }
        sealed class Run { public Rider r; public List<Report> reports; public Report end; public double t, startSpeed; }

        static readonly double[] SEEDS = Enumerable.Range(0, 41).Select(i => 101.0 + i * 104729).ToArray();

        /// <summary>Ride `pre` s down the plane, then hold a press (dir +1 nose, -1 tail) up to `max` s, with W / S from `ctl`.</summary>
        static Run press(double deg = 12, double mogul = 0, PressMode mode = PressMode.On, double dir = -1, double seed = 1, double pre = 3, double max = 30,
            Func<Rider, double> ctl = null, double speed = double.NaN, bool powder = false)
        {
            var r = new Rider(ground(deg, mogul, 6, powder ? 0 : 1), null) { PressMode = mode, JumpMode = JumpMode.Arcade };
            if (powder) { r.SnowWorld.newSnow = 1; r.SnowWorld.day = SnowDay.fresh; r.SnowWorld.hour = 10; r.SnowWorld.storm = 0; } // FEAT-152's powder day
            var reports = new List<Report>();
            r.PressEnded += p => reports.Add(new Report { how = p.How, d = p.Dir, t = p.Time, dist = p.Distance });
            r.Reset(0, 0, Math.PI, seed);
            void hold() { if (!double.IsNaN(speed)) { double s = DetMath.orElse(DetMath.hypot(r.Vx, r.Vy), 1); r.Vx *= speed / s; r.Vy *= speed / s; } }
            for (int k = 0; k < pre * 60; k++) { r.Update(S, inp()); hold(); }
            double startSpeed = r.Speed, tt = 0;
            Report end = null;
            for (int k = 0; k < max * 60; k++)
            {
                r.Update(S, inp(dir, ctl != null ? ctl(r) : 0));
                hold();
                tt += S;
                if (reports.Count > 0) { end = reports[0]; break; }
            }
            return new Run { r = r, reports = reports, end = end, t = tt, startSpeed = startSpeed };
        }

        static double[] times(Func<double, Run> run) => SEEDS.Select(seed => { var p = run(seed); return p.end != null ? p.end.t : 30; }).ToArray();

        [Test]
        public void OffHoldsAndNoCorrectionLoses()
        {
            var p = press(mode: PressMode.Off, max: 10);
            check("Press balance Off holds the press for 10 s", p.end == null && Math.Abs(p.r.Lean) > 0.95 && p.r.Crashed <= 0 && !p.r.Pressing, $"lean {f(p.r.Lean)}");

            var ends = SEEDS.Select(seed => press(seed: seed)).ToArray();
            var lost = ends.Where(e => e.end != null && e.end.t < 10).ToArray();
            var slams = ends.Where(e => e.end?.how == PressEnd.Slam).ToArray();
            var flats = ends.Where(e => e.end?.how == PressEnd.Flat).ToArray();
            check("with no correction the press is lost within 10 s", lost.Length == ends.Length, $"{lost.Length}/{ends.Length}, median {f(median(ends.Select(e => e.end?.t ?? 30)), 1)} s at {f(ends[0].startSpeed, 1)} m/s");
            check("losing it toward the loaded end slams, the other way drops flat", slams.Length > 5 && flats.Length > 5 && slams.All(e => e.r.Crashed > 0) && flats.All(e => e.r.Crashed <= 0), $"{slams.Length} slams, {flats.Length} flat");
            var flat = flats.FirstOrDefault();
            if (flat != null)
            {
                for (int k = 0; k < 60; k++) flat.r.Update(S, inp(-1));
                check("a dropped press stays flat while the key is still held", Math.Abs(flat.r.Lean) < 0.05 && !flat.r.Pressing, $"lean {f(flat.r.Lean)}");
                for (int k = 0; k < 6; k++) flat.r.Update(S, inp());
                for (int k = 0; k < 30; k++) flat.r.Update(S, inp(-1));
                check("let go and press again starts a new press", flat.r.Pressing && flat.r.Lean < -0.5, $"lean {f(flat.r.Lean)}");
            }
            check("the report carries the time and the distance", ends.All(e => e.end == null || (e.end.t >= 0.5 && e.end.dist > e.end.t * 3 && e.end.d == -1)), ends[0].end?.ToString());
        }

        [Test]
        public void PlayersSpeedBumpsAndEasy()
        {
            double T(Func<double, Run> run) => median(times(run));
            Func<Rider, double> sloppy = player(0.35, 0.3), careful = player(0.2, 0.18), fastC = player(0.2, 0.18), mogulC = player(0.2, 0.18);
            double none = T(s => press(seed: s, speed: 10));
            double sl = T(s => press(seed: s, speed: 10, ctl: sloppy));
            double ca = T(s => press(seed: s, speed: 10, ctl: careful));
            double fa = T(s => press(seed: s, speed: 20, ctl: fastC));
            double mo = T(s => press(seed: s, speed: 10, mogul: 0.5, ctl: mogulC));
            double ea = T(s => press(seed: s, speed: 10, mode: PressMode.Easy));
            TestContext.WriteLine($"median press (s): none {f(none, 1)}, sloppy {f(sl, 1)}, careful {f(ca, 1)}, fast {f(fa, 1)}, moguls {f(mo, 1)}, easy {f(ea, 1)}");
            check("a sloppy keyboard player holds a groomer press 4 to 10 s", sl >= 4 && sl <= 10, f(sl, 1));
            check("a careful player holds it longer than a sloppy one", ca > sl * 1.2, $"{f(ca, 1)} vs {f(sl, 1)}");
            check("faster is harder", fa < ca, $"{f(fa, 1)} at 20 m/s vs {f(ca, 1)} at 10");
            check("moguls are harder", mo < ca, $"{f(mo, 1)} vs {f(ca, 1)}");
            check("Easy lasts longer with no correction", ea > none * 1.5, $"{f(ea, 1)} vs {f(none, 1)}");
        }

        [Test]
        public void SlowOverPressStalls()
        {
            var stalls = SEEDS.Select(seed => press(seed: seed, speed: 2)).Where(p => p.end != null && (p.end.how == PressEnd.Stall || p.end.how == PressEnd.Slam)).ToArray();
            check("an over-press below 3 m/s stalls, no crash", stalls.Length > 5 && stalls.All(p => p.end.how == PressEnd.Stall && p.r.Crashed <= 0 && p.r.Speed < 1), $"{stalls.Length} over-presses: {string.Join("/", stalls.Select(p => p.end.how).Distinct())}");
        }

        [Test]
        public void OllieAndShortHop()
        {
            {
                var r = new Rider(ground(12), null);
                var reports = new List<Report>(); r.PressEnded += p => reports.Add(new Report { how = p.How, d = p.Dir, t = p.Time, dist = p.Distance });
                r.Reset(0, 0, Math.PI, 3);
                for (int k = 0; k < 180; k++) r.Update(S, inp());
                var ctl = player(0.15, 0.1);
                for (int k = 0; k < 60; k++) r.Update(S, inp(-1, ctl(r)));
                bool held = r.Pressing;
                for (int k = 0; k < 20; k++) r.Update(S, inp(-1, ctl(r), jumpHeld: true));
                r.Update(S, inp(-1, jumpReleased: true));
                check("an ollie out of a 1.3 s tail press reports it clean on takeoff", held && !r.OnGround && !r.Pressing && reports.Count == 1 && reports[0].how == PressEnd.Clean && reports[0].d == -1, string.Join(", ", reports));
            }
            {
                var r = new Rider(ground(12), null);
                var reports = new List<PressEnd>(); r.PressEnded += p => reports.Add(p.How);
                r.Reset(0, 0, Math.PI, 5);
                for (int k = 0; k < 180; k++) r.Update(S, inp());
                var ctl = player(0.15, 0.1);
                for (int k = 0; k < 40; k++) r.Update(S, inp(-1, ctl(r)));
                r.OnGround = false; r.Vz += 1.2; r.Z += 0.05; r.AirTime = 0; // bucked off a roller
                int air = 0;
                for (int k = 0; k < 60; k++) { r.Update(S, inp(-1, ctl(r))); if (!r.OnGround) air++; }
                check("the press rides through a short hop", air > 3 && air < 18 && r.Pressing && reports.Count == 0, $"{f(air / 60.0)} s of air, {(reports.Count > 0 ? string.Join("/", reports) : "no report")}");
            }
        }

        [Test]
        public void QuickPlayerNeverLoses()
        {
            // reads where the needle is and how fast it moves (a person watching it does both), no reaction delay
            Func<Rider, double> quick()
            {
                double prev = 0;
                return r => { double b = r.Pressing ? r.PressBalance : 0, v = (b - prev) * 60; prev = b; return Math.Max(-1, Math.Min(1, -(4 * b + 0.8 * v))); };
            }
            var ends = SEEDS.Take(15).Select(seed => press(seed: seed, mode: PressMode.Hard, speed: 20, mogul: 0.5, max: 60, ctl: quick()).end).ToArray();
            TestContext.WriteLine("quick on Hard: " + string.Join(", ", ends.Select(e => e != null ? $"{e.how} {f(e.t, 1)}" : "held")));
            var lost = ends.Where(e => e != null && e.how != PressEnd.Clean).ToArray();
            check("a quick player never loses a press on Hard at 20 m/s on moguls in 60 s (no time limit)", lost.Length == 0,
                lost.Length > 0 ? "lost " + string.Join(", ", lost.Select(e => $"{e.how} at {f(e.t, 1)} s")) : $"{ends.Count(e => e == null)} held 60 s, the rest bucked into the air");
        }

        [Test]
        public void LandIntoAPressFromATrick()
        {
            var r = new Rider(ground(12), null);
            var reports = new List<Report>(); r.PressEnded += p => reports.Add(new Report { how = p.How, from = p.From });
            var tricks = new List<string>(); r.TrickLanded += n => tricks.Add(n);
            r.Reset(0, 0, Math.PI, 9);
            for (int k = 0; k < 180; k++) r.Update(S, inp());
            r.OnGround = false; r.Vz = 9; r.Z += 0.1; r.AirTime = 0; r.Spin = 0; r.Flip = 0; r.FlipRate = 0;
            r.SpinCharge = 1; // wound up on the snow before the take-off
            for (int k = 0; k < 108; k++) r.Update(S, inp(1, steer: 1)); // a 360 with the nose press held
            int i = 0;
            while (!r.OnGround && i++ < 600) { var down = inp(1); down.Squat = true; r.Update(S, down); } // a 4 m drop
            var ctl = player(0.15, 0.1);
            for (int j = 0; j < 90; j++) r.Update(S, inp(1, ctl(r)));
            double lean = r.Lean;
            for (int j = 0; j < 30; j++) r.Update(S, inp());
            check("holding the press key through a trick lands into the press, named after the trick", tricks.Count == 1 && lean > 0.5 && reports.Count == 1 && reports[0].from == tricks[0],
                $"trick {string.Join("/", tricks)}, lean on the snow {f(lean)}, {string.Join(", ", reports)}");
        }

        [Test]
        public void DeepPowder()
        {
            var probe = press(powder: true, mode: PressMode.Off, max: 0.5, speed: 4);
            double depth = probe.r.Snow.depth;
            check("the powder day off-piste is deep loose snow", probe.r.Snow.powder > 0.5 && depth >= 0.2, $"powder {f(probe.r.Snow.powder)}, {f(depth * 100, 0)} cm");
            // the nose dig at a held 3 m/s: forward digs it in, back lifts it out
            double dig(double lean) => press(powder: true, mode: PressMode.Off, dir: lean, max: 2, speed: 3).r.NoseSink;
            double dn = dig(1), df = dig(0), dt = dig(-1);
            check("slow in powder a nose press digs the nose in and a tail press lifts it out", dn > df * 1.3 && dt < df * 0.5, $"sink nose {f(dn)}, flat {f(df)}, tail {f(dt)}");
            // coasting 3 s from 3 m/s on a gentle pitch: the tail press keeps its speed, the nose press loses it
            double coast(double lean) { var p = press(powder: true, deg: 8, mode: PressMode.Off, dir: lean, max: 0.01, speed: 3); for (int k = 0; k < 180; k++) p.r.Update(S, inp(lean)); return p.r.Speed; }
            double vn = coast(1), vf = coast(0), vt = coast(-1);
            check("in powder a tail press keeps the speed and a nose press bleeds it", vt > vf && vn < vf - 0.3, $"after 3 s: nose {f(vn, 1)}, flat {f(vf, 1)}, tail {f(vt, 1)} m/s");
            // balance, no correction, held 6 m/s: a nose press is pulled toward its buried nose, a tail press is steadier
            double share(bool pow)
            {
                var e = SEEDS.Select(seed => press(seed: seed, speed: 6, dir: 1, powder: pow)).ToArray();
                return (double)e.Count(p => p.end != null && (p.end.how == PressEnd.Slam || p.end.how == PressEnd.Stall)) / e.Length;
            }
            double NG = share(false), NP = share(true);
            check("a nose press in powder goes over the nose more often", NP > NG + 0.15, $"over the nose {f(NP * 100, 0)}% in powder vs {f(NG * 100, 0)}% on the groomer");
            double T(double dir, bool pow) { var ctl = player(0.35, 0.3); return median(times(s => press(seed: s, dir: dir, speed: 6, powder: pow, ctl: ctl))); }
            double tG = T(-1, false), tP = T(-1, true), nG = T(1, false), nP = T(1, true);
            TestContext.WriteLine($"median press, sloppy player, 6 m/s (s): tail groomer {f(tG, 1)} powder {f(tP, 1)}; nose groomer {f(nG, 1)} powder {f(nP, 1)}");
            check("a tail press in powder lasts longer than on the groomer, a nose press shorter", tP > tG && nP < nG, $"tail {f(tG, 1)} -> {f(tP, 1)}, nose {f(nG, 1)} -> {f(nP, 1)}");
        }
    }
}
