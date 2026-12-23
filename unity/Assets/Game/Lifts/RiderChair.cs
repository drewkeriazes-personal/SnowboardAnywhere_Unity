using System;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Game.World.Built;
using SnowboardAnywhere.Sim;
using UnityEngine;
using UnityEngine.Rendering;

namespace SnowboardAnywhere.Game.Lifts
{
    /// <summary>
    /// The chair or gondola cabin that carries the rider (port of game/src/world/RiderChair.ts). It follows the rider for the
    /// whole ride with the seat under them, facing up the line; in the boarding and unloading dip, where the sim lowers the
    /// rider toward the snow, a hanger stretches from its grip up to the cable, so the rider is carried, not floating. A
    /// gondola is the cabin built to be seen from inside (<see cref="LiftModels.CabinShell"/>), the rider on its back bench
    /// facing up the line and their board in the rack outside the doors. Surface lifts and carpets show nothing (the rider
    /// stays on the snow). Unlike TS it swings a little about its grip, and <see cref="SwayRider"/> swings the drawn rider
    /// with it. The line's own carrier at the rider is hidden by <see cref="LiftNetwork.Update"/>'s `hide`.
    /// </summary>
    public sealed class RiderChair : IDisposable
    {
        /// <summary>where the cabin's middle is from the rider's hips (m, Unity z, -z ahead): they sit on the back bench</summary>
        const float CABIN_RIDER_Z = -(float)LiftRuntime.CABIN_SEAT_Z;
        /// <summary>the grip-to-cable gap (m) past which the hanger is drawn</summary>
        const float HANGER_FROM = 0.1f;
        /// <summary>
        /// the swing (deg) across the line and along it, its rates (rad/s, about a 2.4 m pendulum's 2), and how much more
        /// hanger gap (m) fades it out in the dip, where the board nears the snow
        /// </summary>
        const float SWAY_ROLL = 1.2f, SWAY_PITCH = 0.8f, ROLL_RATE = 1.9f, PITCH_RATE = 2.2f, SWAY_FADE = 1;

        /// <summary>at the grip, turned to the rider's heading and the swing</summary>
        public Transform Root { get; }
        public bool Shown => Root.gameObject.activeSelf;
        /// <summary>the extra hanger to the cable is drawn (the loading or unloading dip)</summary>
        public bool HangerShown => hanger.gameObject.activeSelf;
        /// <summary>the hanger's top (Unity world), meaningful while <see cref="HangerShown"/></summary>
        public Vector3 HangerTop => hanger.TransformPoint(0, 0.5f, 0);

        readonly Transform hanger;
        readonly Material lit, glass, board;
        readonly Func<LiftRuntime, bool> dressed;
        readonly Mesh hangerMesh, boardMesh;
        GameObject seat;
        Mesh seatMesh, glassMesh;
        string kind = "";
        /// <summary>this frame's swing, in world space about <see cref="Root"/></summary>
        Quaternion sway = Quaternion.identity;

        /// <param name="lit">the lifts' material (<see cref="LiftNetwork.Material"/>)</param>
        /// <param name="board">the rider's board material, for the board in the gondola's rack</param>
        /// <param name="dressed">whether a lift's chairs are drawn in real materials (<see cref="LiftNetwork.Dressed"/>); null: none</param>
        public RiderChair(Transform parent, Material lit, Material board, Func<LiftRuntime, bool> dressed = null)
        {
            this.dressed = dressed;
            this.lit = lit;
            this.board = board;
            Root = new GameObject("rider chair").transform;
            Root.SetParent(parent, false);
            Root.gameObject.SetActive(false);
            glass = new Material(Resources.Load<Shader>("LiftGlass")) { name = "rider cabin glass" };
            glass.SetColor("_Color", new Color32(0x6f, 0x8f, 0xa8, (byte)Mathf.RoundToInt(0.22f * 255)));
            hangerMesh = LiftModels.Hanger();
            boardMesh = LiftModels.RackedBoard();
            hanger = Part("hanger", Root, hangerMesh, lit, true).transform;
        }

        /// <summary>
        /// Per frame (TS RiderChair.update): `lift` the lift carrying the rider, null (or a surface lift or carpet) hides it;
        /// the rider at pack (x, y, z) on `heading`; `cableZ` the cable's height over the rider (pack z); `time` the swing's
        /// clock (s)
        /// </summary>
        public void Update(LiftRuntime lift, double x, double y, double z, double heading, double cableZ, double time)
        {
            if (lift == null || (lift.kind != LiftKind.chair && lift.kind != LiftKind.gondola))
            {
                Root.gameObject.SetActive(false);
                sway = Quaternion.identity;
                return;
            }
            bool gondola = lift.kind == LiftKind.gondola;
            bool real = dressed != null && dressed(lift);
            string want = gondola ? "gondola" : $"{(real ? "hero " : "")}chair{lift.seats}";
            if (want != kind) Build(want, gondola, lift.seats, real);
            Root.gameObject.SetActive(true);
            // the grip placed so the seat top (the chair's, or the cabin's bench) is SEAT_TOP above the rider origin
            double seatTop = gondola ? LiftRuntime.CABIN_FLOOR_Y + LiftRuntime.CABIN_BENCH_H : LiftRuntime.CHAIR_SEAT_TOP;
            double originZ = z + LiftRuntime.SEAT_TOP - seatTop;
            float gap = (float)(cableZ - originZ);
            float w = Mathf.Clamp01(1 - (gap - HANGER_FROM) / SWAY_FADE);
            var swing = Quaternion.Euler(SWAY_PITCH * w * Mathf.Sin((float)(time * PITCH_RATE) + 1.3f), 0,
                SWAY_ROLL * w * Mathf.Sin((float)(time * ROLL_RATE)));
            // the models face three.js +z (Unity -z): a half turn faces them along the heading
            var yaw = Quaternion.Euler(0, WorldFrame.Yaw(heading) + 180, 0);
            Root.SetPositionAndRotation(WorldFrame.ToUnity(x, y, originZ), yaw * swing);
            sway = yaw * swing * Quaternion.Inverse(yaw);
            // the extra hanger from the grip up to the cable in the dip (over the cabin's grip, ahead of the rider)
            bool hang = gap > HANGER_FROM;
            hanger.gameObject.SetActive(hang);
            if (!hang) return;
            hanger.localScale = new Vector3(1, gap, 1);
            hanger.localPosition = new Vector3(0, gap / 2, gondola ? CABIN_RIDER_Z : 0);
        }

        /// <summary>the drawn rider swung with the chair about its grip (once a frame, after the rider is drawn)</summary>
        public void SwayRider(Transform rider)
        {
            if (!Shown) return;
            var pivot = Root.position;
            rider.SetPositionAndRotation(pivot + sway * (rider.position - pivot), sway * rider.rotation);
        }

        /// <summary>the chair for `seats`, or the cabin with its glass and racked board, the back bench under the rider</summary>
        void Build(string want, bool gondola, int seats, bool real)
        {
            LiftNetwork.Gone(seat);
            LiftNetwork.Gone(seatMesh);
            LiftNetwork.Gone(glassMesh);
            glassMesh = null;
            kind = want;
            if (!gondola)
            {
                seatMesh = real ? BuiltLook.ToMesh(LiftKit.Chair(seats), "hero chair") : LiftModels.Chair(seats);
                seat = Part("chair", Root, seatMesh, real ? BuiltLook.Material : lit, true);
                return;
            }
            seat = new GameObject("rider cabin");
            seat.transform.SetParent(Root, false);
            seat.transform.localPosition = new Vector3(0, 0, CABIN_RIDER_Z);
            seatMesh = LiftModels.CabinShell();
            glassMesh = LiftModels.CabinGlass();
            Part("cabin shell", seat.transform, seatMesh, lit, true);
            Part("cabin glass", seat.transform, glassMesh, glass, false);
            var b = Part("racked board", seat.transform, boardMesh, board, true).transform;
            b.localPosition = new Vector3(LiftModels.Cabin.RackX, LiftModels.Cabin.RackY, -LiftModels.Cabin.RackZ);
        }

        static GameObject Part(string name, Transform parent, Mesh mesh, Material material, bool shadows)
        {
            var g = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
            g.transform.SetParent(parent, false);
            g.GetComponent<MeshFilter>().sharedMesh = mesh;
            var r = g.GetComponent<MeshRenderer>();
            r.sharedMaterial = material;
            r.shadowCastingMode = shadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
            return g;
        }

        /// <summary>destroy the chair and the meshes and glass it made (the lifts' and the board's materials are not its own)</summary>
        public void Dispose()
        {
            LiftNetwork.Gone(Root.gameObject);
            foreach (var o in new UnityEngine.Object[] { seatMesh, glassMesh, hangerMesh, boardMesh, glass }) LiftNetwork.Gone(o);
        }
    }
}
