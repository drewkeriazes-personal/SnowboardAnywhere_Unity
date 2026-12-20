using System;
using SnowboardAnywhere.Pack;
using UnityEngine;

namespace SnowboardAnywhere.Game.World
{
    /// <summary>
    /// The game's one <see cref="PackContract"/> and the <see cref="PackFormats"/> it reads, each read once from
    /// StreamingAssets (Unity copies that folder into every player as plain files). The plain C# that needs a contract value takes it as a parameter; the Unity
    /// code that builds the world passes it from here. Read it on the main thread: Application paths are main-thread
    /// API, so capture what a worker needs before starting it.
    /// </summary>
    public static class ShippedContract
    {
        static readonly Lazy<PackContract> value = new Lazy<PackContract>(() => PackContract.Load(Application.streamingAssetsPath));

        static readonly Lazy<PackFormats> formats = new Lazy<PackFormats>(() => PackFormats.Load(Application.streamingAssetsPath));

        public static PackContract Value => value.Value;
        public static PackFormats Formats => formats.Value;
    }
}
