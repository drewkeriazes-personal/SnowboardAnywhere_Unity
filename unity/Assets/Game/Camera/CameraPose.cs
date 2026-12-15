using SnowboardAnywhere.Game.World;

namespace SnowboardAnywhere.Game.Cameras
{
    /// <summary>how <see cref="CameraPose"/> turns the camera; each is a native Transform call the rig makes</summary>
    public enum CameraAim
    {
        /// <summary>at <see cref="CameraPose.Position"/>, LookAt <see cref="CameraPose.Target"/></summary>
        LookAt,
        /// <summary>LookAt, then Translate(ShakeX, ShakeY, 0) and Rotate(0, 0, ShakeRoll) in the camera's own frame</summary>
        LookAtShaken,
        /// <summary>Quaternion.Euler(<see cref="CameraPose.Euler"/>) at <see cref="CameraPose.Position"/></summary>
        Euler,
    }

    /// <summary>
    /// One frame's camera, as plain numbers in Unity space: where it is, how it aims, the shake and the field of view.
    /// The engine-free camera math stops here because LookAt, Euler, Translate and Rotate are native, so only Unity gives
    /// their bits; the rig applies the pose with those calls.
    /// </summary>
    public struct CameraPose
    {
        public CameraAim Aim;
        public Float3 Position, Target;
        /// <summary>degrees, for Quaternion.Euler(x, y, z)</summary>
        public Float3 Euler;
        /// <summary>the rumble: metres along the camera's right and up, and its roll in degrees</summary>
        public float ShakeX, ShakeY, ShakeRoll;
        /// <summary>vertical field of view, degrees</summary>
        public float Fov;
    }
}
