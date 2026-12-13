using System;
using SnowboardAnywhere.Game.Snow;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Sim;
using UnityEngine;
using static SnowboardAnywhere.Game.RiderBody.RigMath;
using B = SnowboardAnywhere.Game.RiderBody.RiderRig.B;
using SimRider = SnowboardAnywhere.Sim.Rider;

namespace SnowboardAnywhere.Game.RiderBody
{
    /// <summary>
    /// BUG-054, skating one-footed (TS riderView/BodyPose.ts skatePose and riderView/SkateLegs.ts). Unclipping and clipping
    /// in (the sim's SkateFoot between 0 and 1) the rider bends down and back toward the back binding while the back hand
    /// reaches the ratchet; with the boot out on the snow they stand taller than the riding crouch, chest turned the way
    /// they are going, bobbing into each push. After the feet are pinned the back boot leaves its binding for a spot on the
    /// snow beside the board on the toe side, just behind the front binding; pushing, the stroke runs it back along the
    /// board while planted and swings it forward through the air for the next plant, a print where it comes down. The
    /// front boot stays in its binding. A skier skates two-footed: a crouch bobbing with the push.
    /// </summary>
    public sealed partial class RiderView
    {
        // ---- tuning (TS riderView/SkateLegs.ts and tuning.ts)
        /// <summary>
        /// the boot beside the board: out from the centre line on the toe side (m), on out while pushing, and the
        /// stroke's reach back (m, and per m/s)
        /// </summary>
        const float SKATE_OUT = 0.3f, SKATE_OUT_PUSH = 0.07f, STROKE_MIN = 0.2f, STROKE_MAX = 0.55f, STROKE_PER_MS = 0.09f;
        /// <summary>the back hand is at the ratchet, and the boot comes out, over these shares of the unclip</summary>
        const float HAND_UNTIL = 0.7f, FOOT_FROM = 0.35f, FOOT_TO = 0.9f;
        /// <summary>skating, the hips move this far (m) along the board over the front foot</summary>
        const float SKATE_HIP = 0.1f;
        /// <summary>the ankle above the sole and ahead of the sole's middle (m, TS RiderRig SOLE_FWD)</summary>
        const float SOLE_FWD = 0.06f;
        const float SKATE_PUSH = (float)Tuning.SkatePush;

        /// <summary>the snow the skating boot stands on (TS pack); with none the boot stays in its binding, as TS</summary>
        public IGround Ground { get; set; }
        /// <summary>each plant of the skating boot on the snow (TS onPlant): the session presses a bootprint there</summary>
        public Action<Plant> OnPlant { get; set; }
        /// <summary>the stroke's phase last frame (-1 not pushing), so each plant leaves one print</summary>
        float skatePh = -1;
        readonly double[] skateN = new double[3];

        /// <summary>the skating layer on the riding pose `t` (TS skatePose, and the skier's skate)</summary>
        void SkatePose(Pose t, SimRider r)
        {
            if (!Board)
            {
                if (!r.Skating) return;
                float push = Mathf.Max(0, Mathf.Cos((float)r.SkatePhase * Mathf.PI * 2));
                t.LerpTo(P.crouch, 0.35f + 0.25f * push);
                t.torso.x += 0.25f * push;
                return;
            }
            float u = (float)r.SkateFoot;
            if (u <= 0) return;
            float bend = r.Skate == SkateState.Unclip || r.Skate == SkateState.Clip ? Mathf.Sin(Mathf.PI * u) : 0;
            float s = r.Skating && r.SkatePhase < SKATE_PUSH ? Mathf.Sin(Mathf.PI * (float)r.SkatePhase / SKATE_PUSH) : 0;
            float out_ = Smooth(0.5f, 1, u);
            t.hipsY += 0.05f * out_ - 0.04f * s * s;
            t.torso.x += 0.1f * s * s;
            t.torso.y += 0.3f * out_;
            t.hipsRot.y += 0.2f * out_;
            if (bend > 0)
            {
                t.LerpTo(P.crouch, 0.6f * bend);
                t.torso.x += 0.45f * bend; t.torso.y -= 0.5f * bend; // down and round to the back binding
            }
        }

        /// <summary>a world point in a transform's frame, in three.js's axes (RigMath), so TS's offsets read as written</summary>
        static Vector3 TsLocal(Transform t, Vector3 world)
        {
            var p = t.InverseTransformPoint(world);
            return V(p.x, p.y, p.z);
        }

        /// <summary>
        /// After the feet are pinned (TS skateLegs): the back boot out of its binding onto the snow and the stroke, a print
        /// per plant, and the back hand to the ratchet while unclipping and clipping in. `lp` / `rp` the knee directions.
        /// </summary>
        void SkateLegs(SimRider r, Vector3 lp, Vector3 rp)
        {
            float u = (float)r.SkateFoot;
            if (u <= 0 || Ground == null) { skatePh = -1; return; }
            // the leading end is the rig's nose drawn the normal way round, its tail drawn turned round; the back foot is the other
            int b = Facing > 0 ? 1 : 0, fi = 1 - b;
            Vector3 aL = Rig.ankleL.position, aR = Rig.ankleR.position;
            Quaternion qL = Rig.ankleL.rotation, qR = Rig.ankleR.rotation;
            Vector3 front = TsLocal(Rig.board, fi == 0 ? aL : aR), back = TsLocal(Rig.board, b == 0 ? aL : aR);
            float aft = back.z - front.z < 0 ? -1 : 1;
            // the stroke: 0 at the plant (by the front binding), 1 at the end of the push (behind it)
            float along = 0, lift = 0;
            bool pushing = r.Skating;
            if (pushing)
            {
                float ph = (float)r.SkatePhase;
                if (ph < SKATE_PUSH) along = ph / SKATE_PUSH;
                else { float k = (ph - SKATE_PUSH) / (1 - SKATE_PUSH); along = 1 - Smooth(0, 1, k); lift = Mathf.Sin(Mathf.PI * k); }
            }
            float len = Mathf.Min(STROKE_MAX, STROKE_MIN + STROKE_PER_MS * (float)r.Speed);
            var spot = Rig.board.TransformPoint(V(SKATE_OUT + SKATE_OUT_PUSH * along, 0, front.z + aft * (0.14f + len * along)));
            var (px, py, spotZ) = WorldFrame.ToPack(spot);
            // on the pack's snow; off it (NaN) the spot keeps the board's own height
            double gz = Ground.groundHeight(px, py);
            if (double.IsNaN(gz)) gz = spotZ;
            var n = WorldFrame.Dir(Ground.groundNormal(px, py, skateN)).normalized;
            // the boot points along the board toward the leading end, toes turned out a little to the toe side
            var dir = Rig.board.TransformDirection(V(0.35f, 0, -aft));
            float yaw = Mathf.Atan2(dir.x, dir.z);
            var snowQ = Quaternion.FromToRotation(Vector3.up, n) * Quaternion.AngleAxis(yaw * Mathf.Rad2Deg, Vector3.up);
            var snowA = snowQ * V(0, RiderRig.ANKLE_H, SOLE_FWD) + WorldFrame.ToUnity(px, py, gz) + Vector3.up * (0.1f * lift);
            // out of the binding with a lift, onto the snow; the clip-in plays it backward
            float kOut = Smooth(FOOT_FROM, FOOT_TO, u);
            var bindA = b == 0 ? aL : aR;
            var bindQ = b == 0 ? qL : qR;
            if (kOut < 1)
            {
                snowA = Vector3.Lerp(bindA, snowA, kOut) + Vector3.up * (0.14f * Mathf.Sin(Mathf.PI * kOut));
                snowQ = Quaternion.Slerp(bindQ, snowQ, kOut);
            }
            if (b == 0) { aL = snowA; qL = snowQ; } else { aR = snowA; qR = snowQ; }
            FootGap = RiderIK.SolveLegs(Rig, aL, aR, qL, qR, lp, rp);
            // a print each time the boot comes down: the first pushing frame, then each time the phase wraps round
            float phase = pushing ? (float)r.SkatePhase : -1;
            if (pushing && (skatePh < 0 || phase < skatePh)) OnPlant?.Invoke(new Plant { side = b, x = px, y = py, yaw = yaw });
            skatePh = phase;
            ReachRatchet(r, u, b, back);
        }

        /// <summary>
        /// the back hand down to the ankle strap's ratchet on the way out and in (`back` the back binding's anchor,
        /// board frame)
        /// </summary>
        void ReachRatchet(SimRider r, float u, int b, Vector3 back)
        {
            bool moving = r.Skate == SkateState.Unclip || r.Skate == SkateState.Clip;
            float reach = moving ? Mathf.Sin(Mathf.PI * Mathf.Min(1, u / HAND_UNTIL)) : 0;
            if (reach <= 0.01f) return;
            Transform up = Rig[ARM[b]], lo = Rig[FORE_ARM[b]], end = Rig[HAND[b]];
            Quaternion keepUp = up.localRotation, keepLo = lo.localRotation;
            // the ratchet: on the toe side of the binding, a hand's width up, held a little short of it toward the shoulder
            var t = Rig.board.TransformPoint(V(back.x + 0.06f, back.y + 0.12f, back.z));
            t += (up.position - t).normalized * 0.07f;
            var pole = Rig[B.Spine2].rotation * V(b == 1 ? 0.7f : -0.7f, -1, 0.4f);
            RiderIK.TwoBone(up, lo, end, t, pole);
            up.localRotation = Quaternion.Slerp(keepUp, up.localRotation, reach);
            lo.localRotation = Quaternion.Slerp(keepLo, lo.localRotation, reach);
        }
    }
}
