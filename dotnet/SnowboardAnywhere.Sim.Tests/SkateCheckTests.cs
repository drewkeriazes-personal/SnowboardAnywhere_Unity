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

        static Input skate(bool on = true) => new Input { Skate = on };

        static Rider start(double deg, double heading, Discipline disc = Discipline.Board)
        {
            var r = new Rider(new PlaneGround(deg), null) { Discipline = disc };
            r.Reset(0, 0, heading);
            for (int i = 0; i < 60; i++) r.Update(DT, skate(false)); // settle onto the snow
            return r;
        }

        /// <summary>run `t` s with `inp`, calling `each(r, t)` after every step (the TS float loop)</summary>
        static void run(Rider r, double t, Input inp, Action<Rider, double> each = null)
        {
            for (double s = 0; s < t; s += DT) { r.Update(DT, inp); each?.Invoke(r, s + DT); }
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
                    double x0 = r.X, y0 = r.Y;
                    run(r, 3, skate());
                    double moved = DetMath.hypot(r.X - x0, r.Y - y0);
                    bool climb = h == UP && deg > 3;
                    bool ok = climb ? moved > 0.3 && r.Y < y0 : r.Speed >= 2;
                    string name = h == DOWN ? "down the hill" : h == ACROSS ? "across the hill" : "up the hill";
                    check($"{deg} deg, {name}", ok, $"{f(r.Speed)} m/s, moved {f(moved, 1)} m{(climb ? " up the hill" : "")}, {r.Skate}");
                }
        }

        [Test]
        public void UnclipPushAndClipIn()
        {
            var r = start(0, ACROSS);
            double vUnclip = 0, onAt = double.NaN, accPlanted = 0, accSwing = 0, lastV = r.Speed;
            run(r, 2, skate(), (q, t) =>
            {
                if (q.Skate == SkateState.Unclip) vUnclip = Math.Max(vUnclip, q.Speed);
                if (q.Skate == SkateState.On && double.IsNaN(onAt)) onAt = t;
                if (q.Skate == SkateState.On && t > onAt + 0.05) { double dv = q.Speed - lastV; if (q.SkatePhase < 0.45) accPlanted += dv; else accSwing += dv; }
                lastV = q.Speed;
            });
            check("unclips before pushing", vUnclip < 0.05 && Math.Abs(onAt - SkateUnclip) < 0.03, $"pushing from {f(onAt, 3)} s (SKATE_UNCLIP {SkateUnclip}), top speed while unclipping {f(vUnclip, 3)} m/s");
            check("the push comes from the planted boot", accPlanted > 1 && accSwing <= 0.01, $"{f(accPlanted)} m/s gained while planted, {f(accSwing, 3)} while the boot swings forward");
            double inAt = double.NaN;
            run(r, 1, skate(false), (q, t) => { if (q.Skate == SkateState.None && double.IsNaN(inAt)) inAt = t; });
            check("letting go clips back in", inAt <= 0.5, $"clipped in after {f(inAt, 3)} s");

            // let go part way through the unclip, then press again part way through the clip-in
            var r2 = start(3, ACROSS);
            run(r2, 0.15, skate());
            double mid = r2.SkateFoot, in2 = double.NaN;
            run(r2, 0.6, skate(false), (q, t) => { if (q.Skate == SkateState.None && double.IsNaN(in2)) in2 = t; });
            check("letting go mid-unclip clips back in", in2 <= 0.5, $"foot {f(mid)} out, back in after {f(in2, 3)} s");
            run(r2, 2, skate());
            run(r2, 0.2, skate(false));
            var clipping = r2.Skate;
            double foot = r2.SkateFoot;
            run(r2, 0.05, skate());
            check("pressing again while clipping in unclips", clipping == SkateState.Clip && r2.Skate == SkateState.Unclip && Math.Abs(r2.SkateFoot - foot) < 0.2, $"{clipping} at foot {f(foot)}, then {r2.Skate} at {f(r2.SkateFoot)}");
        }

        [Test]
        public void FastOrSteepClipsIn()
        {
            var steep = start(SkateSlope + 5, ACROSS);
            var seen = SkateState.None;
            run(steep, 2, skate(), (q, _) => { if (q.Skate != SkateState.None) seen = q.Skate; });
            check("no skating steeper than SKATE_SLOPE", seen == SkateState.None, $"{SkateSlope + 5} deg: {seen}");
            var down = start(8, DOWN);
            double oneTop = 0, top = 0;
            bool clipped = false;
            run(down, 6, skate(), (q, _) => { top = Math.Max(top, q.Speed); if (q.OneFooted) oneTop = Math.Max(oneTop, q.Speed); if (q.Skate == SkateState.Clip) clipped = true; });
            check("picking up speed clips in", clipped && oneTop < SkateMax + 0.8 && down.Skate == SkateState.None, $"8 deg down the hill: top {f(top, 1)} m/s, one-footed up to {f(oneTop)} m/s (SKATE_MAX {SkateMax}), ends {down.Skate}");
        }

        [Test]
        public void OneFootedInputsOff()
        {
            var r = start(0, ACROSS);
            run(r, 1.5, skate());
            var inp = skate(); inp.JumpHeld = true; inp.Tuck = true; inp.Squat = true; inp.Steer = 1;
            run(r, 0.3, inp);
            inp.JumpHeld = false; inp.JumpReleased = true;
            bool air = false;
            run(r, 0.5, inp, (q, _) => { if (!q.OnGround) air = true; inp.JumpReleased = false; });
            check("one-footed: no jump, squat or hard carve", !air && r.JumpCharge == 0 && r.Squat == 0 && r.HardCarve == 0 && r.Skate == SkateState.On, $"air {air}, charge {f(r.JumpCharge)}, squat {f(r.Squat)}, hard carve {f(r.HardCarve)}, {r.Skate}");
            r.Crash(1);
            r.Update(DT, skate());
            check("a crash clips the foot back in", r.Skate == SkateState.None, r.Skate.ToString());
        }

        [Test]
        public void StandingStillHolds()
        {
            foreach (var (deg, fl, most) in new[] { (3.0, 0.0, 0.01), (6.0, 0.0, 0.01), (3.0, 1.0, 0.08), (6.0, 1.0, 0.3) })
            {
                var r = start(deg, ACROSS);
                r.FallLine = fl;
                double x0 = r.X, y0 = r.Y;
                run(r, 3, skate(false));
                double moved = DetMath.hypot(r.X - x0, r.Y - y0);
                check($"{deg} deg across, nothing pressed, fall line {(fl != 0 ? "Realistic" : "Off")}, holds as before", moved < most, $"moved {f(moved, 3)} m (at most {most})");
            }
        }

        [Test]
        public void SkisSkateWithNoUnclip()
        {
            var r = start(3, ACROSS, Discipline.Ski);
            bool unclip = false;
            run(r, 3, skate(), (q, _) => { if (q.Skate == SkateState.Unclip || q.Skate == SkateState.Clip) unclip = true; });
            check("skis skate with no unclip", r.Speed >= 2 && !unclip, $"{f(r.Speed)} m/s");
        }
    }
}
