using System.Collections.Generic;
using UnityEngine;

namespace SnowboardAnywhere.Game.RiderBody
{
    /// <summary>
    /// The cloth bones of the rig's free ends (the hem's four quadrants, each cuff, the hoodie's hood): a
    /// <see cref="ClothChain"/> per piece, hanging from its parent bone, and a transform per chain segment under that bone,
    /// appended after the rig's own in the skinned renderers' bone list. <see cref="RiderRig.bones"/> stays the 20 the ragdoll
    /// and the pose drive; RiderView swings the chains (RiderCloth.cs).
    /// </summary>
    public sealed partial class RiderRig
    {
        /// <summary>one chain and its bones: bone j sits on point j (the pivot, then each joint) and turns to segment j</summary>
        public sealed class ClothFlap
        {
            public readonly Transform Parent;
            public readonly ClothChain Chain;
            /// <summary>on the torso mesh, which first person hides</summary>
            public readonly bool OnCore;
            readonly Transform[] segs;

            internal ClothFlap(Transform parent, ClothChain chain, bool onCore, Transform[] segs)
            {
                Parent = parent; Chain = chain; OnCore = onCore; this.segs = segs;
            }

            /// <summary>the bone on segment <paramref name="j"/> (the skinned renderers' bone list holds it after the rig's)</summary>
            public Transform Segment(int j) => segs[j];

            /// <summary>the chain at rest and its bones with it</summary>
            public void Rest()
            {
                Chain.Reset();
                Apply();
            }

            /// <summary>each bone onto its point, turned from its rest segment to where the segment is now</summary>
            public void Apply()
            {
                for (int j = 0; j < segs.Length; j++)
                {
                    Vector3 a = At(j), b = At(j + 1);
                    Vector3 ra = RestAt(j), rb = RestAt(j + 1);
                    segs[j].localPosition = a;
                    segs[j].localRotation = Quaternion.FromToRotation(rb - ra, b - a);
                }
            }

            Vector3 At(int i) => new Vector3((float)Chain.X(i), (float)Chain.Y(i), (float)Chain.Z(i));
            Vector3 RestAt(int i) => new Vector3((float)Chain.RestX(i), (float)Chain.RestY(i), (float)Chain.RestZ(i));
        }

        readonly List<ClothFlap> flaps = new List<ClothFlap>();
        readonly List<Transform> addedBones = new List<Transform>();

        /// <summary>the cloth chains, in the order they were built</summary>
        public IReadOnlyList<ClothFlap> Flaps => flaps;

        /// <summary>the skinned renderers' bones: the rig's, then every cloth bone and the bones between a joint's two</summary>
        Transform[] SkinBones()
        {
            var all = new Transform[bones.Length + addedBones.Count];
            bones.CopyTo(all, 0);
            addedBones.CopyTo(all, bones.Length);
            return all;
        }

        /// <summary>
        /// a chain under <paramref name="parent"/> through <paramref name="points"/> (the pivot, then each joint, three.js
        /// frame, the body's bind pose), built at rest. Returns each segment's bone index in the skinned bone list.
        /// </summary>
        int[] Chain(B parent, bool onCore, params Vector3[] points)
        {
            var at = body.InverseTransformPoint(this[parent].position);
            var local = new double[3 * points.Length];
            for (int i = 0; i < points.Length; i++)
            {
                var u = RigMath.V(points[i].x, points[i].y, points[i].z) - at; // every bone is unrotated in the bind pose
                local[3 * i] = u.x; local[3 * i + 1] = u.y; local[3 * i + 2] = u.z;
            }
            var segs = new Transform[points.Length - 1];
            var index = new int[segs.Length];
            for (int j = 0; j < segs.Length; j++)
            {
                segs[j] = New($"{parent} cloth {flaps.Count}.{j}", this[parent]);
                index[j] = bones.Length + addedBones.Count;
                addedBones.Add(segs[j]);
            }
            var flap = new ClothFlap(this[parent], new ClothChain(local), onCore, segs);
            flap.Rest();
            flaps.Add(flap);
            return index;
        }

        /// <summary>every chain back at rest (a ghost out of range)</summary>
        public void RestCloth()
        {
            foreach (var f in flaps) f.Rest();
        }

        /// <summary>
        /// The hem's four quadrant chains from the ring above the free hem (`pivot`), through the ring between (`mid`), to
        /// the hem: each ring's y and radii (three.js). Returns the flaps for the upper rings (segment 0) and the hem (1).
        /// </summary>
        (RigMesh.Flap upper, RigMesh.Flap hem) HemChains((float y, float rx, float rz) pivot, (float y, float rx, float rz) mid,
            (float y, float rx, float rz) hem)
        {
            var seg = new int[4][];
            var dirs = new[] { (1, 0), (0, 1), (-1, 0), (0, -1) }; // right, back (+z), left, front
            for (int q = 0; q < 4; q++)
            {
                var (dx, dz) = dirs[q];
                Vector3 P((float y, float rx, float rz) r) => new Vector3(dx * r.rx, r.y, dz * r.rz);
                seg[q] = Chain(B.Hips, true, P(pivot), P(mid), P(hem));
            }
            return (new RigMesh.Flap(UpperShare, seg[0][0], seg[1][0], seg[2][0], seg[3][0]),
                new RigMesh.Flap(HemShare, seg[0][1], seg[1][1], seg[2][1], seg[3][1]));
        }

        /// <summary>the share of a ring's weight on its chain: a chain's upper rings, the hem, the cuff (taste calls)</summary>
        const float UpperShare = 0.3f, HemShare = 0.6f, CuffShare = 0.5f;
    }
}
