using System;

namespace SnowboardAnywhere.Sim
{
    // FEAT-053: what the snow is like under the board (sim/SnowConditions.ts; the full notes are there). Six kinds
    // share the ground, weights summing to 1, shifted by the weather and the time of day.

    public enum SnowKind { groomed, powder, chop, ice, slush, rock }
    public enum SnowDay { fresh, mid, spring }

    /// <summary>the day's conditions, set by the game from the settings and the weather</summary>
    public sealed class SnowWorld
    {
        /// <summary>local hour 0..24</summary>
        public double hour = 13;
        /// <summary>0..1 it is snowing now</summary>
        public double storm = 0;
        /// <summary>0..1 new snow lying</summary>
        public double newSnow = 0;
        public SnowDay day = SnowDay.mid;
        /// <summary>the mountain's elevation range (m), for where "high up" is</summary>
        public double zLow = 0, zHigh = 3000;
    }

    public sealed class SnowState
    {
        public double groomed = 1, powder, chop, ice, slush, rock;
        public SnowKind kind = SnowKind.groomed;
        /// <summary>loose snow depth (m) a board or boot sinks into</summary>
        public double depth = 0.02;
        public double grip = 1, drag0 = 0.07, drag1 = 0, turn = 1, jolt = 0, skidScrub = 1;
    }

    public static class SnowConditions
    {
        /// <summary>per-kind physics, in SnowKind order: grip, drag0 (m/s^2), drag1 (per m/s), turn, skid scrub, loose depth (m)</summary>
        static readonly double[][] K =
        {
            new[] { 1.0, 0.07, 0.000, 1.0, 1.0, 0.025 },
            new[] { 0.85, 0.15, 0.000, 0.7, 1.3, 0.3 },
            new[] { 0.9, 0.18, 0.003, 0.9, 1.1, 0.08 },
            new[] { 0.5, 0.04, 0.000, 1.0, 0.4, 0.004 },
            new[] { 0.9, 0.5, 0.01, 0.85, 1.2, 0.06 },
            new[] { 1.0, 0.2, 0.000, 1.0, 1.0, 0.008 },
        };
        const double JOLT_FROM = 0.3, JOLT_RANGE = 0.5;
        const double WORN_CHOP = 0.75;

        static double clamp01(double v) => v < 0 ? 0 : v > 1 ? 1 : v;

        /// <summary>The snow at a spot. `n` is the ground normal (pack frame: x east, y north, z up), `z` the elevation.</summary>
        public static SnowState snowAt(SurfaceInfo s, double[] n, double z, SnowWorld w, SnowState @out)
        {
            double hard = Math.Min(1, s.rock + s.scree);
            double groomedRaw = Math.Min(1, s.groomed) * (1 - hard);
            double off = Math.Max(0, 1 - Math.Min(1, s.groomed)) * (1 - hard);
            double trees = clamp01((s.canopy - 0.15) / 0.3);
            double fall = Js.hypot(n[0], n[1]);
            double shade = clamp01(0.5 + 0.5 * n[1] / Math.Max(0.2, fall));
            double steep = clamp01((fall - 0.25) / 0.4);
            double e = clamp01((z - w.zLow) / Math.Max(1, w.zHigh - w.zLow));
            double afternoon = clamp01((w.hour - 12) / 4);
            double morning = clamp01((9.5 - w.hour) / 2.5);
            double skiedDay = clamp01((w.hour - 8.5) / 6.5);
            double sunny = (1 - w.storm) * (1 - shade);
            double fresh = clamp01(w.newSnow + w.storm * 0.5);
            double warmth = (w.day == SnowDay.spring ? 0.55 + 0.45 * afternoon : w.day == SnowDay.mid ? 0.35 * afternoon : 0.15 * afternoon)
                * (0.35 + 0.65 * sunny) * (1 - 0.75 * e) * (1 - fresh) * (1 - morning);
            double slushShare = clamp01(warmth * 1.4 - 0.25);
            double refreeze = (w.day == SnowDay.spring ? 0.7 : w.day == SnowDay.mid ? 0.2 : 0.05) * morning;
            double scoured = e * e * (1 - trees) * (0.6 + 0.4 * steep) * (1 - 0.6 * shade) * (1 - 0.7 * groomedRaw);
            double iceShare = clamp01(Math.Max(refreeze, 0.8 * scoured) * (1 - fresh)) * (1 - slushShare);
            double keep = clamp01(0.15 + 0.25 * shade + 0.15 * e + 0.45 * trees + fresh);
            double tracked = (w.day == SnowDay.fresh ? 0.4 : w.day == SnowDay.mid ? 0.9 : 0.75) * (0.05 + 0.95 * skiedDay) * (1 - trees) * (1 - fresh) * (1 - w.storm);
            double worn = s.worn * (1 - 0.6 * fresh);
            double chopShare = Math.Max(clamp01(tracked * (1 - keep)), WORN_CHOP * worn);
            double groomPow = clamp01((w.newSnow - 0.3) / 0.7) * 0.6;

            double groomed = groomedRaw * (1 - groomPow);
            double powder = groomedRaw * groomPow + off * (1 - chopShare);
            double chop = off * chopShare;
            double snow = groomed + powder + chop;
            double ice = snow * iceShare, slush = (snow - ice) * slushShare;
            double left = snow > 0 ? (snow - ice - slush) / snow : 0;
            groomed *= left; powder *= left; chop *= left;
            double rock = hard;
            double total = groomed + powder + chop + ice + slush + rock;
            double f = total > 1e-6 ? 1 / total : 0;
            @out.groomed = groomed * f; @out.powder = powder * f; @out.chop = chop * f; @out.ice = ice * f; @out.slush = slush * f; @out.rock = rock * f;
            if (total <= 1e-6) { @out.groomed = 1; }

            double powDepth = 0.12 + 0.08 * shade + 0.1 * trees + 0.2 * fresh;
            SnowKind kind = SnowKind.groomed; double best = -1;
            double grip = 0, drag0 = 0, drag1 = 0, turn = 0, scrub = 0, depth = 0;
            Span<double> wk = stackalloc double[6];
            wk[0] = @out.groomed; wk[1] = @out.powder; wk[2] = @out.chop; wk[3] = @out.ice; wk[4] = @out.slush; wk[5] = @out.rock;
            for (int k = 0; k < 6; k++)
            {
                if (wk[k] > best) { best = wk[k]; kind = (SnowKind)k; }
                var p = K[k];
                grip += wk[k] * p[0]; drag0 += wk[k] * p[1]; drag1 += wk[k] * p[2]; turn += wk[k] * p[3]; scrub += wk[k] * p[4];
                depth += wk[k] * ((SnowKind)k == SnowKind.powder ? powDepth : p[5]);
            }
            double jolt = clamp01((@out.chop - JOLT_FROM) / JOLT_RANGE);
            @out.kind = kind; @out.grip = grip; @out.drag0 = drag0; @out.drag1 = drag1; @out.turn = turn; @out.jolt = jolt; @out.skidScrub = scrub; @out.depth = depth;
            return @out;
        }
    }

    /// <summary>FEAT-268: the tree-line part of terrain/Moguls.ts the rider reads (the rest of the mogul field is U-22)</summary>
    public static class Moguls
    {
        public const double LINE_STEEP_DEG = 25, LINE_FLAT_DEG = 15, LINE_FLAT_AMP = 0.3;

        public static double lineSteep(double slopeTan) => smoothstep(LINE_FLAT_DEG, LINE_STEEP_DEG, Math.Atan(Math.Abs(slopeTan)) * (180 / Math.PI));

        /// <summary>the share of a tree line's bump height left at this pitch, `line` its pattern weight (1 off the lines)</summary>
        public static double lineEase(double slopeTan, double line) => line > 0 ? 1 - line * (1 - LINE_FLAT_AMP) * (1 - lineSteep(slopeTan)) : 1;

        static double smoothstep(double e0, double e1, double x)
        {
            double t = Math.Min(1, Math.Max(0, (x - e0) / (e1 - e0)));
            return t * t * (3 - 2 * t);
        }
    }
}
