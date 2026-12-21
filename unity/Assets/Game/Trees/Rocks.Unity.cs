using SnowboardAnywhere.Game.Ride;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Sim;
using UnityEngine;

namespace SnowboardAnywhere.Game.Trees
{
    /// <summary>
    /// The Unity half of <see cref="Rocks"/>: the Unity log, the snow cap's shader global, and the rocks' meshes and material.
    /// </summary>
    public sealed partial class Rocks
    {
        static readonly int SnowId = Shader.PropertyToID("_RockSnow");

        /// <param name="sink">draws the rocks (TreeRenderer); null draws none (colliders only)</param>
        /// <param name="feed">takes the colliders; null fits none (a still, the menu)</param>
        public Rocks(PackStream stream, DemGround ground, IInstanceSink sink, ColliderFeed feed)
            : this(stream, ground, sink, feed, Debug.LogError) { }

        partial void ShowSnow() => Shader.SetGlobalVector(SnowId, new Vector3((float)SnowCap, (float)LeeX, (float)LeeZ));

        /// <summary>the rock material: the terrain's rock photo textures on the rocks' shader</summary>
        public static Material Material(Shader shader, Material terrain)
        {
            var m = new Material(shader);
            if (terrain != null)
                foreach (string tex in new[] { "_RockAlb", "_RockNrm" }) m.SetTexture(tex, terrain.GetTexture(tex));
            return m;
        }

        /// <summary>
        /// The four variants as meshes, kept in the three.js frame (the shader flips z after placing), so each face's
        /// winding is turned for Unity; the colour is the baked shade.
        /// </summary>
        public static Mesh[] Meshes()
        {
            var o = new Mesh[RockShape.Variants];
            for (int v = 0; v < o.Length; v++)
            {
                var src = RockShape.Variant(v);
                int n = src.Shade.Length;
                var pos = new Vector3[n]; var col = new Color[n]; var idx = new int[n];
                for (int i = 0; i < n; i++)
                {
                    pos[i] = new Vector3(src.Positions[i * 3], src.Positions[i * 3 + 1], src.Positions[i * 3 + 2]);
                    col[i] = new Color(src.Shade[i], src.Shade[i], src.Shade[i], 1);
                    idx[i] = i % 3 == 0 ? i : i % 3 == 1 ? i + 1 : i - 1;
                }
                var m = new Mesh { name = $"rock {v}", hideFlags = HideFlags.DontSave };
                m.SetVertices(pos); m.SetColors(col);
                m.SetIndices(idx, MeshTopology.Triangles, 0);
                m.UploadMeshData(true);
                o[v] = m;
            }
            return o;
        }
    }
}
