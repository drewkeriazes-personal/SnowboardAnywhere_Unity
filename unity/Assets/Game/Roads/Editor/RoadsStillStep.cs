using SnowboardAnywhere.Game.EditorTools;
using SnowboardAnywhere.Game.World;
using UnityEngine;

namespace SnowboardAnywhere.Game.Roads.EditorTools
{
    /// <summary>
    /// Bridges and roads in the stills (U-54), standing on the terrain. -roadsOnSnow is the "Roads and trails on snow"
    /// setting, off by default as in TS.
    /// </summary>
    sealed class RoadsStillStep : StillStep
    {
        Bridges _bridges;
        Roads _roads;

        public override int Order => 300;

        public override void Setup(StillScene scene)
        {
            _bridges = new GameObject("Bridges").AddComponent<Bridges>();
            _bridges.Init(scene.Stream.Reader);
            _roads = new GameObject("Roads").AddComponent<Roads>();
            _roads.decks = _bridges.Decks;
            _roads.Init(scene.Terrain, scene.Args.Has("-roadsOnSnow"));
        }

        public override void Settle(StillScene scene, EyePose pose)
        {
            _roads.Tick(scene.Camera.transform.position);
            var (px, py, _) = WorldFrame.ToPack(scene.Camera.transform.position);
            _bridges.Maintain(1, px, py); // the creek-bed dips under the now loaded fine tiles
        }
    }
}
