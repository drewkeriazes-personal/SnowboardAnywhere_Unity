using System.IO;
using SnowboardAnywhere.Game.Options;
using SnowboardAnywhere.Pack;
using UnityEngine;

namespace SnowboardAnywhere.Game.World
{
    /// <summary>The game's packs folder and log for <see cref="PackStream"/>.</summary>
    public sealed partial class PackStream
    {
        public PackStream(PackReader reader) : this(reader, Debug.LogError) { }

        /// <summary>
        /// packs/&lt;slug&gt;/ under <paramref name="packsDir"/> (empty: <see cref="DefaultPacksDir()"/>); no tiles yet.
        /// A pack in a format the game does not read throws (<see cref="ShippedContract.Formats"/>).
        /// </summary>
        public static PackStream Open(string slug, string packsDir = null)
        {
            string dir = Path.Combine(string.IsNullOrEmpty(packsDir) ? DefaultPacksDir() : packsDir, slug);
            return new PackStream(PackReader.Load(dir, ShippedContract.Formats));
        }

        /// <summary><see cref="DefaultPacksDir(string, string)"/> with this run's -packs and this project's Assets folder</summary>
        public static string DefaultPacksDir() => DefaultPacksDir(RunOptions.Current.Packs, Application.dataPath);
    }
}
