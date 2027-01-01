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

        /// <summary>where his friend stands: by the window, clear of the rider, or at the bench's end to watch him work</summary>
        public static LocalSpot Friend(LocalScene scene) =>
            scene == LocalScene.Cheers ? new LocalSpot(-1.62f, 2.02f, 138) : new LocalSpot(-0.16f, 2.42f, 205);

        public Vector3 P(float x, float y, float z) => At + Turn * new Vector3(x, y, z);
        public Vector3 D(float x, float y, float z) => Turn * new Vector3(x, y, z);
    }
}
