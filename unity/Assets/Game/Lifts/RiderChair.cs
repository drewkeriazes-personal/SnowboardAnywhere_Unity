using System;
using System.Collections.Generic;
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
    /// gondola is the cabin built to be seen from inside (<see cref="LiftKit.CabinShell"/>), the rider on its back bench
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
        readonly Material glass, board;
        readonly Mesh hangerMesh, boardMesh;
        GameObject seat;
        Mesh seatMesh, glassMesh;
        string kind = "";
        /// <summary>this frame's swing, in world space about <see cref="Root"/></summary>
        Quaternion sway = Quaternion.identity;

        /// <param name="board">the rider's board material, for the board in the gondola's rack</param>
        public RiderChair(Transform parent, Material board)
        {
            this.board = board;
            Root = new GameObject("rider chair").transform;
            Root.SetParent(parent, false);
            Root.gameObject.SetActive(false);
            glass = new Material(Resources.Load<Shader>("LiftGlass")) { name = "rider cabin glass" };
            glass.SetColor("_Color", new Color32(0x6f, 0x8f, 0xa8, (byte)Mathf.RoundToInt(0.22f * 255)));
            hangerMesh = BuiltLook.ToMesh(LiftKit.Hanger(), "rider chair hanger");
            boardMesh = RackedBoard();
            hanger = Part("hanger", Root, hangerMesh, BuiltLook.Material, true).transform;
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
            string want = gondola ? "gondola" : $"chair{lift.seats}";
            if (want != kind) Build(want, gondola, lift.seats);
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
        void Build(string want, bool gondola, int seats)
        {
            LiftNetwork.Gone(seat);
            LiftNetwork.Gone(seatMesh);
            LiftNetwork.Gone(glassMesh);
            glassMesh = null;
            kind = want;
            if (!gondola)
            {
                seatMesh = BuiltLook.ToMesh(LiftKit.Chair(seats), "rider chair");
                seat = Part("chair", Root, seatMesh, BuiltLook.Material, true);
                return;
            }
            seat = new GameObject("rider cabin");
            seat.transform.SetParent(Root, false);
            seat.transform.localPosition = new Vector3(0, 0, CABIN_RIDER_Z);
            seatMesh = BuiltLook.ToMesh(LiftKit.CabinShell(), "rider cabin");
            glassMesh = BuiltLook.ToMesh(LiftKit.CabinGlass(), "rider cabin glass");
            Part("cabin shell", seat.transform, seatMesh, BuiltLook.Material, true);
            Part("cabin glass", seat.transform, glassMesh, glass, false);
            var b = Part("racked board", seat.transform, boardMesh, board, true).transform;
            b.localPosition = new Vector3(LiftKit.Cabin.RackX, LiftKit.Cabin.RackY, LiftKit.Cabin.RackZ);
        }

        /// <summary>
        /// the rider's board standing on its tail in the cabin's rack: rounded nose and tail, its thin side along x,
        /// about its centre; smooth shaded
        /// </summary>
        static Mesh RackedBoard()
        {
            const float r = 0.135f, half = 0.625f, thin = 0.12f;
            const int caps = 4, radial = 12;
            var pos = new List<Vector3>();
            var nrm = new List<Vector3>();
            // rings from the top pole down: the top cap, then the bottom cap (the straight side joins them)
            for (int i = 0; i <= 2 * caps + 1; i++)
            {
                bool top = i <= caps;
                float phi = Mathf.PI / 2 * (top ? i : i - 1) / caps, cy = top ? half : -half;
                for (int j = 0; j < radial; j++)
                {
                    float th = 2 * Mathf.PI * j / radial;
                    var n = new Vector3(Mathf.Sin(phi) * Mathf.Sin(th), Mathf.Cos(phi), Mathf.Sin(phi) * Mathf.Cos(th));
                    pos.Add(new Vector3(r * n.x * thin, cy + r * n.y, r * n.z));
                    nrm.Add(new Vector3(n.x / thin, n.y, n.z).normalized);
                }
            }
            var idx = new List<int>();
            void Tri(int a, int b, int c)
            {
                // Unity's front face: Cross(b - a, c - a) points out
                var outward = nrm[a] + nrm[b] + nrm[c];
                if (Vector3.Dot(Vector3.Cross(pos[b] - pos[a], pos[c] - pos[a]), outward) < 0) (b, c) = (c, b);
                idx.Add(a); idx.Add(b); idx.Add(c);
            }
            for (int i = 0; i < 2 * caps + 1; i++)
                for (int j = 0; j < radial; j++)
                {
                    int a = i * radial + j, b = i * radial + (j + 1) % radial, c = a + radial, d = b + radial;
                    Tri(a, c, b); Tri(b, c, d);
                }
            var m = new Mesh { name = "racked board" };
            m.SetVertices(pos);
            m.SetNormals(nrm);
            m.SetTriangles(idx, 0);
            m.RecalculateBounds();
            return m;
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

        /// <summary>destroy the chair and the meshes and glass it made (the board's and the shared materials are not its own)</summary>
        public void Dispose()
        {
            LiftNetwork.Gone(Root.gameObject);
            foreach (var o in new UnityEngine.Object[] { seatMesh, glassMesh, hangerMesh, boardMesh, glass }) LiftNetwork.Gone(o);
        }
    }
}
