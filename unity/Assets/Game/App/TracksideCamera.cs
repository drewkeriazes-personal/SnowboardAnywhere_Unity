using SnowboardAnywhere.Game.Cameras;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.App
{
    /// <summary>
    /// The replay's trackside camera: a fixed spot beside the line, ahead of the rider and over the ground, moved on ahead
    /// once the rider is far past it, always looking at the rider. The spot is kept in Unity's floats and read back from
    /// them, so the move-on distance is from where the camera really is. Port of TS ReplayState.trackside.
    /// </summary>
    public sealed class TracksideCamera
    {
        /// <summary>the spot: ahead along the line, to the side, over the ground, the distance that moves it on (m)</summary>
        const double Ahead = 25, Side = 10, Height = 1.6, MoveOn = 45, LookUp = 1;
        /// <summary>the field of view: this much under the setting, never under the floor (deg)</summary>
        const float FovUnder = 25, FovFloor = 15;

        Float3 _spot;
        bool _set;

        /// <summary>the next <see cref="Step"/> picks a new spot (the viewer opened, or a camera was picked)</summary>
        public void Reset() => _set = false;

        /// <param name="ground">the rider's ground, which the spot stands on</param>
        /// <param name="fovSetting">the Field of view setting (deg)</param>
        /// <param name="photoFov">the viewer's zoom (deg, added)</param>
        public CameraPose Step(Rider r, IGround ground, double fovSetting, double photoFov)
        {
            double sp = Geom2D.Length(r.Vx, r.Vy);
            if (sp == 0) sp = 1;
            double ux = r.Vx / sp, uy = r.Vy / sp;
            var (px, py, _) = WorldFrame.ToPack(_spot);
            if (!_set || Geom2D.Length(px - r.X, py - r.Y) > MoveOn)
            {
                double tx = r.X + ux * Ahead - uy * Side, ty = r.Y + uy * Ahead + ux * Side;
                _spot = WorldFrame.Point(tx, ty, ground.groundHeight(tx, ty) + Height);
                _set = true;
            }
            return new CameraPose
            {
                Aim = CameraAim.LookAt, Position = _spot, Target = WorldFrame.Point(r.X, r.Y, r.Z + LookUp),
                Fov = UnityMath.Max(FovFloor, (float)fovSetting - FovUnder + (float)photoFov),
            };
        }
    }
}
