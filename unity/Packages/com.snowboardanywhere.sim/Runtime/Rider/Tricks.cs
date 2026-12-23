using System;
using System.Globalization;
using static SnowboardAnywhere.Sim.Tuning;

namespace SnowboardAnywhere.Sim
{
    /// <summary>FEAT-110 / FEAT-139 trick names and the landing (sim/rider/Tricks.ts)</summary>
    public static class Tricks
    {
        /// <summary>the share of the speed a clean landing costs, and what each m/s into the snow adds</summary>
        internal const double CleanCost = 0.08, CleanCostPerImpact = 0.012;
        /// <summary>
        /// a landing is clean with the board this far along its travel (the cosine), or having spun no more than this off whole
        /// turns (rad)
        /// </summary>
        internal const double CleanAlong = 0.6, CleanSpin = 0.6;
        /// <summary>into the snow this fast (m/s), any landing is a slam</summary>
        internal const double SlamImpact = 16;
        static readonly string[] CountPrefix = { "", "", "Double ", "Triple ", "Quad " };
        static readonly double[] N = new double[3];

        /// <summary>"Backflip", "Double front flip", "Front flip 180", "Rodeo 540" (a backflip with a spin of 360 or more)</summary>
        public static string TrickName(double flip, double spin, int rotations)
        {
            string n = CountPrefix[Math.Min(rotations, 4)];
            double turns = Math.Floor(Math.Abs(spin) / Math.PI + 0.5) * 180;
            string @base = flip < 0 ? (turns >= 360 ? "rodeo" : "backflip") : "front flip";
            string s = n + @base + (turns >= 180 ? " " + turns.ToString(CultureInfo.InvariantCulture) : "");
            return char.ToUpperInvariant(s[0]) + s.Substring(1);
        }

        /// <summary>
        /// FEAT-139: a spin with no flip ("Frontside 180", "Backside 360"), or "" under a half turn. One that ends `across` the
        /// travel, into a slide, goes by the odd quarter turns: none for the first, then 270, 450.
        /// </summary>
        public static string SpinName(double spin, double toe, bool across = false)
        {
            double half = Math.Abs(spin) / Math.PI, turns = across ? Math.Floor(half) * 180 + 90 : Math.Floor(half + 0.5) * 180;
            return turns < 180 ? "" : (spin * toe < 0 ? "Frontside" : "Backside") + " " + turns.ToString(CultureInfo.InvariantCulture);
        }

        /// <summary>FEAT-139: "Switch backside 180": a trick taken off riding switch</summary>
        public static string SwitchName(string name, bool sw)
            => sw && name.Length > 0 ? "Switch " + char.ToLowerInvariant(name[0]) + name.Substring(1) : name;

        /// <summary>how far a turn is off whole turns (rad)</summary>
        internal static double OffWhole(double turned) => Math.Abs(((turned % (Math.PI * 2)) + Math.PI * 3) % (Math.PI * 2) - Math.PI);

        /// <summary>Touch down from the air: the landing is judged clean, a wobble or a crash (FEAT-110), and a trick reported.</summary>
        public static void Land(Rider r, double ground, Input input)
        {
            var n = Collision.GroundNormalAt(r, r.X, r.Y, r.Z, N); // BUG-141: landing on a rock's dome
            r.Z = ground;
            r.OnGround = true;
            r.EndLatePop();
            var rb = Collision.RockBumpAt(r, r.X, r.Y);
            r.RockOn = (rb != null ? rb.B : 0) > 0;
            Touch(r, n, input);
        }

        /// <summary>
        /// The board meets the snow of normal `n`: the speed into it goes, the landing is judged and paid for, and the air's turns
        /// are over. `pipe` is what a map cannot say about one on a pipe's wall.
        /// </summary>
        internal static LandingQuality Touch(Rider r, double[] n, Input input, PipeTouch? pipe = null)
        {
            // impact normal to the surface: remove it (inelastic), keep tangential
            double vn = r.Vx * n[0] + r.Vy * n[1] + r.Vz * n[2];
            r.Vx -= vn * n[0]; r.Vy -= vn * n[1]; r.Vz -= vn * n[2];
            double impact = Math.Max(0, -vn) * (pipe?.Hard ?? 1);
            double hx = Math.Sin(r.Heading), hy = Math.Cos(r.Heading);
            double spd = Geom2D.Length(r.Vx, r.Vy);
            double align = pipe.HasValue ? Math.Abs(pipe.Value.Along) : spd > 0.5 ? Math.Abs((r.Vx * hx + r.Vy * hy) / spd) : 1;
            // in a pipe the board's own angle is known, so having spun little excuses nothing
            double spinOff = pipe.HasValue ? Math.PI : OffWhole(r.Spin);
            double flipOff = OffWhole(r.Flip);
            int flipped = (int)Math.Floor(Math.Abs(r.Flip) / (Math.PI * 2) + 0.5);
            // tipped off a rail: what that costs is settled here, where the board meets the snow
            double tipOff = r.Rail.TipOff;
            r.Rail.TipOff = 0; r.Rail.KeySide = 1; r.Rail.Asked = false;
            // off a kicker the drop itself costs, as far as it would be onto the flat
            double drop = r.OffKicker && r.AirTune.Drop > 0 ? impact * impact / (2 * G) / r.AirTune.Drop : 0;
            r.OffKicker = false;
            bool sketchy = flipOff > FlipClean && flipOff <= FlipCrash || tipOff >= Grind.SketchyAt;
            bool clean = (align > CleanAlong || spinOff < CleanSpin) && flipOff <= FlipClean && !sketchy;
            bool slam = impact > SlamImpact || (!clean && !sketchy && impact > 8 && !input.Grab) || flipOff > FlipCrash
                || tipOff >= Grind.FallAt || drop >= 1;
            if (drop >= 0.5) { clean = false; sketchy = true; }
            // neither clean nor a slam: a wobble or an off-line touchdown, both ridden away with a speed penalty
            var quality = slam ? LandingQuality.Crash : clean ? LandingQuality.Clean : LandingQuality.Sketchy;
            r.RaiseLanded(new Landing(r.AirTime, Math.Abs(r.Spin) / D2R, Math.Abs(r.Flip) / D2R, input.Grab, quality,
                impact, Math.Acos(Math.Min(1, align)) / D2R));
            if (slam) r.Crash(1.3, CrashLoss, tipOff >= Grind.FallAt ? FallReason.TipOff : FallReason.Crash);
            else
            {
                double penalty = (clean ? CleanCost * (pipe?.Cost ?? 1) : sketchy ? 0.3 : 0.5)
                    + impact * (clean ? CleanCostPerImpact : 0.03);
                r.Vx *= Math.Max(0, 1 - penalty); r.Vy *= Math.Max(0, 1 - penalty);
            }
            r.LandingShock = Math.Min(1, impact / 12);
            if (sketchy) r.LandingShock = Math.Max(r.LandingShock, 0.6); // a wobble
            if (r.Crashed <= 0)
            {
                string name = flipped > 0 ? TrickName(r.Flip, r.Spin, flipped) : clean && r.Discipline == Discipline.Board ? SpinName(r.Spin, r.ToeSign) : "";
                if (name.Length > 0) r.RaiseTrickLanded(SwitchName(name, r.Switch));
                r.LandTrick = name.Length > 0 ? SwitchName(name, r.Switch) : ""; r.LandStep = r.Steps;
                EdgeModel.OpenSettle(r, pipe.HasValue);
            }
            // FEAT-139: landed with the board backwards: ride away switch
            bool back = pipe.HasValue ? pipe.Value.Along < 0 : spd > 0.5 && r.Vx * hx + r.Vy * hy < 0;
            if (r.Discipline == Discipline.Board && back) r.TurnRound();
            if (!clean) r.Heading = Math.Atan2(r.Vx, r.Vy); // the board snaps to the direction of travel
            r.Spin = 0; r.SpinCharge = 0; r.Flip = 0; r.FlipRate = 0; r.TuckDir = 0;
            r.AirTime = 0;
            return quality;
        }
    }
}
