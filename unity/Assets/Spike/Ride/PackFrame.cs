using SnowboardAnywhere.Game.World;
using UnityEngine;

namespace SnowboardAnywhere.Spike.Ride
{
    /// <summary>The spike ride's names for <see cref="WorldFrame"/> (U-40), which holds the pack-to-Unity flip; new code calls WorldFrame.</summary>
    public static class PackFrame
    {
        public static Vector3 ToUnity(double x, double y, double z) => WorldFrame.ToUnity(x, y, z);

        /// <summary>a pack-frame direction (a normal) to Unity</summary>
        public static Vector3 Dir(double[] v) => WorldFrame.Dir(v);

        /// <summary>a sim heading (0 north, clockwise, radians) to a Unity yaw in degrees (rotation about +y)</summary>
        public static float Yaw(double heading) => WorldFrame.Yaw(heading);
    }
}
