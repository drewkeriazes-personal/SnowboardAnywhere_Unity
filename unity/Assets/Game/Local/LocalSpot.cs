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
            LocalScene.Cheers => new LocalSpot(0.12f, 2.62f, 166), // the near end of the boot bench, turned a little to the yeti
            LocalScene.Desk => new LocalSpot(-2.68f, 2.05f, 104),
            LocalScene.Game => new LocalSpot(2.05f, -2.25f, 172),
            _ => new LocalSpot(-1.06f, 2.5f, 180),
        };

        /// <summary>behind the bar along the left wall, behind the menu's panel: its middle, facing the room</summary>
        public static LocalSpot Bar => new LocalSpot(-3.02f, 0.3f, 90);

        /// <summary>his friend behind it, turned a little to the room</summary>
        public static LocalSpot Friend => new LocalSpot(-3.02f, 0.28f, 72);

        /// <summary>the floor before the television, right of the board on its stand, facing the glass; and his other friend, sat
        /// at the wall's side of it so that there is room for two</summary>
        public static LocalSpot Television => new LocalSpot(2.5f, -2.1f, 180);
        public static LocalSpot Gamer => new LocalSpot(2.95f, -2.05f, 198);

        public Vector3 P(float x, float y, float z) => At + Turn * new Vector3(x, y, z);
        public Vector3 D(float x, float y, float z) => Turn * new Vector3(x, y, z);
    }
}
