using System;
using UnityEngine;

namespace SnowboardAnywhere.Game.World
{
    /// <summary>
    /// FEAT-429 (U-40): the one place pack metres meet Unity space. Pack: x east, y north, z up, double, (0, 0) at the
    /// pack centre (the point MapPacker projects from). Unity: x east, y up, z north, float, relative to <see cref="Origin"/>.
    /// Every axis swap and every heading or pitch conversion goes through here; nothing else writes (x, z, y).
    /// With the origin at the pack centre a float holds about 1 to 2 mm out to 8 to 16 km (plan, "Terrain and trees"),
    /// so the origin stays put for now; a floating origin later moves it with <see cref="SetOrigin"/>.
    /// </summary>
    public static class WorldFrame
    {
        /// <summary>the pack point (metres) at Unity (0, 0, 0)</summary>
        public static (double x, double y, double z) Origin { get; private set; }

        /// <summary>raised after the origin moves, with the old and the new origin; whatever holds Unity positions re-places itself</summary>
        public static event Action<(double x, double y, double z), (double x, double y, double z)> OriginMoved;

        public static void SetOrigin(double x, double y, double z)
        {
            var old = Origin;
            Origin = (x, y, z);
            if (old != Origin) OriginMoved?.Invoke(old, Origin);
        }

        /// <summary>a pack point (metres) to Unity</summary>
        public static Vector3 ToUnity(double x, double y, double z) =>
            new Vector3((float)(x - Origin.x), (float)(z - Origin.z), (float)(y - Origin.y));

        /// <summary>a Unity point back to pack metres</summary>
        public static (double x, double y, double z) ToPack(Vector3 p) => (p.x + Origin.x, p.z + Origin.y, p.y + Origin.z);

        /// <summary>a pack direction (a normal, a velocity) to Unity; no origin</summary>
        public static Vector3 Dir(double x, double y, double z) => new Vector3((float)x, (float)z, (float)y);

        public static Vector3 Dir(double[] v) => Dir(v[0], v[1], v[2]);

        public static (double x, double y, double z) DirToPack(Vector3 d) => (d.x, d.z, d.y);

        /// <summary>
        /// A view direction: heading clockwise from pack north and pitch up, both in degrees (the TS eye camera's and
        /// spot.json's convention). Unity's yaw about +y is clockwise seen from above and its x rotation tips the view down,
        /// so this is Euler(-pitch, heading, 0); the same Y then X order as the TS Euler(pitch, -yaw, 0, 'YXZ').
        /// </summary>
        public static Quaternion View(double headingDeg, double pitchDeg) => Quaternion.Euler((float)-pitchDeg, (float)headingDeg, 0);

        /// <summary>a sim heading (radians, 0 north, clockwise) to a Unity yaw in degrees about +y</summary>
        public static float Yaw(double headingRad) => (float)(headingRad * 180 / Math.PI);

        /// <summary>the heading (degrees clockwise from north, 0 to 360), pitch (degrees up) and roll (degrees) of a Unity rotation</summary>
        public static (double heading, double pitch, double roll) HeadingPitchRoll(Quaternion q)
        {
            var (fx, fy, fz) = DirToPack(q * Vector3.forward);
            var (_, _, rz) = DirToPack(q * Vector3.right);
            double h = Math.Atan2(fx, fy) * 180 / Math.PI;
            double pitch = Math.Asin(Math.Max(-1, Math.Min(1, fz))) * 180 / Math.PI;
            // roll: how far the camera's right vector tips out of the horizontal, positive right side down
            double roll = Math.Asin(Math.Max(-1, Math.Min(1, -rz))) * 180 / Math.PI;
            return ((h % 360 + 360) % 360, pitch, roll);
        }
    }
}
