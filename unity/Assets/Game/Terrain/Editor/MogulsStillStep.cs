using System;
using SnowboardAnywhere.Game.EditorTools;
using SnowboardAnywhere.Game.Riding;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.Terrain.EditorTools
{
    /// <summary>
    /// Moguls in the stills (U-43): TS's default season (February's creep, full size). -nomoguls is TS ?nomoguls;
    /// -debugMoguls is TS ?debug=moguls (green: bumps in the geometry, red: in the shader only); -newsnow softens them.
    /// The busy groomers are as bumped up as the still's hour makes them.
    /// </summary>
    sealed class MogulsStillStep : StillStep
    {
        public override int Order => 100;

        public override void Setup(StillScene scene)
        {
            // new snow softens the fields, as the ride's snowpack does (RideScene.ApplySnowpack)
            double snow = scene.Conditions?.SnowCover ?? 0, scale = scene.Options.NoMoguls ? 0 : DaySnow.BumpsLeft(snow);
            scene.Terrain.SetMoguls(scale, TerrainMoguls.SeasonCreep(2, DateTime.UtcNow.Year));
            double hour = scene.Sky.Clock.Hour(DateTime.UtcNow);
            scene.Terrain.SetAfternoon(scene.Options.NoMoguls ? 0 : DaySnow.Bumps(hour, snow, JumpMode.Real));
            TerrainLod.SetMogulDebug(scene.Options.DebugMoguls);
        }
    }
}
