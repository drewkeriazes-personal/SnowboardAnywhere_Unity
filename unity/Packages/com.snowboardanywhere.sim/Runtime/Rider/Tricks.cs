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
        /// <summary>a soaked landing sinks deep from this hard to that (m/s into the snow); under it his knees stay quiet</summary>
        const double DeepFrom = 4, DeepTo = 10;
        /// <summary>the least turn in the air (rad) that is a 180 off a rail he left with the board turned</summary>
        const double HalfOff = 160 * D2R;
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
            int flipped = (int)Math.Floor(Math.Abs(r.Flip) / (Math.PI * 2) + 0.5);
            var tune = r.LandTune;
            bool hill = tune.On && !pipe.HasValue;
            double off = LandingAim.Off(r);
            bool slides = Math.Abs(off) <= LandingAim.SlidesTo;
            var v = LandingJudge.Judge(new Touchdown
            {
                Impact = impact, Align = align, Off = off, Spin = r.Spin, Flip = r.Flip, Air = r.AirTime,
                Absorb = r.Absorb, Bumps = Jumps.Bumps(r), Grab = input.Grab, Pipe = pipe.HasValue, CleanShare = pipe?.Cost ?? 1,
                // tipped off a rail: what that costs is settled here, where the board meets the snow
                TipOff = r.Rail.TipOff, OffRail = r.Rail.Crooked,
                Popped = r.PoppedKicker,
                Kicker = r.OffKicker && r.AirTune.Drop > 0 ? LandTune.Drop(impact) / r.AirTune.Drop : 0,
            }, tune);
            // what he turned on the rail is the rail's trick: only a half turn made in the air is a spin off it
            double spin = r.Rail.Crooked && Math.Abs(r.Spin) < HalfOff ? 0 : r.Spin;
            r.Rail.TipOff = r.Rail.Rate = 0; r.Rail.KeySide = 1; r.Rail.Asked = r.Rail.Crooked = false; r.Rail.Halves = 0;
            r.OffKicker = r.PoppedKicker = false;
            bool clean = v.Quality == LandingQuality.Clean;
            r.RaiseLanded(new Landing(r.AirTime, Math.Abs(r.Spin) / D2R, Math.Abs(r.Flip) / D2R, input.Grab, v.Quality,
                impact, Math.Acos(Math.Min(1, align)) / D2R, v.Fault));
            if (v.Catches) EdgeModel.Trip(r, Geom2D.Sign(r.Vx * hy - r.Vy * hx));
            else if (v.Quality == LandingQuality.Crash)
                r.Crash(1.3, CrashLoss, v.Fault == LandingFault.Rail ? FallReason.TipOff : FallReason.Crash);
            else { r.Vx *= Math.Max(0, 1 - v.Cost); r.Vy *= Math.Max(0, 1 - v.Cost); }
            r.LandingShock = Math.Min(1, impact / 12);
            r.LandingSoak = 0;
            if (hill)
            {
                r.LandingShock *= 1 - LandingJudge.SoakShare * r.Absorb;
                r.LandingSoak = r.Absorb * Math.Max(0, Math.Min(1, (impact - DeepFrom) / (DeepTo - DeepFrom)));
            }
            if (v.Wobbles) r.LandingShock = Math.Max(r.LandingShock, 0.6);
            if (r.Crashed <= 0)
            {
                // in Realistic a spin he slides out of is still that spin; further across he never made it
                string name = flipped > 0 ? TrickName(r.Flip, r.Spin, flipped)
                    : (clean || hill && slides) && r.Discipline == Discipline.Board ? SpinName(spin, r.ToeSign) : "";
                if (name.Length > 0) r.RaiseTrickLanded(SwitchName(name, r.Switch));
                r.LandTrick = name.Length > 0 ? SwitchName(name, r.Switch) : ""; r.LandStep = r.Steps;
                EdgeModel.OpenSettle(r, pipe.HasValue);
            }
            // FEAT-139: landed with the board backwards: ride away switch
            bool back = pipe.HasValue ? pipe.Value.Along < 0 : spd > 0.5 && r.Vx * hx + r.Vy * hy < 0;
            if (r.Discipline == Discipline.Board && back) r.TurnRound();
            if (v.Catches) r.CatchSide = r.CrashSide; // turned round with him
            if (v.Snaps) r.Heading = Math.Atan2(r.Vx, r.Vy); // the board snaps to the direction of travel
            r.Spin = 0; r.SpinCharge = 0; r.Flip = 0; r.FlipRate = 0; r.TuckDir = 0;
            r.AirTime = 0;
            return v.Quality;
        }
    }
}
