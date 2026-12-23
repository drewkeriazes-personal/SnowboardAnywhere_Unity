using UnityEngine;
using UnityEngine.Rendering;
using static SnowboardAnywhere.Game.RiderBody.RigMath;
using B = SnowboardAnywhere.Game.RiderBody.RiderRig.B;

namespace SnowboardAnywhere.Game.RiderBody
{
    /// <summary>
    /// FEAT-449 (U-60): the first person body pass (TS RiderView.setFirstPerson and eye, riderView/BodyPose's `v.fp`). In
    /// first person and the helmet cam the head and the torso are hidden (within a few tens of cm of the eye, they would
    /// fill the view or be seen from inside) but still cast their shadow, so the shadow on the snow keeps its head; the
    /// arms, legs, boots and the board stay in view, drawn with the camera's close near plane (CameraRig.FirstPersonNear).
    /// The arms are held closer to the sides (0.35 of the abduction) and the balance arms' wobble, swing and pop are damped
    /// to 0.35, so the front arm does not hang across the view.
    /// </summary>
    public sealed partial class RiderView
    {
        /// <summary>BodyPose: the share of the arms' spread kept in first person</summary>
        const float FP_SPREAD = 0.35f;

        bool firstPerson;

        /// <summary>drawn for the first person or helmet camera (TS cam.firstPerson, set before each update)</summary>
        public bool FirstPerson
        {
            get => firstPerson;
            set { firstPerson = value; ShowFirstPerson(); }
        }

        /// <summary>the head and core meshes cast only their shadow in first person; again after a stance change rebuilds the rig</summary>
        void ShowFirstPerson() =>
            Rig.head.shadowCastingMode = Rig.core.shadowCastingMode = firstPerson ? ShadowCastingMode.ShadowsOnly : ShadowCastingMode.On;

        /// <summary>BodyPose: the balance arms' share in first person</summary>
        float FpDamp => firstPerson ? 0.35f : 1;

        /// <summary>BodyPose: in first person the arms are held closer to the sides</summary>
        void FirstPersonArms(Pose t)
        {
            if (!firstPerson) return;
            t.lShoulder.z *= FP_SPREAD;
            t.rShoulder.z *= FP_SPREAD;
        }

        bool eyeHeld;
        Vector3 headForEye;

        /// <summary>
        /// the eyes in Unity world, from the posed head (TS RiderView.eye), for <c>ICameraTarget.Eye</c>. On a board the head's
        /// place is the pose's own, before he sits back over his boots: how he is drawn does not move the camera
        /// </summary>
        public Vector3 Eye() => (eyeHeld ? headForEye : Rig[B.Head].position) + Rig[B.Head].rotation * V(0, 0.1f, -0.02f);
    }
}
