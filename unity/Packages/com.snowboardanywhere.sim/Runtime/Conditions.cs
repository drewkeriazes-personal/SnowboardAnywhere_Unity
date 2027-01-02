using System;
using System.Collections.Generic;
using System.Globalization;

namespace SnowboardAnywhere.Sim
{
    /// <summary>
    /// FEAT-221: what the snow is doing to you, in plain words, for the HUD's first line (ui/Conditions.ts): the snow
    /// kind (with its depth when it is loose and deep), the mogul size on a bump field, and at most two tags from numbers
    /// the rider already has ("Powder 14 in · floating", "Moguls 4 ft · Ice · edges skittering"). No new physics. The
    /// TS module keeps one hold in module state; here the HUD owns a Conditions instance.
    /// </summary>
    public sealed class Conditions
    {
        /// <summary>mogul field strength from which the readout names the bumps</summary>
        public const double MOGUL_SHOW = 0.3;
        /// <summary>chop and slush show their depth past this much loose snow (m); powder always does</summary>
        const double DEPTH_SHOW = 0.1;
        /// <summary>new text has to hold this long (s) before it replaces what is shown</summary>
        public const double HOLD = 0.5;
        /// <summary>smoothing time (s) on the bump size: the slope swings over each bump face</summary>
        const double MOGUL_TAU = 1.5;

        readonly bool _namesSnow;
        /// <summary><paramref name="namesSnow"/> false: the bumps and the tags alone, for a readout that names the snow itself</summary>
        public Conditions(bool namesSnow = true) => _namesSnow = namesSnow;

        /// <summary>the tags in order, first match wins, at most two shown</summary>
        static readonly (string tag, Func<Rider, bool> when)[] TAGS =
        {
            ("edge letting go", r => r.Washout > 0.5),
            ("bogging down", r => r.Snow.powder > 0.5 && r.Speed < 0.6 * Tuning.PlaneSpeed),
            ("nose sinking", r => r.NoseSink > 0.3),
            ("floating", r => r.Snow.powder > 0.5 && r.Speed >= Tuning.PlaneSpeed),
            ("edges skittering", r => r.Snow.grip < 0.75),
            // a bump field already reads "Moguls 4 ft" in front, so the bumps from moguls go without saying
            ("bumpy", r => r.Snow.jolt > 0.3 || r.Surface.Soft > 0.3),
            ("heavy and slow", r => r.Snow.slush > 0.5),
            ("catchy", r => r.CatchRisk > 0.5),
            ("brushing shrubs", r => r.Surface.Shrub > 0.2),
            ("in the trees", r => r.Surface.Canopy > 0.4),
        };

        /// <summary>the tags that apply, at most two</summary>
        public static List<string> conditionTags(Rider r)
        {
            var @out = new List<string>();
            foreach (var (tag, when) in TAGS)
                if (when(r)) { @out.Add(tag); if (@out.Count == 2) break; }
            return @out;
        }

        /// <summary>the bump height (m) of the field under the rider at this slope</summary>
        public static double mogulHeightAt(Rider r) => Math.Min(1, r.Surface.Moguls) * Moguls.mogulSize(Math.Tan(r.SlopeDeg * Math.PI / 180));

        /// <summary>TS snowLabel</summary>
        public static string snowLabel(SnowKind k)
        {
            string s = k.ToString();
            return char.ToUpperInvariant(s[0]) + s.Substring(1);
        }

        /// <summary>the readout for one instant, no hold; `mogulM` the bump height to name (m), NaN for mogulHeightAt</summary>
        public static string conditionsNow(Rider r, bool metric, double mogulM = double.NaN, bool namesSnow = true)
        {
            if (double.IsNaN(mogulM)) mogulM = mogulHeightAt(r);
            var parts = new List<string>();
            var inv = CultureInfo.InvariantCulture;
            if (r.Surface.Moguls >= MOGUL_SHOW)
                parts.Add("Moguls " + (metric
                    ? (Math.Floor(mogulM * 10 + 0.5) / 10).ToString("F1", inv) + " m"
                    : (Math.Floor(mogulM * 3.28084 * 2 + 0.5) / 2).ToString(inv) + " ft"));
            var k = r.Snow.kind;
            double d = r.Snow.depth;
            string snow = snowLabel(k);
            if (k == SnowKind.powder || ((k == SnowKind.chop || k == SnowKind.slush) && d > DEPTH_SHOW))
            {
                // inches in 2 in steps, cm in 5 cm steps
                double n = metric ? Math.Floor(d * 100 / 5 + 0.5) * 5 : Math.Floor(d * 39.3701 / 2 + 0.5) * 2;
                if (n > 0) snow += " " + n.ToString(inv) + (metric ? " cm" : " in");
            }
            if (namesSnow) parts.Add(snow);
            var tags = conditionTags(r);
            if (tags.Count > 0) parts.Add(string.Join(", ", tags));
            return string.Join(" · ", parts);
        }

        // the one hold: what is shown, the text waiting to replace it and since when, the smoothed bump size
        string shown = "", pending = "";
        double pendingSince, last = double.NegativeInfinity, mogulM;

        /// <summary>forget what was shown: the next call shows its text at once (tests, a new session)</summary>
        public void reset() { shown = ""; pending = ""; pendingSince = 0; last = double.NegativeInfinity; mogulM = 0; }

        /// <summary>
        /// The HUD's conditions text. A change only shows once the new text has held for HOLD seconds, so a state that
        /// flips every frame never flickers. `now` is in seconds. A gap in the calls (the line hidden in the air or on
        /// foot) starts over and shows the snow at once.
        /// </summary>
        public string conditionsText(Rider r, bool metric, double now)
        {
            double dt = now - last;
            bool fresh = !(dt >= 0 && dt < 0.25);
            last = now;
            double target = mogulHeightAt(r);
            mogulM = fresh || r.Surface.Moguls < MOGUL_SHOW ? target : mogulM + (target - mogulM) * (1 - Math.Exp(-dt / MOGUL_TAU));
            string text = conditionsNow(r, metric, mogulM, _namesSnow);
            if (fresh || shown == "") { shown = text; pending = ""; return shown; }
            if (text == shown) { pending = ""; return shown; }
            if (text != pending) { pending = text; pendingSince = now; return shown; }
            if (now - pendingSince >= HOLD) { shown = text; pending = ""; }
            return shown;
        }
    }
}
