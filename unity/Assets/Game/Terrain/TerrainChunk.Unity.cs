using UnityEngine;

namespace SnowboardAnywhere.Game.Terrain
{
    public sealed partial class TerrainChunk
    {
        public MeshRenderer Renderer { get; internal set; }
        internal Mesh mesh;
        internal GameObject go;
    }
}
