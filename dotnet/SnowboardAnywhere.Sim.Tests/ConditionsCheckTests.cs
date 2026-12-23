using System;
using System.Collections.Generic;
using NUnit.Framework;
using static SnowboardAnywhere.Sim.Tests.Plane;

namespace SnowboardAnywhere.Sim.Tests
{
    /// <summary>
    /// Port of the TS HUD conditions check (game/tools/conditionscheck.mjs, FEAT-221): each row of the tag table gives
    /// its text, the depth shows in 2 in (5 cm) steps, a mogul field names its size in front, at most two tags show, a
    /// state flipping every frame never changes the text before the 0.5 s hold, and the real rider on a groomer reads
    /// "Groomed" only. Same states and expected strings.
    /// </summary>
    public class ConditionsCheckTests
    {
        /// <summary>a groomed cruise at 15 m/s on a 20 degree run, then `f` changes what it needs</summary>
        static Rider rider(Action<Rider> f = null)
        {
            var r = new Rider(new PlaneGround(0), null) { Speed = 15, SlopeDeg = 20 };
            r.Surface.Groomed = 1;
            f?.Invoke(r);
            return r;
        }

        static void snow(Rider r, double groomed, SnowKind kind, double depth, double powder = 0, double chop = 0, double ice = 0, double slush = 0, double rock = 0, double grip = 1, double jolt = 0)
        {
            var s = r.Snow;
            s.groomed = groomed; s.powder = powder; s.chop = chop; s.ice = ice; s.slush = slush; s.rock = rock;
            s.kind = kind; s.depth = depth; s.grip = grip; s.jolt = jolt;
        }

        /// <summary>powder `d` m deep (all powder: grip 0.85, so no skitter)</summary>
        static Action<Rider> powder(double d) => r => { snow(r, 0, SnowKind.powder, d, powder: 1, grip: 0.85); r.Surface.Groomed = 0; };
        static readonly Action<Rider> ice = r => snow(r, 0.2, SnowKind.ice, 0.004, ice: 0.8, grip: 0.6);
        static Action<Rider> both(params Action<Rider>[] fs) => r => { foreach (var f in fs) f(r); };
        static Action<Rider> moguls(double amp, double deg) => r => { r.Surface.Moguls = amp; r.SlopeDeg = deg; };

        static void expect(string label, Rider r, string want, bool metric = false)
        {
            string got = Conditions.conditionsNow(r, metric);
            check(label, got == want, $"\"{got}\"{(got == want ? "" : $" (want \"{want}\")")}");
        }

        [Test]
        public void TagTable()
        {
            expect("groomed cruise", rider(), "Groomed");
            expect("rock", rider(r => snow(r, 0, SnowKind.rock, 0.008, rock: 1)), "Rock");

            expect("edge letting go", rider(r => r.Washout = 0.6), "Groomed · edge letting go");
            expect("nose sinking", rider(r => r.NoseSink = 0.4), "Groomed · nose sinking");
            expect("bogging down", rider(both(powder(0.41), r => r.Speed = 5)), "Powder 16 in · bogging down");
            expect("floating", rider(powder(0.36)), "Powder 14 in · floating");
            expect("between bogging and floating", rider(both(powder(0.36), r => r.Speed = 9)), "Powder 14 in");
            expect("edges skittering", rider(ice), "Ice · edges skittering");
            expect("bumpy (chop jolts)", rider(r => snow(r, 0.1, SnowKind.chop, 0.075, chop: 0.9, jolt: 0.75)), "Chop · bumpy");
            expect("bumpy (an afternoon groomer)", rider(r => r.Surface.Soft = 0.5), "Groomed · bumpy");
            expect("heavy and slow", rider(r => snow(r, 0.3, SnowKind.slush, 0.06, slush: 0.7, grip: 0.93)), "Slush · heavy and slow");
            expect("catchy", rider(r => r.CatchRisk = 0.8), "Groomed · catchy");
            expect("brushing shrubs", rider(r => r.Surface.Shrub = 0.3), "Groomed · brushing shrubs");
            expect("in the trees", rider(r => r.Surface.Canopy = 0.6), "Groomed · in the trees");
            expect("just under every threshold", rider(r => { r.Washout = 0.5; r.NoseSink = 0.3; r.CatchRisk = 0.5; r.Surface.Shrub = 0.2; r.Surface.Soft = 0.3; r.Surface.Canopy = 0.4; r.Snow.grip = 0.75; r.Snow.jolt = 0.3; }), "Groomed");

            // at most two tags, first match wins
            expect("two tags", rider(both(powder(0.41), r => { r.Speed = 3; r.NoseSink = 0.5; })), "Powder 16 in · bogging down, nose sinking");
            expect("three match, two shown", rider(r => { r.Washout = 0.7; r.NoseSink = 0.5; r.Surface.Canopy = 0.8; }), "Groomed · edge letting go, nose sinking");

            // depth: chop and slush only past 10 cm, 2 in / 5 cm steps, metric
            expect("deep chop shows its depth", rider(r => snow(r, 0, SnowKind.chop, 0.15, chop: 1, jolt: 1)), "Chop 6 in · bumpy");
            expect("powder in cm", rider(powder(0.36)), "Powder 35 cm · floating", true);
            expect("powder 2 in steps", rider(powder(0.39)), "Powder 16 in · floating");
            expect("powder 5 cm steps", rider(powder(0.39)), "Powder 40 cm · floating", true);

            // moguls: the size in front, feet in 0.5 ft steps (m in metric); the bumps alone add no "bumpy"
            double h = Conditions.mogulHeightAt(rider(moguls(1, 33)));
            expect("moguls on ice", rider(both(ice, moguls(1, 33))), $"Moguls {DetMath.round(h * 3.28084 * 2) / 2} ft · Ice · edges skittering");
            check("steep full field is head high", h > 1.2 && h < 1.5, $"{f(h)} m = {f(h * 3.28084, 1)} ft");
            expect("moguls metric", rider(moguls(1, 33)), $"Moguls {f(h, 1)} m · Groomed", true);
            expect("a weak field reads as snow", rider(moguls(0.29, 33)), "Groomed");
        }

        [Test]
        public void Hold()
        {
            var C = new Conditions();
            Rider g = rider(), p = rider(powder(0.36));
            double t = 100;
            check("first call shows at once", C.conditionsText(g, false, t) == "Groomed", C.conditionsText(g, false, t));
            bool changed = false;
            for (int i = 1; i <= 120; i++) { t += 1.0 / 60; if (C.conditionsText(i % 2 != 0 ? p : g, false, t) != "Groomed") changed = true; }
            check("a state flipping every frame never changes the text", !changed, $"2 s of flipping groomed / powder, text {(changed ? "changed" : "held")}");
            double at = double.NaN;
            for (int i = 1; i <= 60; i++) { t += 1.0 / 60; if (C.conditionsText(p, false, t) != "Groomed" && double.IsNaN(at)) at = i / 60.0; }
            check("a steady change shows after 0.5 s", at >= Conditions.HOLD && at < Conditions.HOLD + 0.05, $"after {f(at, 3)} s");
            t += 1;
            check("a gap in the calls shows the snow at once", C.conditionsText(g, false, t) == "Groomed", C.conditionsText(g, false, t));
            bool cruise = true;
            for (int i = 0; i < 600; i++) { t += 1.0 / 60; if (C.conditionsText(g, false, t) != "Groomed") cruise = false; }
            check("a groomed cruise reads Groomed only", cruise, "10 s");
            // the bump size eases instead of following each bump face
            C.reset();
            Rider mog(double deg) => rider(moguls(1, deg));
            string first = C.conditionsText(mog(30), false, t);
            var sizes = new List<string>();
            for (int i = 1; i <= 240; i++) { t += 1.0 / 60; string s = C.conditionsText(mog(i % 20 < 10 ? 24 : 36), false, t); if (!sizes.Contains(s)) sizes.Add(s); }
            check("bump size holds over bump faces", sizes.Count <= 2, $"{first} then {string.Join(" | ", sizes)}");
        }

        [TestCase("straight", 0.0)]
        [TestCase("linked turns", 0.6)]
        public void RealRiderOnAGroomer(string label, double amt)
        {
            double tn = Math.Tan(15 * D);
            var r = new Rider(new PlaneGround(15), null);
            r.Surface.Groomed = 1;
            r.Reset(0, 0, 0);
            r.Vy = 12; r.Vz = -tn * 12;
            var inp = input();
            var seen = new HashSet<string>();
            for (int i = 0; i < 1200; i++)
            {
                double s = i / 120.0;
                inp.Steer = amt == 0 ? 0 : Math.Floor(s / 1.5) % 2 != 0 ? amt : -amt;
                r.Update(1.0 / 120, inp);
                if (i > 120 && r.OnGround) seen.Add(Conditions.conditionsNow(r, false));
            }
            check($"real rider, groomer, {label}", seen.Count == 1 && seen.Contains("Groomed"), $"{string.Join(" | ", seen)} (at {f(r.Speed, 1)} m/s)");
        }
    }
}
