using System;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.Ride
{
    /// <summary>
    /// The menu shot's eye as the ghost bot sees it (pack metres): where it is, and whether a rider is in frame and not
    /// behind the terrain. A pinhole with the vertical FOV and a 16:9 frame, as the eye camera (EyeCamera.Place).
    /// Port of the view tests in TS game/tools/ghost_lines/page.mjs ride.
    /// </summary>
    public sealed class ShotView
    {
        /// <summary>the frame the takes are fitted to (TS rides them in a 1920 x 1080 page)</summary>
        public const double Aspect = 16.0 / 9;
        /// <summary>a point counts in frame this far past the edge (NDC)</summary>
        const double Edge = 1.02;
        /// <summary>the sight line aims this high over the rider's feet, and terrain this far over it blocks the view (m)</summary>
        const double Head = 1, Clear = 0.5;
        /// <summary>the eye sits at least this high over the snow, as EyeCamera.MinEye (that file is Unity-side)</summary>
        const double MinEye = 0.3;

        readonly IGround _ground;
        readonly double _tanY, _tanX;
        readonly double _fx, _fy, _fz, _rx, _ry, _ux, _uy, _uz;

        public double X { get; }
        public double Y { get; }
        public double Z { get; }

        /// <param name="pose">the shot's pose where the menu goes live</param>
        /// <param name="groundUnderEye">the snow under the eye (the eye camera's ground), NaN for none</param>
        /// <param name="ground">the terrain that hides a rider (its height with the bridge decks)</param>
        public ShotView(EyePose pose, double groundUnderEye, IGround ground)
        {
            _ground = ground;
            if (double.IsNaN(groundUnderEye) || double.IsInfinity(groundUnderEye)) groundUnderEye = 0;
            X = pose.x; Y = pose.y; Z = groundUnderEye + Math.Max(MinEye, pose.eye);
            double h = pose.h * Math.PI / 180, p = pose.pitch * Math.PI / 180;
            _fx = Math.Sin(h) * Math.Cos(p); _fy = Math.Cos(h) * Math.Cos(p); _fz = Math.Sin(p);
            _rx = Math.Cos(h); _ry = -Math.Sin(h);
            // up = right x forward
            _ux = _ry * _fz; _uy = -_rx * _fz; _uz = _rx * _fy - _ry * _fx;
            _tanY = Math.Tan(pose.fov * Math.PI / 360); _tanX = _tanY * Aspect;
        }

        /// <summary>straight-line distance from the eye</summary>
        public double Distance(double x, double y, double z) => Geom2D.Length(x - X, y - Y, z - Z);

        /// <summary>the terrain height the bot reads (with decks)</summary>
        public double Ground(double x, double y) => _ground.groundHeight(x, y, 9000);

        /// <summary>a rider standing at (x, y, z) is in frame and not behind the terrain</summary>
        public bool Sees(double x, double y, double z) => InFrame(x, y, z + Head) && !Occluded(x, y, z + Head);

        /// <summary>the point is in frame, whatever terrain stands before it</summary>
        public bool InFrame(double x, double y, double z)
        {
            double dx = x - X, dy = y - Y, dz = z - Z;
            double depth = dx * _fx + dy * _fy + dz * _fz;
            if (depth <= 0) return false;
            double sx = (dx * _rx + dy * _ry) / (depth * _tanX), sy = (dx * _ux + dy * _uy + dz * _uz) / (depth * _tanY);
            return Math.Abs(sx) < Edge && Math.Abs(sy) < Edge;
        }

        /// <summary>the sight line marched from 2 % to 96 % of the way, a sample per 1 %</summary>
        bool Occluded(double x, double y, double z)
        {
            for (int i = 2; i <= 96; i++)
            {
                double k = i / 100.0, px = X + (x - X) * k, py = Y + (y - Y) * k, pz = Z + (z - Z) * k;
                double g = Ground(px, py);
                if (!double.IsNaN(g) && !double.IsInfinity(g) && g > pz + Clear) return true;
            }
            return false;
        }
    }
}
