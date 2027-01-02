using UnityEngine;
using UnityEngine.Rendering;
using static SnowboardAnywhere.Game.RiderBody.RigMath;
using B = SnowboardAnywhere.Game.RiderBody.RiderRig.B;

namespace SnowboardAnywhere.Game.RiderBody
{
    /// <summary>
    /// FEAT-449 (U-60): the first person body pass (TS RiderView.setFirstPerson and eye, riderView/BodyPose's `v.fp`). In
    /// first person and the helmet cam the head is hidden, and the hood with it (the eye is in front of the face, and would see
    /// them from inside), but still casts its shadow, so the shadow on the snow keeps its head. The torso, arms, legs, boots and
    /// the board stay in view, drawn with the camera's close near plane (CameraRig.FirstPersonNear). The torso is hidden the
    /// same way in the helmet cam, and in a crash, where the eye can tumble through the chest.
    /// The arms are held closer to the sides (0.35 of the abduction) and the balance arms' wobble, swing and pop are damped
    /// to 0.35, so the front arm does not hang across the view. A snowboarder's hanging hands are brought forward for the eye,
    /// as a skier's are lifted (RiderSki.cs), so looking down at the board finds his gloves; a pose that has them forward
    /// already, a fists-forward tuck or a squat, keeps its own, and looking ahead none of him is in the picture.
    /// </summary>
    public sealed partial class RiderView
    {
        /// <summary>BodyPose: the share of the arms' spread kept in first person</summary>
        const float FP_SPREAD = 0.35f;
        /// <summary>
        /// first person: the shoulder's swing forward and the elbow's bend with it, and where the swing stops (deg). Measured on
        /// the modelled body over the riding poses: gloves and forearms come in from 35 degrees down, and past this the hands
        /// show looking ahead
        /// </summary>
        const float HandsForward = 25, HandsBend = 30, HandsMost = 35;

        bool firstPerson;

        /// <summary>drawn for the first person or helmet camera (TS cam.firstPerson, set before each update)</summary>
        public bool FirstPerson
        {
            get => firstPerson;
            set { firstPerson = value; ShowFirstPerson(); }
        }

        bool helmetCam;

        /// <summary>of the two first person cameras, the one on the helmet (set beside <see cref="FirstPerson"/>)</summary>
        public bool HelmetCam
        {
            get => helmetCam;
            set { helmetCam = value; ShowFirstPerson(); }
        }

        bool TorsoHidden => firstPerson && (helmetCam || Tumble.active);

        /// <summary>what the eye must not see casts only its shadow; again when a rig is rebuilt and a crash starts or ends</summary>
        void ShowFirstPerson()
        {
            Rig.head.shadowCastingMode = Shown(!firstPerson);
            Rig.core.shadowCastingMode = Shown(!TorsoHidden);
        }

        static ShadowCastingMode Shown(bool drawn) => drawn ? ShadowCastingMode.On : ShadowCastingMode.ShadowsOnly;

        /// <summary>cloth on a mesh the eye does not see, which need not swing</summary>
        bool Unseen(RiderRig.ClothFlap f) => f.On == RiderRig.Part.Head ? firstPerson : f.On == RiderRig.Part.Core && TorsoHidden;

        /// <summary>BodyPose: the balance arms' share in first person</summary>
        float FpDamp => firstPerson ? 0.35f : 1;

        /// <summary>BodyPose: in first person the arms are held closer to the sides</summary>
        void FirstPersonArms(Pose t)
        {
            if (!firstPerson) return;
            t.lShoulder.z *= FP_SPREAD;
            t.rShoulder.z *= FP_SPREAD;
        }

        /// <summary>a hanging hand brought forward to where the first person eye finds it; the helmet camera's stays</summary>
        void HandInView(ref Vector3 shoulder, ref float elbow)
        {
            if (!firstPerson || helmetCam) return;
            float share = Mathf.Clamp01((HandsMost - shoulder.x * Mathf.Rad2Deg) / HandsForward);
            shoulder.x += share * HandsForward * D2R;
            elbow += share * HandsBend;
        }

        /// <summary>the eyes in Unity world, from the posed head (TS RiderView.eye), for <c>ICameraTarget.Eye</c></summary>
        public Vector3 Eye() => Rig[B.Head].TransformPoint(V(0, 0.1f, -0.02f));
    }
}
