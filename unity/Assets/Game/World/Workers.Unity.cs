using System;
using UnityEngine;

namespace SnowboardAnywhere.Game.World
{
    public static partial class Workers
    {
        static partial void Report(Exception e) => Debug.LogException(e);
    }
}
