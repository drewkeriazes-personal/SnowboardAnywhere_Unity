using System.IO;
using SnowboardAnywhere.Pack;
using UnityEngine;

namespace SnowboardAnywhere.Game.UI
{
    /// <summary><see cref="AttractContent"/> with the game's attract folder from StreamingAssets.</summary>
    public sealed partial class AttractContent
    {
        public static AttractContent Load(PackReader pack) => Load(pack, Path.Combine(Application.streamingAssetsPath, "attract"));
    }
}
