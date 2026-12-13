using UnityEngine;
using static SnowboardAnywhere.Game.RiderBody.RigMath;
using B = SnowboardAnywhere.Game.RiderBody.RiderRig.B;
using SimRider = SnowboardAnywhere.Sim.Rider;

namespace SnowboardAnywhere.Game.RiderBody
{
    /// <summary>
    /// The skier (TS riderView/BoardFlex.ts rollSkis and the skis' tip-up, riderView/Limbs.ts skiHands): each ski rolls past
    /// the body's lean about its own edge on the turn's side (FEAT-127), both tip up about the end that stays down on a lean
    /// (FEAT-112), the hands are placed by IK in the chest's frame and the poles aimed at a plant point beside the boots.
    /// The snowboard's passes (flex, press, deck clearance, balance arms, one-footed skating) are not run for skis.
    /// </summary>
    public sealed partial class RiderView
    {
        /// <summary>FEAT-112: the most the skis tip up on a full lean (rad), about the end TIP_HALF m out</summary>
        const float LEAN_TIP = 18 * D2R;
        /// <summary>FEAT-127: each ski rolls on its own edge, this far off its centre (m)</summary>
        const float SKI_EDGE_OFF = 0.05f;

        /// <summary>the skis' roll by `ex` past the lean (the pivot `pv` off centre), then their tip on a lean</summary>
        void SkiRoll(SimRider r, float ex, float pv)
        {
            Rig.board.localPosition = V(-pv, 0, 0);
            float side = pv / EDGE_OFF;
            for (int i = 0; i < Rig.carriers.Length; i++)
            {
                float x0 = Rig.CarrierRestX(i), e = side * SKI_EDGE_OFF;
                Rig.carriers[i].localRotation = Euler(0, 0, -ex);
                Rig.carriers[i].localPosition = V(x0 + e - e * Mathf.Cos(ex), e * Mathf.Sin(ex), 0);
            }
            float L = (float)r.Lean;
            if (Mathf.Abs(L) <= 0.01f) { Rig.board.localRotation = Quaternion.identity; return; }
            var end = V(0, 0, L < 0 ? TIP_HALF : -TIP_HALF); // the end that stays down (three.js -z is the tips)
            var q = Euler((L < 0 ? 1 : -1) * Mathf.Abs(L) * LEAN_TIP, 0, 0);
            Rig.board.localRotation = q;
            Rig.board.localPosition += end - q * end;
        }

        /// <summary>
        /// the skier's hands by IK in the chest's frame (neutral at the waist, tucked ahead of the knees, out in the
        /// air), and the poles aimed
        /// </summary>
        void SkiHands(SimRider r, bool tuck, bool free)
        {
            var chest = Rig[B.Spine2];
            if (free)
            {
                float tk = tuck ? 1 : Mathf.Min(1, (float)(r.JumpCharge + r.LandingShock)), air = r.OnGround ? 0 : 1;
                for (int i = 0; i < 2; i++)
                {
                    float side = 2 * i - 1;
                    var t = new Vector3(side * 0.26f, -0.25f, -0.28f);
                    t = Vector3.Lerp(t, new Vector3(side * 0.14f, -0.15f, -0.38f), tk * (1 - air));
                    t = Vector3.Lerp(t, new Vector3(side * 0.38f, -0.2f, -0.15f), air);
                    if (FirstPerson) { t.y += 0.1f; t.z -= 0.08f; }
                    // elbows out and back
                    var pole = chest.rotation * V(side * 0.7f, -0.3f, 0.6f);
                    RiderIK.TwoBone(Rig[ARM[i]], Rig[FORE_ARM[i]], Rig[HAND[i]], chest.TransformPoint(V(t.x, t.y, t.z)), pole);
                }
            }
            for (int i = 0; i < 2; i++)
            {
                var grip = i == 0 ? Rig.poleL : Rig.poleR;
                float side = 2 * i - 1;
                var plant = V(side * 0.34f, r.OnGround ? 0 : -0.3f, r.OnGround ? 0.3f : 0.55f);
                var dir = free ? (Rig.board.TransformPoint(plant) - grip.position).normalized : V(0, -1, 0.3f).normalized;
                grip.rotation = Quaternion.FromToRotation(Vector3.down, dir);
            }
        }
    }
}
