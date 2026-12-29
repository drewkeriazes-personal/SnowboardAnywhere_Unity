using System;
using SnowboardAnywhere.Game.Trees.Kit;
using UnityEngine;

namespace SnowboardAnywhere.Game.Trees
{
    /// <summary>
    /// U-45: the tree kit on the GPU, from the kit baked in the Editor (<see cref="TreeKitAssets"/>): the card atlas and its
    /// detail map, the 120 LOD0, mid-distance LOD0 and LOD1 meshes, the close trees and the shrubs, the impostor albedo, normal and snow
    /// atlases (8 views a species round its trunk at 6 degrees up, a row per species, 128 px tiles), and the LOD2 and
    /// impostor quads made here.
    /// </summary>
    public sealed class TreeKitGpu : IDisposable
    {
        public const int Angles = 8, Tile = 128;
        /// <summary>LOD2 and impostor quads: x -1..1, y -0.04..1.04 (the bake frame's 0.5 +- 0.54)</summary>
        const float Y0 = -0.04f, Y1 = 1.04f;

        public TreeKitAssets Assets { get; private set; }
        public Texture2D Atlas => Assets.Atlas;
        public Texture2D Detail => Assets.Detail;
        /// <summary>[species * 4 + variant]; Lod0Mid: LOD0 with one quad a branch card, drawn from mid distance</summary>
        public Mesh[] Lod0 => Assets.Lod0;
        public Mesh[] Lod0Mid => Assets.Lod0Mid;
        public Mesh[] Lod1 => Assets.Lod1;
        /// <summary>the trees within a few metres; null for a species without one</summary>
        public Mesh[] Close => Assets.Close;
        /// <summary>the species with a close tree for every variant, a bit each (TreeKit.hlsl _TreeCloseKits)</summary>
        public int CloseSpecies
        {
            get
            {
                int mask = (1 << Close.Length / TreeSpecies.Variants) - 1;
                for (int i = 0; i < Close.Length; i++) if (Close[i] == null) mask &= ~(1 << i / TreeSpecies.Variants);
                return mask;
            }
        }
        /// <summary>the shrub meshes by ShrubKit's mesh index; the young conifers' are the spruce and fir <see cref="Lod1"/></summary>
        public Mesh[] Shrubs => Assets.Shrubs;
        public Texture2D ImpAlbedo => Assets.ImpAlbedo;
        public Texture2D ImpNormal => Assets.ImpNormal;
        public Texture2D ImpSnow => Assets.ImpSnow;
        public Mesh Crossed { get; private set; }
        public Mesh Billboard { get; private set; }
        /// <summary>the impostor frame's half-width per species, in crown radii</summary>
        public float[] HalfW => Assets.HalfW;
        public float HalfWMax { get; private set; }

        /// <summary>the kit over a complete baked asset; it owns only the quads it makes</summary>
        public TreeKitGpu(TreeKitAssets assets)
        {
            if (assets == null || !assets.Complete)
                throw new InvalidOperationException($"the baked tree kit (Resources/{TreeKitAssets.ResourcePath}) is missing or empty: "
                    + "run Game > Trees > Bake tree kit, or SnowboardAnywhere.Game.Trees.EditorTools.TreeKitBake.Run in batchmode");
            Assets = assets;
            HalfWMax = Mathf.Max(assets.HalfW);
            Crossed = Quads(true); Billboard = Quads(false);
        }

        /// <summary>LOD2's crossed quads (A in x-y seen from -z: view 0; B in z-y seen from +x: view 2) or the billboard; uv z is the view</summary>
        static Mesh Quads(bool crossed)
        {
            var m = new Mesh { name = crossed ? "tree lod2" : "tree impostor", hideFlags = HideFlags.DontSave };
            var p = new System.Collections.Generic.List<Vector3> { new Vector3(-1, Y0, 0), new Vector3(1, Y0, 0), new Vector3(1, Y1, 0), new Vector3(-1, Y1, 0) };
            var uv = new System.Collections.Generic.List<Vector3> { new Vector3(0, 0, 0), new Vector3(1, 0, 0), new Vector3(1, 1, 0), new Vector3(0, 1, 0) };
            var idx = new System.Collections.Generic.List<int> { 0, 2, 1, 0, 3, 2 };
            if (crossed)
            {
                p.AddRange(new[] { new Vector3(0, Y0, -1), new Vector3(0, Y0, 1), new Vector3(0, Y1, 1), new Vector3(0, Y1, -1) });
                uv.AddRange(new[] { new Vector3(0, 0, 2), new Vector3(1, 0, 2), new Vector3(1, 1, 2), new Vector3(0, 1, 2) });
                idx.AddRange(new[] { 4, 6, 5, 4, 7, 6 });
            }
            m.SetVertices(p); m.SetUVs(0, uv); m.SetIndices(idx, MeshTopology.Triangles, 0);
            m.bounds = new Bounds(Vector3.zero, Vector3.one * 4);
            return m;
        }

        public void Dispose()
        {
            UnityEngine.Object.DestroyImmediate(Crossed); UnityEngine.Object.DestroyImmediate(Billboard);
            Crossed = Billboard = null;
        }
    }
}
