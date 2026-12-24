using System;
using System.Globalization;

namespace SnowboardAnywhere.Game.UI
{
    /// <summary>How a press moves a row's value: the settings screen and the pause menu each keep TS's own rule.</summary>
    public enum StepRule
    {
        /// <summary>
        /// Settings' left / right: stops at the ends; a value off the list goes to the end the step points at; a toggle
        /// turns on going right and off going left; a slider moves one step
        /// </summary>
        Adjust,
        /// <summary>
        /// The pause menu's left / right: stops at the ends; a value off the list counts as before the first; a
        /// toggle flips
        /// </summary>
        Nudge,
        /// <summary>A / Enter / click on either screen: past the last option comes round to the first; a toggle flips</summary>
        Cycle,
    }

    /// <summary>
    /// The value one press gives a settings row, shared by the settings screen and the pause menu's quick rows. Port of
    /// the stepping in game/src/ui/SettingsOverlay.ts (adjust, activate) and ui/PauseMenu.ts (cycle).
    /// </summary>
    public static class RowStep
    {
        /// <summary>
        /// The row's value in <paramref name="src"/> moved <paramref name="d"/> (-1 or 1) by <paramref name="rule"/>;
        /// false when the press changes nothing (an end, a row that is off or has no value or options, a slider already there). A
        /// toggle under <see cref="StepRule.Adjust"/> always gives a value, as TS sets it even when it is already so.
        /// </summary>
        public static bool TryStep(Row r, Settings src, int d, StepRule rule, out object next)
        {
            next = null;
            if (!r.valued || r.off?.Invoke(src) != null) return false;
            object v = r.get(src);
            if (r.kind == RowKind.toggle)
            {
                next = rule == StepRule.Adjust ? d > 0 : !(v is bool on && on);
                return true;
            }
            if (r.opts != null)
            {
                var opts = r.opts(src);
                int n = opts.Length;
                if (n == 0) return false;
                int i = SettingsRows.IndexOf(opts, v);
                int j = rule == StepRule.Cycle ? ((i + d) % n + n) % n
                    : rule == StepRule.Adjust && i < 0 ? (d > 0 ? 0 : n - 1)
                    : Math.Max(0, Math.Min(n - 1, i + d));
                if (j == i) return false;
                next = opts[j].v;
                return true;
            }
            if (r.kind == RowKind.slider && rule == StepRule.Adjust)
            {
                double moved = Math.Max(r.min, Math.Min(r.max, (v is double x ? x : 0) + d * r.step));
                double f = Fixed(Math.Round(moved / r.step, MidpointRounding.AwayFromZero) * r.step);
                if (SettingsRows.Str(f) == SettingsRows.Str(v)) return false;
                next = f;
                return true;
            }
            return false;
        }

        /// <summary>A dragged slider's raw value on the row's step, to 4 places</summary>
        public static double Snap(Row r, double raw) => Math.Round(Math.Round(raw / r.step) * r.step, 4);

        /// <summary>JS Number(n.toFixed(4)): drops the float noise a step leaves</summary>
        static double Fixed(double n) => double.Parse(Units.F(n, 4), CultureInfo.InvariantCulture);
    }
}
