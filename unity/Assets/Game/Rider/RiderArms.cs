using UnityEngine;
using static SnowboardAnywhere.Game.RiderBody.RigMath;
using SimRider = SnowboardAnywhere.Sim.Rider;

namespace SnowboardAnywhere.Game.RiderBody
{
    /// <summary>
    /// The snowboarder's arms at rest: riding straight and calm they hang at the sides, a little bent, hands by the hips.
    /// What calls for balance (a lean or an edge, the turn's load, a change of speed, a landing, the air, a tuck, charge,
    /// squat, press or brake) raises them toward the pose table's arms in proportion, slowly, and they settle back slower
    /// still. Unity's own (Drew, Dec 15: "always arms out balance looks kind of silly"); TS holds the table's arms out.
    /// The skier keeps the table's arms, which hold the poles forward.
    /// </summary>
    public sealed partial class RiderView
    {
        /// <summary>the arms at rest: shoulders (rad, three.js frame as Poses) and elbows (deg)</summary>
        static readonly Vector3 REST_L = new Vector3(5, 0, -12) * D2R, REST_R = new Vector3(5, 0, 12) * D2R;
        const float REST_ELBOW = 20;
        /// <summary>
        /// the raise's critically damped lag (s) up, back down, and up for a grab; a step settles in about 2.4 lags, so the
        /// arms come up in about 0.5 s and down in about 1.1 s. Taste values
        /// </summary>
        const float ARMS_RISE = 0.22f, ARMS_FALL = 0.45f, ARMS_GRAB = 0.06f;
        /// <summary>the lean (rad), turn load (g) and speed change (m/s^2) over which each raises the arms from none to full</summary>
        const float LEAN_FROM = 0.12f, LEAN_FULL = 0.6f, LOAD_FROM = 0.2f, LOAD_FULL = 0.9f, ACC_FROM = 3, ACC_FULL = 8;

        readonly Follow armsUp = new Follow();
        float armsPrevSpeed = -1;

        /// <summary>how far the arms are raised from rest toward the pose's own: 0 at the sides, 1 the pose's</summary>
        public float ArmsUp => armsUp.x;

        void ResetArms()
        {
            armsUp.Snap(0);
            armsPrevSpeed = -1;
        }

        /// <summary>
        /// blend the drawn pose's arms between rest and its own by the eased raise (an offset Settle takes back off, so the
        /// pose blend stays exact at any frame rate); off the snowboard's ride, its own
        /// </summary>
        void RestArms(Pose t, SimRider r, float dt, bool free, bool tuck, bool grab)
        {
            float speed = (float)r.Speed;
            float acc = armsPrevSpeed >= 0 && dt > 0 ? Mathf.Abs(speed - armsPrevSpeed) / dt : 0;
            armsPrevSpeed = speed;
            if (!Board) return;
            if (!free) armsUp.Snap(1); // seated, or the crash pose: the table's arms; they settle from there after
            else
            {
                float need = ArmsDemand(r, acc, tuck);
                float lag = grab && !r.OnGround ? ARMS_GRAB : need > armsUp.x ? ARMS_RISE : ARMS_FALL;
                armsUp.Spring(need, lag, dt);
            }
            float k = Mathf.Clamp01(armsUp.x);
            t.lShoulder = REST_L + (t.lShoulder - REST_L) * k;
            t.rShoulder = REST_R + (t.rShoulder - REST_R) * k;
            t.lElbow = REST_ELBOW + (t.lElbow - REST_ELBOW) * k;
            t.rElbow = REST_ELBOW + (t.rElbow - REST_ELBOW) * k;
        }

        /// <summary>how much the ride calls for the arms (0 to 1): the most of what is going on</summary>
        float ArmsDemand(SimRider r, float acc, bool tuck)
        {
            if (!r.OnGround || tuck || r.Pressing) return 1;
            float d = Mathf.Max(Smooth(LEAN_FROM, LEAN_FULL, Mathf.Abs(LeanAngle)),
                Smooth(LOAD_FROM, LOAD_FULL, Mathf.Abs((float)r.LateralG)));
            d = Mathf.Max(d, Mathf.Max(Smooth(ACC_FROM, ACC_FULL, acc), ShockWeight(r.LandingShock)));
            float held = (float)System.Math.Max(r.JumpCharge, System.Math.Max(r.Squat, r.BrakeAmt));
            return Mathf.Max(d, Mathf.Min(1, held));
        }
    }
}
