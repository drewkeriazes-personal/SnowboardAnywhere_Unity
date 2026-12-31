using System;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.App
{
    /// <summary>
    /// The ride session as the modes see it: the rider, the lift ride and the teleport. The game passes its
    /// <c>RideSession</c>; the dotnet tests pass a rider on flat ground, so no pack is read.
    /// </summary>
    interface IRide
    {
        Rider Rider { get; }
        /// <summary>the last frame carried the rider on a lift</summary>
        bool OnLift { get; }
        /// <summary>the lift ride on the scene's lifts, or null with none</summary>
        LiftRide Lift { get; }
        /// <summary>the rider at (x, y) facing <paramref name="heading"/>, at rest, off any lift</summary>
        void Place(double x, double y, double heading, bool groomed);
        /// <summary>a frame the rider takes no steps: not on a lift this frame; <see cref="Stepped"/> goes on</summary>
        void Hold(double dt);
        /// <summary>called on a step (a catch): the rider takes no more of this frame's steps</summary>
        void Halt();
        /// <summary>after each fixed 1/120 s step of the ride (RideSteps)</summary>
        event Action Stepped;
        /// <summary>how far the frame is past its last step, as a share of a step, for drawing between the last two</summary>
        double Alpha { get; }
    }
}
