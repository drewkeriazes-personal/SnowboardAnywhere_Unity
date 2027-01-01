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

        /// <summary>behind the bar along the left wall, past the rider and most of it behind the menu's panel: its middle, facing
        /// the room</summary>
        public static LocalSpot Bar => new LocalSpot(-3.02f, 1.08f, 90);

        /// <summary>his two friends at the bar, half turned to each other and the room: 0 the far one, 1 the near one</summary>
        public static LocalSpot Friend(int which)
        {
            var at = Bar.P(which == 0 ? -0.37f : 0.37f, 0, 0);
            return new LocalSpot(at.x, at.z, which == 0 ? 128 : 102);
        }

        public Vector3 P(float x, float y, float z) => At + Turn * new Vector3(x, y, z);
        public Vector3 D(float x, float y, float z) => Turn * new Vector3(x, y, z);
    }
}
