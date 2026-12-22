using System.Globalization;
using System.Linq;
using SnowboardAnywhere.Game.EditorTools;
using SnowboardAnywhere.Game.Terrain;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Sim;
using UnityEngine;

namespace SnowboardAnywhere.Game.Trees.EditorTools
{
    /// <summary>
    /// The forest in the stills (U-45, TS High), settled before each still, and the tree wells round the eye (U-48, TS's
    /// default February snowpack). -notrees leaves both out, -nowells the wells, -hidetrees keeps the trees and wells but
    /// does not draw the trees; -treedump &lt;dir&gt; writes the card and impostor atlases there;
    /// -noocclusion draws the trees a view from the same eye had hidden too. -quality and -newsnow (StillConditions) set
    /// the Trees, Forest, tree shadows and the snow on the boughs and under the shrubs as the game does; every still logs the
    /// crown cover drawn round its spot (CrownCover). The rocks and the shrubs
    /// ride the forest's renderer (so -notrees leaves them out too): every rock cell in range and the shrubs in reach of
    /// the eye, under the month's snowpack (-snowdepth sets one depth everywhere); -norocks and -noshrubs leave them out.
    /// The trees sink into the same snowpack's settled part (TreeBurial); -noburial stands them on the bare ground.
    /// </summary>
    sealed class TreesStillStep : StillStep
    {
        TreeRenderer _trees;
        Rocks _rocks;
        Shrubs _shrubs;
        /// <summary>updates a still gives the rocks and shrubs to stream in before it says what is still missing</summary>
        const int StreamUpdates = 20000;

        public override int Order => 200;

        public override void Setup(StillScene scene)
        {
            if (scene.Args.Has("-notrees")) return;
            _trees = StillCapture.MakeTrees(scene.Stream.Reader, scene.Camera);
            if (scene.Conditions is StillConditions c)
            {
                // the game's Trees, Forest, Shadows and the snow on the boughs at this Detail and New snow (RideScene.Settings)
                (_trees.density, _trees.forest, _trees.castShadows) = (c.Trees, c.Forest, c.Shadows);
                var (load, melt, ghost) = c.TreeSnow(scene.Sky);
                (_trees.snowLoad, _trees.snowMelt, _trees.snowGhost) = ((float)load, (float)melt, (float)ghost);
            }
            // the trees sink into the month's settled snowpack, as in the ride (-snowdepth one depth, -noburial none)
            var snowpack = Snowpack.snowpackState(scene.Args.Number("-month", 2), SnowDay.mid, scene.Conditions?.SnowCover ?? 0,
                scene.Options.SnowDepth);
            if (!scene.Options.NoBurial) _trees.burial = new TreeBurial(scene.Stream.Reader, snowpack);
            if (!scene.Args.Has("-nowells")) scene.Terrain.SetTrees(new TreeCellSource(scene.Stream.Reader, () => _trees.Stream?.Cells));
            _trees.drawTrees = !scene.Args.Has("-hidetrees");
            var ground = scene.Terrain.Moguls.Ground;
            if (!scene.Args.Has("-norocks")) _rocks = new Rocks(scene.Stream, ground, _trees, null);
            if (scene.Args.Has("-noshrubs")) return;
            _shrubs = new Shrubs(scene.Stream.Reader, ground, _trees, null);
            _shrubs.SetSnowpack(snowpack);
        }

        /// <summary>every rock cell in range placed and the shrubs round the eye gathered on their ground, then uploaded</summary>
        void StreamRocksAndShrubs(StillScene scene, EyePose pose)
        {
            if (_rocks == null && _shrubs == null) return;
            int left = 0;
            for (int i = 0; i < StreamUpdates; i++)
            {
                scene.Stream.Apply();
                _rocks?.Update(pose.x, pose.y, pose.x, pose.y);
                if (_shrubs != null) { _shrubs.NearRadius = _trees.NearRadius; _shrubs.Update(pose.x, pose.y, pose.x, pose.y); }
                left = (_rocks?.Pending ?? 0) + (_shrubs?.Pending ?? 0) + (_shrubs?.Unresolved ?? 0);
                if (left == 0) break;
                System.Threading.Thread.Sleep(1);
            }
            StillCapture.SettleTrees(_trees, scene.Camera);
            Debug.Log($"StillCapture: {pose.id} rocks: {_trees.LiveIn(InstanceLayer.Rock).count} in {_rocks?.PlacedCells ?? 0} cells; "
                + $"shrubs: {_shrubs?.Drawn ?? 0} drawn, {_shrubs?.Buried ?? 0} under the snow; not streamed in: {left}");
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
            StreamRocksAndShrubs(scene, pose);
            if (scene.Args.Get("-treedump") is string dump) TreeDump.Write(_trees, dump);
        }

        public override void AfterRender(StillScene scene, EyePose pose)
        {
            if (_trees == null) return;
            var n = _trees.DrawnPerLod();
            Debug.Log($"StillCapture: {pose.id} trees: {_trees.LiveTrees} in {_trees.LiveCells} cells, drawn lod0 {n[0]} "
                + $"({_trees.DrawnMid()} one-quad) lod1 {n[1]} lod2 {n[2]} impostors {n[3]}, "
                + $"buffers {_trees.BufferBytes / 1048576.0:F1} MB"
                + (_trees.Clumps != null ? $", clumps {_trees.Clumps.Count} ({_trees.Clumps.BakedTrees} trees baked)" : "") + $", canopy {_trees.Canopy:F2}");
            LogCover(scene, pose);
        }

        /// <summary>
        /// The forest check's number: the crown cover drawn round the eye from the live cells, one line tools/forest_check.mjs
        /// reads (`... crown cover at x,y quality q newsnow n: 250 m 0.1733, 600 m ...`). For a chase view the point is the
        /// view's own x, y (the rider's), where the reference was measured, not the camera behind it.
        /// </summary>
        void LogCover(StillScene scene, EyePose pose)
        {
            var cells = _trees.Stream?.Cells.Values;
            if (cells == null) return;
            var at = scene.View;
            string q = scene.Conditions?.Quality ?? "default", n = scene.Conditions?.NewSnow ?? "default";
            var radii = CrownCover.Radii.Select(r =>
                string.Format(CultureInfo.InvariantCulture, "{0} m {1:F4}", r, CrownCover.Around(cells, at.x, at.y, r)));
            Debug.Log(string.Format(CultureInfo.InvariantCulture, "StillCapture: {0} crown cover at {1},{2} quality {3} newsnow {4}: {5}",
                pose.id, at.x, at.y, q, n, string.Join(", ", radii)));
        }
    }
}
