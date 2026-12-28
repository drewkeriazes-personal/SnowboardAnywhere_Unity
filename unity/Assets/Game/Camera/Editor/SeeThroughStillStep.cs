using SnowboardAnywhere.Game.EditorTools;
using SnowboardAnywhere.Game.World;

namespace SnowboardAnywhere.Game.Cameras.EditorTools
{
    /// <summary>
    /// The see-through trees in a chase still, as the ride has them on that frame (<see cref="TreeFade.Arrive"/>): without it a
    /// crown the camera is in hides the view. Eye views draw every tree solid, as first person does.
    /// </summary>
    sealed class SeeThroughStillStep : StillStep
    {
        public override int Order => 210;

        public override void BeforeRender(StillScene scene, EyePose pose)
        {
            if (scene.View.chase != null) new TreeFade().Arrive(scene.Camera, new StillCapture.GroundNow(scene.Terrain), scene.View);
            else TreeFade.Off();
        }

        public override void AfterRender(StillScene scene, EyePose pose) => TreeFade.Off();
    }
}
