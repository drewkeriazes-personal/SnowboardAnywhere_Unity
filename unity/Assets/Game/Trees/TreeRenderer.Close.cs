using System.Runtime.InteropServices;
using SnowboardAnywhere.Game.World;
using UnityEngine;

namespace SnowboardAnywhere.Game.Trees
{
    /// <summary>The close trees' edge, set for each camera drawn: see <see cref="CloseReach"/>.</summary>
    public sealed partial class TreeRenderer
    {
        [Tooltip("m: nearer than this the spires draw their close mesh, boughs of several sprays with the snow as lumps on them; 0 off")]
        public float closeTrees = 16;
        [Tooltip("in a dense stand the edge comes in until about this many close trees are in view; 0: no limit")]
        public float closeMost = 8;
        [Tooltip("how wide the crossfade into the full cards is, as a share of the edge (3 m at least)")]
        [Range(0, 1)] public float closeFade = TreeBands.CloseFade;
        [Tooltip("draw a close tree's near boughs first (off: always in the one order)")]
        public bool closeOrder = true;

        /// <summary>LOD0's full cards' band, from the last SetBands: the close trees take over its near end</summary>
        TreeBand bandNear;
        CloseReach closeReach;
        /// <summary>m the close trees went out to in the last Draw, the middle of their crossfade</summary>
        public float CloseEdge { get; private set; }

        /// <summary>after <see cref="planeVecs"/> are the camera's</summary>
        void SetCloseBand(Vector3 pos)
        {
            CloseEdge = closeTrees;
            var inst = Pack?.Meta.Instances;
            if (closeTrees > 0 && Stream != null && inst != null)
            {
                closeReach ??= new CloseReach(inst.MinX, inst.MinY, inst.CellSize);
                // a tree draws both forms in the crossfade, so what is counted reaches its far end
                float end = closeReach.Follow(Stream.Cells, Kit.CloseSpecies, new Float3(pos.x, pos.y, pos.z),
                    MemoryMarshal.Cast<Vector4, float>(planeVecs), Kit.HalfWMax, TreeBands.CloseEnd(closeTrees, closeFade), closeMost,
                    Application.isPlaying ? Time.deltaTime : 0);
                CloseEdge = TreeBands.CloseReach(end, closeFade);
            }
            var band = TreeBands.Close(bandNear, CloseEdge, closeFade);
            Shader.SetGlobalVector(Id("_TreeBandClose"), V(band));
            // no species has a close tree while the band is off: LOD0 starts at the camera again
            Shader.SetGlobalFloat(Id("_TreeCloseKits"), band.FadeInStart < 0 ? Kit.CloseSpecies : 0);
            Shader.SetGlobalFloat(Id("_TreeCloseOrder"), closeOrder ? 1 : 0);
        }
    }
}
