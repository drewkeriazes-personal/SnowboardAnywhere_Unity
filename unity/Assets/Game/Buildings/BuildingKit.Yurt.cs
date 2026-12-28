using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Game.World.Built;

namespace SnowboardAnywhere.Game.Buildings
{
    /// <summary>a yurt: a round canvas wall on a timber platform under a cone of snow</summary>
    public sealed partial class BuildingKit
    {
        const int YurtSides = 24;
        /// <summary>the platform over the highest ground, how far the roof hangs over the wall, and the ring at its tip (m)</summary>
        const double Platform = 0.12, YurtEaves = 0.2, Crown = 0.55;
        static readonly Coat Canvas = Coat.Of(Surface.Stucco, "#c4b797"), Hem = Coat.Of(Surface.Rubber, "#5d5a4c");

        void Yurt()
        {
            var foot = At(_p.Middle.x, _p.Middle.y, 0);
            double r = _p.Radius, tip = _height + _p.Rise, snow = _dress.Snow / 2, brim = r + YurtEaves;
            void Ring(Coat c, params (double, double)[] line) => _m.Turned(foot, Up, line, YurtSides, c);
            Ring(_dress.Timber, (r + 0.1, _low), (r + 0.1, Platform), (r, Platform));
            Ring(Canvas, (r, Platform), (r, _height));
            Ring(Hem, (r, _height - 0.05), (brim, _height - 0.05), (brim, _height));
            Ring(Snow, (brim, _height), (brim - 0.12, _height + snow), (Crown, tip - 0.1), (0, tip));
            // the door, in the side the outline starts on
            var p = _p.Points[0];
            var front = new Float3((float)(p[0] - _p.Middle.x), 0, (float)(p[1] - _p.Middle.y)).Normalized;
            var right = BuiltMesh.Cross(front, Up);
            var f = new Face(foot + front * (float)(r - 0.08) - right * 0.55f, right, front, 1.1);
            Slab(f, 0, 1.1, Platform, 1.95, 0.14, _dress.Timber);
            Slab(f, 0.1, 1, Platform, 1.85, 0.17, _dress.Railing);
        }
    }
}
