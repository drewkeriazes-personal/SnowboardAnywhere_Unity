using System;
using UnityEngine;

namespace SnowboardAnywhere.Game.Trees
{
    public sealed partial class TreeStream
    {
        static partial void Report(Exception e) => Debug.LogException(e);
    }
}
