using System.Collections.Generic;
using System.Linq;
using SnowboardAnywhere.Game.RiderBody;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Sim;
using UnityEngine;
using static SnowboardAnywhere.Game.RiderBody.RigMath;

namespace SnowboardAnywhere.Game.Monster
{
    /// <summary>
    /// The Abominable: the Outrun monster, the out of bounds yeti and the gear room's guest (port of TS world/Monster.ts
    /// MonsterView). A grey, shaggy, upright yeti about 3.4 m tall, modelled in Blender with a coat of shells and locks
    /// (tools/yeti_model/README.md) on TS's 18 bones. He runs on two legs with both arms thrown up overhead: every limb is
    /// two-bone IK to a target swung by the sim's gait phase, so nothing needs keyframes. The poses are written in three.js's
    /// frame and mirrored (RigMath), so the TS numbers carry over. The lodge's poses are in MonsterView.Lodge.cs.
    /// </summary>
    public sealed partial class MonsterView
    {
        public enum MB { Hips, Spine, Chest, Neck, Head, Jaw, LArm, LFore, LHand, RArm, RFore, RHand, LThigh, LShin, LFoot, RThigh, RShin, RFoot }

        /// <summary>the hips' and the ankles' height standing, and the shoulders' over the hips (m); the model is built to them</summary>
        const float HIP_H = 1.92f, ANKLE = 0.12f, SHOULDERS = 0.84f;

        public readonly Transform root, body;
        readonly Transform[] bones;
        public Transform this[MB b] => bones[(int)b];
        /// <summary>last solved world positions of the hands and feet, for the prints and the eat sequence</summary>
        public Vector3 lHand, rHand, lFoot, rFoot;

        readonly YetiBody yeti;
        readonly YetiFace face;
        readonly YetiHair hair;
        float idleT, lean, bob;

        /// <param name="mats">the materials every yeti shares (<see cref="Materials"/>)</param>
        /// <param name="seed">sets where in his sway he starts, so two do not breathe together</param>
        public MonsterView(Transform parent, IReadOnlyDictionary<string, Material> mats, int seed)
        {
            root = new GameObject("monster").transform;
            root.SetParent(parent, false);
            body = new GameObject("monster body").transform;
            body.SetParent(root, false);
            yeti = new YetiBody(body, YetiModel.Load(), mats);
            bones = System.Array.ConvertAll(System.Enum.GetNames(typeof(MB)), name => yeti[name]);
            face = new YetiFace(yeti);
            hair = new YetiHair(yeti);
            MugHand = Socket();
            idleT = seed * 3.7f % 10;
        }

        /// <summary>the materials all yetis share, by the model's slots; the caller destroys them</summary>
        public static Dictionary<string, Material> Materials() =>
            new[] { "Skin", "Coat", "Locks" }.ToDictionary(slot => slot, YetiModel.Load().Make);

        public bool visible { get => root.gameObject.activeSelf; set { if (root.gameObject.activeSelf != value) root.gameObject.SetActive(value); } }

        void Place(double x, double y, double z, double heading)
        {
            root.SetPositionAndRotation(WorldFrame.ToUnity(x, y, z), Quaternion.Euler(0, WorldFrame.Yaw(heading), 0));
        }

        /// <summary>a world point from body-local three.js coordinates (x right, y up, z back)</summary>
        Vector3 Local(float x, float y, float z) => root.TransformPoint(V(x, y, z));
        Vector3 LocalDir(float x, float y, float z) => root.TransformDirection(V(x, y, z));

        /// <summary>the snow's Unity height under a world point (the body's own height where there is no ground)</summary>
        static float GroundY(IGround ground, Vector3 w, float fallback)
        {
            var (px, py, _) = WorldFrame.ToPack(w);
            double g = ground.groundHeight(px, py);
            return double.IsNaN(g) ? fallback : WorldFrame.ToUnity(px, py, g).y;
        }

        Vector3 Limb(MB up, MB lo, MB end, Vector3 target, Vector3 pole)
        {
            if (up == MB.LArm || up == MB.RArm) RiderIK.TwoBoneArm(this[up], this[lo], this[end], target, pole);
            else RiderIK.TwoBone(this[up], this[lo], this[end], target, pole);
            return this[end].position;
        }

        /// <summary>
        /// The chase pose from the sim state (FEAT-104, TS updateChase): an upright run with both arms thrown up and
        /// flailing out of step with the legs; standing, it sways with the arms half raised; on a lift it tucks its knees.
        /// Allocation-free.
        /// </summary>
        public void Chase(MonsterState m, IGround ground, float dt, double alpha = 1)
        {
            var at = m.poseAt(alpha);
            Place(at.x, at.y, at.z, at.heading);
            bool onLift = m.mode == MonsterMode.lift;
            float want = onLift ? 1 : Mathf.Min(1, (float)m.speed / 7);
            lean += (want - lean) * Mathf.Min(1, dt * 4);
            float L = lean;
            idleT += dt;
            float ph = (float)at.phase * Mathf.PI * 2, sp = Mathf.Sin(ph);
            bob = L * 0.12f * Mathf.Abs(sp);
            float idle = (1 - L) * 0.03f * Mathf.Sin(idleT * 1.7f);
            this[MB.Hips].localPosition = V(0, HIP_H - 0.2f * L + bob + idle + (onLift ? 0.2f : 0), 0);
            this[MB.Hips].localRotation = Euler(-0.22f * L, 0.12f * L * sp, 0.05f * L * sp);
            this[MB.Spine].localRotation = Euler(-0.08f * L, -0.1f * L * sp, 0);
            this[MB.Chest].localRotation = Euler(-0.04f * L, -0.1f * L * sp, 0.05f * (1 - L) * Mathf.Sin(idleT * 1.1f));
            this[MB.Neck].localRotation = Euler(0.2f * L + 0.05f * Mathf.Sin(idleT * 0.9f), 0.15f * (1 - L) * Mathf.Sin(idleT * 0.7f), 0.08f * L * Mathf.Sin(ph + 1));
            // the maw hangs open, roaring wider as it runs
            face.Set(YetiLook.Snarl, 0.35f + 0.25f * L + 0.12f * Mathf.Max(0, Mathf.Sin(idleT * 5)), Vector3.one, dt);
            this[MB.Head].localRotation = Euler(0.1f * L + face.Thrown, 0, 0);
            float gz = root.position.y;
            // legs: the foot swings forward (three.js -z) in the air and drags back planted; knees forward
            float A = 0.85f * L, Hh = 0.5f * L;
            for (int s = 0; s < 2; s++)
            {
                float lat = s == 0 ? -0.3f : 0.3f, a = (float)((at.phase + (s == 0 ? 0 : 0.5)) % 1) * Mathf.PI * 2;
                float tz = A * Mathf.Cos(a), ty;
                if (onLift) { tz = -0.5f; ty = 0.9f; }
                else ty = GroundY(ground, Local(lat, 0, tz), gz) - gz + ANKLE + Mathf.Max(0, Mathf.Sin(a)) * Hh;
                var end = s == 0 ? MB.LFoot : MB.RFoot;
                var p = Limb(s == 0 ? MB.LThigh : MB.RThigh, s == 0 ? MB.LShin : MB.RShin, end, Local(lat, ty, tz), LocalDir(lat, 0, -2));
                this[end].rotation = root.rotation;
                if (s == 0) lFoot = p; else rFoot = p;
            }
            // arms: up overhead, elbows out, flailing side to side out of step with the legs; half raised standing
            const float shoulderY = HIP_H + SHOULDERS;
            for (int s = 0; s < 2; s++)
            {
                float lat = s == 0 ? -1 : 1, a = (float)((at.phase + (s == 0 ? 0.25 : 0.75)) % 1) * Mathf.PI * 2;
                float w = idleT * 2.3f + (lat > 0 ? 1.5f : 0);
                float raise = onLift ? 1 : 0.55f + 0.45f * L;
                float tx = lat * (0.75f + 0.35f * Mathf.Sin(a) * L + 0.12f * Mathf.Sin(w) * (1 - L));
                float ty = shoulderY + (-0.4f + 2.0f * raise) + 0.3f * Mathf.Cos(a) * L + 0.08f * Mathf.Sin(w);
                float tz = -0.25f - 0.2f * Mathf.Sin(a + 1) * L;
                var p = Limb(s == 0 ? MB.LArm : MB.RArm, s == 0 ? MB.LFore : MB.RFore, s == 0 ? MB.LHand : MB.RHand, Local(tx, ty, tz), LocalDir(lat * 3, 0.2f, 0.6f));
                if (s == 0) lHand = p; else rHand = p;
            }
            Curl(MB.LHand, 0.35f, 0.55f, 0.1f);
            Curl(MB.RHand, 0.35f, 0.55f, 0.1f);
            Finish(dt, true);
        }

        /// <summary>
        /// The eat pose (FEAT-100, TS poseEat): upright at (x, y, z) facing `heading`, feet planted wide, hands on the
        /// targets (world, null hangs them), the head pitched back and the jaw opening (0..1, past 0.5 it stretches).
        /// </summary>
        public void Eat(double x, double y, double z, double heading, float leanTo, Vector3? lTarget, Vector3? rTarget, float headPitch, float jawOpen, IGround ground, float dt)
        {
            Place(x, y, z, heading);
            lean += (leanTo - lean) * Mathf.Min(1, dt * 6);
            float L = lean;
            idleT += dt;
            this[MB.Hips].localPosition = V(0, HIP_H - 0.2f * L + 0.02f * Mathf.Sin(idleT * 2), 0);
            this[MB.Hips].localRotation = Euler(-0.22f * L, 0, 0);
            this[MB.Spine].localRotation = Euler(-0.08f * L, 0, 0);
            this[MB.Chest].localRotation = Euler(-0.04f * L, 0, 0);
            this[MB.Neck].localRotation = Euler(0.2f * L + headPitch * 0.4f, 0, 0);
            float open = Mathf.Min(1, jawOpen * 2), stretch = Mathf.Max(0, jawOpen * 2 - 1);
            face.Set(YetiLook.Snarl, 0.15f + 0.7f * open, new Vector3(1 + 0.4f * stretch, 1 + 3.2f * stretch, 1 + 0.5f * stretch), dt);
            this[MB.Head].localRotation = Euler(0.1f * L + headPitch * 0.6f + face.Thrown, 0, 0);
            float gz = root.position.y;
            for (int s = 0; s < 2; s++)
            {
                float lat = s == 0 ? -0.42f : 0.42f;
                var end = s == 0 ? MB.LFoot : MB.RFoot;
                var p = Limb(s == 0 ? MB.LThigh : MB.RThigh, s == 0 ? MB.LShin : MB.RShin, end,
                    Local(lat, GroundY(ground, Local(lat, 0, 0.1f), gz) - gz + ANKLE, 0.1f), LocalDir(lat, 0, -2));
                this[end].rotation = root.rotation;
                if (s == 0) lFoot = p; else rFoot = p;
            }
            for (int s = 0; s < 2; s++)
            {
                float lat = s == 0 ? -0.75f : 0.75f;
                var t = (s == 0 ? lTarget : rTarget) ?? Local(lat, 1.0f, 0.05f);
                var p = Limb(s == 0 ? MB.LArm : MB.RArm, s == 0 ? MB.LFore : MB.RFore, s == 0 ? MB.LHand : MB.RHand, t, LocalDir(lat * 2.5f, 0.5f, 0.8f));
                if (s == 0) lHand = p; else rHand = p;
            }
            Curl(MB.LHand, 0.6f, 0.8f, 0.4f);
            Curl(MB.RHand, 0.6f, 0.8f, 0.4f);
            Finish(dt, true);
        }

        /// <summary>the fingers bent at their roots and tips, and the thumb across (rad)</summary>
        void Curl(MB hand, float roots, float tips, float thumb)
        {
            string side = hand == MB.LHand ? "L" : "R";
            float s = hand == MB.LHand ? 1 : -1;
            yeti[side + "Fingers"].localRotation = Euler(0, 0, s * roots);
            yeti[side + "Tips"].localRotation = Euler(0, 0, s * tips);
            yeti[side + "Thumb"].localRotation = Euler(0, 0, s * thumb);
        }

        /// <summary>what follows from a pose: the shoulders, the hair's lag, the distance he is drawn for and the head</summary>
        void Finish(float dt, bool snowy)
        {
            yeti.Settle();
            hair.Follow(dt);
            var cam = Viewer != null ? Viewer : Camera.main;
            float away = cam != null ? Vector3.Distance(cam.transform.position, this[MB.Chest].position) : 0;
            yeti.ShowAt(away, face.Open);
            hair.Dress(yeti, snowy ? 1 : 0);
        }

        /// <summary>the camera his distance is measured from (null: the main one)</summary>
        public Camera Viewer { get; set; }
        /// <summary>0 near, 1 chase, 2 far: which of the model's distances is drawn</summary>
        public int Distance => yeti.Distance;

        /// <summary>every mesh of every distance drawn at `size`, for <see cref="YetiWarmUp"/>; a pose ends it</summary>
        internal void ShowAllAsSpeck(float size)
        {
            yeti.ShowAll();
            YetiHair.Speck(yeti);
            root.localScale = Vector3.one * size;
        }

        /// <summary>he was not drawn this frame, so his hair hangs still when he next is</summary>
        public void Unseen() => hair.Rest();
        /// <summary>how far the hair of a part of him trails (world, a share of a lock's length); the parts are YetiHair's</summary>
        public Vector3 HairLag(int part) => hair.Lag(part);

        /// <summary>world point just inside the mouth</summary>
        public Vector3 Mouth => this[MB.Head].TransformPoint(V(0, -0.06f, -0.4f));
        /// <summary>world point at the front of the belly</summary>
        public Vector3 Belly => this[MB.Spine].TransformPoint(V(0, 0, -0.6f));

        public void Destroy()
        {
            RiderRig.Gone(root.gameObject);
        }
    }
}
