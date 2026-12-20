using UnityEngine;
using static SnowboardAnywhere.Game.RiderBody.RigMath;
using SimRider = SnowboardAnywhere.Sim.Rider;

namespace SnowboardAnywhere.Game.RiderBody
{
    /// <summary>
    /// The snowboarder's arms: carried by the situation (ArmCarriage: the T flat out, low at the sides cruising, hands
    /// behind the back on a calm glide), each arm eased there on its own timing, and raised toward the pose table's arms by
    /// what calls for balance, again each arm on its own lag. Unity's own (Drew, Dec 15: "always arms out balance looks
    /// kind of silly"; Dec 19: arms "like a flapping bird"); TS holds the table's arms out. The skier keeps the table's.
    /// </summary>
    public sealed partial class RiderView
    {
        /// <summary>
        /// each carriage's left shoulder (rad, three.js frame as Poses; the right mirrors y and z) and elbow (deg), in
        /// Carriage order. Back turns the upper arm in so the bent elbow brings the hand to the small of the back, about
        /// 0.23 m behind the chest bone, clear of the puffy jacket
        /// </summary>
        static readonly Vector3[] CARRY_L = { new Vector3(5, 0, -12) * D2R, new Vector3(-36, -88, 0) * D2R, new Vector3(8, 0, -80) * D2R };
        static readonly float[] CARRY_ELBOW = { 20, 60, 15 };
        /// <summary>
        /// the raise's critically damped lag (s) up, back down, and up for a grab, before each arm's draw scales it; a step
        /// settles in about 2.4 lags, so the arms come up in about 0.5 s and down in about 1.1 s. Taste values
        /// </summary>
        const float ARMS_RISE = 0.22f, ARMS_FALL = 0.45f, ARMS_GRAB = 0.06f;
        /// <summary>how fast (1/s) an arm takes up its drawn few degrees off the plan</summary>
        const float SHAPE_RATE = 4;

        readonly ArmCarriage carriage = new ArmCarriage();
        readonly Follow[] armUp = { new Follow(), new Follow() };
        /// <summary>each arm's weight on each carriage; an arm's three follow one lag from a sum of 1, so they keep summing to 1</summary>
        readonly Follow[][] carry = { CarryLow(), CarryLow() };
        /// <summary>each arm's eased draw: shoulder swing and spread, elbow (deg)</summary>
        readonly Vector3[] shape = new Vector3[2];
        float armsPrevSpeed = -1;

        /// <summary>how far the arms are raised from their carriage toward the pose's own: 0 carried, 1 the pose's (the two arms' mean)</summary>
        public float ArmsUp => (armUp[0].x + armUp[1].x) / 2;

        /// <summary>the carriage chosen now</summary>
        public Carriage ArmsCarriage => carriage.Rest;

        /// <summary>the carriage this arm is heading for (ArmCarriage.Left or Right)</summary>
        public Carriage ArmCarriageOf(int arm) => carriage.For(arm);

        static Follow[] CarryLow() => new[] { new Follow { x = 1 }, new Follow(), new Follow() };

        void ResetArms()
        {
            carriage.Reset();
            SettleArms(0);
            armsPrevSpeed = -1;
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
            else StepArms(r, dt, speed, (float)ArmCarriage.Demand(Load(r, acc, tuck)), grab);
            CarryArm(0, ref t.lShoulder, ref t.lElbow);
            CarryArm(1, ref t.rShoulder, ref t.rElbow);
        }

        /// <summary>the carriage's choice, then each arm's raise, move and shape on its own draw</summary>
        void StepArms(SimRider r, float dt, float speed, float need, bool grab)
        {
            carriage.Step(r.X, r.Y, speed, need, ArmsUp, r.OnGround, dt);
            for (int a = 0; a < 2; a++)
            {
                var d = carriage.Draw(a);
                float lag = grab && !r.OnGround ? ARMS_GRAB : (need > armUp[a].x ? ARMS_RISE : ARMS_FALL) * (float)d.RiseScale;
                armUp[a].Spring(need, lag, dt);
                var heading = carriage.For(a);
                for (int c = 0; c < 3; c++) carry[a][c].Spring(c == (int)heading ? 1 : 0, (float)d.MoveLag, dt);
                var drawn = new Vector3((float)d.SwingDeg, (float)d.SpreadDeg, (float)d.ElbowDeg);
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
        ArmLoad Load(SimRider r, float acc, bool tuck) => new ArmLoad
        {
            Lean = LeanAngle,
            LeanAhead = r.PredictIncline(LeadUpper),
            LateralG = r.LateralG,
            SpeedChange = acc,
            Shock = ShockWeight(r.LandingShock),
            Bump = bump,
            Held = System.Math.Max(r.JumpCharge, System.Math.Max(r.Squat, r.BrakeAmt)),
            OnGround = r.OnGround,
            Tuck = tuck,
            Pressing = r.Pressing,
        };
    }
}
