using System.Linq;
using System.Threading;
using SnowboardAnywhere.Game.Buildings;
using SnowboardAnywhere.Game.EditorTools;
using SnowboardAnywhere.Game.World;

namespace SnowboardAnywhere.Game.Lifts.EditorTools
{
    /// <summary>
    /// Lifts in the stills (U-52), built on the ground a rider at the eye would get, carriers at time 0 and no markers (as
    /// TS's eye camera), with their lift-line mazes.
    /// </summary>
    sealed class LiftsStillStep : StillStep
    {
        LiftNetwork _lifts;
        LiftLines _lines;

        public override int Order => 400;

        public override void Setup(StillScene scene)
        {
            // its stations kept under the shelters the pack has over them, as in the game
            var roofs = new StationRoofs(scene.Stream.Reader.Features, ShippedContract.Value.BigLodge);
            _lifts = new LiftNetwork(scene.Stream, roof: roofs.Over) { CarrierTime = 0 };
            _lifts.Markers.SetActive(false);
            scene.Lifts = _lifts.All;
            scene.LiftNetwork = _lifts;
            scene.Towers = () => _lifts.All.SelectMany(l => l.standing);
            _lines = new LiftLines(scene.Stream, _lifts.All, null);
        }

        public override void Settle(StillScene scene, EyePose pose)
        {
            _lifts.Settle(pose.x, pose.y);
            while (_lines.Maintain(pose.x, pose.y)) { scene.Stream.Apply(); Thread.Sleep(2); }
        }
    }
}
