using UnityEngine;

namespace SnowboardAnywhere.Game.World
{
    /// <summary><see cref="Float3"/> to and from UnityEngine.Vector3: plain copies of the three floats, so exact both ways</summary>
    public static class Float3Unity
    {
        public static Float3 ToFloat3(this Vector3 v) => new Float3(v.x, v.y, v.z);
        public static Vector3 ToVector3(this Float3 v) => new Vector3(v.X, v.Y, v.Z);
    }
}
