using System;
using NUnit.Framework;

namespace SnowboardAnywhere.Sim.Tests
{
    /// <summary>What the TS plane checks (game/tools/carvecheck.mjs, brakecheck.mjs) share: riders on exact planes, the input, the frame step.</summary>
    static class Plane
    {
        public const double D = Math.PI / 180;
        public const double DT = 1.0 / 120;

        public static Input input() => new Input();
        public static double wrap(double a) => Math.Atan2(Math.Sin(a), Math.Cos(a));
        /// <summary>wrapped, in degrees</summary>
        public static double angle(double a) => wrap(a) / D;

        /// <summary>carvecheck's start: `v` m/s along `dir` (radians from +y, clockwise) on a groomed `deg` slope</summary>
        public static Rider carveStart(double deg, double v, double dir = 0, Discipline disc = Discipline.Board)
        {
            var r = new Rider(new PlaneGround(deg), null) { Discipline = disc };
            r.Surface.Groomed = 1; // a groomer: no pack mask, so the surface stays as set
            r.Reset(0, 0, dir);
            r.Vx = Math.Sin(dir) * v; r.Vy = Math.Cos(dir) * v;
            r.Vz = -Math.Tan(deg * D) * r.Vy * Math.Cos(dir);
            return r;
        }

        /// <summary>brakecheck's start: `v` m/s along `dir` on a `deg` slope (no groomer)</summary>
        public static Rider brakeStart(double deg, double v, double dir = 0, Discipline disc = Discipline.Board)
        {
            var r = new Rider(new PlaneGround(deg), null) { Discipline = disc };
            r.Reset(0, 0, dir);
            r.Vx = Math.Sin(dir) * v; r.Vy = Math.Cos(dir) * v;
            r.Vz = -Math.Tan(deg * D) * r.Vy; // on the surface, or the first step reads it as a launch
            return r;
        }

        /// <summary>the TS check's line: printed (no colon after an empty detail), then asserted</summary>
        public static void check(string label, bool ok, string detail)
        {
            TestContext.WriteLine($"{(ok ? "ok  " : "FAIL")} {label}{(detail != "" ? ": " + detail : "")}");
            Assert.That(ok, label + ": " + detail);
        }

        public static string f(double v, int digits = 2) => double.IsNaN(v) ? "NaN" : v.ToString("F" + digits, System.Globalization.CultureInfo.InvariantCulture);
    }
}
