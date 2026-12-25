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
    /// Skating one-footed. Through the sim's SkateFoot, 0 strapped in to 1 out: he bends, his weight goes over the front foot
    /// and the back hand opens the binding; the foot steps out onto the board and down behind the heel edge. Then
    /// <see cref="SkateStride"/> has the boot, planted in the world through each push and on the board through a glide, and the
    /// body stands on the strapped leg, turned the way he goes, sinking into each push. Clipping in is the same backward.
    /// A skier skates two-footed: a crouch bobbing with the push. Began as TS riderView/BodyPose.ts skatePose and SkateLegs.ts.
    /// </summary>
    public sealed partial class RiderView
    {
        // shares of the unclip: the bend and the glance in and out, and the hand on the strap
        const float BENDS = 0.25f, STANDS_FROM = 0.5f, STANDS = 0.85f;
        const float HAND_FROM = 0.1f, HAND_ON = 0.3f, HAND_OFF = 0.5f, HAND_AWAY = 0.65f;
        /// <summary>the hips go this far (m) along the board, over the strapped foot, by the time the other leaves (shares)</summary>
        const float SKATE_HIP = 0.24f, WEIGHT_FROM = 0.25f, WEIGHT_ON = 0.55f;
        /// <summary>and sit this far back over the heel edge, the pushing leg's side (m)</summary>
        const float SKATE_BACK = 0.04f;
        /// <summary>on one foot he stands this much lower than riding, and lower still as the pushing leg runs out behind him (m)</summary>
        const float SKATE_LOW = 0.07f, PUSH_DROP = 0.08f;
        /// <summary>how quickly he gets to the strap and up (1/s): the pose's own ease is as long as the whole clip-in</summary>
        const float StrapEase = 20;
        /// <summary>the share of the bend kept in first person: the eye is on the head</summary>
        const float FP_BEND = 0.35f;
        /// <summary>the arms: how far out he holds them on one foot (share), and their swing against the push (rad)</summary>
        const float SkateArmsOut = 0.35f, ARM_SWING = 0.35f;
        /// <summary>the ankle above the sole and ahead of the sole's middle (m, TS RiderRig SOLE_FWD)</summary>
        const float SOLE_FWD = 0.06f;
        /// <summary>the foot steps this high out of its binding (m)</summary>
        const float STEP_OUT = 0.14f;
        /// <summary>a drop beside the board the leg does not reach down: the boot stays this near the deck's height (m)</summary>
        const float LEG_DOWN = 0.3f;

        /// <summary>the ankle strap's buckle from the ankle bone, out along the board toward its near end (m)</summary>
        const float BUCKLE_OUT = 0.15f;

        /// <summary>the snow the skating boot stands on (TS pack); with none the boot stays in its binding, as TS</summary>
        public IGround Ground { get; set; }
        /// <summary>each plant of the skating boot on the snow (TS onPlant): the session presses a bootprint there</summary>
        public Action<Plant> OnPlant { get; set; }
        /// <summary>where the skating boot is on the snow or the board</summary>
        public SkateStride Stride { get; } = new SkateStride();
        /// <summary>the foot out of its binding while he skates (0 the left, 1 the right), or -1</summary>
        int _freeFoot = -1;
        /// <summary>that foot's ankle and boot this frame</summary>
        Vector3 _freeAnkle;
        Quaternion _freeBoot;

        void ResetSkate()
        {
            _freeFoot = -1;
            Stride.Reset();
        }

        /// <summary>
        /// Before the pose: where the free boot is on this frame's board. The foot that came out stays the one that is out, even
        /// if he comes round to ride the other way
        /// </summary>
        void StepSkate(SimRider r, float dt)
        {
            if (r.SkateFoot <= 0 || seated || !Board) { ResetSkate(); return; }
            // the leading end is the rig's nose drawn the normal way round, its tail drawn turned round; the back foot is the other
            if (_freeFoot < 0) _freeFoot = Facing > 0 ? 1 : 0;
            Transform bound = _freeFoot == 0 ? Rig.ankleL : Rig.ankleR, strapped = _freeFoot == 0 ? Rig.ankleR : Rig.ankleL;
            (_freeAnkle, _freeBoot) = (bound.position, bound.rotation);
            if (Ground == null) return;
            var bd = Rig.board;
            // in the board's own frame its travel is +z drawn the normal way round, and the heel edge -x always
            float front = bd.InverseTransformPoint(strapped.position).z, back = bd.InverseTransformPoint(_freeAnkle).z;
            var from = WorldFrame.ToPack(bd.TransformPoint(0, 0, front));
            Vector3 aft = bd.forward * -Facing, heel = -bd.right;
            Stride.Step(r, new BoardPlane(from.x, from.y, aft.x, aft.z, heel.x, heel.z), (front - back) * Facing, dt);
            var at = Stride.At;
            float z = front - Facing * (float)at.Back;
            var deck = bd.TransformPoint(new Vector3(-(float)at.Heel, Rig.flex.DeckY(-z) + DECK_TOP, z)); // the bend is in three.js z
            // the pack's snow; off it (NaN) or off the snow himself, the board's own height
            double snow = r.OnGround ? Ground.groundHeight(Stride.X, Stride.Y) : double.NaN, on = WorldFrame.ToPack(deck).z;
            if (double.IsNaN(snow)) snow = on;
            snow = Math.Clamp(snow, on - LEG_DOWN, on + LEG_DOWN);
            var (ankle, boot) = FootTarget(Stride.X, Stride.Y, snow + (on - snow) * Stride.OnBoard + at.Lift, Stride.Heading, Stride.Toe);
            float free = (float)Stride.Free;
            _freeAnkle = Vector3.Lerp(_freeAnkle, ankle, free) + bd.up * (STEP_OUT * Mathf.Sin(Mathf.PI * free));
            _freeBoot = Quaternion.Slerp(_freeBoot, boot, free);
            if (Stride.Landed) OnPlant?.Invoke(new Plant { side = _freeFoot, x = Stride.X, y = Stride.Y, yaw = Stride.Heading });
        }

        /// <summary>a boot's ankle and turn (0 the left, 1 the right): its binding's, or the skating one's own</summary>
        (Vector3 ankle, Quaternion boot) BootAt(int foot)
        {
            if (foot == _freeFoot) return (_freeAnkle, _freeBoot);
            var anchor = foot == 0 ? Rig.ankleL : Rig.ankleR;
            return (anchor.position, anchor.rotation);
        }

        /// <summary>the skating layer on the riding pose `t`, before it is turned round for <see cref="Facing"/></summary>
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
            float bend = Smooth(0, BENDS, u) * (1 - Smooth(STANDS_FROM, STANDS, u)) * (firstPerson ? FP_BEND : 1);
            float out_ = Smooth(STANDS_FROM, 1, u), into = (float)Stride.Push;
            t.hipsY -= SKATE_LOW * out_ + PUSH_DROP * into;
            t.torso.x += (0.1f + 0.12f * into) * out_;
            t.torso.y += 0.3f * out_;
            t.hipsRot.y += Facing * 0.35f * out_;
            if (bend <= 0) return;
            // down and round to the back binding, his eyes on the strap
            t.LerpTo(P.crouch, bend);
            t.torso.x += 0.85f * bend; t.torso.y -= 0.6f * bend;
            t.head.x += 0.3f * bend; t.head.y -= 0.5f * bend;
        }

        /// <summary>how far along the board (three.js z) skating has the hips: over the strapped foot before the other leaves</summary>
        float SkateHips(SimRider r) => (_freeFoot == 0 ? SKATE_HIP : -SKATE_HIP) * Smooth(WEIGHT_FROM, WEIGHT_ON, (float)r.SkateFoot);

        float SkateBack(SimRider r) => Board ? SKATE_BACK * Smooth(STANDS_FROM, 1, (float)r.SkateFoot) : 0;

        /// <summary>the arms swing against the push, as in a stride</summary>
        void SkateArms(Pose p)
        {
            if (_freeFoot < 0) return;
            float swing = ARM_SWING * (float)Stride.ArmSwing * FpDamp, left = _freeFoot == 0 ? 1 : -1;
            p.lShoulder.x += left * swing; p.rShoulder.x -= left * swing;
        }

        /// <summary>the back hand down to the ankle strap on the way out and in</summary>
        void ReachStrap(SimRider r)
        {
            if (_freeFoot < 0) return;
            float u = (float)r.SkateFoot, reach = Smooth(HAND_FROM, HAND_ON, u) * (1 - Smooth(HAND_OFF, HAND_AWAY, u));
            if (reach <= 0.01f) return;
            // the ankle strap's buckle, on the outside of the boot and clear of the trouser leg, the fist a little short of it
            var bound = _freeFoot == 0 ? Rig.ankleL : Rig.ankleR;
            var back = Rig.board.InverseTransformPoint(bound.position);
            var at = Rig.board.TransformPoint(back + new Vector3(0.03f, 0.05f, BUCKLE_OUT * Mathf.Sign(back.z)));
            Reach(_freeFoot, at + (Rig[ARM[_freeFoot]].position - at).normalized * 0.07f, null, reach);
        }
    }
}
