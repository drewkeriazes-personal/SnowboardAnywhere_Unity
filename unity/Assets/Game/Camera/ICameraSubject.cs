using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.Cameras
{
    /// <summary>
    /// What <see cref="ChaseCamera"/> reads of the ride, without UnityEngine: <see cref="ICameraTarget"/> with the eye as
    /// a <see cref="Float3"/>. <see cref="CameraRig"/> wraps its target in one; the dotnet tests implement it directly.
    /// </summary>
    public interface ICameraSubject
    {
        /// <summary>the sim rider; the camera poses it for drawing around its frame</summary>
        Rider Rider { get; }
        bool Tuck { get; }
        bool OnLift { get; }
        bool LiftAirborne { get; }
        /// <summary>the posed head in Unity space, or false with no rider rig</summary>
        bool Eye(out Float3 eye);
        /// <summary>the drawn snow (pack metres), NaN where the pack has none</summary>
        double GroundHeight(double x, double y);
        double BumpAt(double x, double y);
        /// <summary>the rider view's bump absorb if current at (x, y): smoothed height, its rate, the field's weight</summary>
        bool Absorb(double x, double y, out double z, out double vz, out double weight);
        /// <summary>
        /// <paramref name="v"/> turned <paramref name="degrees"/> about +y: Quaternion.AngleAxis(degrees, Vector3.up) * v in
        /// the game. AngleAxis is native and takes its sine and cosine from the platform's C runtime, which System.Math
        /// does not match bit for bit, so the free-look orbit asks the host instead of copying it.
        /// </summary>
        Float3 TurnAboutUp(float degrees, Float3 v);
    }
}
