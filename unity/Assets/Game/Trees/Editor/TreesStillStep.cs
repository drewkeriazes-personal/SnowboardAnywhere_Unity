using SnowboardAnywhere.Game.EditorTools;
using SnowboardAnywhere.Game.Terrain;
using SnowboardAnywhere.Game.World;
using UnityEngine;

namespace SnowboardAnywhere.Game.Trees.EditorTools
{
    /// <summary>
    /// The forest in the stills (U-45, TS High), settled before each still, and the tree wells round the eye (U-48, TS's
    /// default February snowpack). -notrees leaves both out, -nowells the wells, -hidetrees keeps the trees and wells but
    /// does not draw the trees; -treedump &lt;dir&gt; writes the card and impostor atlases there;
    /// -noocclusion draws the trees a view from the same eye had hidden too.
    /// </summary>
    sealed class TreesStillStep : StillStep
    {
        TreeRenderer _trees;

        public override int Order => 200;

        public override void Setup(StillScene scene)
        {
            if (scene.Args.Has("-notrees")) return;
            _trees = StillCapture.MakeTrees(scene.Stream.Reader, scene.Camera);
            if (!scene.Args.Has("-nowells")) scene.Terrain.SetTrees(new TreeCellSource(scene.Stream.Reader, () => _trees.Stream?.Cells));
            _trees.drawTrees = !scene.Args.Has("-hidetrees");
        }

        public override void PlaceEye(StillScene scene, EyePose pose)
        {
            if (_trees == null) return;
            StillCapture.SettleTrees(_trees, scene.Camera);
            var wells = scene.Terrain.Wells;
            if (wells == null) return;
            wells.Follow(pose.x, pose.y); // as TS's detached camera: the wells follow the eye
            scene.Ground = EyeCamera.Place(scene.Camera, pose, scene.Terrain.GroundNow);
            Debug.Log($"StillCapture: {pose.id} wells: {wells.Sim.count} round ({wells.Sim.x0}, {wells.Sim.y0})");
        }

        public override void BeforeRender(StillScene scene, EyePose pose)
        {
            if (_trees == null) return;
            StillCapture.SettleTrees(_trees, scene.Camera);
            if (scene.Args.Get("-treedump") is string dump) { _trees.Kit.Dump(dump); _trees.Clumps?.Dump(dump); }
        }

        public override void AfterRender(StillScene scene, EyePose pose)
        {
            if (_trees == null) return;
            var n = _trees.DrawnPerLod();
            Debug.Log($"StillCapture: {pose.id} trees: {_trees.LiveTrees} in {_trees.LiveCells} cells, drawn lod0 {n[0]} lod1 {n[1]} lod2 {n[2]} impostors {n[3]}, "
                + $"buffers {_trees.BufferBytes / 1048576.0:F1} MB"
                + (_trees.Clumps != null ? $", clumps {_trees.Clumps.Count} ({_trees.Clumps.BakedTrees} trees baked)" : "") + $", canopy {_trees.Canopy:F2}");
        }
    }
}
