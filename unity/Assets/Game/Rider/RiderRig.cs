using System;
using System.Collections.Generic;
using SnowboardAnywhere.Sim;
using UnityEngine;
using Object = UnityEngine.Object;
using static SnowboardAnywhere.Game.RiderBody.RigMath;

namespace SnowboardAnywhere.Game.RiderBody
{
    /// <summary>
    /// FEAT-048 skeletal rider (TS world/RiderRig.ts): one bone hierarchy with Mixamo names, a smooth skinned body built
    /// in code (tubes along the bones with blended weights at the joints, spheres and boxes for the head and boots), and
    /// the snowboard (or two skis, with poles in the hands) as rigid meshes the boots are pinned to by two-bone IK (RiderIK).
    /// Bind pose: standing, arms hanging, every bone rotation identity. All sizes are the TS ones, built in three.js's frame
    /// and mirrored (RigMath).
    /// </summary>
    public sealed class RiderRig
    {
        public enum B { Hips, Spine, Spine1, Spine2, Neck, Head, LeftArm, LeftForeArm, LeftHand, RightArm, RightForeArm, RightHand,
            LeftUpLeg, LeftLeg, LeftFoot, RightUpLeg, RightLeg, RightFoot }

        static readonly B?[] Parent = { null, B.Hips, B.Spine, B.Spine1, B.Spine2, B.Neck, B.Spine2, B.LeftArm, B.LeftForeArm,
            B.Spine2, B.RightArm, B.RightForeArm, B.Hips, B.LeftUpLeg, B.LeftLeg, B.Hips, B.RightUpLeg, B.RightLeg };

        /// <summary>offsets from the parent in the bind pose (m, three.js frame): pelvis to ankle 0.93 m, head top about 1.84 m</summary>
        static readonly Vector3[] Offset =
        {
            new Vector3(0, 1.0f, 0), new Vector3(0, 0.1f, 0), new Vector3(0, 0.13f, 0), new Vector3(0, 0.13f, 0), new Vector3(0, 0.17f, 0), new Vector3(0, 0.08f, 0),
            new Vector3(-0.19f, 0.13f, 0), new Vector3(0, -0.28f, 0), new Vector3(0, -0.26f, 0),
            new Vector3(0.19f, 0.13f, 0), new Vector3(0, -0.28f, 0), new Vector3(0, -0.26f, 0),
            new Vector3(-0.1f, -0.07f, 0), new Vector3(0, -0.44f, 0), new Vector3(0, -0.42f, 0),
            new Vector3(0.1f, -0.07f, 0), new Vector3(0, -0.44f, 0), new Vector3(0, -0.42f, 0),
        };

        /// <summary>ankle above the boot sole (m)</summary>
        public const float ANKLE_H = 0.1f;
        /// <summary>half the board's length (m)</summary>
        public const float BOARD_HALF = 0.78f;
        /// <summary>each ski sits this far out from the centre line (m)</summary>
        const float SKI_X = 0.12f;

        /// <summary>outfit material slots, in submesh order</summary>
        public enum M { Jacket, Pants, Helmet, Gloves, Boots, Board, Skin, Goggles }

        /// <summary>child of the lean group: the bones and the skinned body</summary>
        public readonly Transform body;
        public readonly Transform[] bones = new Transform[18];
        public readonly Discipline discipline;
        /// <summary>the board (or skis) group, child of the lean group; the snowboard's deck carries the bindings (null on skis)</summary>
        public readonly Transform board, deck;
        /// <summary>
        /// the rigid parts the boots ride on (the deck, or each ski), with the one under each foot: the crash hangs them from
        /// the feet and puts them back at rest after (TS carriers)
        /// </summary>
        public readonly Transform[] carriers;
        readonly Vector3[] carrierRest;
        /// <summary>ankle targets on the bindings (position and boot orientation)</summary>
        public readonly Transform ankleL, ankleR;
        /// <summary>the ski poles' grips, children of the hands; each shaft runs down the grip's local -y (null on a board)</summary>
        public readonly Transform poleL, poleR;
        public readonly Material[] mats;
        /// <summary>FEAT-118: the deck's bend (null on skis)</summary>
        public readonly BoardFlex flex;
        /// <summary>the head and torso meshes, hidden in first person (U-59)</summary>
        public readonly SkinnedMeshRenderer head, core;

        public Transform this[B b] => bones[(int)b];
        /// <summary>the pieces this rig was built with</summary>
        public readonly RiderLook Look;

        /// <summary>
        /// Build under `lean`. FEAT-139 goofy: the same body (left foot toward the nose end of a regular board) on a board
        /// turned round, so drawn turned round it is a true goofy stance. Skis have no stance.
        /// </summary>
        public RiderRig(Transform lean, Material[] mats, bool goofy, Discipline discipline = Discipline.Board, RiderLook look = null)
        {
            this.mats = mats;
            this.discipline = discipline;
            Look = look ?? RiderLook.Default;
            body = New("rider body", lean);
            for (int i = 0; i < bones.Length; i++)
            {
                var p = Parent[i];
                bones[i] = New(((B)i).ToString(), p.HasValue ? bones[(int)p.Value] : body);
                bones[i].localPosition = V(Offset[i].x, Offset[i].y, Offset[i].z);
            }
            float Y(B b) => body.InverseTransformPoint(this[b].position).y;
            float X(B b) => body.InverseTransformPoint(this[b].position).x;
            float hip = Y(B.Hips), sp2 = Y(B.Spine2), headY = Y(B.Head);

            var headM = new RigMesh();
            var coreM = new RigMesh();
            var limbsM = new RigMesh();
            // pelvis and seat (pants), then the jacket from the hem to the collar. BUG-038: the pants' waist is tucked under
            // the jacket and follows the pelvis, and the jacket's hem hangs past it a little wider than the seat, so the
            // pants never show between them when the spine bends forward in a tuck
            coreM.Add((int)M.Pants, RigMesh.Tube(new[] {
                R(hip + 0.06f, 0.16f, 0.11f, 0, (B.Hips, 0.85f), (B.Spine, 0.15f)),
                R(hip - 0.02f, 0.175f, 0.12f, 0, (B.Hips, 1)),
                R(hip - 0.11f, 0.14f, 0.1f, 0, (B.Hips, 1)),
            }));
            coreM.Add((int)M.Jacket, RigMesh.Tube(new[] {
                R(sp2 + 0.19f, 0.07f, 0.07f, 0, (B.Neck, 1)),
                R(sp2 + 0.15f, 0.15f, 0.095f, 0, (B.Spine2, 0.7f), (B.Neck, 0.3f)),
                R(sp2 + 0.09f, 0.2f, 0.12f, 0, (B.Spine2, 1)),
                R(sp2, 0.19f, 0.125f, 0, (B.Spine2, 0.8f), (B.Spine1, 0.2f)),
                R(sp2 - 0.11f, 0.175f, 0.12f, 0, (B.Spine1, 0.6f), (B.Spine2, 0.4f)),
                R(hip + 0.15f, 0.17f, 0.115f, 0, (B.Spine, 0.7f), (B.Spine1, 0.3f)),
                R(hip + 0.04f, 0.185f, 0.13f, 0, (B.Hips, 0.6f), (B.Spine, 0.4f)),
                R(hip - 0.05f, 0.19f, 0.135f, 0, (B.Hips, 1)),
            }));
            // neck and head
            headM.Add((int)M.Skin, RigMesh.Tube(new[] { R(headY + 0.04f, 0.055f, 0.055f, 0, (B.Head, 1)), R(headY - 0.1f, 0.06f, 0.06f, 0, (B.Neck, 1)) }, 8, 1));
            headM.Add((int)M.Skin, RigMesh.Sphere(0.11f, 14, 10).Rigid((int)B.Head, new Vector3(0, headY + 0.1f, -0.01f)));
            HeadPieces(headM, headY);
            headM.Add((int)M.Goggles, RigMesh.Box(0.2f, 0.065f, 0.06f).Rigid((int)B.Head, new Vector3(0, headY + 0.11f, -0.1f)));
            // arms: sleeve from inside the shoulder to the cuff, mitten on the hand
            foreach (var (A, F, H) in new[] { (B.LeftArm, B.LeftForeArm, B.LeftHand), (B.RightArm, B.RightForeArm, B.RightHand) })
            {
                float a = Y(A), f = Y(F), h = Y(H), x = X(A);
                limbsM.Add((int)M.Jacket, RigMesh.Tube(new[] {
                    R(a + 0.05f, 0.06f, 0.06f, x, (B.Spine2, 1)),
                    R(a - 0.01f, 0.07f, 0.068f, x, (B.Spine2, 0.45f), (A, 0.55f)),
                    R(a - 0.1f, 0.062f, 0.06f, x, (A, 1)),
                    R(f + 0.04f, 0.055f, 0.055f, x, (A, 1)),
                    R(f, 0.053f, 0.053f, x, (A, 0.5f), (F, 0.5f)),
                    R(f - 0.05f, 0.052f, 0.052f, x, (F, 1)),
                    R(h + 0.02f, 0.048f, 0.048f, x, (F, 0.8f), (H, 0.2f)),
                }));
                limbsM.Add((int)M.Gloves, RigMesh.Tube(HandRings(h, x, F, H), 10, 1));
            }
            // legs: baggy pants from inside the pelvis to the boot cuff; boots rigid on the feet, toe toward three.js -z
            foreach (var (U, Kn, Ft) in new[] { (B.LeftUpLeg, B.LeftLeg, B.LeftFoot), (B.RightUpLeg, B.RightLeg, B.RightFoot) })
            {
                float u = Y(U), k = Y(Kn), an = Y(Ft), x = X(U);
                limbsM.Add((int)M.Pants, RigMesh.Tube(new[] {
                    R(u + 0.07f, 0.09f, 0.09f, x, (B.Hips, 1)),
                    R(u, 0.098f, 0.098f, x, (B.Hips, 0.45f), (U, 0.55f)),
                    R(u - 0.12f, 0.092f, 0.092f, x, (U, 1)),
                    R(k + 0.1f, 0.077f, 0.077f, x, (U, 1)),
                    R(k, 0.072f, 0.074f, x, (U, 0.5f), (Kn, 0.5f)),
                    R(k - 0.09f, 0.075f, 0.075f, x, (Kn, 1)),
                    R(an + 0.16f, 0.074f, 0.074f, x, (Kn, 1)),
                    R(an + 0.08f, 0.078f, 0.078f, x, (Kn, 0.6f), (Ft, 0.4f)),
                }));
                limbsM.Add((int)M.Boots, RigMesh.Box(0.13f, 0.12f, 0.3f).Rigid((int)Ft, new Vector3(x, an - ANKLE_H + 0.06f, -0.06f)));
                limbsM.Add((int)M.Boots, RigMesh.Cylinder(0.075f, 0.07f, 0.14f, 10).Rigid((int)Ft, new Vector3(x, an + 0.04f, 0.005f)));
            }
            head = Skin("body head", headM);
            core = Skin("body core", coreM);
            Skin("body limbs", limbsM);

            board = New(discipline == Discipline.Board ? "snowboard" : "skis", lean);
            if (discipline == Discipline.Board) (deck, ankleL, ankleR, flex) = Snowboard(goofy);
            else
            {
                (ankleL, ankleR) = (Ski(-SKI_X, "left"), Ski(SKI_X, "right"));
                poleL = Pole(this[B.LeftHand], "left");
                poleR = Pole(this[B.RightHand], "right");
            }
            carriers = deck != null ? new[] { deck } : new[] { ankleL.parent, ankleR.parent };
            carrierRest = Array.ConvertAll(carriers, c => c.localPosition);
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

        /// <summary>
        /// The snowboard: a strip with a row of vertices every 4 cm (FEAT-118, bent by BoardFlex); 0.13 m half-width at the
        /// nose tapering to 0.92 of that at the tail, rounded tips. FEAT-139: goofy's nose is three.js +z.
        /// </summary>
        (Transform deck, Transform ankleL, Transform ankleR, BoardFlex flex) Snowboard(bool goofy)
        {
            var deck = New("deck", board);
            const float L = BOARD_HALF, Wd = 0.13f, tip = 0.12f;
            float nz = goofy ? -1 : 1;
            float Outline(float z)
            {
                float w = Wd * (1 - 0.08f * Mathf.Clamp01((nz * z + L - tip) / (2 * (L - tip))));
                float e = Mathf.Abs(z) - (L - tip);
                return e <= 0 ? w : w * Mathf.Sqrt(Mathf.Max(0, 1 - (e / tip) * (e / tip)));
            }
            var deckM = new RigMesh();
            deckM.Add(0, RigMesh.Strip(Outline, 0, 0.022f, -L, L, 41));
            deckM.Add(1, RigMesh.Strip(_ => 0.03f, 0.022f, 0.026f, -0.65f, 0.65f, 34));
            var deckMesh = deckM.Build("board");
            Rigid("board", deck, deckMesh, mats[(int)M.Board], mats[(int)M.Jacket]);
            // bindings across the board, highback on the heel edge (-x); duck stance front +15, back -6. The front (nose) is
            // the left foot riding regular; goofy, the right foot's binding is the front one. The left foot's comes first.
            var bootMat = mats[(int)M.Boots];
            var parts = new RigMesh();
            parts.Add(0, RigMesh.Box(0.3f, 0.02f, 0.2f)); // baseplate, top at 0.035
            parts.Add(0, Moved(RigMesh.Box(0.03f, 0.26f, 0.2f), -0.13f, 0.13f, 0)); // highback
            parts.Add(0, Moved(RigMesh.Box(0.2f, 0.04f, 0.03f), 0.02f, 0.1f, -0.07f)); // toe strap
            parts.Add(0, Moved(RigMesh.Box(0.2f, 0.04f, 0.03f), 0.02f, 0.1f, 0.07f)); // ankle strap
            var bindingMesh = parts.Build("binding");
            var stance = goofy ? new[] { (-0.3f, 6f, "back"), (0.28f, -15f, "front") } : new[] { (-0.28f, 15f, "front"), (0.3f, -6f, "back") };
            var anchor = new Transform[2];
            var binds = new Transform[2];
            for (int i = 0; i < 2; i++)
            {
                var (z, ang, which) = stance[i];
                var b = binds[i] = New($"binding {which}", deck);
                b.localPosition = V(0, 0.025f, z);
                b.localRotation = Euler(0, ang * D2R, 0);
                Rigid("binding", b, bindingMesh, bootMat);
                // ankle above the baseplate; the boot's toe (three.js -z in the bind pose) turned to the toe edge (+x)
                anchor[i] = New($"ankle anchor {which}", b);
                anchor[i].localPosition = V(-0.04f, 0.01f + ANKLE_H, 0);
                anchor[i].localRotation = Euler(0, -Mathf.PI / 2, 0);
            }
            return (deck, anchor[0], anchor[1], new BoardFlex(deckMesh, binds));
        }

        /// <summary>
        /// One ski `x` m out (TS's extruded outline: 1.7 m by 10 cm, 1.5 cm thick, one end rounded over its last 10 cm, which
        /// TS's turn of the shape puts at the tail, three.js +z), a binding block, and the ankle anchor on it, toe forward
        /// </summary>
        Transform Ski(float x, string side)
        {
            var ski = New($"ski {side}", board);
            ski.localPosition = V(x, 0, 0);
            var m = new RigMesh();
            m.Add(0, RigMesh.Prism(SkiOutline(), 0, 0.015f));
            Rigid($"ski base {side}", ski, m.Build("ski"), mats[(int)M.Board]);
            var binding = New($"binding {side}", ski);
            binding.localPosition = V(0, 0.03f, 0.05f);
            var bm = new RigMesh();
            bm.Add(0, RigMesh.Box(0.09f, 0.05f, 0.32f)); // top at 0.055
            Rigid("binding", binding, bm.Build("ski binding"), mats[(int)M.Boots]);
            var a = New($"ankle anchor {side}", ski);
            a.localPosition = V(0, 0.055f + ANKLE_H, 0.11f);
            return a;
        }

        /// <summary>
        /// TS's ski shape (x, y): from (-sw, -sl + 0.1) a quadratic curve round (-sw, -sl) to (0, -sl), another round
        /// (sw, -sl) to (sw, -sl + 0.1), then straight to (sw, sl) and (-sw, sl); three.js's 12 segments a curve. Turned flat
        /// as TS does (rotateX(-PI / 2)), the shape's y is three.js -z.
        /// </summary>
        static List<Vector2> SkiOutline()
        {
            const float sl = 0.85f, sw = 0.05f;
            const int seg = 12;
            var o = new List<Vector2>();
            void Quad(Vector2 a, Vector2 c, Vector2 b)
            {
                for (int i = 0; i < seg; i++)
                {
                    float t = (float)i / seg, u = 1 - t;
                    o.Add(u * u * a + 2 * u * t * c + t * t * b);
                }
            }
            Quad(new Vector2(-sw, -sl + 0.1f), new Vector2(-sw, -sl), new Vector2(0, -sl));
            Quad(new Vector2(0, -sl), new Vector2(sw, -sl), new Vector2(sw, -sl + 0.1f));
            o.Add(new Vector2(sw, -sl + 0.1f));
            o.Add(new Vector2(sw, sl));
            o.Add(new Vector2(-sw, sl));
            return o.ConvertAll(p => new Vector2(p.x, -p.y));
        }

        /// <summary>
        /// a ski pole on the hand: the grip 6 cm down the hand, a 1.15 m shaft (helmet colour) and the basket near its
        /// tip
        /// </summary>
        Transform Pole(Transform hand, string side)
        {
            var grip = New($"pole {side}", hand);
            grip.localPosition = V(0, -0.06f, 0);
            var m = new RigMesh();
            m.Add(0, Moved(RigMesh.Cylinder(0.008f, 0.008f, 1.15f, 5), 0, -0.55f, 0));
            m.Add(1, Moved(RigMesh.Torus(0.05f, 0.008f, 5, 10), 0, -1.03f, 0));
            Rigid($"pole {side}", grip, m.Build("pole"), mats[(int)M.Helmet], mats[(int)M.Boots]);
            return grip;
        }

        /// <summary>the carriers back at rest under the bindings, after the crash hung them from the feet (TS restCarriers)</summary>
        public void RestCarriers()
        {
            for (int i = 0; i < carriers.Length; i++)
            {
                carriers[i].localPosition = carrierRest[i];
                carriers[i].localRotation = Quaternion.identity;
            }
        }

        /// <summary>the carrier under a foot (0 left, 1 right): the deck under both, or the foot's own ski</summary>
        public int CarrierOf(int foot) => foot == 0 ? 0 : carriers.Length - 1;

        /// <summary>a carrier's rest x along the rig (three.js and Unity alike)</summary>
        public float CarrierRestX(int i) => carrierRest[i].x;

        static RigMesh.Piece Moved(RigMesh.Piece p, float x, float y, float z) { p.Translate(new Vector3(x, y, z)); return p; }

        /// <summary>destroy the body and board objects and the meshes built for them (the materials belong to the caller)</summary>
        public void Destroy()
        {
            var meshes = new HashSet<Mesh>();
            foreach (var r in body.GetComponentsInChildren<SkinnedMeshRenderer>()) meshes.Add(r.sharedMesh);
            foreach (var f in board.GetComponentsInChildren<MeshFilter>()) meshes.Add(f.sharedMesh);
            foreach (var f in body.GetComponentsInChildren<MeshFilter>()) meshes.Add(f.sharedMesh); // the poles
            Gone(body.gameObject);
            Gone(board.gameObject);
            foreach (var m in meshes) Gone(m);
        }

        /// <summary>Destroy in play mode, DestroyImmediate in the editor tools</summary>
        public static void Gone(Object o)
        {
            if (Application.isPlaying) Object.Destroy(o); else Object.DestroyImmediate(o);
        }

        static Transform New(string name, Transform parent)
        {
            var t = new GameObject(name).transform;
            t.SetParent(parent, false);
            return t;
        }

        static void Rigid(string name, Transform t, Mesh mesh, params Material[] m)
        {
            t.gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
            t.gameObject.AddComponent<MeshRenderer>().sharedMaterials = m;
        }

        /// <summary>one skinned mesh over the whole skeleton, a submesh per material slot; bound in the bind pose</summary>
        SkinnedMeshRenderer Skin(string name, RigMesh m)
        {
            var mesh = m.Build(name);
            var t = New(name, body);
            var bind = new Matrix4x4[bones.Length];
            for (int i = 0; i < bones.Length; i++) bind[i] = bones[i].worldToLocalMatrix * t.localToWorldMatrix;
            mesh.bindposes = bind;
            var r = t.gameObject.AddComponent<SkinnedMeshRenderer>();
            r.sharedMesh = mesh;
            r.bones = bones;
            r.rootBone = this[B.Hips];
            r.sharedMaterials = mats[..mesh.subMeshCount];
            r.updateWhenOffscreen = true;
            return r;
        }

        /// <summary>
        /// An outfit's colours (hex, as Settings keeps them) on the material slots (TS RiderView.setOutfit). A colour that does
        /// not parse keeps the one before, as three.js's Color.set does.
        /// </summary>
        public static void SetOutfit(Material[] mats, string jacket, string pants, string helmet, string board, string gloves)
        {
            void Set(M slot, string hex)
            {
                if (ColorUtility.TryParseHtmlString(hex ?? "", out var c)) mats[(int)slot].SetColor("_BaseColor", c);
            }
            Set(M.Jacket, jacket); Set(M.Pants, pants); Set(M.Helmet, helmet); Set(M.Board, board); Set(M.Gloves, gloves);
        }

        /// <summary>the player rider's template: URP Lit with the snow cover (RiderSnow.shader)</summary>
        public const string SNOW_TEMPLATE = "RiderSnow";

        /// <summary>
        /// The TS default outfit (world/RiderModel.ts defaultMaterials) as URP Lit materials, in M order, copied from
        /// Resources/RiderLit.mat (or another template there, such as <see cref="SNOW_TEMPLATE"/>). That asset is what puts
        /// its shader in a player build (Shader.Find alone would find nothing there), with only the variants a plain opaque
        /// material needs.
        /// </summary>
        public static Material[] DefaultMaterials(string template = "RiderLit")
        {
            var lit = Resources.Load<Material>(template);
            Material Mat(string name, uint rgb, float roughness = 0.8f, float metal = 0)
            {
                var m = new Material(lit) { name = name };
                m.SetColor("_BaseColor", new Color32((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, 255));
                m.SetFloat("_Smoothness", 1 - roughness);
                m.SetFloat("_Metallic", metal);
                return m;
            }
            return new[] { Mat("jacket", 0xef4444), Mat("pants", 0x1f2937, 0.9f), Mat("helmet", 0x111111, 0.5f), Mat("gloves", 0x111111),
                Mat("boots", 0x22262e, 0.7f), Mat("board", 0x1d4ed8, 0.35f, 0.2f), Mat("skin", 0xd9b08c), Mat("goggles", 0xff8a00, 0.2f, 0.4f) };
        }
    }
}
