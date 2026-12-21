using UnityEngine;
using UnityEngine.Rendering;
using B = SnowboardAnywhere.Game.RiderBody.RiderRig.B;

namespace SnowboardAnywhere.Game.RiderBody
{
    /// <summary>the half of the rider a copy keeps: the top (head, arms, torso) or the legs (pelvis, legs, board)</summary>
    public enum RiderHalf { Top, Legs }

    public sealed partial class RiderView
    {
        /// <summary>a scaled-away bone's scale: everything it carries folds into its joint (TS splitPart's `tiny`)</summary>
        const float FoldedAway = 0.001f;

        /// <summary>
        /// A copy of the rider as drawn now, under <paramref name="parent"/>, keeping one half (TS RiderView.splitPart, for
        /// the Outrun eat's rip). It has the same pose, outfit and pieces, and it shares the materials and meshes. The top
        /// folds the legs away at the hips and hides the board. The legs fold the spine away and hide the head and torso
        /// meshes. The top's head and torso draw even if the rider was in first person. <paramref name="grip"/> is where a
        /// hand holds the half: the top by Spine1, the legs by the hips.
        /// </summary>
        public Transform SplitCopy(RiderHalf half, Transform parent, out Transform grip)
        {
            var copy = Object.Instantiate(Group.gameObject, parent, true).transform;
            copy.name = half == RiderHalf.Top ? "rider top half" : "rider legs";
            Transform Twin(Transform t) => t == Group ? copy : Twin(t.parent).GetChild(t.GetSiblingIndex());
            bool top = half == RiderHalf.Top;
            float legs = top ? FoldedAway : 1, torso = top ? 1 : FoldedAway;
            Twin(Rig[B.LeftUpLeg]).localScale = Twin(Rig[B.RightUpLeg]).localScale = Vector3.one * legs;
            Twin(Rig[B.Spine]).localScale = Vector3.one * torso;
            Twin(Rig.board).gameObject.SetActive(!top);
            foreach (var r in new[] { Rig.head, Rig.core })
            {
                var twin = Twin(r.transform).GetComponent<SkinnedMeshRenderer>();
                twin.enabled = top;
                twin.shadowCastingMode = ShadowCastingMode.On;
            }
            grip = Twin(Rig[top ? B.Spine1 : B.Hips]);
            return copy;
        }
    }
}
