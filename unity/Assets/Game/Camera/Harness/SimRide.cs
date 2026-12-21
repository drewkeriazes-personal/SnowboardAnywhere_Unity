using System;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;
using SnowboardAnywhere.Game.Terrain;
using UnityEngine;

namespace SnowboardAnywhere.Game.Cameras.Harness
{
    /// <summary>
    /// FEAT-448 (U-59): the camera harness's ride, a stand-in for U-29's driver: the sim rider on a pack (the drawn
    /// terrain's ground, no colliders) stepped from Update on a script, so every camera can be tried without riding:
    /// straight down from the top of Born Free, tucked under <see cref="tuckBelow"/> m/s, back to the top every
    /// <see cref="restartAfter"/> s. It stands still while the camera is detached (free fly), as TS does. Draws a capsule and a board at the render pose.
    /// </summary>
    public sealed class SimRide : MonoBehaviour, ICameraTarget
    {
        /// <summary>the top of Born Free on Vail (U-13's RunStart: pack metres, heading in degrees clockwise from north), groomed</summary>
        public const double BornFreeX = -3245.3, BornFreeY = 2220.8, BornFreeHeading = -2.7;

        [Tooltip("Folder holding the packs; blank: SBA_PACKS, else packs/ beside the checkout")]
        public string packsDir = "";
        public string packSlug = "vail";
        public double startX = BornFreeX, startY = BornFreeY, startHeadingDeg = BornFreeHeading;
        public float tuckBelow = 12;
        public float restartAfter = 40;
        public RideCamera rideCamera;
        public TerrainLod terrain;
        public Transform body, board;

        public PackStream stream { get; private set; }
        public Rider sim { get; private set; }
        public double time { get; private set; }
        DemGround ground;
        readonly Sim.Input input = new Sim.Input();

        void Awake()
        {
            try { Open(); }
            catch (Exception e) { Debug.LogException(e, this); enabled = false; }
        }

        void Update()
        {
            var rig = rideCamera != null ? rideCamera.Rig : null;
            if (rig == null || !rig.Detached) Tick(Time.deltaTime);
            if (time > restartAfter)
            {
                Restart();
                if (rig != null) rig.Snap();
            }
            Draw();
        }

        /// <summary>
        /// open the pack, hand its stream to the terrain and put the rider at the start; the rider rides the terrain's
        /// ground (its moguls as drawn), so the board sits on the snow on screen, else the pack's own DemGround
        /// </summary>
        public void Open()
        {
            stream = PackStream.Open(packSlug, packsDir);
            foreach (var s in stream.Reader.Sets) if (s != stream.Reader.Fine) s.LoadAll();
            if (terrain != null) terrain.Init(stream);
            ground = terrain != null ? terrain.Moguls.Ground : new DemGround(stream.Reader);
            sim = new Rider(ground, null);
            Restart();
        }

        public void Restart()
        {
            Surround(startX, startY);
            sim.Reset(startX, startY, startHeadingDeg * Math.PI / 180);
            sim.Surface.Groomed = 1;
            time = 0;
        }

        /// <summary>one frame of the scripted ride: straight, tucked below tuckBelow</summary>
        public void Tick(double dt)
        {
            Surround(sim.X, sim.Y);
            input.Steer = 0;
            input.Tuck = sim.Speed < tuckBelow;
            sim.Update(dt, input);
            time += dt;
        }

        /// <summary>the fine tiles round the rider: asked for 500 m round, and the ones under it now</summary>
        void Surround(double x, double y)
        {
            stream.Apply();
            stream.Request(stream.Reader.Fine, x - 500, y - 500, x + 500, y + 500);
            for (int j = -1; j <= 1; j++)
                for (int i = -1; i <= 1; i++)
                    stream.GroundNow(x + i * 50, y + j * 50);
        }

        public void Draw()
        {
            if (body == null) return;
            sim.ApplyRenderPose();
            try
            {
                var up = WorldFrame.Dir(sim.Normal);
                var fwd = Quaternion.Euler(0, WorldFrame.Yaw(sim.Heading), 0) * Vector3.forward;
                body.SetPositionAndRotation(WorldFrame.ToUnity(sim.X, sim.Y, sim.Z), Quaternion.LookRotation(Vector3.ProjectOnPlane(fwd, up), up));
                if (board != null) board.localRotation = Quaternion.Euler(0, WorldFrame.Yaw(sim.BoardYaw - sim.Heading), (float)(-sim.Edge * 180 / Math.PI));
            }
            finally { sim.RestoreSimPose(); }
        }

        public Rider Rider => sim;
        public bool Tuck => input.Tuck;
        public bool OnLift => false;
        public bool LiftAirborne => false;

        public bool Eye(out Vector3 eye)
        {
            eye = default;
            return false;
        }

        public double GroundHeight(double x, double y) => ground.groundHeight(x, y);
        public double BumpAt(double x, double y) => 0;

        public bool Absorb(double x, double y, out double z, out double vz, out double weight)
        {
            z = vz = weight = 0;
            return false;
        }
    }
}
