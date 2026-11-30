using System;
using System.Collections.Generic;
using SnowboardAnywhere.Game.World;
using UnityEngine;

namespace SnowboardAnywhere.Game.UI
{
    /// <summary>
    /// FEAT-454 (U-71): riders dropping lines behind the main menu, the TS world/AttractGhosts.ts timing on stand-in
    /// figures. Every take starts when the menu goes live (<see cref="Restart"/>), first sets off after its `delay`,
    /// again every `every` seconds, and shows only from the last moment it is out of the shot's frame before it rides
    /// in to the first moment it is out again after (FEAT-177), so it rides in and out instead of popping. Not ported:
    /// the fade for a take that starts or ends in frame, the distance LODs and the behind-the-terrain skip (TS costs on
    /// full rider meshes; the depth buffer hides a stand-in), and park / unpark (the figures are cheap).
    /// </summary>
    public sealed class AttractGhosts
    {
        const double VIEW_STEP = 0.1, GHOST_R = 3;

        sealed class Ghost { public AttractTake take; public Figure fig; public double from, to; }

        public readonly Transform root;
        readonly List<Ghost> ghosts = new List<Ghost>();
        readonly Plane[] planes = new Plane[6];
        double t;

        public AttractGhosts(IReadOnlyList<AttractTake> takes, Material material)
        {
            root = new GameObject("Attract ghosts").transform;
            for (int i = 0; i < takes.Count; i++)
                ghosts.Add(new Ghost { take = takes[i], fig = new Figure($"Ghost {i}", takes[i].outfit, i, root, material), to = takes[i].end });
        }

        public int count => ghosts.Count;
        /// <summary>the ghosts drawn now</summary>
        public int shown { get { int n = 0; foreach (var g in ghosts) if (g.fig.visible) n++; return n; } }

        /// <summary>every take from its start, its window fitted to the camera on the shot's start pose</summary>
        public void Restart(Camera cam)
        {
            GeometryUtility.CalculateFrustumPlanes(cam, planes);
            foreach (var g in ghosts)
            {
                double first = -1, last = -1;
                for (double lt = 0; lt <= g.take.end; lt += VIEW_STEP) if (Seen(g, lt)) { if (first < 0) first = lt; last = lt; }
                g.from = first < 0 ? 0 : Math.Max(0, first - VIEW_STEP);
                g.to = last < 0 ? g.take.end : Math.Min(g.take.end, last + VIEW_STEP);
            }
            t = 0;
            Update(0);
        }

        bool Seen(Ghost g, double lt)
        {
            var s = g.take.At(lt);
            return GeometryUtility.TestPlanesAABB(planes, new Bounds(WorldFrame.ToUnity(s.x, s.y, s.z + 1), Vector3.one * (float)(2 * GHOST_R)));
        }

        public void Update(double dt)
        {
            t += dt;
            foreach (var g in ghosts)
            {
                var k = g.take;
                // its time in the take: -1 before its delay or between its runs
                double lt = t < k.delay ? -1 : (t - k.delay) % k.every;
                bool on = lt >= g.from && lt <= g.to;
                g.fig.visible = on;
                if (!on) continue;
                var s = k.At(lt);
                var heading = Quaternion.Euler(0, WorldFrame.Yaw(s.hd), 0);
                // TS RiderView turns a goofy rider's board round; the stand-in is symmetric, so only the yaw and edge show
                g.fig.Pose(WorldFrame.ToUnity(s.x, s.y, s.z), heading, Quaternion.Euler(0, WorldFrame.Yaw(s.h - s.hd), (float)(-s.e * 60)));
            }
        }

        public bool visible { set => root.gameObject.SetActive(value); }
    }
}
