using SnowboardAnywhere.Sim;
using UnityEngine;
using static SnowboardAnywhere.Game.RiderBody.RigMath;
using B = SnowboardAnywhere.Game.RiderBody.RiderRig.B;
using SimRider = SnowboardAnywhere.Sim.Rider;

namespace SnowboardAnywhere.Game.RiderBody
{
    /// <summary>
    /// The knees taking a landing and the head held level. A landing kicks a compression spring on the hips' height in
    /// proportion to how hard the sim says it was (its LandingShock), so the hips dip and come back up a little past rest:
    /// a slightly underdamped spring, where the land pose's weight alone gave a dip with no rebound. The land pose still
    /// turns the torso, arms and head. On the snow the head takes most of its roll from the horizon back out, about its own
    /// look axis, within the neck's reach, so the eyes stay near level through a carve. Stylized, not full stabilisation.
    /// </summary>
    public sealed partial class RiderView
    {
        /// <summary>the knee spring: rings at 1.6 Hz and settles to 10 % in 0.45 s (about 15 % rebound)</summary>
        const float KneeHz = 1.6f, KneeSettle = 0.45f;
        /// <summary>the hips' downward rate (m/s) a full landing kicks in; it peaks near 0.25 m, TS's land pose's dip</summary>
        const float KneeKick = 4.6f;
        /// <summary>what a hard landing taken on bent legs adds to it, over the softer jolt the sim gives it</summary>
        const float SoakKick = 3.2f;
        /// <summary>how many of the sim's steps after a landing a frame still belongs to it</summary>
        const int LandedFor = 12;
        /// <summary>the same for the board stopping square across a rail: a dip of about 4 cm</summary>
        const float SquareKick = 0.8f;
        /// <summary>the share of the head's roll from level taken out, the most the neck turns for it (rad), its lag (s)</summary>
        const float HeadLevelShare = 0.75f, HeadRollMax = 30 * D2R, HeadLevelLag = 0.08f;

        readonly DampedSpring knee = new DampedSpring(KneeHz, KneeSettle, 0.1f);
        readonly Follow headLevelF = new Follow();
        float prevShockW;
        bool prevSquared;
        /// <summary>this frame's rise of the landing weight that kicked the knees (0 for none); the clothes take it too</summary>
        float landRise;

        /// <summary>the hips' height from the knee spring this frame (m, + up)</summary>
        public float KneeDip => knee.X;
        /// <summary>the roll the head is turned by toward level this frame (rad)</summary>
        public float HeadLevelAngle => headLevelF.x;

        /// <summary>the land pose's weight for a shock (TS BodyPose.ts), which the kick follows so a sketchy landing dips as deep</summary>
        static float ShockWeight(double shock) => Mathf.Min(1, 1.5f * (float)shock);

        /// <summary>
        /// kick the knees on the snow when the landing weight rises (a touchdown or a graze); a fall of the shock (its decay,
        /// a reset) and the first frame of a view or a rig are no kick
        /// </summary>
        void LandingKick(SimRider r, bool fresh)
        {
            float w = ShockWeight(r.LandingShock);
            landRise = !fresh && r.OnGround && r.Crashed <= 0 && w > prevShockW ? w - prevShockW : 0;
            // a graze later on is not the landing he soaked
            bool landed = r.Steps - r.LandStep <= LandedFor && r.Steps >= r.LandStep;
            if (landRise > 0) knee.Kick(-KneeKick * landRise - (landed ? SoakKick * (float)r.LandingSoak : 0));
            prevShockW = w;
            bool squared = RailTurn.Squared(r);
            if (squared && !prevSquared && !fresh) knee.Kick(-SquareKick);
            prevSquared = squared;
        }

        /// <summary>
        /// after FK and the press's head level: the head's remaining roll from the horizon, a share of it within the neck's
        /// reach, eased; on the snow only, so a flip or a crash is never fought
        /// </summary>
        void LevelHead(SimRider r, float dt, bool free)
        {
            var head = Rig[B.Head];
            var fwd = head.rotation * Vector3.forward;
            float want = 0;
            if (free && r.OnGround && new Vector2(fwd.x, fwd.z).magnitude > 0.1f)
            {
                var level = Vector3.Cross(Vector3.up, fwd).normalized;
                float roll = Vector3.SignedAngle(head.rotation * Vector3.right, level, fwd) * D2R;
                want = Mathf.Clamp(roll * HeadLevelShare, -HeadRollMax, HeadRollMax);
            }
            headLevelF.To(want, HeadLevelLag, dt);
            if (Mathf.Abs(headLevelF.x) > 1e-4f) head.rotation = Quaternion.AngleAxis(headLevelF.x * Mathf.Rad2Deg, fwd) * head.rotation;
        }

        /// <summary>a new rig or a get-up: the knees at rest and the head as posed</summary>
        void ResetLanding()
        {
            knee.Reset();
            headLevelF.Snap(0);
        }
    }
}
