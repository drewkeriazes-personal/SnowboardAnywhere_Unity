using System;
using SnowboardAnywhere.Game.EditorTools;

namespace SnowboardAnywhere.Game.Terrain.EditorTools
{
    /// <summary>
    /// Moguls in the stills (U-43): TS's default season (February's creep, full size). -nomoguls is TS ?nomoguls;
    /// -debugMoguls is TS ?debug=moguls (green: bumps in the geometry, red: in the shader only).
    /// </summary>
    sealed class MogulsStillStep : StillStep
    {
        public override int Order => 100;

        public override void Setup(StillScene scene)
        {
            scene.Terrain.SetMoguls(scene.Args.Has("-nomoguls") ? 0 : 1, TerrainMoguls.SeasonCreep(2, DateTime.UtcNow.Year));
            TerrainLod.SetMogulDebug(scene.Args.Has("-debugMoguls"));
        }
    }
}
