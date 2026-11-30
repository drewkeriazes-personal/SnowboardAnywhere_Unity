using UnityEngine;
using B = SnowboardAnywhere.Game.RiderBody.RiderRig.B;

namespace SnowboardAnywhere.Game.RiderBody
{
    /// <summary>
    /// TS RiderRig.ts IK, a direct port: analytic two-bone IK and the boots pinned to the bindings with the pelvis nudged
    /// into reach. Kept as code rather than Animation Rigging constraints because the riding pass re-runs it inside a
    /// loop (raise the hips, solve again) until the knees and the seat clear the snow and the deck.
    /// </summary>
    public static class RiderIK
    {
        /// <summary>
        /// Two-bone IK in world space. `upper` and `lower` hang along their local -y in the bind pose (the lengths are the
        /// children's offsets); the middle joint (knee, elbow) is placed toward `pole`. Returns the distance left between
        /// the end joint and the target (0 when reachable).
        /// </summary>
        public static float TwoBone(Transform upper, Transform lower, Transform end, Vector3 target, Vector3 pole)
        {
            float a = lower.localPosition.magnitude, b = end.localPosition.magnitude;
            var H = upper.position;
            var d = target - H;
            float dist = d.magnitude;
            float c = Mathf.Clamp(dist, Mathf.Abs(a - b) + 0.02f, a + b - 1e-4f);
            var dn = dist > 1e-6f ? d / dist : Vector3.down;
            float cosA = Mathf.Clamp((a * a + c * c - b * b) / (2 * a * c), -1, 1), sinA = Mathf.Sqrt(1 - cosA * cosA);
            var p = pole - dn * Vector3.Dot(pole, dn);
            if (p.sqrMagnitude < 1e-8f) p = Vector3.right - dn * dn.x;
            p.Normalize();
            var K = H + dn * (a * cosA) + p * (a * sinA);
            var E = H + dn * c;
            // upper: +y from the knee up to the hip, its front (three.js -z, Unity +z) toward the pole
            var y = (H - K).normalized;
            var front = (p - y * Vector3.Dot(p, y)).normalized;
            upper.rotation = Quaternion.LookRotation(front, y);
            // lower: the same hinge, +y from the end up to the knee (TS's cross products change sign mirrored)
            var hinge = Vector3.Cross(y, front);
            var yl = (K - E).normalized;
            lower.rotation = Quaternion.LookRotation(Vector3.Cross(hinge, yl), yl);
            return Vector3.Distance(E, target);
        }

        /// <summary>
        /// Pin both boots to the binding anchors: first the pelvis is nudged (fewest centimetres) until both ankles are in
        /// reach, then each leg is solved and the foot takes the binding's orientation. `lPole` and `rPole` are the world
        /// directions the knees point. Returns the worst ankle-to-binding gap (m).
        /// </summary>
        public static float PinFeet(RiderRig rig, Vector3 lPole, Vector3 rPole)
        {
            Vector3 lAnkle = rig.ankleL.position, rAnkle = rig.ankleR.position;
            Quaternion lQ = rig.ankleL.rotation, rQ = rig.ankleR.rotation;
            var legs = new[]
            {
                (up: rig[B.LeftUpLeg], lo: rig[B.LeftLeg], foot: rig[B.LeftFoot], target: lAnkle, q: lQ, pole: lPole),
                (up: rig[B.RightUpLeg], lo: rig[B.RightLeg], foot: rig[B.RightFoot], target: rAnkle, q: rQ, pole: rPole),
            };
            float reach = rig[B.LeftLeg].localPosition.magnitude + rig[B.LeftFoot].localPosition.magnitude;
            float cMax = reach * 0.985f, cMin = 0.3f;
            var hips = rig[B.Hips];
            for (int it = 0; it < 6; it++)
            {
                float worst = 0;
                var best = Vector3.zero;
                foreach (var l in legs)
                {
                    var D = l.target - l.up.position;
                    float dist = D.magnitude;
                    float over = dist > cMax ? dist - cMax : dist < cMin ? dist - cMin : 0; // > 0 move toward, < 0 away
                    if (Mathf.Abs(over) > Mathf.Abs(worst)) { worst = over; best = D.normalized * over; }
                }
                if (Mathf.Abs(worst) < 1e-4f) break;
                hips.position += best;
            }
            float gap = 0;
            foreach (var l in legs)
            {
                gap = Mathf.Max(gap, TwoBone(l.up, l.lo, l.foot, l.target, l.pole));
                l.foot.rotation = l.q;
            }
            return gap;
        }
    }
}
