using UnityEngine;

namespace SnowboardAnywhere.Game.Local
{
    /// <summary>Where a scene has him on the gear room's floor, and his own space there: x to his right, y up, z ahead of him.</summary>
    public readonly struct LocalSpot
    {
        public readonly Vector3 At;
        public readonly Quaternion Turn;

        LocalSpot(float x, float z, float facing) => (At, Turn) = (new Vector3(x, 0, z), Quaternion.Euler(0, facing, 0));

        public static LocalSpot Of(LocalScene scene) => scene switch
        {
            LocalScene.Cheers => new LocalSpot(-0.10f, 2.62f, 166), // the near end of the boot bench, turned a little to the yeti
            LocalScene.Desk => new LocalSpot(-1.95f, 2.02f, 104),
            _ => new LocalSpot(-1.3f, 2.5f, 180),
        };

        /// <summary>the bar's middle along the back wall, and half its length: where the scene leaves the window free</summary>
        public static (float X, float Half) Bar(LocalScene scene) => scene == LocalScene.Cheers ? (-1.86f, 0.62f) : (0.10f, 0.47f);

        /// <summary>his two friends behind the bar, side by side and half turned to each other: 0 the left one, 1 the right</summary>
        public static LocalSpot Friend(LocalScene scene, int which)
        {
            var (x, half) = Bar(scene);
            return new LocalSpot(x + (which == 0 ? -0.6f : 0.6f) * half, 2.48f, which == 0 ? 158 : 200);
        }

        public Vector3 P(float x, float y, float z) => At + Turn * new Vector3(x, y, z);
        public Vector3 D(float x, float y, float z) => Turn * new Vector3(x, y, z);
    }
}
