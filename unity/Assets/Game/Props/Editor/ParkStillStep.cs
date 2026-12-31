using SnowboardAnywhere.Game.EditorTools;
using SnowboardAnywhere.Game.Ride;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Sim;
using UnityEngine;

namespace SnowboardAnywhere.Game.Props.EditorTools
{
    /// <summary>the parks in the stills as the ride builds them: the snow, rails, boxes, pipes, signs and fences</summary>
    sealed class ParkStillStep : StillStep
    {
        public override int Order => 450;

        public override void Setup(StillScene scene)
        {
            var pack = scene.Stream.Reader;
            if (pack.Features.Parks == null) return;
            PackParks.LoadGround(pack.Fine, pack.Features.Parks, pack.Moguls);
            var parks = PackParks.Lay(pack.Features, scene.Terrain.Moguls.Ground);
            Debug.Log(parks.Text());
            foreach (var p in parks.Problems) Debug.Log("Parks: " + p);
            scene.Terrain.SetEdits(parks.Ridden(), parks.Drawn());
            scene.Parks = parks;
            scene.Jibs = parks.Jibs;
            if (parks.Jibs.Count > 0) new ParkJibs(parks.Jibs);
            for (int i = 0; i < parks.Pipes.Count; i++) PipeMesh.Build(parks.Pipes[i], parks.PipeSnows[i]);
            new ParkFurniture(pack.Features, parks.JumpLines, parks.Jibs, parks.Pipes, parks.PipeSnows,
                (x, y) => scene.Terrain.Moguls.Ground.groundHeight(x, y), metric: false);
        }
    }
}
