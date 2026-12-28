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
        /// <summary>the leg bones, left then right (static, so a solve allocates nothing)</summary>
        public static readonly B[] UpLeg = { B.LeftUpLeg, B.RightUpLeg }, Leg = { B.LeftLeg, B.RightLeg }, Foot = { B.LeftFoot, B.RightFoot };

        /// <summary>
        /// Two-bone IK in world space. `upper` and `lower` hang along their local -y in the bind pose (the lengths are the
        /// children's offsets); the middle joint (knee, elbow) is placed toward `pole`. Returns the distance left between
        /// the end joint and the target (0 when reachable).
        /// </summary>
        public static float TwoBone(Transform upper, Transform lower, Transform end, Vector3 target, Vector3 pole) =>
            Solve(upper, lower, end, target, pole, 1);

        /// <summary>
        /// <see cref="TwoBone"/> for an arm: the elbow's point toward `pole`, the forearm folding toward the upper arm's front
        /// (local +z) as the pose's elbow does. A knee's front faces the joint and an elbow's faces away from it, so solving
        /// an arm as a leg turned both bones half round, the sleeve and glove twisted inside the joint
        /// </summary>
        public static float TwoBoneArm(Transform upper, Transform lower, Transform end, Vector3 target, Vector3 pole) =>
            Solve(upper, lower, end, target, pole, -1);

        /// <summary>how far a wrist bends any way (deg), its share of the forearm's turn, and the most the two turn</summary>
        const float WristBend = 65, WristShare = 0.4f, ArmTurn = 130;

        /// <summary>
        /// The hand at the end of a solved arm turned to `want`, as far as a wrist bends; a turn about the forearm's own length
        /// is mostly the forearm's (it is the two bones in it that turn a hand over), so the sleeve and the cuff share it.
        /// The joints stay where they were
        /// </summary>
        public static void TurnHand(Transform lower, Transform hand, Quaternion want)
        {
            var fore = lower.rotation;
            var q = Quaternion.Inverse(fore) * want;
            float twist = Twist(q);
            var swing = Quaternion.RotateTowards(Quaternion.identity, q * Quaternion.AngleAxis(-twist, Vector3.up), WristBend);
            twist = Mathf.Clamp(twist, -ArmTurn, ArmTurn);
            lower.rotation = fore * Quaternion.AngleAxis(twist * (1 - WristShare), Vector3.up);
            hand.rotation = fore * swing * Quaternion.AngleAxis(twist, Vector3.up);
        }

        /// <summary>the most a shoulder turns an arm about its own length before the sleeve wrings out of the armpit (deg)</summary>
        const float ShoulderTurn = 35;

        /// <summary>
        /// The upper arm turned back about its own length, by `w`, to within <see cref="ShoulderTurn"/> of how it hangs from its
        /// parent, the collar bone; the elbow takes the rest and the forearm stays
        /// </summary>
        public static void EaseShoulder(Transform upper, Transform lower, float w)
        {
            float twist = Twist(upper.localRotation), over = twist - Mathf.Clamp(twist, -ShoulderTurn, ShoulderTurn);
            var keep = lower.rotation;
            upper.localRotation *= Quaternion.AngleAxis(-over * w, Vector3.up);
            lower.rotation = keep;
        }

        /// <summary>a bone's turn from its parent with its twist about its own length held to `most` (deg) either way</summary>
        public static Quaternion HoldTwist(Quaternion q, float most)
        {
            float twist = Twist(q);
            return q * Quaternion.AngleAxis(Mathf.Clamp(twist, -most, most) - twist, Vector3.up);
        }

        /// <summary>a rotation's turn about the bone's own length, its y (deg, -180 to 180)</summary>
        static float Twist(Quaternion q) => Mathf.DeltaAngle(0, 2 * Mathf.Atan2(q.y, q.w) * Mathf.Rad2Deg);

        /// <summary>the solve; `facing` is +1 where the bone's front faces the middle joint (a knee), -1 away (an elbow)</summary>
        static float Solve(Transform upper, Transform lower, Transform end, Vector3 target, Vector3 pole, float facing)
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
            var front = facing * (p - y * Vector3.Dot(p, y)).normalized;
            upper.rotation = Quaternion.LookRotation(front, y);
            // lower: the same hinge, +y from the end up to the knee (TS's cross products change sign mirrored)
            var hinge = Vector3.Cross(y, front);
            var yl = (K - E).normalized;
            lower.rotation = Quaternion.LookRotation(Vector3.Cross(hinge, yl), yl);
            return Vector3.Distance(E, target);
        }

        /// <summary>how far a shin leans in a boot (deg): toward the toes, and to either side</summary>
        public readonly struct BootLimit
        {
            public readonly float forward, side;
            public BootLimit(float forward, float side) { this.forward = forward; this.side = side; }
        }

        /// <summary>
        /// Which way the knee goes off the line from the ankle to the hip for the shin to lean the way `pole` points from the
        /// `boot`, within its limit to the side and the knee in front; and how far the shin then leans toward the toes (deg).
        /// Taken from the boot and not off the line: with the hips low and back that line lies over, and the pole would turn round
        /// </summary>
        public static (Vector3 pole, float lean) OverBoot(RiderRig rig, Vector3 hip, Vector3 ankle, Quaternion boot, Vector3 pole,
            BootLimit limit)
        {
            float thigh = rig[B.LeftLeg].localPosition.magnitude, shin = rig[B.LeftFoot].localPosition.magnitude;
            var d = hip - ankle;
            float c = Mathf.Clamp(d.magnitude, Mathf.Abs(thigh - shin) + 0.02f, thigh + shin - 1e-4f);
            d = d.normalized;
            float cosA = Mathf.Clamp((shin * shin + c * c - thigh * thigh) / (2 * shin * c), -1, 1), sinA = Mathf.Sqrt(1 - cosA * cosA);
            Vector3 side = boot * Vector3.right, toe = boot * Vector3.forward;
            // the knee is on a circle round the line: `across` it points most to the boot's side, `front` most to its toes
            var across = side - d * Vector3.Dot(side, d);
            float width = across.magnitude;
            across /= width;
            var front = Vector3.Cross(d, across);
            if (Vector3.Dot(front, toe) < 0) front = -front;
            float turn = Mathf.Atan2(Vector3.Dot(pole, side), Vector3.Dot(pole, toe)) * Mathf.Rad2Deg;
            float want = Mathf.Sin(Mathf.Clamp(turn, -limit.side, limit.side) * Mathf.Deg2Rad);
            float x = Mathf.Clamp((want - cosA * Vector3.Dot(side, d)) / Mathf.Max(sinA * width, 1e-4f), -1, 1);
            var p = across * x + front * Mathf.Sqrt(1 - x * x);
            var leg = d * cosA + p * sinA;
            return (p, Mathf.Atan2(Vector3.Dot(leg, toe), Vector3.Dot(leg, boot * Vector3.up)) * Mathf.Rad2Deg);
        }

        /// <summary>
        /// Pin both boots to the binding anchors (<see cref="SolveLegs"/> on the anchors). `lPole` and `rPole` are the world
        /// directions the knees point; in a `boot` its shins stay within that. Returns the worst ankle-to-binding gap (m).
        /// </summary>
        public static float PinFeet(RiderRig rig, Vector3 lPole, Vector3 rPole, BootLimit? boot = null) =>
            SolveLegs(rig, rig.ankleL.position, rig.ankleR.position, rig.ankleL.rotation, rig.ankleR.rotation, lPole, rPole,
                limit: boot);

        /// <summary>
        /// Both ankles on world targets with the given boot orientations (the bindings, or a boot out on the snow skating):
        /// first the pelvis is nudged (fewest centimetres) until both are in reach, then each leg is solved and the foot takes
        /// its orientation. The pelvis moves at most `maxNudge` m in all (walking: a foot left out of reach is a gap, not a
        /// collapse). Returns the worst ankle-to-target gap (m).
        /// </summary>
        public static float SolveLegs(RiderRig rig, Vector3 lAnkle, Vector3 rAnkle, Quaternion lQ, Quaternion rQ,
            Vector3 lPole, Vector3 rPole, float maxNudge = float.PositiveInfinity, BootLimit? limit = null)
        {
            float reach = rig[B.LeftLeg].localPosition.magnitude + rig[B.LeftFoot].localPosition.magnitude;
            float cMax = reach * 0.985f, cMin = 0.3f;
            var hips = rig[B.Hips];
            float nudged = 0;
            for (int it = 0; it < 6; it++)
            {
                float worst = 0;
                var best = Vector3.zero;
                for (int s = 0; s < 2; s++)
                {
                    var D = (s == 0 ? lAnkle : rAnkle) - rig[UpLeg[s]].position;
                    float dist = D.magnitude;
                    float over = dist > cMax ? dist - cMax : dist < cMin ? dist - cMin : 0; // > 0 move toward, < 0 away
                    if (Mathf.Abs(over) > Mathf.Abs(worst)) { worst = over; best = D.normalized * over; }
                }
                if (Mathf.Abs(worst) < 1e-4f || nudged >= maxNudge) break;
                float len = best.magnitude;
                if (nudged + len > maxNudge) best *= (maxNudge - nudged) / len;
                nudged += best.magnitude;
                hips.position += best;
            }
            float gap = 0;
            for (int s = 0; s < 2; s++)
            {
                Vector3 ankle = s == 0 ? lAnkle : rAnkle, pole = s == 0 ? lPole : rPole;
                var boot = s == 0 ? lQ : rQ;
                if (limit is BootLimit most) pole = OverBoot(rig, rig[UpLeg[s]].position, ankle, boot, pole, most).pole;
                gap = Mathf.Max(gap, TwoBone(rig[UpLeg[s]], rig[Leg[s]], rig[Foot[s]], ankle, pole));
                rig[Foot[s]].rotation = boot;
            }
            return gap;
        }
    }
}
