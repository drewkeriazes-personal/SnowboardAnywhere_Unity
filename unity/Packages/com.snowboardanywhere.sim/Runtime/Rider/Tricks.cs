using System;
using System.Globalization;
using static SnowboardAnywhere.Sim.Tuning;

namespace SnowboardAnywhere.Sim
{
    /// <summary>FEAT-110 / FEAT-139 trick names and the landing (sim/rider/Tricks.ts)</summary>
    public static class Tricks
    {
        static readonly string[] COUNT = { "", "", "Double ", "Triple ", "Quad " };
        static readonly double[] N = new double[3];

        /// <summary>"Backflip", "Double front flip", "Front flip 180", "Rodeo 540" (a backflip with a spin of 360 or more)</summary>
        public static string trickName(double flip, double spin, int rotations)
        {
            string n = COUNT[Math.Min(rotations, 4)];
            double turns = Math.Floor(Math.Abs(spin) / Math.PI + 0.5) * 180;
            string @base = flip < 0 ? (turns >= 360 ? "rodeo" : "backflip") : "front flip";
            string s = n + @base + (turns >= 180 ? " " + turns.ToString(CultureInfo.InvariantCulture) : "");
            return char.ToUpperInvariant(s[0]) + s.Substring(1);
        }

        /// <summary>FEAT-139: a spin with no flip ("Frontside 180", "Backside 360"), or "" under a half turn</summary>
        public static string spinName(double spin, double toe)
        {
            double turns = Math.Floor(Math.Abs(spin) / Math.PI + 0.5) * 180;
            return turns < 180 ? "" : (spin * toe < 0 ? "Frontside" : "Backside") + " " + turns.ToString(CultureInfo.InvariantCulture);
        }

        /// <summary>FEAT-139: "Switch backside 180": a trick taken off riding switch</summary>
        public static string switchName(string name, bool sw)
            => sw && name.Length > 0 ? "Switch " + char.ToLowerInvariant(name[0]) + name.Substring(1) : name;

        /// <summary>Touch down from the air: the landing is judged clean, a wobble or a crash (FEAT-110), and a trick reported.</summary>
        public static void land(Rider r, double ground, Input input)
        {
            var n = Collision.groundNormalAt(r, r.x, r.y, r.z, N); // BUG-141: landing on a rock's dome
            r.z = ground;
            r.onGround = true;
            var rb = Collision.rockBumpAt(r, r.x, r.y);
            r.rockOn = (rb != null ? rb.b : 0) > 0;
            // impact normal to the surface: remove it (inelastic), keep tangential
            double vn = r.vx * n[0] + r.vy * n[1] + r.vz * n[2];
            r.vx -= vn * n[0]; r.vy -= vn * n[1]; r.vz -= vn * n[2];
            double impact = Math.Max(0, -vn);
            double hx = Math.Sin(r.heading), hy = Math.Cos(r.heading);
            double spd = Geom2D.Length(r.vx, r.vy);
            double align = spd > 0.5 ? Math.Abs((r.vx * hx + r.vy * hy) / spd) : 1;
            double spinOff = Math.Abs(((r.spin % (Math.PI * 2)) + Math.PI * 3) % (Math.PI * 2) - Math.PI);
            double flipOff = Math.Abs(((r.flip % (Math.PI * 2)) + Math.PI * 3) % (Math.PI * 2) - Math.PI);
            int flipped = (int)Math.Floor(Math.Abs(r.flip) / (Math.PI * 2) + 0.5);
            bool sketchy = flipOff > FLIP_CLEAN && flipOff <= FLIP_CRASH;
            bool clean = (align > 0.6 || spinOff < 0.6) && flipOff <= FLIP_CLEAN;
            bool slam = impact > 16 || (!clean && !sketchy && impact > 8 && !input.grab) || flipOff > FLIP_CRASH;
            if (slam) r.crash(1.3);
            else
            {
                double penalty = (clean ? 0.08 : sketchy ? 0.3 : 0.5) + impact * (clean ? 0.012 : 0.03);
                r.vx *= Math.Max(0, 1 - penalty); r.vy *= Math.Max(0, 1 - penalty);
            }
            r.landingShock = Math.Min(1, impact / 12);
            if (sketchy) r.landingShock = Math.Max(r.landingShock, 0.6); // a wobble
            if (r.crashed <= 0)
            {
                string name = flipped > 0 ? trickName(r.flip, r.spin, flipped) : clean && r.discipline == Discipline.board ? spinName(r.spin, r.toeSign) : "";
                if (name.Length > 0) r.onTrick?.Invoke(switchName(name, r.@switch));
                r.landTrick = name.Length > 0 ? switchName(name, r.@switch) : ""; r.landStep = r.steps;
            }
            // FEAT-139: landed with the board backwards: ride away switch
            if (r.discipline == Discipline.board && spd > 0.5 && r.vx * hx + r.vy * hy < 0) r.turnRound();
            if (!clean) r.heading = Math.Atan2(r.vx, r.vy); // the board snaps to the direction of travel
            r.spin = 0; r.flip = 0; r.flipRate = 0; r.tuckDir = 0;
            r.airTime = 0;
        }
    }
}
