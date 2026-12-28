using UnityEngine;

namespace SnowboardAnywhere.Game.RiderBody
{
    /// <summary>
    /// The collar bones: each turned from the way its upper arm points in the chest's frame, so the shoulder rises with a raised
    /// arm and draws back with a hand behind the back. The arm keeps its direction, only its root moves, so a pose's arm angles
    /// are measured from the chest. Whatever turns an arm calls this after. tools/rider_model/shoulder.py is the same.
    /// </summary>
    public sealed partial class RiderRig
    {
        /// <summary>
        /// the first of an arm's raise that leaves the shoulder down (deg; the shoulder blade hardly moves there, Inman 1944), so
        /// a hanging arm's shoulders are not square; then its share of the rest of the raise, and the most it lifts. Taste values
        /// </summary>
        const float LiftFrom = 30, LiftShare = 0.3f, LiftMost = 30;
        /// <summary>
        /// its share of the arm's angle behind the body, and the most it goes back and ahead (deg): 18 on a bone of 16 cm is the
        /// 5 cm a shoulder blade draws back. Taste values
        /// </summary>
        const float BackShare = 0.3f, BackMost = 18, AheadMost = 10;

        static readonly B[] Shoulder = { B.LeftShoulder, B.RightShoulder }, Arm = { B.LeftArm, B.RightArm },
            ForeArm = { B.LeftForeArm, B.RightForeArm }, Hand = { B.LeftHand, B.RightHand };

        /// <summary>both shoulders put where their arms have them</summary>
        public void CarryShoulders()
        {
            CarryShoulder(0);
            CarryShoulder(1);
        }

        /// <summary>one side's (0 the left, 1 the right)</summary>
        public void CarryShoulder(int side)
        {
            Transform arm = this[Arm[side]], bone = this[Shoulder[side]];
            var turn = arm.rotation;
            var along = Quaternion.Inverse(bone.parent.rotation) * (turn * Vector3.down);
            float up = Vector3.Angle(along, Vector3.down), behind = Mathf.Asin(Mathf.Clamp(-along.z, -1, 1)) * Mathf.Rad2Deg;
            float lift = Mathf.Min(LiftShare * Mathf.Max(0, up - LiftFrom), LiftMost);
            float back = Mathf.Clamp(BackShare * behind, -AheadMost, BackMost), way = side == 0 ? -1 : 1;
            bone.localRotation = Quaternion.AngleAxis(way * back, Vector3.up) * Quaternion.AngleAxis(way * lift, Vector3.forward);
            arm.rotation = turn;
        }

        /// <summary>
        /// an arm's hand to `target` (world), its elbow toward `pole`, the shoulder going with it: each solve starts from where
        /// the last one put the shoulder
        /// </summary>
        public void ReachArm(int side, Vector3 target, Vector3 pole)
        {
            Transform arm = this[Arm[side]], fore = this[ForeArm[side]], hand = this[Hand[side]];
            for (int i = 0; i < 2; i++)
            {
                RiderIK.TwoBoneArm(arm, fore, hand, target, pole);
                CarryShoulder(side);
            }
            RiderIK.TwoBoneArm(arm, fore, hand, target, pole);
        }
    }
}
