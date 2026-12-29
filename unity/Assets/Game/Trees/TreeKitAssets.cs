using System;
using SnowboardAnywhere.Pack;
using UnityEngine;

namespace SnowboardAnywhere.Game.Trees
{
    /// <summary>
    /// The tree kit baked in the Editor (Game > Trees > Bake tree kit, or TreeKitBake.Run in batchmode): the main object of
    /// Trees/Resources/TreeKit.treekit, made by TreeKitImporter. The card atlas and its detail map (tangent normal in rg,
    /// translucency in b), the impostor albedo, normal and snow atlases, the LOD meshes in Unity's frame, the impostor
    /// half-widths and the species crown ratios it was built for.
    /// </summary>
    public sealed class TreeKitAssets : ScriptableObject
    {
        /// <summary>the Resources path the game loads the kit from</summary>
        public const string ResourcePath = "TreeKit";

        [SerializeField] Texture2D _atlas, _detail, _impAlbedo, _impNormal, _impSnow;
        [SerializeField] Mesh[] _lod0, _lod0Mid, _lod1, _close, _shrubs;
        [SerializeField] float[] _halfW;
        [SerializeField] float _meanThrough;
        [SerializeField] double[] _crownRatio;

        public Texture2D Atlas { get => _atlas; set => _atlas = value; }
        public Texture2D Detail { get => _detail; set => _detail = value; }
        public Texture2D ImpAlbedo { get => _impAlbedo; set => _impAlbedo = value; }
        public Texture2D ImpNormal { get => _impNormal; set => _impNormal = value; }
        public Texture2D ImpSnow { get => _impSnow; set => _impSnow = value; }
        /// <summary>[species * 4 + variant]; Lod0Mid: LOD0 with each branch card one quad, drawn from mid distance</summary>
        public Mesh[] Lod0 { get => _lod0; set => _lod0 = value; }
        public Mesh[] Lod0Mid { get => _lod0Mid; set => _lod0Mid = value; }
        public Mesh[] Lod1 { get => _lod1; set => _lod1 = value; }
        /// <summary>the trees within a few metres, [species * 4 + variant]; null for a species that draws its Lod0 there</summary>
        public Mesh[] Close { get => _close; set => _close = value; }
        /// <summary>the shrub meshes by ShrubKit mesh index; the young conifers' slots hold the spruce and fir Lod1 meshes</summary>
        public Mesh[] Shrubs { get => _shrubs; set => _shrubs = value; }
        /// <summary>the impostor frame's half-width per species, in crown radii</summary>
        public float[] HalfW { get => _halfW; set => _halfW = value; }
        /// <summary>the detail map's mean translucency over the needle cards, for the LODs drawn without the map</summary>
        public float MeanThrough { get => _meanThrough; set => _meanThrough = value; }
        /// <summary>the contract's species crown ratios the meshes were built at</summary>
        public double[] CrownRatio { get => _crownRatio; set => _crownRatio = value; }

        public static TreeKitAssets Load() => Resources.Load<TreeKitAssets>(ResourcePath);

        /// <summary>whether the meshes were built for these species rules (the contract's crown ratios)</summary>
        public bool BuiltFor(SpeciesRule species)
        {
            if (_crownRatio == null || species.CrownRatio.Count != _crownRatio.Length) return false;
            for (int i = 0; i < _crownRatio.Length; i++) if (species.CrownRatio[i] != _crownRatio[i]) return false;
            return true;
        }

        /// <summary>everything the renderer draws with is there (a failed import leaves it empty)</summary>
        public bool Complete => _atlas != null && _detail != null && _impAlbedo != null && _impNormal != null && _impSnow != null
            && Full(_lod0) && Full(_lod0Mid) && Full(_lod1) && Full(_shrubs)
            && _close != null && _close.Length == _lod0.Length && _halfW != null && _halfW.Length > 0;

        static bool Full(Mesh[] a) => a != null && a.Length > 0 && Array.TrueForAll(a, m => m != null);
    }
}
