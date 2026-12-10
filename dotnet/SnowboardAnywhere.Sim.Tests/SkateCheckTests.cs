using System;
using NUnit.Framework;
using static SnowboardAnywhere.Sim.Tuning;
using static SnowboardAnywhere.Sim.Tests.Plane;

namespace SnowboardAnywhere.Sim.Tests
{
    /// <summary>
    /// Port of the TS skate check (game/tools/skatecheck.mjs, BUG-054): holding the skate key on exact planes, the
    /// unclip and clip-in, no skating fast or steep, one-footed inputs off, and standing still across the hill.
    /// </summary>
    public class SkateCheckTests
    {
        const double DOWN = 0, ACROSS = Math.PI / 2, UP = Math.PI;

        static Input skate(bool on = true) => new Input { skate = on };

        static Rider start(double deg, double heading, Discipline disc = Discipline.board)
        {
            var r = new Rider(new PlaneGround(deg), null) { discipline = disc };
            r.reset(0, 0, heading);
            for (int i = 0; i < 60; i++) r.update(DT, skate(false)); // settle onto the snow
            return r;
        }

        /// <summary>run `t` s with `inp`, calling `each(r, t)` after every step (the TS float loop)</summary>
        static void run(Rider r, double t, Input inp, Action<Rider, double> each = null)
        {
            for (double s = 0; s < t; s += DT) { r.update(DT, inp); each?.Invoke(r, s + DT); }
        }

        [Test]
        public void FromAStandstill()
        {
            foreach (double deg in new double[] { 0, 1, 3, 6, 9, 15, 19 })
                foreach (double h in new[] { ACROSS, DOWN, UP })
                {
                    if (deg == 0 && h != ACROSS) continue;
                    if (h == UP && deg > 9) continue; // pointed straight up a steeper pitch the board slides back however hard you push
                    var r = start(deg, h);
                    double x0 = r.x, y0 = r.y;
                    run(r, 3, skate());
                    double moved = DetMath.hypot(r.x - x0, r.y - y0);
                    bool climb = h == UP && deg > 3;
                    bool ok = climb ? moved > 0.3 && r.y < y0 : r.speed >= 2;
                    string name = h == DOWN ? "down the hill" : h == ACROSS ? "across the hill" : "up the hill";
                    check($"{deg} deg, {name}", ok, $"{f(r.speed)} m/s, moved {f(moved, 1)} m{(climb ? " up the hill" : "")}, {r.skate}");
                }
        }

        [Test]
        public void UnclipPushAndClipIn()
        {
            var r = start(0, ACROSS);
            double vUnclip = 0, onAt = double.NaN, accPlanted = 0, accSwing = 0, lastV = r.speed;
            run(r, 2, skate(), (q, t) =>
            {
                if (q.skate == SkateState.unclip) vUnclip = Math.Max(vUnclip, q.speed);
                if (q.skate == SkateState.on && double.IsNaN(onAt)) onAt = t;
                if (q.skate == SkateState.on && t > onAt + 0.05) { double dv = q.speed - lastV; if (q.skatePhase < 0.45) accPlanted += dv; else accSwing += dv; }
                lastV = q.speed;
            });
            check("unclips before pushing", vUnclip < 0.05 && Math.Abs(onAt - SKATE_UNCLIP) < 0.03, $"pushing from {f(onAt, 3)} s (SKATE_UNCLIP {SKATE_UNCLIP}), top speed while unclipping {f(vUnclip, 3)} m/s");
            check("the push comes from the planted boot", accPlanted > 1 && accSwing <= 0.01, $"{f(accPlanted)} m/s gained while planted, {f(accSwing, 3)} while the boot swings forward");
            double inAt = double.NaN;
            run(r, 1, skate(false), (q, t) => { if (q.skate == SkateState.none && double.IsNaN(inAt)) inAt = t; });
            check("letting go clips back in", inAt <= 0.5, $"clipped in after {f(inAt, 3)} s");

            // let go part way through the unclip, then press again part way through the clip-in
            var r2 = start(3, ACROSS);
            run(r2, 0.15, skate());
            double mid = r2.skateFoot, in2 = double.NaN;
            run(r2, 0.6, skate(false), (q, t) => { if (q.skate == SkateState.none && double.IsNaN(in2)) in2 = t; });
            check("letting go mid-unclip clips back in", in2 <= 0.5, $"foot {f(mid)} out, back in after {f(in2, 3)} s");
            run(r2, 2, skate());
            run(r2, 0.2, skate(false));
            var clipping = r2.skate;
            double foot = r2.skateFoot;
            run(r2, 0.05, skate());
            check("pressing again while clipping in unclips", clipping == SkateState.clip && r2.skate == SkateState.unclip && Math.Abs(r2.skateFoot - foot) < 0.2, $"{clipping} at foot {f(foot)}, then {r2.skate} at {f(r2.skateFoot)}");
        }

        [Test]
        public void FastOrSteepClipsIn()
        {
            var steep = start(SKATE_SLOPE + 5, ACROSS);
            var seen = SkateState.none;
            run(steep, 2, skate(), (q, _) => { if (q.skate != SkateState.none) seen = q.skate; });
            check("no skating steeper than SKATE_SLOPE", seen == SkateState.none, $"{SKATE_SLOPE + 5} deg: {seen}");
            var down = start(8, DOWN);
            double oneTop = 0, top = 0;
            bool clipped = false;
            run(down, 6, skate(), (q, _) => { top = Math.Max(top, q.speed); if (q.oneFooted) oneTop = Math.Max(oneTop, q.speed); if (q.skate == SkateState.clip) clipped = true; });
            check("picking up speed clips in", clipped && oneTop < SKATE_MAX + 0.8 && down.skate == SkateState.none, $"8 deg down the hill: top {f(top, 1)} m/s, one-footed up to {f(oneTop)} m/s (SKATE_MAX {SKATE_MAX}), ends {down.skate}");
        }

        [Test]
        public void OneFootedInputsOff()
        {
            var r = start(0, ACROSS);
            run(r, 1.5, skate());
            var inp = skate(); inp.jumpHeld = true; inp.tuck = true; inp.squat = true; inp.steer = 1;
            run(r, 0.3, inp);
            inp.jumpHeld = false; inp.jumpReleased = true;
            bool air = false;
            run(r, 0.5, inp, (q, _) => { if (!q.onGround) air = true; inp.jumpReleased = false; });
            check("one-footed: no jump, squat or hard carve", !air && r.jumpCharge == 0 && r.squat == 0 && r.hardCarve == 0 && r.skate == SkateState.on, $"air {air}, charge {f(r.jumpCharge)}, squat {f(r.squat)}, hard carve {f(r.hardCarve)}, {r.skate}");
            r.crash(1);
            r.update(DT, skate());
            check("a crash clips the foot back in", r.skate == SkateState.none, r.skate.ToString());
        }

        [Test]
        public void StandingStillHolds()
        {
            foreach (var (deg, fl, most) in new[] { (3.0, 0.0, 0.01), (6.0, 0.0, 0.01), (3.0, 1.0, 0.08), (6.0, 1.0, 0.3) })
            {
                var r = start(deg, ACROSS);
                r.fallLine = fl;
                double x0 = r.x, y0 = r.y;
                run(r, 3, skate(false));
                double moved = DetMath.hypot(r.x - x0, r.y - y0);
                check($"{deg} deg across, nothing pressed, fall line {(fl != 0 ? "Realistic" : "Off")}, holds as before", moved < most, $"moved {f(moved, 3)} m (at most {most})");
            }
        }

        [Test]
        public void SkisSkateWithNoUnclip()
        {
            var r = start(3, ACROSS, Discipline.ski);
            bool unclip = false;
            run(r, 3, skate(), (q, _) => { if (q.skate == SkateState.unclip || q.skate == SkateState.clip) unclip = true; });
            check("skis skate with no unclip", r.speed >= 2 && !unclip, $"{f(r.speed)} m/s");
        }
    }
}
