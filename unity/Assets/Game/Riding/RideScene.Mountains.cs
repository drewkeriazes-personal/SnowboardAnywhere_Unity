using SnowboardAnywhere.Game.Sky;
using SnowboardAnywhere.Game.Terrain;

namespace SnowboardAnywhere.Game.Riding
{
    /// <summary>The mountains' shade at a low sun or moon: on the snow, all that stands on it, and the spray off the board</summary>
    public sealed partial class RideScene
    {
        /// <summary>off under Settings > Shadows and -nomountainshade</summary>
        public MountainShade Mountains { get; private set; }

        /// <summary>the ground has settled once, so the first bake is queued behind the tiles the start waits for</summary>
        bool _groundSettled;

        void BuildMountainShade(Pack.PackReader pack)
        {
            Mountains = new MountainShade(pack);
            _vfx.MountainSun = Mountains.Sun;
        }

        /// <summary>after the sky is drawn for the frame, whose light it follows</summary>
        void MountainFrame(float dt)
        {
            _groundSettled |= Terrain.Settled;
            if (_groundSettled) Mountains.Frame(Sky.Light.LightDirPack, Weather.MountainShade(Sky.Light, Sky.Drawn), dt);
        }
    }
}
