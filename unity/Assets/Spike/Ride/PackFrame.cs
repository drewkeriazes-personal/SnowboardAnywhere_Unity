using UnityEngine;

namespace SnowboardAnywhere.Spike.Ride
{
    /// <summary>
    /// Pack metres (x east, y north, z up; the sim's doubles) to Unity (x east, y up, z north; float). Pack (0, 0) is the
    /// pack's centre, the origin MapPacker projects from, so floats hold about half a millimetre anywhere in an 8 km pack.
    /// U-40 sets the frame for good (floating origin or not).
    /// </summary>
    public static class PackFrame
    {
        public static Vector3 ToUnity(double x, double y, double z) => new Vector3((float)x, (float)z, (float)y);

        /// <summary>a pack-frame direction (a normal) to Unity</summary>
        public static Vector3 Dir(double[] v) => new Vector3((float)v[0], (float)v[2], (float)v[1]);

        /// <summary>a sim heading (0 north, clockwise, radians) to a Unity yaw in degrees (rotation about +y)</summary>
        public static float Yaw(double heading) => (float)(heading * 180 / System.Math.PI);
    }
}
