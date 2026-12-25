using UnityEngine;
using static SnowboardAnywhere.Game.RiderBody.RigMath;
using B = SnowboardAnywhere.Game.RiderBody.RiderRig.B;
using SimRider = SnowboardAnywhere.Sim.Rider;

namespace SnowboardAnywhere.Game.RiderBody
{
    /// <summary>
    /// The snowboarder's arms: carried by the situation (ArmCarriage: the T flat out, low at the sides cruising, hands
    /// behind the back on a calm glide or a straight tuck), each arm eased there on its own timing, and raised toward the
    /// pose table's arms by what calls for balance, again each arm on its own lag and reach. Unity's own (Drew, Dec 15:
    /// "always arms out balance looks kind of silly"; Dec 19: arms "like a flapping bird"); TS holds the table's arms out.
    /// The skier keeps the table's.
    /// </summary>
    public sealed partial class RiderView
    {
        /// <summary>
        /// each carriage's left shoulder (rad, three.js frame as Poses; the right mirrors y and z) and elbow (deg), in
        /// Carriage order. Back starts from Low's: the hand's way behind the back is solved after FK (BackHands), since
        /// joint angles alone turned the upper arm in 88 degrees on its one bone, tearing the shoulder, and put the forearm
        /// through the jacket's side
        /// </summary>
        static readonly Vector3[] CARRY_L = { new Vector3(5, 0, -12) * D2R, new Vector3(5, 0, -12) * D2R, new Vector3(8, 0, -80) * D2R };
        static readonly float[] CARRY_ELBOW = { 20, 20, 15 };
        /// <summary>
        /// behind the back, in the lower back bone's frame (m, Unity's: +z the front, x toward the arm's own side): the
        /// wrist on the small of the back, BACK_HAND.x off the middle so the two hands meet there, the fist clear of the
        /// jacket (0.166 m behind the spine at the bone, tools/rider_model/garments.py JACKET_KEYS, plus a fist); a one-handed
        /// glide's hand on its own side. The elbow points out its own side more than back: a hand crossing the middle, or
        /// an elbow aimed back, drew the arm nearly straight and the elbow into the jacket's side
        /// </summary>
        static readonly Vector3 BACK_HAND = new Vector3(0.02f, 0.12f, -0.23f), BACK_POLE = new Vector3(1, -0.2f, -0.2f);
        const float BACK_ONE_X = 0.07f;
        /// <summary>
        /// the ways a tuck holds its arms (ArmCarriage.TuckStyle): left and right shoulder (deg, three.js frame as Poses) and
        /// elbows. 0 is the pose table's fists forward; then hands low by the knees; a racer's arms along the sides to the
        /// hips (near hanging in the forward-pitched chest's frame); and one fist forward with the other hand low. Taste calls
        /// </summary>
        static readonly (Vector3 l, Vector3 r, float le, float re)[] TUCK_ARMS =
        {
            (Vector3.zero, Vector3.zero, 0, 0),
            (new Vector3(30, 0, -15), new Vector3(30, 0, 15), 30, 30),
            (new Vector3(-5, 0, -22), new Vector3(-5, 0, 22), 10, 10),
            (new Vector3(60, 0, -20), new Vector3(25, 0, 15), 90, 35),
        };
        /// <summary>the lag (s) the tuck's own arms come in and go on</summary>
        const float TUCK_ARMS_LAG = 0.15f;

        /// <summary>a hand on its way behind the back keeps this far round the spine (m): the jacket's half size plus a fist</summary>
        const float BODY_HALF_W = 0.25f + 0.05f, BODY_HALF_D = 0.17f + 0.05f;
        /// <summary>an elbow keeps at least this far out on that section (the sleeve round the joint is about 7 cm)</summary>
        const float ELBOW_OUT = 1;
        /// <summary>the least elbow bend (deg) with the hands behind the back: taste call, the relaxed clasp in the references</summary>
        const float ELBOW_BENT = 70;
        /// <summary>
        /// the raise's critically damped lag (s) up, back down, and up for a grab, before each arm's draw scales it; a step
        /// settles in about 2.4 lags, so the arms come up in about 0.5 s and down in about 1.1 s. Taste values
        /// </summary>
        const float ARMS_RISE = 0.22f, ARMS_FALL = 0.45f, ARMS_GRAB = 0.06f;
        /// <summary>
        /// the raise's damping ratio on the way up, a little overshoot (4.6 %) and settle so a raise reads as a reaction, and
        /// its lag over ARMS_RISE's, so it crosses half way at the same 0.18 s as the critically damped raise did
        /// </summary>
        const float ARMS_RISE_ZETA = 0.7f, ARMS_RISE_BOUNCY = 1 / 0.851f;
        /// <summary>how fast (1/s) an arm takes up its drawn few degrees off the plan</summary>
        const float SHAPE_RATE = 4;

        readonly ArmCarriage carriage = new ArmCarriage();
        /// <summary>how far the drawn pose's arms are this tuck's own (0 to 1)</summary>
        readonly Follow tuckArms = new Follow();
        readonly Follow[] armUp = { new Follow(), new Follow() };
        /// <summary>each arm's weight on each carriage; an arm's three follow one lag from a sum of 1, so they keep summing to 1</summary>
        readonly Follow[][] carry = { CarryLow(), CarryLow() };
        /// <summary>each arm's eased draw: shoulder swing and spread, elbow (deg)</summary>
        readonly Vector3[] shape = new Vector3[2];
        float armsPrevSpeed = -1;
        bool armsWasOnGround = true;

        /// <summary>how far the arms are raised from their carriage toward the pose's: 0 carried, 1 the pose's (both arms' mean)</summary>
        public float ArmsUp => (armUp[0].x + armUp[1].x) / 2;

        /// <summary>the carriage chosen now</summary>
        public Carriage ArmsCarriage => carriage.Rest;

        /// <summary>how far this arm is raised toward the pose's (ArmCarriage.Left or Right)</summary>
        public float ArmUpOf(int arm) => armUp[arm].x;

        /// <summary>the carriage this arm is heading for (ArmCarriage.Left or Right)</summary>
        public Carriage ArmCarriageOf(int arm) => carriage.For(arm);

        static Follow[] CarryLow() => new[] { new Follow { x = 1 }, new Follow(), new Follow() };

        void ResetArms()
        {
            carriage.Reset();
            tuckArms.Snap(0);
            SettleArms(0);
            armsPrevSpeed = -1;
            armsWasOnGround = true;
        }

        /// <summary>both arms in Low at once, raised to `up`</summary>
        void SettleArms(float up)
        {
            for (int a = 0; a < 2; a++)
            {
                armUp[a].Snap(up);
                for (int c = 0; c < 3; c++) carry[a][c].Snap(c == (int)Carriage.Low ? 1 : 0);
                shape[a] = Vector3.zero;
            }
        }

        /// <summary>
        /// blend the drawn pose's arms between each arm's carriage and its own by that arm's eased raise (an offset Settle
        /// takes back off, so the pose blend stays exact at any frame rate); off the snowboard's ride, its own
        /// </summary>
        void RestArms(Pose t, SimRider r, float dt, bool free, bool tuck, bool grab)
        {
            float speed = (float)r.Speed;
            float acc = armsPrevSpeed >= 0 && dt > 0 ? Mathf.Abs(speed - armsPrevSpeed) / dt : 0;
            armsPrevSpeed = speed;
            if (!Board) return;
            if (!free)
            {
                // seated, or the crash pose: the table's arms; they settle to the sides from there after
                carriage.Settle();
                SettleArms(1);
            }
            else
            {
                var load = Load(r, acc);
                StepArms(r, dt, speed, (float)ArmCarriage.Demand(load), (float)ArmCarriage.EdgeOf(load), tuck, grab);
                TuckArms(t, tuck, dt);
            }
            CarryArm(0, ref t.lShoulder, ref t.lElbow);
            CarryArm(1, ref t.rShoulder, ref t.rElbow);
        }

        /// <summary>the drawn pose's arms toward this tuck's own way (style 0 keeps the table's)</summary>
        void TuckArms(Pose t, bool tuck, float dt)
        {
            tuckArms.Spring(tuck ? 1 : 0, TUCK_ARMS_LAG, dt);
            var s = TUCK_ARMS[carriage.TuckStyle];
            float k = carriage.TuckStyle == 0 ? 0 : Mathf.Clamp01(tuckArms.x);
            if (k <= 0) return;
            t.lShoulder = Vector3.Lerp(t.lShoulder, s.l * D2R, k);
            t.rShoulder = Vector3.Lerp(t.rShoulder, s.r * D2R, k);
            t.lElbow += (s.le - t.lElbow) * k;
            t.rElbow += (s.re - t.rElbow) * k;
        }

        /// <summary>the carriage's choice, then each arm's raise, move and shape on its own draw</summary>
        void StepArms(SimRider r, float dt, float speed, float demand, float edge, bool tuck, bool grab)
        {
            carriage.Step(r.X, r.Y, speed, demand, ArmsUp, r.OnGround, tuck, dt);
            bool landed = r.OnGround && !armsWasOnGround;
            armsWasOnGround = r.OnGround;
            for (int a = 0; a < 2; a++)
            {
                var d = carriage.Draw(a);
                float need = (float)carriage.Need(a, demand, tuck, edge);
                if (landed) armUp[a].v += (float)carriage.LandingKick(a, ShockWeight(r.LandingShock));
                if (grab && !r.OnGround) armUp[a].Spring(need, ARMS_GRAB, dt);
                else if (need > armUp[a].x)
                    armUp[a].Bouncy(need, ARMS_RISE * ARMS_RISE_BOUNCY * (float)d.RiseScale, ARMS_RISE_ZETA, dt);
                else armUp[a].Spring(need, ARMS_FALL * (float)d.RiseScale, dt);
                var heading = carriage.For(a);
                for (int c = 0; c < 3; c++) carry[a][c].Spring(c == (int)heading ? 1 : 0, (float)d.MoveLag, dt);
                var (swing, spread) = ArmCarriage.Drift(a, r.X, r.Y);
                var drawn = new Vector3((float)(d.SwingDeg + swing), (float)(d.SpreadDeg + spread), (float)d.ElbowDeg);
                shape[a] += (drawn - shape[a]) * Ease(SHAPE_RATE, dt);
            }
        }

        /// <summary>one arm between its carriage (with its drawn shape) and the pose's own, by its raise</summary>
        void CarryArm(int a, ref Vector3 shoulder, ref float elbow)
        {
            // the right arm mirrors the left's y and z; abduction is - for the left arm and + for the right
            float side = a == ArmCarriage.Left ? 1 : -1, total = 0, carriedElbow = 0;
            var carried = Vector3.zero;
            for (int c = 0; c < 3; c++)
            {
                float w = Mathf.Clamp01(carry[a][c].x);
                var s = CARRY_L[c];
                carried += w * new Vector3(s.x, side * s.y, side * s.z);
                carriedElbow += w * CARRY_ELBOW[c];
                total += w;
            }
            total = Mathf.Max(total, 1e-3f);
            carried /= total;
            carriedElbow /= total;
            if (firstPerson) carried.z *= FP_SPREAD;
            carried += new Vector3(shape[a].x, 0, -side * shape[a].y) * D2R;
            carriedElbow += shape[a].z;
            float k = Mathf.Clamp01(armUp[a].x);
            shoulder = carried + (shoulder - carried) * k;
            elbow = carriedElbow + (elbow - carriedElbow) * k;
        }

        /// <summary>what the ride asks of the arms: the turn now and LeadUpper ahead (where the shoulders are built for), bumps</summary>
        ArmLoad Load(SimRider r, float acc) => new ArmLoad
        {
            Lean = LeanAngle,
            LeanAhead = r.PredictIncline(LeadUpper),
            LateralG = r.LateralG,
            SpeedChange = acc,
            Shock = ShockWeight(r.LandingShock),
            Bump = bump,
            Held = System.Math.Max(System.Math.Max(r.JumpCharge, r.Squat),
                System.Math.Max(System.Math.Max(r.BrakeAmt, balance.Now.Arms), SkateArmsOut * r.SkateFoot)),
            OnGround = r.OnGround,
            Pressing = r.Pressing,
        };

        /// <summary>
        /// after FK: each arm as far behind the back as its Back weight not raised, by two-bone IK from where FK put the
        /// hand, round the body (never nearer the spine than the jacket and a fist) so the hand passes round the hip, the
        /// elbow out and back. Its drawn place moves the hand a few cm up or down the back and across it
        /// </summary>
        void BackHands()
        {
            if (!Board) return;
            var spine = Rig[B.Spine];
            for (int a = 0; a < 2; a++)
            {
                float w = Mathf.Clamp01(carry[a][(int)Carriage.Back].x) * (1 - Mathf.Clamp01(armUp[a].x));
                if (w < 1e-3f) continue;
                float side = a == ArmCarriage.Left ? -1 : 1; // the left arm hangs at -x
                var d = carriage.Draw(a);
                float x = carriage.BackArm == a ? side * BACK_ONE_X : side * (BACK_HAND.x - (float)d.BackAcross);
                Transform up = Rig[ARM[a]], lo = Rig[FORE_ARM[a]], hand = Rig[HAND[a]];
                var goal = Bent(new Vector3(x, BACK_HAND.y + (float)d.BackUp, BACK_HAND.z), spine.InverseTransformPoint(up.position),
                    lo.localPosition.magnitude, hand.localPosition.magnitude);
                var from = spine.InverseTransformPoint(hand.position);
                var bent = (lo.position - (up.position + hand.position) / 2).normalized; // FK's elbow
                var back = spine.TransformDirection(new Vector3(side * BACK_POLE.x, BACK_POLE.y, BACK_POLE.z)).normalized;
                var target = spine.TransformPoint(RoundTheBody(from, goal, w));
                RiderIK.TwoBoneArm(up, lo, hand, target, Vector3.Slerp(bent, back, w));
                // an elbow the solve put in the body's side (a twisted chest brings a shoulder forward) goes again, aimed
                // straight out of the body where it was
                var e = spine.InverseTransformPoint(lo.position);
                if (Section(e) < ELBOW_OUT)
                    RiderIK.TwoBoneArm(up, lo, hand, target, spine.TransformDirection(new Vector3(e.x + side * 0.05f, 0, e.z)).normalized);
                RiderIK.EaseShoulder(up, lo, w);
            }
        }

        /// <summary>
        /// the hand's place moved up the back until the shoulder reaches it with the elbow bent ELBOW_BENT: a nearly straight
        /// arm cannot swing its elbow out of the body's side (a tuck's twisted chest brings a shoulder forward and far from it).
        /// `a` and `b` are the upper arm's and forearm's lengths (m)
        /// </summary>
        static Vector3 Bent(Vector3 goal, Vector3 shoulder, float a, float b)
        {
            float reach2 = a * a + b * b + 2 * a * b * Mathf.Cos(ELBOW_BENT * D2R);
            float dx = goal.x - shoulder.x, dz = goal.z - shoulder.z, flat = dx * dx + dz * dz;
            if (flat >= reach2 || (goal - shoulder).sqrMagnitude <= reach2) return goal;
            goal.y = Mathf.Max(goal.y, shoulder.y - Mathf.Sqrt(reach2 - flat));
            return goal;
        }

        /// <summary>a point's place against the jacket's section round the spine (the bone's frame): 1 on it, over 1 outside</summary>
        static float Section(Vector3 p) =>
            Mathf.Sqrt(p.x * p.x / (BODY_HALF_W * BODY_HALF_W) + p.z * p.z / (BODY_HALF_D * BODY_HALF_D));

        /// <summary>
        /// `w` of the way from `a` to `b` (the spine bone's frame) round its y axis, kept outside the jacket's ellipse plus a
        /// fist, so a hand on its way behind the back goes round the hip rather than through it
        /// </summary>
        static Vector3 RoundTheBody(Vector3 a, Vector3 b, float w)
        {
            float ta = Mathf.Atan2(a.x, a.z) * Mathf.Rad2Deg;
            float t = (ta + Mathf.DeltaAngle(ta, Mathf.Atan2(b.x, b.z) * Mathf.Rad2Deg) * w) * D2R;
            float sin = Mathf.Sin(t), cos = Mathf.Cos(t), clear = 1 / Section(new Vector3(sin, 0, cos));
            float r = Mathf.Lerp(new Vector2(a.x, a.z).magnitude, new Vector2(b.x, b.z).magnitude, w);
            // only the way round is held out: the goal itself sits on the back, already clear
            r = Mathf.Max(r, clear * Mathf.Sin(Mathf.PI * w));
            return new Vector3(sin * r, Mathf.Lerp(a.y, b.y, w), cos * r);
        }
    }
}
