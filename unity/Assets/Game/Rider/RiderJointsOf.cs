using SnowboardAnywhere.Game.Sky;
using UnityEngine;
using B = SnowboardAnywhere.Game.RiderBody.RiderRig.B;
using V3 = System.Numerics.Vector3;

namespace SnowboardAnywhere.Game.RiderBody
{
    /// <summary>where the drawn rider's joints and board are now, for the sky he hides from the snow (Sky/Model/RiderShade.cs)</summary>
    public static class RiderJointsOf
    {
        /// <summary>half the board's width with the boots and bindings over its edges; half a ski's length and width (m)</summary>
        const float BoardAcross = 0.14f, SkiAlong = 0.85f, SkiAcross = 0.05f;
        /// <summary>how much shorter a square-ended board is than one with round ends that hides as much (m)</summary>
        const float RoundEnd = 0.04f;
        /// <summary>the head bone is at the neck: up it to the helmet's middle (m)</summary>
        const float HeadUp = 0.1f;

        public static RiderJoints Read(RiderRig rig)
        {
            V3 At(B b) => Of(rig[b].position);
            var carriers = rig.carriers;
            bool skis = rig.deck == null;
            return new RiderJoints
            {
                Head = Of(rig[B.Head].position + rig[B.Head].up * HeadUp),
                Chest = At(B.Spine2),
                Hips = At(B.Hips),
                Left = (At(B.LeftLeg), At(B.LeftFoot), At(B.LeftForeArm), At(B.LeftHand)),
                Right = (At(B.RightLeg), At(B.RightFoot), At(B.RightForeArm), At(B.RightHand)),
                Plate = Plate(carriers[0], rig.BoardHalf - RoundEnd, skis, rig.BoardAhead),
                Second = carriers.Length > 1 ? Plate(carriers[1], SkiAlong, skis) : default,
                TwoPlates = carriers.Length > 1,
            };
        }

        static (V3, V3, V3) Plate(Transform t, float along, bool ski, float ahead = 0) => (Of(t.position + t.forward * ahead),
            Of(t.forward * (ski ? SkiAlong : along)), Of(t.right * (ski ? SkiAcross : BoardAcross)));

        static V3 Of(Vector3 v) => new V3(v.x, v.y, v.z);
    }
}
