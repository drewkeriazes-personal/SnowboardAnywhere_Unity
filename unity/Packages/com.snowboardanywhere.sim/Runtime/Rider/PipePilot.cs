using System;

namespace SnowboardAnywhere.Sim
{
    /// <summary>
    /// The hands on a scripted run down a pipe, for the tests and the stills: down the middle into it, then one
    /// line carried wall to wall, the board only pointed back at it across the flat, and nothing steered at the top of a wall
    /// or in the air.
    /// </summary>
    public sealed class PipePilot
    {
        /// <summary>above the pipe: the heading back to its middle for each metre off it, to a most (rad)</summary>
        const double Middle = 0.05, MiddleMost = 0.3;
        /// <summary>the wall (degrees) he stops steering at, and the steer for each radian off the line</summary>
        const double HandsOff = 50, Pull = 2.5;

        readonly double _line;
        int _side = 1;

        /// <param name="line">the line to carry, degrees off straight down the pipe</param>
        public PipePilot(double line) { _line = line * Tuning.D2R; }

        /// <summary>the steer for this frame</summary>
        public double Steer(Rider r)
        {
            var p = r.Pipe.Shape;
            if (p == null)
            {
                if (r.Pipes == null || !r.OnGround) return 0;
                r.Pipes[0].Plan(r.X, r.Y, out _, out double off);
                double middle = r.Pipes[0].Heading - Math.Clamp(off * Middle, -MiddleMost, MiddleMost);
                return Math.Clamp(RiderMath.Wrap(middle - r.Heading) * Pull, -1, 1);
            }
            var here = p.At(r.Pipe.U);
            var f = p.FrameAt(here);
            double across = f.Across(r.Vx, r.Vy, r.Vz);
            if (Math.Abs(across) > 1) _side = Geom2D.Sign(across);
            if (Math.Abs(here.Wall) >= HandsOff * Tuning.D2R) return 0;
            return Math.Clamp(RiderMath.Wrap(_side * _line - f.FromDrawn(r.Heading)) * Pull, -1, 1);
        }
    }
}
