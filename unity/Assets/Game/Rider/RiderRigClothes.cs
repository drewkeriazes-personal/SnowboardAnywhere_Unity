using System;
using System.Collections.Generic;
using UnityEngine;

namespace SnowboardAnywhere.Game.RiderBody
{
    /// <summary>
    /// The rider's clothes and pieces on the rig, as the look says (FEAT-595, FEAT-596): the jacket and pants tubes with the
    /// fit's ring radii and hem, the sleeves, the head piece and the hands. Every ring carries the colour stream's sway and
    /// occlusion (RigMesh.Ring): sway 1 at the free ends (the hem, the cuffs, the hood) and the whole top's share over the
    /// jacket (<see cref="TopSway"/>), occlusion where the body closes in (the crotch, the armpits, the neck). One-piece
    /// builds the pants in the jacket's material.
    /// </summary>
    public sealed partial class RiderRig
    {
        float BindY(B b) => body.InverseTransformPoint(this[b].position).y;
        float BindX(B b) => body.InverseTransformPoint(this[b].position).x;

        /// <summary>the pants' material slot: the jacket's on a one-piece</summary>
        int PantsSlot => (int)(Look.OnePiece ? M.Jacket : M.Pants);

        /// <summary>a ring marked for the colour stream (sway, occlusion) and, with `split`, swinging with the thighs</summary>
        static RigMesh.Ring Mark(RigMesh.Ring r, float sway = 0, float occ = 0, float split = 0)
        {
            r.sway = sway; r.occ = occ; r.split = split;
            r.legL = (int)B.LeftUpLeg; r.legR = (int)B.RightUpLeg;
            return r;
        }

        /// <summary>
        /// a jacket point's sway from the whole top at height `y` (the rig's frame): WindTune.TopSway below the neck bone. By
        /// height alone, so the sleeves, the torso and the hood take the same where they meet and the wind moves them as one
        /// </summary>
        float TopSway(float y) => (float)RiderView.Flutter.TopSway(BindY(B.Neck) - y);

        /// <summary>a jacket ring swaying with the whole top where that is more than its own mask</summary>
        RigMesh.Ring Top(RigMesh.Ring r)
        {
            r.sway = Mathf.Max(r.sway, TopSway(r.y));
            return r;
        }

        /// <summary>a ring with a share of its weight on a cloth chain's bones</summary>
        static RigMesh.Ring On(RigMesh.Ring r, RigMesh.Flap f)
        {
            r.flaps = new[] { f };
            return r;
        }

        /// <summary>
        /// the pelvis and seat (pants), then the jacket from the hem to the collar. BUG-038: the pants' waist is tucked under
        /// the jacket and follows the pelvis, and the jacket's hem hangs past it a little wider than the seat, so the pants
        /// never show between them when the spine bends forward in a tuck. FEAT-596: a last hem ring stands off the hips
        /// below it, lower and wider by the fit, its sides swinging with the thighs; baggy drops the crotch. The rings below
        /// the hips hang on the hem's cloth chains, from the ring at the hips
        /// </summary>
        void Torso(RigMesh coreM, RigMesh headM, float hip, float sp2)
        {
            var fit = Look.Fit;
            float t = fit.Torso, crotch = fit.DropCrotch ? 0.16f : 0.11f;
            coreM.Add(PantsSlot, RigMesh.Tube(new[] {
                R(hip + 0.06f, 0.16f, 0.11f, 0, (B.Hips, 0.85f), (B.Spine, 0.15f)),
                R(hip - 0.02f, 0.175f, 0.12f, 0, (B.Hips, 1)),
                Mark(R(hip - crotch, 0.14f, 0.1f, 0, (B.Hips, 1)), occ: 0.35f),
            }));
            var rings = new List<RigMesh.Ring> {
                Mark(R(sp2 + 0.19f, 0.07f, 0.07f, 0, (B.Neck, 1)), occ: 0.2f),
                R(sp2 + 0.15f, 0.15f * t, 0.095f * t, 0, (B.Spine2, 0.7f), (B.Neck, 0.3f)),
                R(sp2 + 0.09f, 0.2f * t, 0.12f * t, 0, (B.Spine2, 1)),
                R(sp2, 0.19f * t, 0.125f * t, 0, (B.Spine2, 0.8f), (B.Spine1, 0.2f)),
                R(sp2 - 0.11f, 0.175f * t, 0.12f * t, 0, (B.Spine1, 0.6f), (B.Spine2, 0.4f)),
                R(hip + 0.15f, 0.17f * t, 0.115f * t, 0, (B.Spine, 0.7f), (B.Spine1, 0.3f)),
                R(hip + 0.04f, 0.185f * t, 0.13f * t, 0, (B.Hips, 0.6f), (B.Spine, 0.4f)),
            };
            float drop = fit.HemDrop, flare = fit.HemFlare;
            var top = (y: hip - 0.05f, rx: 0.19f * t, rz: 0.135f * t);
            var mid = drop > 0 ? (y: hip - 0.05f - drop / 2, rx: 0.195f * t, rz: 0.14f * t) : top;
            var hem = (y: hip - 0.1f - drop, rx: 0.205f * t * flare, rz: 0.15f * t * flare);
            var (upper, free) = HemChains((hip + 0.04f, 0.185f * t, 0.13f * t), mid, hem);
            rings.Add(On(Mark(R(top.y, top.rx, top.rz, 0, (B.Hips, 1)), sway: 0.2f), upper));
            if (drop > 0) rings.Add(On(Mark(R(mid.y, mid.rx, mid.rz, 0, (B.Hips, 1)), sway: 0.4f, split: 0.25f), upper));
            rings.Add(On(Mark(R(hem.y, hem.rx, hem.rz, 0, (B.Hips, 1)), sway: 1, split: drop > 0 ? 0.4f : 0.25f), free));
            coreM.Add((int)M.Jacket, RigMesh.Tube(rings.ConvertAll(Top).ToArray()));
            if (fit.Hood) headM.Add((int)M.Jacket, HoodBump(sp2)); // first person hides it with the head
        }

        /// <summary>
        /// the hoodie's hood lying on the back of the neck (three.js +z is the back), its free bottom swaying in the colour
        /// stream (from the back's own share at the top, so it stays on the collar, to 1) and hanging on a cloth chain down
        /// its middle: none of the top on it, 0.6 of the bottom
        /// </summary>
        RigMesh.Piece HoodBump(float sp2)
        {
            const float r = 0.085f, half = 0.8f * r;
            var at = new Vector3(0, sp2 + 0.17f, 0.1f);
            var seg = Chain(B.Spine2, Part.Head, at + new Vector3(0, half, 0), at, at - new Vector3(0, half, 0));
            var p = RigMesh.Sphere(r, 12, 8).Scale(new Vector3(1.1f, 0.8f, 0.7f));
            var free = new List<float>();
            foreach (var v in p.pos)
            {
                float f = Mathf.Clamp01((half - v.y) / (2 * half));
                free.Add(f);
                p.col.Add(new Color(Mathf.Max(f, TopSway(at.y + v.y)), 1, 0, 1));
            }
            p.Rigid((int)B.Spine2, at);
            for (int i = 0; i < free.Count; i++)
            {
                float f = free[i], up = UpperShare * f, low = UpperShare * f * f;
                p.w[i] = RigMesh.Weights(new[] { ((int)B.Spine2, 1 - up - low), (seg[0], up), (seg[1], low) });
            }
            return p;
        }

        /// <summary>
        /// the sleeves (inside the shoulder to the cuff) and the hands, then the pants legs (inside the pelvis to the boot
        /// cuff, baggy with a ring stacked over the boot) and the boots, rigid on the feet with the toe toward three.js -z
        /// </summary>
        void ArmsAndLegs(RigMesh limbsM)
        {
            var fit = Look.Fit;
            float am = fit.Arm, el = fit.Elbow;
            foreach (var (S, A, F, H) in new[] { (B.LeftShoulder, B.LeftArm, B.LeftForeArm, B.LeftHand), (B.RightShoulder, B.RightArm, B.RightForeArm, B.RightHand) })
            {
                float a = BindY(A), f = BindY(F), h = BindY(H), x = BindX(A);
                limbsM.Add((int)M.Jacket, RigMesh.Tube(Array.ConvertAll(new[] {
                    // rounded in toward the neck, so a shoulder that rises is no flat puck beside it
                    R(a + 0.062f, 0.028f * am, 0.036f * am, x * 0.8f, (S, 1)),
                    R(a + 0.04f, 0.055f * am, 0.058f * am, x * 0.93f, (S, 1)),
                    Mark(R(a + 0.01f, 0.068f * am, 0.066f * am, x, (S, 0.75f), (A, 0.25f)), occ: 0.15f),
                    Mark(R(a - 0.04f, 0.068f * am, 0.066f * am, x, (S, 0.25f), (A, 0.75f)), occ: 0.15f),
                    R(a - 0.1f, 0.062f * am, 0.06f * am, x, (A, 1)),
                    R(f + 0.04f, 0.055f * el, 0.055f * el, x, (A, 1)),
                    R(f, 0.053f * el, 0.053f * el, x, (A, 0.5f), (F, 0.5f)),
                    Mark(R(f - 0.05f, 0.052f * am, 0.052f * am, x, (F, 1)), sway: 0.5f),
                    Mark(R(h + 0.02f, 0.048f * am, 0.048f * am, x, (F, 0.8f), (H, 0.2f)), sway: 1),
                }, Top)));
                limbsM.Add((int)M.Gloves, RigMesh.Tube(HandRings(h, x, F, H), 10, 1));
            }
            float th = fit.Thigh, kn = fit.Knee, sh = fit.Shin, cu = fit.Cuff;
            foreach (var (U, Kn, Ft) in new[] { (B.LeftUpLeg, B.LeftLeg, B.LeftFoot), (B.RightUpLeg, B.RightLeg, B.RightFoot) })
            {
                float u = BindY(U), k = BindY(Kn), an = BindY(Ft), x = BindX(U);
                // the cuff hangs on a chain down the shin's middle, from below the knee
                var seg = Chain(Kn, Part.Limbs, new Vector3(x, k - 0.09f, 0), new Vector3(x, an + 0.16f, 0), new Vector3(x, an + 0.08f, 0));
                var rings = new List<RigMesh.Ring> {
                    Mark(R(u + 0.07f, 0.09f * th, 0.09f * th, x, (B.Hips, 1)), occ: 0.3f),
                    R(u, 0.098f * th, 0.098f * th, x, (B.Hips, 0.45f), (U, 0.55f)),
                    R(u - 0.12f, 0.092f * th, 0.092f * th, x, (U, 1)),
                    R(k + 0.1f, 0.077f * kn, 0.077f * kn, x, (U, 1)),
                    R(k, 0.072f * kn, 0.074f * kn, x, (U, 0.5f), (Kn, 0.5f)),
                    R(k - 0.09f, 0.075f * sh, 0.075f * sh, x, (Kn, 1)),
                    On(Mark(R(an + 0.16f, 0.074f * sh, 0.074f * sh, x, (Kn, 1)), sway: 0.5f), new RigMesh.Flap(UpperShare, seg[0])),
                    On(Mark(R(an + 0.08f, 0.078f * cu, 0.078f * cu, x, (Kn, 0.6f), (Ft, 0.4f)), sway: fit.BootRing ? 0.75f : 1),
                        new RigMesh.Flap(CuffShare, seg[1])),
                };
                // the cuff stacked over the boot's top (its cylinder, radius 0.075, below)
                if (fit.BootRing) rings.Add(Mark(R(an + 0.03f, 0.105f, 0.105f, x, (Kn, 0.4f), (Ft, 0.6f)), sway: 1));
                limbsM.Add(PantsSlot, RigMesh.Tube(rings.ToArray()));
                if (boots != null) continue;
                limbsM.Add((int)M.Boots, RigMesh.Box(0.13f, 0.12f, 0.3f).Rigid((int)Ft, new Vector3(x, an - ANKLE_H + 0.06f, -0.06f)));
                limbsM.Add((int)M.Boots, RigMesh.Cylinder(0.075f, 0.07f, 0.14f, 10).Rigid((int)Ft, new Vector3(x, an + 0.04f, 0.005f)));
            }
        }

        /// <summary>a tube ring at height y (three.js frame), radii across and through, centre x, bone weights</summary>
        static RigMesh.Ring R(float y, float rx, float rz, float x, params (B b, float w)[] w) =>
            new RigMesh.Ring { y = y, rx = rx, rz = rz, x = x, w = Array.ConvertAll(w, e => ((int)e.b, e.w)) };

        /// <summary>
        /// The head piece over the head sphere (FEAT-595), each in an existing material: today's helmet half sphere; a beanie
        /// (a taller, smaller cap in the helmet colour with a pompom); a hood (a larger cap in the jacket, set back so the
        /// face and goggles show, running down onto the collar); bare (a neck gaiter in the gloves colour)
        /// </summary>
        void HeadPieces(RigMesh headM, float headY)
        {
            switch (Look.Head)
            {
                case HeadPiece.Helmet:
                    headM.Add((int)M.Helmet, RigMesh.Sphere(0.128f, 14, 10, Mathf.PI * 0.6f).Rigid((int)B.Head, new Vector3(0, headY + 0.115f, 0)));
                    break;
                case HeadPiece.Beanie:
                    headM.Add((int)M.Helmet, RigMesh.Sphere(0.118f, 14, 10, Mathf.PI * 0.58f).Scale(new Vector3(1, 1.15f, 1))
                        .Rigid((int)B.Head, new Vector3(0, headY + 0.11f, 0)));
                    headM.Add((int)M.Helmet, RigMesh.Sphere(0.035f, 8, 6).Rigid((int)B.Head, new Vector3(0, headY + 0.11f + 0.118f * 1.15f + 0.02f, 0)));
                    break;
                case HeadPiece.Hood:
                    headM.Add((int)M.Jacket, RigMesh.Sphere(0.145f, 14, 10, Mathf.PI * 0.72f).Rigid((int)B.Head, new Vector3(0, headY + 0.1f, 0.03f)));
                    headM.Add((int)M.Jacket, RigMesh.Tube(new[] {
                        R(headY + 0.02f, 0.1f, 0.1f, 0, (B.Head, 1)),
                        R(headY - 0.06f, 0.095f, 0.095f, 0, (B.Neck, 1)),
                        R(headY - 0.13f, 0.11f, 0.1f, 0, (B.Neck, 0.4f), (B.Spine2, 0.6f)),
                    }, 12, 1));
                    break;
                case HeadPiece.Bare:
                    headM.Add((int)M.Gloves, RigMesh.Tube(new[] {
                        R(headY + 0.03f, 0.066f, 0.066f, 0, (B.Head, 1)),
                        R(headY - 0.08f, 0.072f, 0.072f, 0, (B.Neck, 1)),
                    }, 10, 1));
                    break;
            }
        }

        /// <summary>
        /// the glove tube's rings from the wrist to the fingertips (`h` the hand bone's height): gloves have a thumb bulge
        /// across the palm; mitts drop it and fatten the fingers into one mitten (FEAT-595)
        /// </summary>
        RigMesh.Ring[] HandRings(float h, float x, B F, B H) => Look.Hands == HandPiece.Mitts
            ? new[] {
                R(h + 0.03f, 0.045f, 0.042f, x, (F, 0.3f), (H, 0.7f)),
                R(h - 0.03f, 0.046f, 0.04f, x, (H, 1)),
                R(h - 0.09f, 0.05f, 0.04f, x, (H, 1)),
                R(h - 0.12f, 0.04f, 0.032f, x, (H, 1)),
            }
            : new[] {
                R(h + 0.03f, 0.045f, 0.042f, x, (F, 0.3f), (H, 0.7f)),
                R(h - 0.03f, 0.05f, 0.035f, x, (H, 1)),
                R(h - 0.09f, 0.045f, 0.03f, x, (H, 1)),
                R(h - 0.12f, 0.028f, 0.02f, x, (H, 1)),
            };
    }
}
