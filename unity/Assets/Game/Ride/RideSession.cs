using System;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.Ride
{
    /// <summary>
    /// U-29: one ride on a pack, as TS main runs it each frame: the ground and colliders brought in round the rider, the
    /// per-frame hit clears (RideFrame), then Rider.Update with the frame's real dt, whose 1/120 s accumulator (capped at
    /// 0.1 s a frame) makes the fixed steps. Unity's FixedUpdate and PhysX play no part. After the steps the pose is read
    /// interpolated between the last two (applyRenderPose / restoreSimPose), for drawing. Plain C# under a MonoBehaviour,
    /// so a test can drive it frame by frame. With <see cref="Lift"/> set (the production scene's lifts), each frame first
    /// runs the lift ride (TS RideFrame.simulate): E boards in a boarding zone, and while the rider is carried the rider's
    /// own steps are skipped.
    /// </summary>
    public sealed partial class RideSession
    {
        /// <summary>fine tiles are asked for this far round the rider (m); the ones under it are read now if still out</summary>
        const double FineAhead = 1000;

        public PackStream Stream { get; }
        /// <summary>the snow: the DEM with the tree lines' trench and the mogul bumps (and, on the production terrain, the tree wells)</summary>
        public DemGround Ground { get; }
        /// <summary>what the rider rides: <see cref="Ground"/>, or it with the bridge decks over it (TS Pack.groundHeight)</summary>
        public IGround RiderGround { get; }
        public ColliderFeed Colliders { get; } = new ColliderFeed();
        public TreeColliders Trees { get; }
        public Rider Rider { get; }
        /// <summary>the lift ride on the scene's lifts, or null with none (the tools, a scene whose lifts failed to build)</summary>
        public LiftRide Lift { get; set; }
        /// <summary>the last Tick carried the rider on a lift (TS RideFrame onLift); false after a frame with no Tick</summary>
        public bool OnLift { get; private set; }
        public PackReader Pack => Stream.Reader;
        /// <summary>the mask sets the sim reads each step (the surface mask, the mogul amplitude, the afternoon bumps), streamed like the fine heights</summary>
        readonly MaskSet[] _masks;

        /// <summary>a ride on the pack's own ground with a field of <paramref name="mogulShape"/> (null: the default; the trace
        /// tests, the tools)</summary>
        public RideSession(PackStream stream, MogulShape mogulShape = null) : this(stream, null, null, mogulShape) { }

        /// <summary>
        /// A ride on <paramref name="ground"/> (null: a new <see cref="DemGround"/> on the pack), riding
        /// <paramref name="riderGround"/> (null: the ground itself). The production scene passes the terrain's ground and
        /// the bridge decks over it, so the rider stands on what is drawn.
        /// </summary>
        public RideSession(PackStream stream, DemGround ground, IGround riderGround) : this(stream, ground, riderGround, null) { }

        RideSession(PackStream stream, DemGround ground, IGround riderGround, MogulShape mogulShape)
        {
            Stream = stream;
            foreach (var s in Pack.Sets) if (s != Pack.Fine) s.LoadAll();
            // the snow under the trees reads the canopy grid from the first step, not once the trees' cover task has it (70 ms on Vail)
            if (Pack.Canopy != null && !Pack.Canopy.Loaded) Pack.Canopy.Load();
            Ground = ground ?? new DemGround(Pack, true, mogulShape);
            RiderGround = riderGround ?? Ground;
            _masks = Array.FindAll(new[] { Pack.Mask, Pack.Moguls, Pack.AfternoonBumps }, k => k != null);
            Trees = new TreeColliders(Pack, Colliders);
            Rider = new Rider(RiderGround, Colliders.Collider) { Lines = Ground.treeLines };
        }

        /// <summary>where the rider was last placed (pack m): a restart mostly comes back here</summary>
        public (double x, double y) PlacedAt { get; private set; }

        /// <summary>the rider at (x, y) facing `heading`, at rest; `groomed` the snow under it until the first step reads the mask</summary>
        public void Place(double x, double y, double heading, bool groomed)
        {
            // every teleport leaves the lift first (TS liftRide.cancel at each reset), so no carry writes the rider after it
            Lift?.cancel();
            OnLift = false;
            PlacedAt = (x, y);
            Surround(x, y);
            Rider.Reset(x, y, heading);
            Rider.Surface.Groomed = groomed ? 1 : 0;
            UpdatePose();
        }

        /// <summary>
        /// one frame of real time `dt` with this frame's input; <paramref name="interact"/> is E this frame (board, skip to
        /// the top), and the tuck held fast-forwards a ride
        /// </summary>
        public void Tick(double dt, Sim.Input input, bool interact = false)
        {
            Surround(Rider.X, Rider.Y);
            Rider.LastHit = ""; Rider.HitSpeed = 0; // TS RideFrame clears these before each frame
            OnLift = Lift != null && Lift.update(Rider, dt, interact, input.Tuck || input.TuckButton);
            if (!OnLift) Rider.Update(dt, input);
            UpdatePose();
        }

        /// <summary>
        /// a frame behind the map (TS RideFrame's `hold` drive): no physics step, but a lift ride carries on (no skip, no
        /// fast-forward); off a lift the rider stays where they are
        /// </summary>
        public void Carry(double dt)
        {
            Surround(Rider.X, Rider.Y);
            OnLift = Lift != null && Lift.update(Rider, dt, false);
            UpdatePose();
        }

        /// <summary>
        /// a frame the sim does not run (the free camera is off the rider): not on a lift this frame (TS onLift is !detached
        /// &amp;&amp; ...)
        /// </summary>
        public void Hold() => OnLift = false;

        /// <summary>a frame with the rider moved outside the sim (a replay on it): not on a lift, the pose read from it as it is</summary>
        public void Repose()
        {
            OnLift = false;
            UpdatePose();
        }

        /// <summary>the ground, masks and tree trunks round (x, y) brought in now (U-70: a map drop finds its spot after this)</summary>
        public void Surround(double x, double y)
        {
            Stream.Apply();
            Request(x - FineAhead, y - FineAhead, x + FineAhead, y + FineAhead);
            LoadUnder(x, y); // the rider never rides on a coarser set for want of a tile that is still decoding
            Trees.Stream(x, y);
        }

        /// <summary>the 3 x 3 tiles under (x, y) of the fine heights and the masks the sim reads, now, on the calling thread</summary>
        public void LoadUnder(double x, double y)
        {
            var f = Pack.Fine;
            var m = f.Meta;
            int tx = (int)Math.Floor((x - m.MinX) / f.Size), ty = (int)Math.Floor((y - m.MinY) / f.Size);
            for (int j = ty - 1; j <= ty + 1; j++)
                for (int i = tx - 1; i <= tx + 1; i++)
                    if (i >= 0 && j >= 0 && i < m.TilesX && j < m.TilesY && !f.IsLoaded(i, j)) f.LoadTile(i, j);
            foreach (var k in _masks)
            {
                var km = k.Meta;
                int kx = (int)Math.Floor((x - km.MinX) / k.Size), ky = (int)Math.Floor((y - km.MinY) / k.Size);
                for (int j = ky - 1; j <= ky + 1; j++)
                    for (int i = kx - 1; i <= kx + 1; i++)
                        if (i >= 0 && j >= 0 && i < km.TilesX && j < km.TilesY && !k.Has(km.MinX + (i + 0.5) * k.Size, km.MinY + (j + 0.5) * k.Size)) k.LoadTile(i, j);
            }
        }

        /// <summary>ask for the fine heights and the masks the sim reads under a rect (pack m), without waiting for them</summary>
        public void Request(double minX, double minY, double maxX, double maxY)
        {
            // a pack may ship without a fine set (PackReader leaves it null): then only the masks stream
            if (Pack.Fine != null) Stream.Request(Pack.Fine, minX, minY, maxX, maxY);
            foreach (var k in _masks) Stream.Request(k, minX, minY, maxX, maxY, k.Dir);
        }

        /// <summary>the drawn pose read from the rider (RideSession.Pose.cs); a dotnet build has no pose to keep</summary>
        partial void UpdatePose();
    }
}
