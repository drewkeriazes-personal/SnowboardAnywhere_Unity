using System;
using SnowboardAnywhere.Game.World;

namespace SnowboardAnywhere.EngineFree.Tests
{
    /// <summary>
    /// A host turn for tests that check behaviour rather than bits: the turn about +y in double, then float. The golden
    /// replays Unity's own turns from its turn tape instead.
    /// </summary>
    static class TurnAboutUp
    {
        public static Float3 Of(float degrees, Float3 v)
        {
            double a = degrees * Math.PI / 180, c = Math.Cos(a), s = Math.Sin(a);
            return new Float3((float)(c * v.X + s * v.Z), v.Y, (float)(-s * v.X + c * v.Z));
        }
    }
}
