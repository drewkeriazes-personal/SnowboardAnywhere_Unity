using System;

namespace SnowboardAnywhere.Sim
{
    /// <summary>
    /// The snow at one place on a pipe as three unit vectors (pack axes): down the pipe, across it up the right wall, and the
    /// normal. A yaw on the sheet is clockwise from down the pipe.
    /// </summary>
    public readonly struct PipeFrame
    {
        readonly double _dx, _dy, _dz, _ax, _ay, _az;
        public readonly double Nx, Ny, Nz;

        public PipeFrame(double sinHeading, double cosHeading, double sinPitch, double cosPitch, double wall)
        {
            double s = Math.Sin(wall), c = Math.Cos(wall);
            _dx = cosPitch * sinHeading; _dy = cosPitch * cosHeading; _dz = -sinPitch;
            _ax = c * cosHeading + s * sinPitch * sinHeading; _ay = -c * sinHeading + s * sinPitch * cosHeading; _az = s * cosPitch;
            Nx = c * sinPitch * sinHeading - s * cosHeading; Ny = c * sinPitch * cosHeading + s * sinHeading; Nz = c * cosPitch;
        }

        /// <summary>a velocity's part down the pipe, and its part across</summary>
        public double Down(double x, double y, double z) => x * _dx + y * _dy + z * _dz;
        public double Across(double x, double y, double z) => x * _ax + y * _ay + z * _az;

        /// <summary>the pack velocity of `across` and `down` on the sheet</summary>
        public void Velocity(double across, double down, out double x, out double y, out double z)
        {
            x = across * _ax + down * _dx; y = across * _ay + down * _dy; z = across * _az + down * _dz;
        }

        /// <summary>the climb that keeps a velocity over the map on the snow here</summary>
        public double Climb(double vx, double vy) => -(vx * Nx + vy * Ny) / Nz;

        // A yaw means two things on a wall. The rider is drawn by projecting it square onto the snow; the snow and the air
        // compare it with the travel over the map, seen from straight above. Both are one to one short of vertical.

        /// <summary>the sheet yaw of a yaw as the rider is drawn</summary>
        public double FromDrawn(double yaw) => OnSheet(yaw, 0);

        /// <summary>the sheet yaw of a yaw over the map</summary>
        public double FromMap(double yaw) => OnSheet(yaw, Climb(Math.Sin(yaw), Math.Cos(yaw)));

        double OnSheet(double yaw, double z)
        {
            double x = Math.Sin(yaw), y = Math.Cos(yaw);
            return Math.Atan2(Across(x, y, z), Down(x, y, z));
        }

        public double ToDrawn(double sheetYaw)
        {
            Velocity(Math.Sin(sheetYaw), Math.Cos(sheetYaw), out double x, out double y, out double z);
            return Math.Atan2(Nz * x - z * Nx, Nz * y - z * Ny);
        }

        public double ToMap(double sheetYaw)
        {
            Velocity(Math.Sin(sheetYaw), Math.Cos(sheetYaw), out double x, out double y, out _);
            return Math.Atan2(x, y);
        }
    }
}
