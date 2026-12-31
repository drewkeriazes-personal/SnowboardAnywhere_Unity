using UnityEngine;
using static SnowboardAnywhere.Game.RiderBody.RigMath;
using B = SnowboardAnywhere.Game.RiderBody.RiderRig.B;
using SimRider = SnowboardAnywhere.Sim.Rider;

namespace SnowboardAnywhere.Game.RiderBody
{
    /// <summary>
    /// How a snowboarder gets low. A boot and its highback let the shin lean only so far, so past that the knees stay put and he
    /// sits: the hips go back over the heel edge and the back folds forward over the board to balance them. With the hips held
    /// over the feet instead, a deep pose knelt, the shins flat on the deck under upright boots. The pose says how low he wants
    /// to be; where even the hips' whole way back cannot reach that, he stands as much taller as the boots ask.
    /// </summary>
    public sealed partial class RiderView
    {
        /// <summary>
        /// The most a shin leans in its boot: over 152 jump landings by 16 snowboarders the back ankle bent 29
        /// (SD 5) at most, "close to physical ROM limits" (McAlpine et al., Biomechanical analyses of snowboard jump landings,
        /// ISBS 2012): that and one SD toward the toes. To the side the same study has 31 (SD 6), a landing's worst; less here, so
        /// the knees stay over the toes and do not splay (taste value)
        /// </summary>
        public static readonly RiderIK.BootLimit Boot = new RiderIK.BootLimit(34, 20);
        /// <summary>the most the hips go back (the thighs level, the seat behind the heels) and up (more than any pose needs) (m)</summary>
        const float SitBack = 0.26f, RiseMost = 0.4f;
        /// <summary>
        /// the least the pelvis sits over the deck (m): thighs folded down onto the calves, and laid over in a carve, where he
        /// stands on his legs
        /// </summary>
        const float SeatLeast = 0.38f, SeatCarving = 0.6f;
        /// <summary>
        /// folding brings his weight to this far behind the board's middle (m), whose edges are at 0.125; laid over on his heels it
        /// is out toward that edge
        /// </summary>
        const float WeightOff = 0.04f, WeightOnHeels = 0.12f;
        /// <summary>the most a fold bends the back from upright (deg), and the pelvis's part of it (the head stays up)</summary>
        const float BackMost = 68, PelvisShare = 0.55f;

        /// <summary>
        /// a segment from one joint to another: where its middle is on the way and its share of his mass (Winter, Biomechanics and
        /// Motor Control of Human Movement, table 4.1). The first <see cref="Folded"/> go with the back
        /// </summary>
        static readonly (B from, B to, float at, float mass)[] Segments =
        {
            (B.Hips, B.Neck, 0.5f, 0.497f), (B.Neck, B.Head, 1, 0.081f),
            (B.LeftArm, B.LeftForeArm, 0.436f, 0.028f), (B.RightArm, B.RightForeArm, 0.436f, 0.028f),
            (B.LeftForeArm, B.LeftHand, 0.682f, 0.022f), (B.RightForeArm, B.RightHand, 0.682f, 0.022f),
            (B.LeftUpLeg, B.LeftLeg, 0.433f, 0.1f), (B.RightUpLeg, B.RightLeg, 0.433f, 0.1f),
            (B.LeftLeg, B.LeftFoot, 0.433f, 0.061f), (B.RightLeg, B.RightFoot, 0.433f, 0.061f), // with the foot
        };
        const int Folded = 6;

        /// <summary>the middle of his segments' mass from the `first` to before the `end` (world), and that mass's share of his</summary>
        (Vector3 at, float mass) Weight(int first, int end)
        {
            var sum = Vector3.zero;
            float mass = 0;
            for (int i = first; i < end; i++)
            {
                var (from, to, at, m) = Segments[i];
                sum += m * Vector3.Lerp(Rig[from].position, Rig[to].position, at);
                mass += m;
            }
            return (sum / mass, mass);
        }

        /// <summary>
        /// the hips' move and the fold follow the boots this far behind (s): the board rolls off his edge in a frame or two when
        /// a brake or a turn is let go, and he cannot
        /// </summary>
        const float StanceLag = 0.05f;
        readonly Follow sitF = new Follow(), riseF = new Follow(), foldF = new Follow();
        bool stanceFresh = true;

        /// <summary>the lift that keeps the legs off the snow and the deck comes at once and settles back at this rate (1/s)</summary>
        const float LiftSettle = 12;
        float held;

        /// <summary>where the pose has the hips: across and along the board, the knees' give, a squat's sit back (m)</summary>
        struct HipsAt
        {
            public float x, z, knees;
            public Vector3 back;
        }

        /// <summary>
        /// The hips placed and the boots pinned to the bindings, raised until the knees and the seat clear the snow and the legs
        /// the deck. `press`: a rail press may move them. `sits`: over his boots (<see cref="SitOverBoots"/>); not, straight over
        /// his feet as the pose alone has him
        /// </summary>
        void PlaceLegs(SimRider r, Pose p, HipsAt at, Vector3 leftPole, Vector3 rightPole, bool nearSnow, bool deckCheck,
            bool press, bool sits, float dt)
        {
            float posed = p.hipsY, need = 0;
            void Place(float lift, bool first)
            {
                p.hipsY = posed + lift;
                ApplyFK(p, at.x, at.z, first ? at.knees : 0);
                Rig[B.Hips].localPosition += at.back;
                if (press) PressLegs(r);
                if (sits)
                {
                    if (first) SitOverBoots(nearSnow, leftPole, rightPole, dt);
                    Sit();
                }
                FootGap = FeetOnGear(leftPole, rightPole, sits);
            }
            Place(0, true);
            for (int it = 0; it < 4 && (nearSnow || deckCheck); it++)
            {
                // a knee sits about halfway between the hips and the boot, so it rises about half as far
                float snow = nearSnow ? SnowDeficit() / Mathf.Max(0.4f, Mathf.Cos(LeanAngle)) : 0;
                float lift = Mathf.Max(snow, deckCheck ? DeckDeficit() : 0);
                if (lift < 0.003f) break;
                Place(need += lift, false);
            }
            if (sits)
            {
                held = Mathf.Max(need, held * (1 - Ease(LiftSettle, dt)));
                if (held > need + 0.001f) Place(held, false);
            }
            if (sits && FoldOverBoard(dt)) FootGap = FeetOnGear(leftPole, rightPole, true);
            p.hipsY = posed;
        }

        /// <summary>
        /// where the hips go: back, and up where that is not enough, until both shins can stand in their boots; after FK, before
        /// the feet are pinned. On a heelside lean back is also down, so no further than the seat clears the snow
        /// </summary>
        void SitOverBoots(bool nearSnow, Vector3 leftPole, Vector3 rightPole, float dt)
        {
            Vector3 up = Rig.board.up, back = -Rig.board.right; // the boots' frame: a fast edge change rolls it well off the body's
            float down = nearSnow ? -Vector3.Dot(back, Group.up) : 0, lift = Vector3.Dot(up, Group.up);
            float room = down > 0.01f ? SnowHeight(B.Hips) - CLEAR_HIP : 0;
            float Most(float rise) => down > 0.01f ? Mathf.Clamp((room + rise * lift) / down, 0, SitBack) : SitBack;
            // a board rolled away from him brings its deck up beside hips this low, and the legs would go round its edge
            float least = Mathf.Lerp(SeatLeast, SeatCarving, Smooth(DEEP_FROM, LEAN_MAX, Mathf.Abs(LeanAngle)));
            float rise = Mathf.Max(0, least - Rig.board.InverseTransformPoint(Rig[B.Hips].position).y), sit = 0;
            if (!InBoots(up * rise + back * Most(rise), leftPole, rightPole))
            {
                float low = rise;
                rise += RiseMost;
                for (int i = 0; i < 10; i++)
                {
                    float mid = (low + rise) / 2;
                    if (InBoots(up * mid + back * Most(mid), leftPole, rightPole)) rise = mid; else low = mid;
                }
            }
            if (!InBoots(up * rise, leftPole, rightPole))
            {
                float low = 0;
                sit = Most(rise);
                for (int i = 0; i < 10; i++)
                {
                    float mid = (low + sit) / 2;
                    if (InBoots(up * rise + back * mid, leftPole, rightPole)) sit = mid; else low = mid;
                }
            }
            var by = Lean.InverseTransformDirection(up * rise + back * sit);
            if (stanceFresh) { sitF.Snap(by.x); riseF.Snap(by.y); }
            else { sitF.To(by.x, StanceLag, dt); riseF.To(by.y, StanceLag, dt); }
        }

        /// <summary>the hips moved to where <see cref="SitOverBoots"/> has them</summary>
        void Sit() => Rig[B.Hips].position += Lean.TransformDirection(new Vector3(sitF.x, riseF.x, 0));

        /// <summary>a new rig, or one back from a crash, starts where the boots have it</summary>
        void ResetStance() { stanceFresh = true; held = 0; }

        /// <summary>whether both shins can stand in their boots with the hips moved by `by`</summary>
        bool InBoots(Vector3 by, Vector3 leftPole, Vector3 rightPole)
        {
            for (int s = 0; s < 2; s++)
            {
                if (s == _freeFoot) continue; // out of its binding it leans as it likes
                var anchor = s == 0 ? Rig.ankleL : Rig.ankleR;
                var hip = Rig[RiderIK.UpLeg[s]].position + by;
                if (RiderIK.OverBoot(Rig, hip, anchor.position, anchor.rotation, s == 0 ? leftPole : rightPole, Boot).lean > Boot.forward)
                    return false;
            }
            return true;
        }

        /// <summary>
        /// The back folded forward about the hip joints until his weight is over the board again, the head kept up. After the feet
        /// are pinned; the legs stay where they are. True when it moved anything
        /// </summary>
        bool FoldOverBoard(float dt)
        {
            Vector3 toe = Lean.right, up = Lean.up, along = Lean.forward;
            float off = Vector3.Dot(Weight(0, Segments.Length).at - Rig.board.position, toe);
            float back = Mathf.Lerp(WeightOff, WeightOnHeels, Smooth(0, DEEP_FROM, -LeanAngle));
            Transform hips = Rig[B.Hips], left = Rig[B.LeftUpLeg], right = Rig[B.RightUpLeg];
            var pivot = (left.position + right.position) / 2;
            var (at, mass) = Weight(0, Folded);
            var arm = at - pivot;
            float x = Vector3.Dot(arm, toe), y = Vector3.Dot(arm, up), reach = Mathf.Sqrt(x * x + y * y);
            float to = Mathf.Asin(Mathf.Clamp((x + Mathf.Max(0, -back - off) / mass) / reach, -1, 1)) - Mathf.Atan2(x, y);
            var spine = Rig[B.Neck].position - hips.position;
            float leans = Mathf.Atan2(Vector3.Dot(spine, toe), Vector3.Dot(spine, up)) * Mathf.Rad2Deg;
            // laid over on his toes he drives the hips in and keeps the chest up; folded there, the pelvis lies along the turn's
            // load and the jacket's hem hangs dead
            float chestUp = Smooth(0, DEEP_FROM, LeanAngle);
            // swaying over he is not in balance yet: his chest is back already, and he folds as he settles
            float fold = Mathf.Clamp(to * Mathf.Rad2Deg, 0, Mathf.Max(0, BackMost - leans)) * (1 - chestUp) * (1 - Sway.Behind);
            if (stanceFresh) foldF.Snap(fold); else foldF.To(fold, StanceLag, dt);
            stanceFresh = false;
            fold = foldF.x;
            if (fold < 0.01f) return false;
            var arms = (Rig[ARM[0]].rotation, Rig[ARM[1]].rotation);
            var hands = (Rig[HAND[0]].position, Rig[HAND[1]].position);
            Quaternion l = left.rotation, r = right.rotation, head = Rig[B.Head].rotation, neck = Rig[B.Neck].rotation;
            Quaternion Turn(float deg) => Quaternion.AngleAxis(-deg, along);
            var pelvis = Turn(fold * PelvisShare);
            hips.position = pivot + pelvis * (hips.position - pivot);
            hips.rotation = pelvis * hips.rotation;
            left.rotation = l; right.rotation = r;
            Rig[B.Spine].rotation = Turn(fold * (1 - PelvisShare)) * Rig[B.Spine].rotation;
            Rig[B.Neck].rotation = Turn(fold / 2) * neck;
            Rig[B.Head].rotation = head;
            HoldArm(0, arms.Item1, hands.Item1);
            HoldArm(1, arms.Item2, hands.Item2);
            return true;
        }

        /// <summary>
        /// an arm after the fold: it points where it did, not tipped with his back, and one raised to balance has its hand as high
        /// </summary>
        void HoldArm(int a, Quaternion was, Vector3 hand)
        {
            var arm = Rig[ARM[a]];
            arm.rotation = was;
            Rig.CarryShoulder(a);
            var to = Rig[HAND[a]].position - arm.position;
            float dropped = Vector3.Dot(hand - Rig[HAND[a]].position, Lean.up) * Mathf.Clamp01(armUp[a].x);
            arm.rotation = Quaternion.FromToRotation(to, to + Lean.up * Mathf.Max(0, dropped)) * was;
            Rig.CarryShoulder(a);
        }
    }
}
