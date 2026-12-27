using System;
using System.Collections.Generic;
using UnityEngine;

namespace SnowboardAnywhere.Game.RiderBody
{
    /// <summary>
    /// A modelled rider's joints spread over a few bones, so he keeps his volume where he bends. Linear skinning averages two
    /// bones' matrices, so where a limb bends or twists by a the cloth halfway between them shrinks to cos(a / 2) of its size
    /// (a knee at 140 degrees to a third) and reads as a flat, empty bag. Between a joint's two bones stand a few more at the
    /// same pivot, each turned an equal part of the way, and a vertex hangs on the two nearest its share, so no two that meet
    /// are more than one step apart. It works at any bend and any twist (a crash's too) and on the far body, where a shape key
    /// is right at the one bend it was made for. tools/rider_model/spread.py is the same, and volume.py there measures it.
    /// </summary>
    public sealed partial class RiderRig
    {
        /// <summary>one spread joint: the bones between its parent (0) and itself (1), and their first index in the skin's list</summary>
        sealed class Joint
        {
            public B bone;
            public Transform[] between;
            public int first;
            /// <summary>a shoulder or a hip, whose cloth hangs on any of the trunk; the others' hangs on the one bone over them</summary>
            public bool OnTrunk => bone is B.LeftArm or B.RightArm or B.LeftUpLeg or B.RightUpLeg;
            /// <summary>the share of the way bone `k` stands from the parent</summary>
            public float At(int k) => (k + 1f) / (between.Length + 1);
        }

        /// <summary>the steps from its parent to a limb's joint, which turns far, and to the trunk's and the wrist, which share a turn</summary>
        const int LimbSteps = 4, TrunkSteps = 2;
        /// <summary>how much of linear skinning's shrink a shoulder keeps, so a raised arm's cap is no balloon (taste call)</summary>
        const float ShoulderDrawnIn = 0.15f;

        static readonly (B bone, int steps)[] Spread =
        {
            (B.LeftForeArm, LimbSteps), (B.RightForeArm, LimbSteps), (B.LeftLeg, LimbSteps), (B.RightLeg, LimbSteps),
            (B.LeftArm, LimbSteps), (B.RightArm, LimbSteps), (B.LeftUpLeg, LimbSteps), (B.RightUpLeg, LimbSteps),
            (B.LeftHand, TrunkSteps), (B.RightHand, TrunkSteps),
            (B.Neck, TrunkSteps), (B.Spine2, TrunkSteps), (B.Spine1, TrunkSteps), (B.Spine, TrunkSteps),
        };

        /// <summary>the spread joints (none on the code-built body)</summary>
        readonly List<Joint> joints = new List<Joint>();

        /// <summary>one vertex's shares while they are worked out: a body has 30,000</summary>
        float[] shares;

        /// <summary>
        /// the bones the front of a modelled jacket's hem hangs on, one a thigh: turned with the thigh, but about a line on the
        /// coat's own front. About the hip joint, 12 cm behind it, a raised thigh would carry the hem up past the cloth over it
        /// and crumple it into points
        /// </summary>
        static readonly B[] Laps = { B.LeftUpLeg, B.RightUpLeg };
        /// <summary>where a lap's bone turns, from the hip joint (m), and how far over the thigh's bone the hem lies (m)</summary>
        static readonly Vector3 LapAt = new Vector3(0, 0.025f, 0.12f);
        const float LapReach = 0.145f;
        /// <summary>the share of the thigh's turn the hem takes, so it falls onto a raised thigh</summary>
        const float LapTurn = 0.75f;
        /// <summary>
        /// past level a thigh would push the hem back through the belly: the share of that taken out, and of the way over the
        /// thigh it loses by it made up straight up, no more than so many times what was taken out
        /// </summary>
        const float LapBelly = 0.8f, LapLift = 0.5f, LapSteep = 2;

        /// <summary>the laps' bones and the first one's index in the skin's list</summary>
        readonly Transform[] laps = new Transform[Laps.Length];
        int firstLap;

        /// <summary>the laps' bones on the hips, turned and pushed off the thighs for the pose drawn now</summary>
        void TurnLaps()
        {
            for (int i = 0; i < laps.Length; i++)
            {
                var thigh = this[Laps[i]];
                var turn = thigh.localRotation;
                var front = turn * Vector3.forward;
                float behind = Mathf.Max(0, -front.y); // how far the thigh is behind him, where it leaves the hem to hang
                front.y += behind;
                front.Normalize();
                var push = front * Mathf.Max(0, LapReach - Vector3.Dot(LapAt, front));
                float belly = LapBelly * Mathf.Max(0, -push.z);
                push.z += belly - (LapReach - LapAt.z); // so there is no push in a stand
                push.y += belly * LapLift * Mathf.Min(LapSteep, Mathf.Max(0, -front.z) / Mathf.Max(front.y, 0.1f));
                laps[i].localRotation = Quaternion.Slerp(Quaternion.identity, turn, LapTurn * Mathf.Max(0, 1 - 2 * behind));
                laps[i].localPosition = thigh.localPosition + LapAt + push;
            }
        }

        /// <summary>the bones between, each a child of the joint's own bone, so a half that folds a limb away takes them with it</summary>
        void SpreadJoints()
        {
            foreach (var (bone, steps) in Spread)
            {
                var j = new Joint { bone = bone, between = new Transform[steps - 1], first = bones.Length + addedBones.Count };
                for (int k = 0; k < j.between.Length; k++) addedBones.Add(j.between[k] = New($"{bone} {k + 1}", this[bone]));
                joints.Add(j);
            }
            firstLap = bones.Length + addedBones.Count;
            for (int i = 0; i < laps.Length; i++)
            {
                addedBones.Add(laps[i] = New($"{Laps[i]} lap", this[B.Hips]));
                laps[i].localPosition = this[Laps[i]].localPosition + LapAt;
            }
        }

        /// <summary>the bones between turned to where they stand for the pose drawn now</summary>
        void TurnJoints()
        {
            if (joints.Count > 0) TurnLaps();
            foreach (var j in joints)
            {
                var back = Quaternion.Inverse(this[j.bone].localRotation);
                float half = Mathf.Sin(Quaternion.Angle(Quaternion.identity, back) / 2 * Mathf.Deg2Rad);
                bool shoulder = j.bone is B.LeftArm or B.RightArm;
                for (int k = 0; k < j.between.Length; k++)
                {
                    float at = j.At(k);
                    j.between[k].localRotation = Quaternion.Slerp(Quaternion.identity, back, 1 - at);
                    if (!shoulder) continue;
                    float linear = Mathf.Sqrt(1 - 4 * at * (1 - at) * half * half);
                    j.between[k].localScale = Vector3.one * Mathf.Lerp(1, linear, ShoulderDrawnIn);
                }
            }
        }

        /// <summary>a vertex's shares of the 18 bones, passed on to the bones between them; a `jacket`'s of a thigh, to its lap</summary>
        List<(int bone, float w)> SpreadOver(BoneWeight w, bool jacket)
        {
            shares ??= new float[bones.Length + addedBones.Count];
            var share = shares;
            Array.Clear(share, 0, share.Length);
            share[w.boneIndex0] += w.weight0; share[w.boneIndex1] += w.weight1;
            share[w.boneIndex2] += w.weight2; share[w.boneIndex3] += w.weight3;
            for (int i = 0; jacket && i < Laps.Length; i++) (share[firstLap + i], share[(int)Laps[i]]) = (share[(int)Laps[i]], 0);
            foreach (var j in joints)
            {
                int child = (int)j.bone, steps = j.between.Length + 1;
                int from = j.OnTrunk ? (int)B.Hips : (int)Parent[child], to = j.OnTrunk ? (int)B.Neck : from;
                float own = share[child], rest = 0;
                for (int b = from; b <= to; b++) rest += share[b];
                if (own <= 0 || rest <= 0) continue;
                float at = own / (own + rest) * steps;
                int step = Mathf.Min((int)at, steps - 1);
                float up = (own + rest) * (at - step), keep = own + rest - up;
                share[child] = 0;
                for (int b = from; b <= to; b++) share[b] *= step == 0 ? keep / rest : 0;
                if (step > 0) share[j.first + step - 1] = keep;
                share[step == steps - 1 ? child : j.first + step] = up;
            }
            var all = new List<(int, float)>();
            for (int b = 0; b < share.Length; b++) if (share[b] > 0) all.Add((b, share[b]));
            return all;
        }

        /// <summary>
        /// the two of the 18 bones a skin bone stands between and how far from the first (0) to the second (1): itself twice for
        /// one of the 18, the bone it hangs from twice for a cloth bone
        /// </summary>
        (B near, B far, float at) Between(Transform bone)
        {
            foreach (var j in joints)
            {
                int k = Array.IndexOf(j.between, bone);
                if (k >= 0) return (Parent[(int)j.bone].Value, j.bone, j.At(k));
            }
            int main;
            while ((main = Array.IndexOf(bones, bone)) < 0) bone = bone.parent;
            return ((B)main, (B)main, 0);
        }

        /// <summary>which of the 18 bones a skin bone counts as: the nearer of the two it stands between</summary>
        public B MainBone(Transform bone)
        {
            var (near, far, at) = Between(bone);
            return at < 0.5f ? near : far;
        }
    }
}
