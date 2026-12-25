using SnowboardAnywhere.Sim;
using UnityEngine;
using static SnowboardAnywhere.Game.RiderBody.RigMath;
using B = SnowboardAnywhere.Game.RiderBody.RiderRig.B;
using SimRider = SnowboardAnywhere.Sim.Rider;

namespace SnowboardAnywhere.Game.RiderBody
{
    /// <summary>
    /// FEAT-118 / FEAT-125 / FEAT-140, the press as drawn (TS riderView/BoardFlex boardPose, BodyPose pressPose and
    /// balanceArms, Limbs pressLegs and the hips and head in settleBody): the board bends under the lean and tips up on
    /// its loaded end, the upper body rolls over that end with the arms out, the hips move over it and the far leg
    /// reaches, the arms wobble and swing to balance and lift on the pop, and the head takes the roll back out.
    /// </summary>
    public sealed partial class RiderView
    {
        // ---- tuning (TS riderView/tuning.ts)
        /// <summary>FEAT-118: the flex spring's natural frequency (rad/s) and damping (overshoots about 20 %, so a full load snaps past flat on the pop)</summary>
        const float FLEX_W = 21, FLEX_ZETA = 0.45f;
        /// <summary>FEAT-140: a held press bends this share of full flex, deeper by BAL_BEND toward the loaded end, never past BEND_MAX</summary>
        const float PRESS_BEND = 0.8f, BAL_BEND = 0.5f, BEND_MAX = 1.15f;
        /// <summary>FEAT-140: the whole board tips up about its loaded tip (rad at the edge of the balance), its response (s), the hips' further shift at full tip (m), and the tip's pivot from the plain board's centre (m, the TS BOARD_HALF)</summary>
        const float PRESS_TIP = 32 * D2R, TIP_RESPONSE = 0.12f, TIP_SHIFT = 0.1f, TIP_HALF = 0.72f;
        float TipHalf => TIP_HALF + Rig.BoardLonger;
        /// <summary>FEAT-125: on a full press the hips move this far toward the loaded end (m), reached at this much bend</summary>
        const float HIP_SHIFT = 0.3f, PRESS_FLEX = 0.6f;
        /// <summary>FEAT-125: the leg over the unloaded end reaches this share of its length; the head takes this share of the pelvis roll back out</summary>
        const float PRESS_REACH = 0.975f, HEAD_LEVEL = 0.8f;
        /// <summary>FEAT-125 balance arms: wobble (rad) at first and after FLAIL_RAMP s, the correction spring (rad/s, damping, kick per unit lean)</summary>
        const float FLAIL_BASE = 0.04f, FLAIL_HOLD = 0.13f, FLAIL_RAMP = 2.5f, CORR_W = 11, CORR_ZETA = 0.35f, CORR_KICK = 5;
        /// <summary>the correction spring's kick per unit of edge change (the rig's frame): the arms swing against the body's move across the board</summary>
        const float CorrEdgeKick = 1.5f;
        /// <summary>FEAT-125 wobble growth: per m/s of speed (to FLAIL_VMAX), at full bumps, and the vertical acceleration that is full bumps (m/s^2)</summary>
        const float FLAIL_SPEED = 0.04f, FLAIL_VMAX = 15, FLAIL_BUMP = 1.5f, BUMP_ACC = 15;
        const float PRESS_RANGE = (float)Tuning.PressRange;
        /// <summary>FEAT-140: wobble added as the balance runs out, the extra pelvis roll (rad) and the hips' slide (m) per unit of balance</summary>
        const float FLAIL_BAL = 1.6f, BAL_ROLL = 0.4f * PRESS_RANGE, BAL_SHIFT = 0.14f * PRESS_RANGE;
        /// <summary>how far the body leans over the side at full tip on a rail (rad)</summary>
        const float RailLean = 22 * D2R;
        /// <summary>
        /// a nose or tail slide: how far out from the board's middle the rail sits, about under the loaded foot (m), and the
        /// share of a press's tip the board keeps on a rail, held near level. A box is too wide to dip past: the loaded end
        /// lies flat across it, and only the bend lifts the free end
        /// </summary>
        const float SlideTip = 0.35f;
        float SlideOut => 0.4f * Rig.BoardHalf / RiderRig.BOARD_HALF;
        /// <summary>FEAT-125: the fore-aft swing as a share of the up-down wave, the elbow's bend (deg) per rad of wave, the pop's length (s) and lift (rad)</summary>
        const float FLAIL_SWING = 0.6f, FLAIL_ELBOW = 40, POP_T = 0.4f, POP_LIFT = 0.45f;

        /// <summary>FEAT-125 wobble waves, each a sum of sines normalised to +-1: rows of weight, frequency (rad/s), phase (rad)</summary>
        static readonly float[] W_LOUT = { 1, 2.3f, 0, 0.6f, 3.7f, 1.1f, 0.3f, 6.1f, 2.3f }, W_ROUT = { 1, 2.9f, 2.0f, 0.6f, 4.3f, 0.4f, 0.3f, 5.3f, 4.1f },
            W_LSWING = { 1, 1.7f, 0.7f, 0.5f, 3.1f, 2.9f }, W_RSWING = { 1, 2.1f, 3.3f, 0.5f, 3.9f, 1.7f };

        static float Wave(float[] rows, float t)
        {
            float s = 0, w = 0;
            for (int i = 0; i < rows.Length; i += 3) { s += rows[i] * Mathf.Sin(rows[i + 1] * t + rows[i + 2]); w += rows[i]; }
            return s / w;
        }

        /// <summary>FEAT-118: the board's bend as drawn (0 flat .. 1 full load), its rate, and the loaded end (-1 tail, +1 nose)</summary>
        public float flex;
        float flexV;
        /// <summary>the weight coming off the board: its camber springs back (s)</summary>
        const float CAMBER_S = 0.06f;
        float unweighted;
        int flexDir = -1;
        /// <summary>FEAT-140: the board's tip up on its loaded end (rad)</summary>
        public float tip => tipF.x;
        readonly Follow tipF = new Follow(), hipZF = new Follow(), balF = new Follow(), slideF = new Follow();
        /// <summary>FEAT-125: the press's pelvis roll (smoothed), the hold time, the correction spring, the wobble, bumps, the pop</summary>
        float pressRoll, holdT, corr, corrV, flailAmp, bump, prevVz, prevLean, prevEdge, popT, load, clock;
        bool wasGround = true;

        /// <summary>FEAT-118 / FEAT-140: bend the board under the lean and tip it up on its loaded end (after the roll is set)</summary>
        void FlexBoard(SimRider r, float dt, float ex)
        {
            float L = Facing * (float)r.Lean; // FEAT-139: the heading's nose is the rig's tail riding turned round
            float jc = Mathf.Min(1, (float)r.JumpCharge);
            float target = r.OnGround && !seated ? Mathf.Abs(L) * (0.6f + 0.4f * jc) : 0;
            float bal = (float)(r.PressBalance * r.PressDir);
            if (r.Pressing && r.OnGround && !seated)
                target = Mathf.Min(BEND_MAX, Mathf.Abs(L) * (PRESS_BEND * (1 + BAL_BEND * bal) + 0.4f * jc));
            // BUG-048: a lean to the other end lets the board come back flat first, then bends it the other way
            if (Mathf.Abs(L) > 0.01f && !seated && (L > 0 ? 1 : -1) != flexDir)
            {
                if (Mathf.Abs(flex) < 0.05f) flexDir = L > 0 ? 1 : -1;
                else target = 0;
            }
            float h = Mathf.Min(dt, 0.05f);
            flexV += (FLEX_W * FLEX_W * (target - flex) - 2 * FLEX_ZETA * FLEX_W * flexV) * h;
            flex += flexV * h;
            unweighted = Mathf.MoveTowards(unweighted, r.OnGround || r.Grinding || seated ? 0 : 1, h / CAMBER_S);
            Rig.flex.Bend(flex, flexDir, unweighted);
            // FEAT-140: deep in a press the whole board tips up about its loaded tip; a held press in the air tips it half way
            float deep = Mathf.Clamp01(0.5f + 0.5f * bal);
            float tipTo = seated ? 0
                : r.Pressing && r.OnGround ? Mathf.Abs(L) * PRESS_TIP * deep
                : !r.OnGround && r.Crashed <= 0 ? Mathf.Abs(L) * PRESS_TIP * 0.5f : 0;
            float slide = Mathf.Abs(slideF.x) / SlideOut; // 0 .. 1 out along the board in a nose or tail slide
            float slideTip = r.Rail.Jib?.Type == JibType.Box ? 0 : SlideTip;
            tipF.To(tipTo * Mathf.Lerp(1, slideTip, slide), TIP_RESPONSE, dt);
            if (tipF.x > 1e-3f)
            {
                float sz = flexDir < 0 ? 1 : -1;
                // snow gives under the last of the tip; steel and plastic do not, so there he stands on the very end
                float half = r.Grinding ? Rig.BoardHalf : TipHalf;
                var end = V(0, 0, sz * Mathf.Lerp(half, SlideOut, slide)); // the loaded end (three.js +z the tail), or the rail under it
                var q = Euler(sz * tipF.x, 0, -ex); // + about x lifts the nose
                Rig.board.localRotation = q;
                Rig.board.localPosition += end - q * end;
            }
        }

        /// <summary>
        /// a nose or tail slide moves the rider along the board until the rail is under the loaded end (three.js z, m); 0 for
        /// anything else. The hips lean back over that end, so his weight stays over the rail.
        /// </summary>
        float SlideAlong(SimRider r, float dt)
        {
            float to = !seated && Grind.LoadedSide(r) != 0 ? Facing * Mathf.Clamp((float)r.Lean, -1, 1) * SlideOut : 0;
            slideF.To(to, BODY_RESPONSE, dt);
            return slideF.x;
        }

        /// <summary>
        /// FEAT-125: the press pose on top of `t` for a lean (the rig's frame): the pelvis, torso and head offsets from
        /// neutral added, the arms blended to the balance pose. FEAT-140: the pelvis rolls on toward the end the balance
        /// runs to. Returns the pelvis roll added (rad), which the head takes back out.
        /// </summary>
        float PressPose(Pose t, SimRider r, float lean)
        {
            Pose Q = lean < 0 ? Poses.Board.pressTail : Poses.Board.pressNose, N = Poses.Board.neutral;
            float k = Smooth(0.05f, 0.9f, Mathf.Abs(lean));
            t.hipsRot += k * (Q.hipsRot - N.hipsRot); t.torso += k * (Q.torso - N.torso); t.head += k * (Q.head - N.head);
            t.lShoulder += k * (Q.lShoulder - t.lShoulder); t.rShoulder += k * (Q.rShoulder - t.rShoulder);
            t.lElbow += k * (Q.lElbow - t.lElbow); t.rElbow += k * (Q.rElbow - t.rElbow);
            float roll = k * (Q.hipsRot.z - N.hipsRot.z);
            if (r.Pressing) { float lr = BAL_ROLL * Facing * (float)r.PressBalance; t.hipsRot.z += lr; roll += lr; }
            return roll;
        }

        /// <summary>
        /// FEAT-125 balance on the smoothed pose (Settle puts the arm angles back after FK): a small out-of-phase wave per
        /// arm while pressing, growing with the hold, the speed, bumps and a balance near its end; a swing when the lean
        /// or the edge changes; both arms up on the pop.
        /// </summary>
        void BalanceArms(SimRider r, float dt, bool free)
        {
            float h = Mathf.Min(dt, 0.05f);
            var p = pose;
            clock += h;
            float La = Mathf.Abs((float)r.Lean);
            bool ground = free && r.OnGround;
            if (wasGround && !r.OnGround && free && load > 0.3f) popT = 1; // leaving the snow with the board loaded
            wasGround = r.OnGround;
            load = r.OnGround ? Mathf.Max(La, Mathf.Min(1, (float)r.JumpCharge)) : 0;
            popT = Mathf.Max(0, popT - h / POP_T);
            holdT = ground && La > 0.3f ? holdT + h : Mathf.Max(0, holdT - 3 * h);
            float az = h > 0 && ground ? Mathf.Abs((float)r.Vz - prevVz) / h : 0;
            prevVz = (float)r.Vz;
            bump += (Mathf.Min(1, az / BUMP_ACC) - bump) * Ease(4, h);
            float lean = Facing * (float)r.Lean; // FEAT-139: in the rig's frame, so turning round is no kick
            float dL = free ? lean - prevLean : 0;
            prevLean = lean;
            // the edge the shoulders are posed for, in the rig's frame, so turning round (Edge and Facing flip together) is no kick
            float dE = free ? EdgeUpper - prevEdge : 0;
            prevEdge = EdgeUpper;
            corrV += CORR_KICK * dL + CorrEdgeKick * dE - (CORR_W * CORR_W * corr + 2 * CORR_ZETA * CORR_W * corrV) * h;
            corr += corrV * h;
            float amp = ground ? Smooth(0.2f, 0.8f, La) * (FLAIL_BASE + FLAIL_HOLD * Mathf.Min(1, holdT / FLAIL_RAMP))
                * (1 + FLAIL_SPEED * Mathf.Min(FLAIL_VMAX, (float)r.Speed) + FLAIL_BUMP * bump + (r.Pressing ? FLAIL_BAL * Smooth(0.2f, 1, Mathf.Abs((float)r.PressBalance)) : 0)) : 0;
            flailAmp += (amp - flailAmp) * Ease(6, h);
            // the flail and the corrections ride on the arms only as far as they are raised from rest (RiderArms.cs)
            float fp = FpDamp * Mathf.Clamp01(ArmsUp), A = flailAmp * fp;
            float wl = Wave(W_LOUT, clock), wr = Wave(W_ROUT, clock), sl = Wave(W_LSWING, clock), sr = Wave(W_RSWING, clock);
            float pop = popT > 0 ? Mathf.Sin(Mathf.PI * Mathf.Sqrt(1 - popT)) * POP_LIFT * fp : 0;
            float lift = Mathf.Abs(corr) * 0.5f * fp + pop;
            // abduction is - for the left arm and + for the right; x swings the arm forward (+) or back
            p.lShoulder.z -= A * wl + lift; p.rShoulder.z += A * wr + lift;
            p.lShoulder.x += FLAIL_SWING * A * sl - corr * fp; p.rShoulder.x += FLAIL_SWING * A * sr - corr * fp;
            p.lElbow += FLAIL_ELBOW * A * wr; p.rElbow += FLAIL_ELBOW * A * wl;
        }

        /// <summary>
        /// FEAT-125 / FEAT-140: how far along the board (three.js z) the hips sit: over the loaded end ahead of the bend
        /// (BUG-056), on toward the end the press balance runs to, on over a tipped board's loaded end, and skating over the
        /// front foot (the leading end: three.js -z drawn the normal way round).
        /// </summary>
        float HipsAlong(SimRider r, float dt, bool free)
        {
            float leanH = free && r.OnGround ? Facing * (float)r.PredictLean(LeadHips) : 0;
            // leaning toward the loaded end (flexDir is -1 or 1; a NaN lean is not)
            float ahead = leanH * flexDir > 0 ? 0.6f * Mathf.Abs(leanH) : 0;
            hipZF.To(Mathf.Clamp01(Mathf.Max(flex, ahead) / PRESS_FLEX), BODY_RESPONSE, dt);
            Grind.Weight(r, out _, out double railAlong);
            balF.To(free ? Facing * (float)((r.Pressing ? r.PressBalance : 0) + railAlong) : 0, BODY_RESPONSE, dt);
            return -flexDir * HIP_SHIFT * hipZF.x - BAL_SHIFT * balF.x - flexDir * TIP_SHIFT * Mathf.Max(0, tipF.x) / PRESS_TIP
                - Facing * SKATE_HIP * Smooth(0.5f, 1, (float)r.SkateFoot); // BUG-054: skating, the weight over the front foot
        }

        /// <summary>BUG-047 / FEAT-140: the least hip height over the deck at `hipZ`, on the bend and up a tipped board</summary>
        float HipFloor(float hipZ)
        {
            float tipRise = Mathf.Max(0, TipHalf + flexDir * hipZ) * Mathf.Sin(Mathf.Max(0, tipF.x));
            return Rig.flex.DeckY(hipZ) + DECK_TOP + HIP_CLEAR + tipRise;
        }

        /// <summary>
        /// FEAT-125: raise the hips so the leg over the unloaded end reaches nearly straight (the loaded leg the IK then
        /// bends deep). Less in a squat or a charge. After FK, before the feet are pinned.
        /// </summary>
        void PressLegs(SimRider r)
        {
            float w = Mathf.Clamp01(flex / PRESS_FLEX) * (1 - 0.8f * (float)r.Squat) * (1 - 0.5f * Mathf.Min(1, (float)r.JumpCharge));
            if (w < 0.01f) return;
            bool tail = flexDir < 0; // tail loaded: the front (left, nose side) leg reaches
            var s = Rig.body.InverseTransformPoint(Rig[tail ? B.LeftUpLeg : B.RightUpLeg].position);
            var a = Rig.body.InverseTransformPoint((tail ? Rig.ankleL : Rig.ankleR).position);
            float reach = Rig[B.LeftLeg].localPosition.magnitude + Rig[B.LeftFoot].localPosition.magnitude;
            float dx = a.x - s.x, dz = a.z - s.z, dy = s.y - a.y;
            float c0 = Mathf.Sqrt(dx * dx + dy * dy + dz * dz), c = c0 + (PRESS_REACH * reach - balance.Now.Drop - c0) * w; // working for it, no leg is that straight
            float r2 = c * c - dx * dx - dz * dz;
            if (r2 <= 0) return;
            Rig[B.Hips].localPosition += new Vector3(0, Mathf.Sqrt(r2) - dy, 0);
        }

        /// <summary>FEAT-125: the head takes most of the press's pelvis roll back out, so it stays up and looks ahead</summary>
        void HeadLevel()
        {
            if (Mathf.Abs(pressRoll) <= 1e-3f) return;
            var ql = Lean.rotation;
            var head = Rig[B.Head];
            head.rotation = ql * Euler(HEAD_LEVEL * pressRoll, 0, 0) * Quaternion.Inverse(ql) * head.rotation;
        }

        /// <summary>a new rig is flat and unpressed</summary>
        void ResetPress()
        {
            flex = flexV = unweighted = 0; flexDir = -1;
            tipF.Snap(0); hipZF.Snap(0); balF.Snap(0); slideF.Snap(0);
            balance.Reset();
        }
    }
}
