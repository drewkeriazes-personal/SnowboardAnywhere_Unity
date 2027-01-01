using SnowboardAnywhere.Game.RiderBody;
using UnityEngine;
using static SnowboardAnywhere.Game.RiderBody.RigMath;

namespace SnowboardAnywhere.Game.Monster
{
    /// <summary>how the yeti waits in the lodge</summary>
    public enum LodgePose { Seated, Leaning }

    /// <summary>
    /// The yeti off duty: sat on a stump or leaning on a wall with a mug in his right hand, his mouth shut and his face
    /// content. The mug is the room's; it hangs on <see cref="MugHand"/>. The same poses are in tools/yeti_model/yeti_poses.py.
    /// </summary>
    public sealed partial class MonsterView
    {
        /// <summary>
        /// where the mug goes, beside his right fist: its middle at the origin, its rim up +y, and its handle, which he holds,
        /// 0.245 m out on -x. It suits one about 0.3 m across and 0.34 m high to the rim
        /// </summary>
        public Transform MugHand { get; }

        /// <summary>how far round he turns his fist to hold the mug out, so that it is the glass that leads (deg)</summary>
        const float ToastTurn = -62;
        float _toast;
        Vector3 _meet;

        Transform Socket()
        {
            var t = new GameObject("mug hand").transform;
            t.SetParent(this[MB.RHand], false);
            t.localPosition = V(-0.325f, -0.20f, -0.045f);
            t.localRotation = Quaternion.LookRotation(Vector3.up, Vector3.forward);
            return t;
        }

        /// <summary>
        /// A frame of a lodge pose, on a floor at `at` (world; under the seat, or his heels) and facing `facing`. `sip` 0..1
        /// brings the mug to his mouth.
        /// </summary>
        /// <param name="seatHeight">the seat over the floor (m), for <see cref="LodgePose.Seated"/></param>
        /// <param name="toast">0..1, the mug held out to `meet` (world, its middle)</param>
        public void Lodge(LodgePose pose, Vector3 at, Quaternion facing, float dt, float sip = 0, float seatHeight = 0.42f,
            float toast = 0, Vector3 meet = default)
        {
            (_toast, _meet) = (toast, meet);
            root.SetPositionAndRotation(at, facing);
            idleT += dt;
            // breathing, and his head following the fire a little
            float breath = Mathf.Sin(idleT * 1.5f), look = Mathf.Sin(idleT * 0.31f) + 0.5f * Mathf.Sin(idleT * 0.73f + 1);
            face.Set(YetiLook.Content, 0, Vector3.one, dt);
            if (pose == LodgePose.Seated) Sit(seatHeight, sip, breath, look);
            else Lean(sip, breath, look);
            Curl(MB.RHand, 1.05f, 1.25f, 0.75f);
            Curl(MB.LHand, pose == LodgePose.Seated ? 0.35f : 0.5f, 0.45f, 0);
            Finish(dt, false);
        }

        void Trunk(Vector3 hips, Vector3 hipsTurn, Vector3 spine, Vector3 chest, Vector3 neck, Vector3 head)
        {
            this[MB.Hips].localPosition = V(hips.x, hips.y, hips.z);
            this[MB.Hips].localRotation = Euler(hipsTurn);
            this[MB.Spine].localRotation = Euler(spine);
            this[MB.Chest].localRotation = Euler(chest);
            this[MB.Neck].localRotation = Euler(neck);
            this[MB.Head].localRotation = Euler(head);
        }

        void Sit(float seat, float sip, float breath, float look)
        {
            Trunk(new Vector3(0, seat + 0.40f, 0), new Vector3(0.20f, 0, 0), new Vector3(0.06f, 0, 0.02f),
                new Vector3(-0.06f + 0.012f * breath, 0.06f, 0),
                new Vector3(-0.10f, 0.05f * look, 0), new Vector3(-0.05f + 0.16f * sip, (-0.12f + 0.08f * look) * (1 - sip),
                    0.05f * (1 - sip)));
            Foot(MB.LFoot, new Vector3(-0.50f, ANKLE, -0.98f), new Vector3(-0.64f, 2, -1), 0.25f);
            Foot(MB.RFoot, new Vector3(0.50f, ANKLE, -0.86f), new Vector3(0.64f, 2, -1), -0.25f);
            var mug = Vector3.Lerp(new Vector3(0.46f, seat + 0.86f, -0.98f), new Vector3(0.24f, seat + 1.30f, -0.16f), sip);
            Mug(mug, new Vector3(2.2f, -1.6f, 0.6f), sip);
            lHand = Limb(MB.LArm, MB.LFore, MB.LHand, Local(-0.52f, seat + 0.42f, -0.62f), LocalDir(-2.2f, 0.2f, 1));
        }

        void Lean(float sip, float breath, float look)
        {
            Trunk(new Vector3(0, HIP_H - 0.10f, -0.16f), new Vector3(0.14f, 0, 0.03f), new Vector3(0.04f, 0, -0.03f),
                new Vector3(-0.02f + 0.012f * breath, 0.05f, 0),
                new Vector3(-0.10f, 0.05f * look, 0), new Vector3(-0.06f + 0.16f * sip, (0.22f + 0.08f * look) * (1 - sip),
                    -0.05f * (1 - sip)));
            Foot(MB.LFoot, new Vector3(-0.30f, ANKLE, -0.42f), new Vector3(-0.42f, 0, -2), 0.2f);
            Foot(MB.RFoot, new Vector3(0.24f, ANKLE, -0.10f), new Vector3(0.34f, 0, -2), -0.2f);
            var mug = Vector3.Lerp(new Vector3(0.54f, 1.95f, -0.80f), new Vector3(0.24f, 2.71f, -0.39f), sip);
            Mug(mug, new Vector3(2.4f, -1.6f, 0.5f), sip);
            lHand = Limb(MB.LArm, MB.LFore, MB.LHand, Local(-0.60f, 1.62f, -0.36f), LocalDir(-2.4f, 0.2f, 1.4f));
        }

        void Foot(MB foot, Vector3 to, Vector3 knee, float turn)
        {
            bool left = foot == MB.LFoot;
            var p = Limb(left ? MB.LThigh : MB.RThigh, left ? MB.LShin : MB.RShin, foot, Local(to.x, to.y, to.z),
                LocalDir(knee.x, knee.y, knee.z));
            this[foot].rotation = root.rotation * Euler(0, turn, 0);
            if (left) lFoot = p; else rFoot = p;
        }

        /// <summary>
        /// the right hand to `to`, its thumb up so the mug stands level, and its fingers toward you, so the mug is beside the
        /// fist and not behind it; a sip tips them up
        /// </summary>
        void Mug(Vector3 to, Vector3 elbow, float sip)
        {
            var back = Quaternion.AngleAxis(ToastTurn * _toast, Vector3.up) * -LocalDir(0.2f + 0.1f * sip, 0.05f + 0.5f * sip, -0.98f);
            var turn = Quaternion.LookRotation(Vector3.ProjectOnPlane(LocalDir(0, 1, 0), back), back);
            var hand = Vector3.Lerp(Local(to.x, to.y, to.z), _meet - turn * MugHand.localPosition, _toast);
            rHand = Limb(MB.RArm, MB.RFore, MB.RHand, hand, LocalDir(elbow.x, elbow.y, elbow.z));
            this[MB.RHand].rotation = turn;
        }
    }
}
