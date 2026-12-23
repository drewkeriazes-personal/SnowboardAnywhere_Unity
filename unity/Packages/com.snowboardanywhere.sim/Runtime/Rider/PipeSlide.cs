using System;
using static SnowboardAnywhere.Sim.Tuning;

namespace SnowboardAnywhere.Sim
{
    /// <summary>
    /// A crashed body in a halfpipe. The hill's slide (<see cref="Crash.CrashStep"/>) keeps the speed over the map, so up a wall it
    /// would gain speed; here the body slides on the pipe's sheet and falls through its air at its true speed. It keeps nothing
    /// between steps: the pipe is looked up under the body. Unity-only.
    /// </summary>
    static class PipeSlide
    {
        /// <summary>a body this far off the snow is in the air (m)</summary>
        const double Off = 0.6;
        /// <summary>and one that starts its fall over this is falling already (m): hit in the air, not put on the snow under him</summary>
        const double OffAtFirst = 0.05;

        /// <summary>One crashed step, the friction and the fall; false when the body is in no pipe and the hill's slide has it.</summary>
        public static bool Step(Rider r, double dt, bool first)
        {
            var p = PipeRide.Around(r, out double u, out double over);
            if (p == null) return false;
            if (over > (first ? OffAtFirst : Off)) r.CrashAir = true;
            if (r.CrashAir) Fall(r, p, dt);
            else Slide(r, p, u, dt, first);
            return true;
        }

        static void Fall(Rider r, PipeShape p, double dt)
        {
            r.Vz -= G * dt;
            r.X += r.Vx * dt; r.Y += r.Vy * dt; r.Z += r.Vz * dt;
            // out of the pipe the hill's step finds its snow
            if (PipeRide.Around(r, out double u, out double over) != p || over > 0) return;
            var c = p.At(u);
            var f = p.FrameAt(c);
            double into = Math.Max(0, -(r.Vx * f.Nx + r.Vy * f.Ny + r.Vz * f.Nz)), keep = Math.Max(0, 1 - CrashLandDrag * into);
            double across = f.Across(r.Vx, r.Vy, r.Vz) * keep, down = f.Down(r.Vx, r.Vy, r.Vz) * keep;
            p.Section(r.X, r.Y, r.Z, out double s, out _, out _);
            p.Point(s, c.Across, c.Height, out r.X, out r.Y, out r.Z);
            f.Velocity(across, down, out r.Vx, out r.Vy, out r.Vz);
            r.CrashAir = false;
        }

        static void Slide(Rider r, PipeShape p, double u, double dt, bool first)
        {
            PipeRide.Surface(r, p);
            var c = p.At(u);
            var f = p.FrameAt(c);
            if (first) r.Vz = f.Climb(r.Vx, r.Vy); // the crash cut the speed over the map only
            double across = f.Across(r.Vx, r.Vy, r.Vz), down = f.Down(r.Vx, r.Vy, r.Vz);
            double weight = Math.Max(0, p.CosPitch * Math.Cos(c.Wall) + c.Curve * across * across / G);
            double ax = -G * p.CosPitch * Math.Sin(p.At(u + across * dt / 2).Wall), ay = G * p.SinPitch;
            double wide = across + ax * dt, on = down + ay * dt, speed = Geom2D.Length(wide, on);
            double keep = speed > 1e-6 ? Math.Max(0, speed - Crash.Slowing(r, weight, speed) * dt) / speed : 0;
            wide *= keep; on *= keep;
            p.Section(r.X, r.Y, r.Z, out double s, out _, out _);
            s += (down + on) / 2 * dt; u += (across + wide) / 2 * dt;
            if (Math.Abs(u) > p.LipU) { u = Geom2D.Sign(u) * p.LipU; r.CrashAir = true; } // out over the lip as he was sliding
            c = p.At(u);
            p.Point(s, c.Across, c.Height, out r.X, out r.Y, out r.Z);
            p.FrameAt(c).Velocity(wide, on, out r.Vx, out r.Vy, out r.Vz);
        }
    }
}
