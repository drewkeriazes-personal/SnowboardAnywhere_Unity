using SnowboardAnywhere.Game.World;
using UnityEngine;
using SimRider = SnowboardAnywhere.Sim.Rider;
using B = SnowboardAnywhere.Game.RiderBody.RiderRig.B;

namespace SnowboardAnywhere.Game.RiderBody
{
    /// <summary>
    /// The clothes' free ends lagging and bouncing on their spring chains (RiderRigCloth.cs, ClothChain): the hem swings
    /// out of a turn and back in the air's drag, and a landing jolts it down, then it settles. Every input is a sim field,
    /// formed in the world and turned into each chain's parent bone, so the drawn turn-round and the stance need no sign of
    /// their own. Runs after the feet are pinned; a crash freezes it (the ragdoll returns before Settle) and the get-up
    /// settles from there. A teleport, a new rig or first person (for the torso, which it hides) puts it back at rest.
    /// </summary>
    public sealed partial class RiderView
    {
        /// <summary>
        /// gravity's share (rest of it is in the chain's stiffness, so a tuck does not swing the hem into the thighs), the
        /// share of the turn's lateral load the cloth feels, the air's drag on it (1/m, times speed squared) and its cap
        /// (m/s^2), and the downward speed (m/s) a full landing jolts it by: taste calls
        /// </summary>
        const float ClothGravity = 0.3f, ClothTurn = 0.6f, ClothDrag = 0.012f, ClothDragMax = 6, ClothLandKick = 1.5f;
        /// <summary>a drawn jump further than this (m) plus twice the frame's travel is a teleport</summary>
        const float ClothTeleport = 5;
        const float Gravity = 9.81f;

        /// <summary>the clothes swing on their chains; false leaves them at rest (a ghost far from the camera, the menu's)</summary>
        public bool Cloth { get; set; } = true;
        /// <summary>a view's first riding frame since a new rig: the chains start at rest and the wind fits the pose</summary>
        bool clothFresh = true;
        /// <summary>
        /// the wind's room is fitted at the end of this frame, once the skin is fitted to the pose (RiderView.Update),
        /// so it is measured on the mesh as drawn: on a new rig's first frame the keys are still at 0, and the knees' and
        /// hips' keys move the pants cuffs a centimetre toward the bindings
        /// </summary>
        bool fitWind;
        Vector3 clothAt;

        /// <summary>
        /// one frame of the chains under this frame's sim: the turn's load outward, the air's drag back along the travel,
        /// gravity, and a landing's jolt down on the same rise of the shock the knees take (<see cref="landRise"/>); on the deck
        /// the cuffs keep the shins' clearance over it
        /// </summary>
        void SwingClothes(SimRider r, float dt, bool onDeck)
        {
            var at = Group.position;
            bool jump = (at - clothAt).magnitude > ClothTeleport + 2 * (float)r.Speed * dt;
            bool reset = clothFresh || jump || !Cloth;
            // the wind's room in the riding pose, once per rig; it writes the body's meshes, so never a shared one's
            if (clothFresh && Windy && !shared) fitWind = true;
            clothAt = at;
            clothFresh = false;
            if (reset)
            {
                Rig.RestCloth();
                if (!Cloth) return;
            }
            float lx = Mathf.Cos((float)r.Heading), ly = -Mathf.Sin((float)r.Heading); // the heading's right (sim Ride.cs)
            var turn = WorldFrame.Dir(lx, ly, 0) * (-(float)r.LateralG * Gravity * ClothTurn);
            var v = WorldFrame.Dir(r.Vx, r.Vy, r.Vz);
            float speed = v.magnitude;
            var air = speed > 0.01f ? -v / speed * Mathf.Min(ClothDragMax, ClothDrag * speed * speed) : Vector3.zero;
            var a = turn + air + Vector3.down * (ClothGravity * Gravity);
            var kick = Vector3.down * (ClothLandKick * landRise);
            foreach (var f in Rig.Flaps)
            {
                if (firstPerson && f.OnCore) { f.Rest(); continue; }
                if (reset) continue;
                var la = f.Parent.InverseTransformDirection(a);
                if (landRise > 0)
                {
                    var lk = f.Parent.InverseTransformDirection(kick);
                    f.Chain.Kick(lk.x, lk.y, lk.z);
                }
                f.Chain.Advance(dt, la.x, la.y, la.z);
                if (onDeck && (f.Parent == Rig[B.LeftLeg] || f.Parent == Rig[B.RightLeg])) OffTheDeck(f);
                f.Apply();
            }
        }

        /// <summary>
        /// a cuff chain's joints, on the shin's line, held as far over the deck as the shin bone (Settle's clearance): the
        /// turn's load in a hard carve would otherwise swing the pants a few centimetres through the board
        /// </summary>
        void OffTheDeck(RiderRig.ClothFlap f)
        {
            var bd = Rig.board;
            float pad = ShinPad;
            for (int i = 1; i <= f.Chain.Joints; i++)
            {
                var at = f.Parent.TransformPoint((float)f.Chain.X(i), (float)f.Chain.Y(i), (float)f.Chain.Z(i));
                float under = UnderDeck(bd.InverseTransformPoint(at), pad);
                if (under <= 0) continue;
                var up = f.Parent.InverseTransformDirection(bd.up) * under;
                f.Chain.Shift(i, up.x, up.y, up.z);
            }
        }

        /// <summary>a get-up: the chains go on from where the crash froze them, still, and the jump check from here</summary>
        void CalmClothes()
        {
            foreach (var f in Rig.Flaps) f.Chain.Calm();
            clothAt = Group.position;
        }
    }
}
