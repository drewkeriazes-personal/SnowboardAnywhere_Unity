using System;
using SnowboardAnywhere.Game.EditorTools;

namespace SnowboardAnywhere.Game.Terrain.EditorTools
{
    /// <summary>
    /// Moguls in the stills (U-43): TS's default season (February's creep, full size). -nomoguls is TS ?nomoguls;
    /// -debugMoguls is TS ?debug=moguls (green: bumps in the geometry, red: in the shader only); -newsnow softens them.
    /// </summary>
    sealed class MogulsStillStep : StillStep
    {
        public override int Order => 100;

        public override void Setup(StillScene scene)
        {
            // new snow softens the fields, as the ride's snowpack does (RideScene.ApplySnowpack)
            double scale = scene.Options.NoMoguls ? 0 : 1 - 0.6 * (scene.Conditions?.SnowCover ?? 0);
            scene.Terrain.SetMoguls(scale, TerrainMoguls.SeasonCreep(2, DateTime.UtcNow.Year));
            TerrainLod.SetMogulDebug(scene.Options.DebugMoguls);
        }
    }
}
