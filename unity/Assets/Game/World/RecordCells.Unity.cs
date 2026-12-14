using SnowboardAnywhere.Pack;
using UnityEngine;

namespace SnowboardAnywhere.Game.World
{
    /// <summary><see cref="RecordCells"/> reporting to the Unity log.</summary>
    public sealed partial class RecordCells
    {
        public RecordCells(PackReader pack, string kind, string[] listed) : this(pack, kind, listed, Debug.LogError) { }
    }
}
