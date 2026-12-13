using System;
using SnowboardAnywhere.Game.World;
using UnityEngine;
using static SnowboardAnywhere.Game.RiderBody.RigMath;
using B = SnowboardAnywhere.Game.RiderBody.RiderRig.B;
using SimRider = SnowboardAnywhere.Sim.Rider;

namespace SnowboardAnywhere.Game.RiderBody
{
    /// <summary>
    /// FEAT-046 (U-62): the crash ragdoll on the rig (TS world/Ragdoll.ts start and apply, and RiderView's crash branch).
    /// Started from the rig's pose on the first crashed frame, with the sim's velocity and the way the crash falls; then
    /// every frame the particles (RagdollBody) are stepped toward the sim's slide with the sim's snow friction, each bone
    /// is turned to point along its particles (parents first) with the pelvis on its particle, and the board hangs from
    /// the front foot (each ski from its own boot). When the sim is up again the last ragdoll pose is eased back into the
    /// animated one over RECOVER s. The slide itself is the sim's (Crash.cs); this only draws the body on it.
    /// </summary>
    public sealed class RiderRagdoll
    {
        /// <summary>blend from the last ragdoll pose back to the animated pose (s)</summary>
        public const float RECOVER = 0.4f;
        /// <summary>bones turned to point at a child particle, and the particle pair their side axis lines up with (-1 for none)</summary>
        static readonly (B bone, int child, int side0, int side1)[] Aim =
        {
            (B.Hips, (int)B.Spine, (int)B.LeftUpLeg, (int)B.RightUpLeg),
            (B.Spine, (int)B.Spine1, -1, -1), (B.Spine1, (int)B.Spine2, -1, -1),
            (B.Spine2, (int)B.Neck, (int)B.LeftArm, (int)B.RightArm),
            (B.Neck, (int)B.Head, -1, -1), (B.Head, RagdollBody.HEAD_TOP, -1, -1),
            (B.LeftArm, (int)B.LeftForeArm, -1, -1), (B.LeftForeArm, (int)B.LeftHand, -1, -1),
            (B.RightArm, (int)B.RightForeArm, -1, -1), (B.RightForeArm, (int)B.RightHand, -1, -1),
            (B.LeftUpLeg, (int)B.LeftLeg, -1, -1), (B.LeftLeg, (int)B.LeftFoot, -1, -1),
            (B.RightUpLeg, (int)B.RightLeg, -1, -1), (B.RightLeg, (int)B.RightFoot, -1, -1),
        };

        public readonly RagdollBody body = new RagdollBody();
        /// <summary>TS Math.random for the tumble; a still or a check pins it</summary>
        public Func<double> random = new System.Random().NextDouble;
        readonly double[] joints = new double[RagdollBody.N * 3];
        readonly Vector3[] p = new Vector3[RagdollBody.N];
        /// <summary>each aimed bone's direction to its child particle in the bone's own frame, at the start</summary>
        readonly Vector3[] bindDir = new Vector3[Aim.Length];
        readonly Quaternion[] recoverQ = new Quaternion[18];
        Vector3 recoverHips;
        /// <summary>s left of the blend back to the animated pose</summary>
        public float recoverT;

        public bool active => body.active;

        /// <summary>Unity world point to the particles' frame (three.js, pack metres)</summary>
        static void ToBody(Vector3 u, double[] o, int i)
        {
            var (x, y, z) = WorldFrame.ToPack(u);
            o[3 * i] = x; o[3 * i + 1] = z; o[3 * i + 2] = -y;
        }

        /// <summary>FEAT-046: start from the rig's current pose, moving with the sim, falling the way the sim's crash falls</summary>
        public void Start(RiderRig rig, SimRider r)
        {
            for (int i = 0; i < 18; i++) ToBody(rig.bones[i].position, joints, i);
            ToBody(rig[B.Head].TransformPoint(V(0, 0.2f, 0)), joints, RagdollBody.HEAD_TOP);
            // FEAT-140: a press slam falls over its loaded end; FEAT-148: a washout to the inside of the turn (three.js x, z)
            double h = r.Heading, fx = 0, fz = 0;
            if (r.CrashFall != 0) { fx = Math.Sin(h) * r.CrashFall; fz = -Math.Cos(h) * r.CrashFall; }
            else if (r.CrashSide != 0) { fx = Math.Cos(h) * r.CrashSide; fz = Math.Sin(h) * r.CrashSide; }
            body.Start(joints, r.Vx, r.Vz, -r.Vy, fx, fz, random, r.Pack, r.Collider);
            Particles();
            for (int a = 0; a < Aim.Length; a++)
            {
                var (bone, child, _, _) = Aim[a];
                var b = rig[bone];
                bindDir[a] = Quaternion.Inverse(b.rotation) * (p[child] - p[(int)bone]).normalized;
            }
            recoverT = 0;
        }

        void Particles()
        {
            for (int i = 0; i < RagdollBody.N; i++) p[i] = WorldFrame.ToUnity(body.px[i], -body.pz[i], body.py[i]);
        }

        /// <summary>
        /// one crashed frame: step toward the sim's slide, turn the bones onto the particles, hang the gear from the
        /// feet
        /// </summary>
        public void Update(RiderRig rig, SimRider r, float dt)
        {
            body.Step(dt, r.X, r.Z, -r.Y, r.CrashMu); // FEAT-288: the sim's snow friction
            Particles();
            rig[B.Hips].position = p[(int)B.Hips];
            for (int a = 0; a < Aim.Length; a++)
            {
                var (bone, child, s0, s1) = Aim[a];
                var b = rig[bone];
                var want = (p[child] - p[(int)bone]).normalized;
                // swing: the shortest turn from where the bone points to where its particle is
                var cur = Quaternion.FromToRotation(b.rotation * bindDir[a], want) * b.rotation;
                if (s0 >= 0)
                {
                    // twist about the bone so its sideways axis lines up with the hip (or shoulder) line
                    var sx = cur * Vector3.right;
                    var t = p[s1] - p[s0];
                    t -= want * Vector3.Dot(t, want);
                    sx -= want * Vector3.Dot(sx, want);
                    if (t.sqrMagnitude > 1e-6f && sx.sqrMagnitude > 1e-6f) cur = Quaternion.FromToRotation(sx, t) * cur;
                }
                b.rotation = cur;
            }
            HangBoard(rig);
        }

        /// <summary>
        /// the gear stays strapped on: each carrier placed so the ankle anchor on it is on its foot, the board from the front
        /// (left) foot, each ski from its own boot (TS hangCarriersFromFeet)
        /// </summary>
        static void HangBoard(RiderRig rig)
        {
            for (int s = 0; s < 2; s++)
            {
                int ci = rig.CarrierOf(s);
                if (s == 1 && ci == rig.CarrierOf(0)) break; // one board under both feet
                Transform carrier = rig.carriers[ci], anchor = s == 0 ? rig.ankleL : rig.ankleR, foot = rig[RiderIK.Foot[s]];
                var relQ = Quaternion.Inverse(carrier.rotation) * anchor.rotation;
                var relP = carrier.InverseTransformPoint(anchor.position);
                carrier.rotation = foot.rotation * Quaternion.Inverse(relQ);
                carrier.position = foot.position - carrier.rotation * relP;
            }
        }

        /// <summary>the sim is up: let go, keep the last pose to ease out of, and put the board (or skis) back under the bindings</summary>
        public void Stop(RiderRig rig)
        {
            body.Stop();
            for (int i = 0; i < 18; i++) recoverQ[i] = rig.bones[i].localRotation;
            recoverHips = rig[B.Hips].localPosition;
            recoverT = RECOVER;
            rig.RestCarriers();
        }

        /// <summary>FEAT-046: after the animated pose, ease from the last ragdoll pose into it</summary>
        public void Recover(RiderRig rig, float dt)
        {
            if (recoverT <= 0) return;
            recoverT = Mathf.Max(0, recoverT - dt);
            float k = 1 - recoverT / RECOVER, e = k * k * (3 - 2 * k);
            for (int i = 0; i < 18; i++) rig.bones[i].localRotation = Quaternion.Slerp(recoverQ[i], rig.bones[i].localRotation, e);
            rig[B.Hips].localPosition = Vector3.Lerp(recoverHips, rig[B.Hips].localPosition, e);
        }

        /// <summary>drop the crash and the blend (a restart or a new rig)</summary>
        public void Reset()
        {
            body.Stop();
            recoverT = 0;
        }
    }
}
