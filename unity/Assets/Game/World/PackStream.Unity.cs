using System.IO;
using SnowboardAnywhere.Pack;
using UnityEngine;

namespace SnowboardAnywhere.Game.World
{
    /// <summary>The game's packs folder and log for <see cref="PackStream"/>.</summary>
    public sealed partial class PackStream
    {
        public PackStream(PackReader reader) : this(reader, Debug.LogError) { }

        /// <summary>packs/&lt;slug&gt;/ under <paramref name="packsDir"/> (empty: <see cref="DefaultPacksDir()"/>); meta and features, no tiles yet</summary>
        public static PackStream Open(string slug, string packsDir = null) =>
            new PackStream(PackReader.Load(Path.Combine(string.IsNullOrEmpty(packsDir) ? DefaultPacksDir() : packsDir, slug)));

        /// <summary><see cref="DefaultPacksDir(string)"/> from this project's Assets folder</summary>
        public static string DefaultPacksDir() => DefaultPacksDir(Application.dataPath);
    }
}
