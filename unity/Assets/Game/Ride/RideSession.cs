using System;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;
using UnityEngine;

namespace SnowboardAnywhere.Game.Ride
{
    /// <summary>
    /// U-29: one ride on a pack, as TS main runs it each frame: the ground and colliders brought in round the rider, the
    /// per-frame hit clears (RideFrame), then Rider.update with the frame's real dt, whose 1/120 s accumulator (capped at
    /// 0.1 s a frame) makes the fixed steps. Unity's FixedUpdate and PhysX play no part. After the steps the pose is read
    /// interpolated between the last two (applyRenderPose / restoreSimPose), for drawing. Plain C# under a MonoBehaviour,
    /// so a test can drive it frame by frame.
    /// </summary>
    public sealed class RideSession
    {
        /// <summary>fine tiles are asked for this far round the rider (m); the ones under it are read now if still out</summary>
        const double FINE_AHEAD = 1000;

        public readonly PackStream stream;
        public readonly DemGround ground;
        public readonly ColliderFeed colliders = new ColliderFeed();
        public readonly TreeColliders trees;
        public readonly Rider sim;
        /// <summary>the interpolated pose after the last Tick or Place, in Unity terms</summary>
        public RidePose pose;

        public PackReader pack => stream.Reader;
        /// <summary>the mask sets the sim reads each step (the surface mask and the mogul amplitude, U-22), streamed like the fine heights</summary>
        readonly MaskSet[] masks;

        public RideSession(PackStream stream)
        {
            this.stream = stream;
            foreach (var s in pack.Sets) if (s != pack.Fine) s.LoadAll();
            ground = new DemGround(pack);
            masks = Array.FindAll(new[] { pack.Mask, pack.Moguls }, k => k != null);
            trees = new TreeColliders(pack, colliders);
            sim = new Rider(ground, colliders.collider);
        }

        /// <summary>the rider at (x, y) facing `heading`, at rest; `groomed` the snow under it until the first step reads the mask</summary>
        public void Place(double x, double y, double heading, bool groomed)
        {
            Surround(x, y);
            sim.reset(x, y, heading);
            sim.surface.groomed = groomed ? 1 : 0;
            Pose();
        }

        /// <summary>one frame of real time `dt` with this frame's input</summary>
        public void Tick(double dt, Sim.Input input)
        {
            Surround(sim.x, sim.y);
            sim.lastHit = ""; sim.hitSpeed = 0; // TS RideFrame clears these before each frame
            sim.update(dt, input);
            Pose();
        }

        /// <summary>the ground, masks and tree trunks round (x, y) brought in now (U-70: a map drop finds its spot after this)</summary>
        public void Surround(double x, double y)
        {
            var f = pack.Fine;
            stream.Apply();
            stream.Request(f, x - FINE_AHEAD, y - FINE_AHEAD, x + FINE_AHEAD, y + FINE_AHEAD);
            // the rider never rides on a coarser set for want of a tile that is still decoding: the 3 x 3 under it, now
            var m = f.Meta;
            int tx = (int)Math.Floor((x - m.MinX) / f.Size), ty = (int)Math.Floor((y - m.MinY) / f.Size);
            for (int j = ty - 1; j <= ty + 1; j++)
                for (int i = tx - 1; i <= tx + 1; i++)
                    if (i >= 0 && j >= 0 && i < m.TilesX && j < m.TilesY && !f.IsLoaded(i, j)) f.LoadTile(i, j);
            foreach (var k in masks)
            {
                stream.Request(k, x - FINE_AHEAD, y - FINE_AHEAD, x + FINE_AHEAD, y + FINE_AHEAD, k.Dir);
                var km = k.Meta;
                int kx = (int)Math.Floor((x - km.MinX) / k.Size), ky = (int)Math.Floor((y - km.MinY) / k.Size);
                for (int j = ky - 1; j <= ky + 1; j++)
                    for (int i = kx - 1; i <= kx + 1; i++)
                        if (i >= 0 && j >= 0 && i < km.TilesX && j < km.TilesY && !k.Has(km.MinX + (i + 0.5) * k.Size, km.MinY + (j + 0.5) * k.Size)) k.LoadTile(i, j);
            }
            trees.Stream(x, y);
        }

        void Pose()
        {
            sim.applyRenderPose();
            try
            {
                var up = WorldFrame.Dir(sim.normal);
                var fwd = Quaternion.Euler(0, WorldFrame.Yaw(sim.heading), 0) * Vector3.forward;
                pose.position = WorldFrame.ToUnity(sim.x, sim.y, sim.z);
                pose.rotation = Quaternion.LookRotation(Vector3.ProjectOnPlane(fwd, up), up);
                pose.board = Quaternion.Euler(0, WorldFrame.Yaw(sim.boardYaw - sim.heading), (float)(-sim.edge * 180 / Math.PI));
            }
            finally { sim.restoreSimPose(); }
        }
    }

    /// <summary>the rider as drawn: turned to its heading on the ground normal, and the board's local turn and edge roll</summary>
    public struct RidePose
    {
        public Vector3 position;
        public Quaternion rotation, board;
    }
}
