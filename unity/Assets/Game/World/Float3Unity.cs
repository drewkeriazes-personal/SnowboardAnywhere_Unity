using UnityEngine;

namespace SnowboardAnywhere.Game.World
{
    /// <summary><see cref="Float3"/> to and from UnityEngine.Vector3: plain copies of the three floats, so exact both ways</summary>
    public static class Float3Unity
    {
        public static Float3 ToFloat3(this Vector3 v) => new Float3(v.x, v.y, v.z);
        public static Vector3 ToVector3(this Float3 v) => new Vector3(v.X, v.Y, v.Z);

        /// <summary>
        /// <paramref name="v"/> turned <paramref name="degrees"/> about +y by Unity's own AngleAxis, whose sine and cosine
        /// come from the platform's C runtime (so no C# copy gives its bits everywhere)
        /// </summary>
        public static Float3 TurnAboutUp(float degrees, Float3 v) => (Quaternion.AngleAxis(degrees, Vector3.up) * v.ToVector3()).ToFloat3();
    }
}
