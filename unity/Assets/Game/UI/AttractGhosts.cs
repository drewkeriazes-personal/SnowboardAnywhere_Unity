using System.Collections.Generic;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Sim;
using UnityEngine;

namespace SnowboardAnywhere.Game.UI
{
    /// <summary>
    /// FEAT-454 (U-71): riders dropping lines behind the main menu (TS world/AttractGhosts.ts): U-28's `AttractGhost`
    /// clock on stand-in figures. Every take starts when the menu goes live (<see cref="Restart"/>), sets off after its
    /// `delay` and again every `every` seconds, and shows only over the window fitted to the shot's frustum (FEAT-177),
    /// so it rides in and out instead of popping. Not drawn yet: the fade where a window starts or ends in frame
    /// (`alpha`; the stand-in is opaque), the distance LODs and the behind-the-terrain skip (TS costs on full rider
    /// meshes; the depth buffer hides a stand-in), and park / unpark (the figures are cheap). U-61's rider body
    /// replaces the figures.
    /// </summary>
    public sealed class AttractGhosts
    {
        const float GHOST_R = 3;

        readonly Transform root;
        readonly List<AttractGhost> ghosts;
        readonly List<Figure> figs = new List<Figure>();
        readonly Plane[] planes = new Plane[6];
        double t;

        public AttractGhosts(List<AttractGhost> ghosts, Material material)
        {
            this.ghosts = ghosts;
            root = new GameObject("Attract ghosts").transform;
            for (int i = 0; i < ghosts.Count; i++) figs.Add(new Figure($"Ghost {i} ({ghosts[i].file})", ghosts[i].take.outfit, i, root, material));
        }

        public int count => ghosts.Count;
        /// <summary>the ghosts drawn now</summary>
        public int shown { get { int n = 0; foreach (var f in figs) if (f.visible) n++; return n; } }

        /// <summary>every take from its start, its window fitted to the camera on the shot's start pose</summary>
        public void Restart(Camera cam)
        {
            GeometryUtility.CalculateFrustumPlanes(cam, planes);
            foreach (var g in ghosts)
                g.fitWindow(s => GeometryUtility.TestPlanesAABB(planes, new Bounds(WorldFrame.ToUnity(s.x, s.y, s.z + 1), Vector3.one * (2 * GHOST_R))));
            t = 0;
            Update(0);
        }

        public void Update(double dt)
        {
            t += dt;
            for (int i = 0; i < ghosts.Count; i++)
            {
                var s = ghosts[i].poseAt(t);
                figs[i].visible = s != null;
                if (s == null) continue;
                // TS RiderView turns a goofy rider's board round; the stand-in is symmetric, so only the yaw and edge show
                figs[i].Pose(WorldFrame.ToUnity(s.x, s.y, s.z), Quaternion.Euler(0, WorldFrame.Yaw(s.hd), 0),
                    Quaternion.Euler(0, WorldFrame.Yaw(s.h - s.hd), (float)(-s.e * Tuning.EDGE_FULL * 180 / System.Math.PI)));
            }
        }

        public bool visible { set => root.gameObject.SetActive(value); }
    }
}
