using System;

namespace SnowboardAnywhere.Sim
{
    // FEAT-165: the rider's input and state types (sim/rider/types.ts). Member names keep the TS names throughout the
    // sim, so a C# line reads against its TS line and the golden traces' field names map one to one.

    public sealed class Input
    {
        /// <summary>-1 left .. +1 right</summary>
        public double steer;
        public bool tuck, brake, jumpHeld, jumpReleased, grab;
        /// <summary>Left Ctrl held: deep squat (FEAT-111)</summary>
        public bool squat;
        /// <summary>hold to skate on the flat with the back foot out (FEAT-085)</summary>
        public bool skate;
        /// <summary>FEAT-112: -1 lean back (nose up, ollie) .. +1 lean forward (tail up, nollie)</summary>
        public double lean;
        /// <summary>FEAT-140: weight forward (+1) or back (-1) to balance a press</summary>
        public double balance;
    }

    public sealed class SurfaceInfo
    {
        public double rock, scree, groomed, canopy;
        /// <summary>FEAT-059: mogul amplitude under the rider, metres (0 off the bump fields)</summary>
        public double moguls;
        /// <summary>FEAT-159: 0..1 brush the board is riding through</summary>
        public double shrub;
        /// <summary>FEAT-333: 0..1 how worn the snow is by a tree line (packed, tracked)</summary>
        public double worn;
    }

    public enum Discipline { board, ski }
    /// <summary>FEAT-140: how a held press ends: let go (or left the snow), dropped flat, slammed or stalled</summary>
    public enum PressEnd { clean, flat, slam, stall }
    /// <summary>FEAT-140: Settings > Game > Press balance</summary>
    public enum PressMode { on, easy, hard, off }
    /// <summary>FEAT-311 / BUG-055: Real (lifelike) or Arcade (big air) pops</summary>
    public enum JumpMode { arcade, real }
    /// <summary>BUG-054: the back foot out to skate and back in</summary>
    public enum SkateState { none, unclip, on, clip }
    /// <summary>FEAT-067: binding transition in progress</summary>
    public enum StrapState { none, off, on }

    public static class RiderMath
    {
        /// <summary>wrap an angle to -PI..PI</summary>
        public static double wrap(double a) => Math.Atan2(Math.Sin(a), Math.Cos(a));
    }
}
