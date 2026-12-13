using System;
using UnityEngine;

namespace SnowboardAnywhere.Game.Riding
{
    /// <summary>
    /// FEAT-478: the materials and shaders the ride scene draws with, referenced from the App's GameAssets.asset (set by
    /// MainScene.Build) so a player build carries them. The rest load from their areas' Resources folders.
    /// </summary>
    [Serializable]
    public sealed class RideAssets
    {
        [SerializeField] Material _terrain, _buildings;
        [SerializeField] ComputeShader _treeCull;
        [SerializeField] Shader _treeNear, _treeFar, _treeBake, _clumps, _clumpBake, _rocks;
        [SerializeField] Shader _roads, _runLines, _tracks, _trackStamp, _bootprints, _printStamp;

        /// <summary>U-41's Game/Terrain/Terrain.mat and U-53's Game/Buildings/Buildings.mat</summary>
        public Material Terrain { get => _terrain; set => _terrain = value; }
        public Material Buildings { get => _buildings; set => _buildings = value; }
        /// <summary>U-45 and U-46's forest: Game/Trees/Shaders/</summary>
        public ComputeShader TreeCull { get => _treeCull; set => _treeCull = value; }
        public Shader TreeNear { get => _treeNear; set => _treeNear = value; }
        public Shader TreeFar { get => _treeFar; set => _treeFar = value; }
        public Shader TreeBake { get => _treeBake; set => _treeBake = value; }
        public Shader Clumps { get => _clumps; set => _clumps = value; }
        public Shader ClumpBake { get => _clumpBake; set => _clumpBake = value; }
        /// <summary>the rocks the forest's renderer draws (Game/Trees/Shaders/Rocks.shader)</summary>
        public Shader Rocks { get => _rocks; set => _rocks = value; }
        /// <summary>U-54's roads and bridges (Game/Roads/Roads.shader)</summary>
        public Shader Roads { get => _roads; set => _roads = value; }
        /// <summary>the piste lines (Game/Roads/RunLines.shader)</summary>
        public Shader RunLines { get => _runLines; set => _runLines = value; }
        /// <summary>U-49's tracks and their stamp, U-51's bootprints and theirs (Game/Snow/)</summary>
        public Shader Tracks { get => _tracks; set => _tracks = value; }
        public Shader TrackStamp { get => _trackStamp; set => _trackStamp = value; }
        public Shader Bootprints { get => _bootprints; set => _bootprints = value; }
        public Shader PrintStamp { get => _printStamp; set => _printStamp = value; }
    }
}
