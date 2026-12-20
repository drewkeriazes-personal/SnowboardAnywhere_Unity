using System;

namespace SnowboardAnywhere.Game.World
{
    /// <summary>
    /// FEAT-429 (U-40): the one place pack metres meet Unity space. Pack: x east, y north, z up, double, (0, 0) at the
    /// pack centre (the point MapPacker projects from). Unity: x east, y up, z north, float, relative to <see cref="Origin"/>.
    /// Every axis swap and every heading or pitch conversion goes through here; nothing else writes (x, z, y).
    /// With the origin at the pack centre a float holds about 1 to 2 mm out to 8 to 16 km (plan, "Terrain and trees"),
    /// so the origin stays at the pack centre; a floating origin would make it state the shell owns and moves.
    /// </summary>
    public static partial class WorldFrame
    {
        /// <summary>the pack point (metres) at Unity (0, 0, 0)</summary>
        public static readonly (double x, double y, double z) Origin = (0, 0, 0);

        /// <summary>a pack point (metres) to Unity, as <see cref="Float3"/>; the same casts as ToUnity</summary>
        public static Float3 Point(double x, double y, double z) =>
            new Float3((float)(x - Origin.x), (float)(z - Origin.z), (float)(y - Origin.y));

        /// <summary>a Unity point back to pack metres</summary>
        public static (double x, double y, double z) ToPack(Float3 p) => (p.X + Origin.x, p.Z + Origin.y, p.Y + Origin.z);

        /// <summary>a sim heading (radians, 0 north, clockwise) to a Unity yaw in degrees about +y</summary>
        public static float Yaw(double headingRad) => (float)(headingRad * 180 / Math.PI);
    }
}
