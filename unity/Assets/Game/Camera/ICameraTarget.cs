using SnowboardAnywhere.Sim;
using UnityEngine;

namespace SnowboardAnywhere.Game.Cameras
{
    /// <summary>
    /// FEAT-448 (U-59): what the cameras read of the ride, so they do not depend on the driver that steps it (U-29's
    /// Game/Ride implements it; Harness/SimRide does for the camera checks). The rig reads <see cref="Rider"/> at the render
    /// pose: it calls applyRenderPose before and restoreSimPose after its own update, as TS RideFrame.cameras does, so the
    /// driver must not hold the render pose applied across LateUpdate.
    /// </summary>
    public interface ICameraTarget
    {
        /// <summary>the sim rider: position, heading, velocity, on-ground, on-foot, the ground normal, landing shock, edge, snow</summary>
        Rider Rider { get; }
        /// <summary>this frame's tuck input (the cameras drop and the FOV opens a little in a tuck)</summary>
        bool Tuck { get; }
        /// <summary>riding a lift (TS RideFrame onLift): the chase cameras sit behind the seat, first person looks freely</summary>
        bool OnLift { get; }
        /// <summary>the lift ride is in the air (chair or gondola, TS liftRide.airborneRide); a surface lift keeps the chase rig</summary>
        bool LiftAirborne { get; }
        /// <summary>the posed head, Unity world, at the render pose (TS RiderView.eye); false with no rider rig (first person then sits a fixed helmet height over the board)</summary>
        bool Eye(out Vector3 eye);
        /// <summary>the snow surface as drawn (pack metres; TS Pack.groundHeight: moguls, trench and wells in) that the cameras keep above</summary>
        double GroundHeight(double x, double y);
        /// <summary>the mogul bump at (x, y) in metres (TS Pack.bumpAt); 0 with no moguls</summary>
        double BumpAt(double x, double y);
        /// <summary>
        /// The rider view's bump absorb (TS world/BumpAbsorb.ts) if it is current at (x, y): the smoothed ground height (pack
        /// metres), its rate and the mogul field weight 0..1. False when there is none (no moguls).
        /// </summary>
        bool Absorb(double x, double y, out double z, out double vz, out double weight);
    }
}
