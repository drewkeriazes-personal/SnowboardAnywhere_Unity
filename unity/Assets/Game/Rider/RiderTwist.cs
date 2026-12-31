using SnowboardAnywhere.Sim;
using UnityEngine;
using static SnowboardAnywhere.Game.RiderBody.RigMath;
using SimRider = SnowboardAnywhere.Sim.Rider;

namespace SnowboardAnywhere.Game.RiderBody
{
    /// <summary>
    /// How the body turns over the board: the chest left along the travel as the board comes across, and gone ahead of it into a
    /// carve, a swing or a spin (the sim's <see cref="BodyLead"/>), coiled the other way as he winds one up.
    /// </summary>
    public sealed partial class RiderView
    {
        /// <summary>how quickly the pose eases to its target (1/s), and how far behind a spin's call the shoulders start (s)</summary>
        const float PoseEase = 10, SpinLag = 0.045f;
        readonly Follow spinLeadF = new Follow();
        /// <summary>the shoulders' counter-turn (rad) at a full spin wind-up, coiled against the spin to come. Taste value</summary>
        const float COIL_TWIST = 0.5f;
        /// <summary>how much later the shoulders turn into a turn when his body sways (of its time)</summary>
        const float SwayTurn = 0.3f;
        /// <summary>how fast the chest turns to the travel as his triggers bring the board round (1/s); 6 when he steers</summary>
        const float RailTwist = 14;
        /// <summary>a board this little past square still counts as square, so rounding does not turn the chest off and on (rad)</summary>
        const float SquareSlack = 0.02f;
        /// <summary>BUG-034: the pelvis's share of a skier's counter-rotation (the rest is the chest)</summary>
        const float SKI_HIP_TWIST = 0.35f;
        /// <summary>
        /// balancing on a jib his chest turns no further from his pelvis than he rides it, so his arms stay out over the board's two
        /// ends to balance it; his neck takes the rest of the look down the line, as far as it goes (rad)
        /// </summary>
        const float SlideChest = 45 * D2R, NeckMost = 80 * D2R;

        /// <summary>The physical layer on top of the pose (turn load, balance arms, the slip twist, the shoulders' lead), eased into `pose`</summary>
        void BodyLayer(SimRider r, float dt, bool free, float yaw, float roll, PoseBranch branch)
        {
            var t = target;
            if (free)
            {
                float g = Mathf.Min(1, Mathf.Abs((float)r.LateralG));
                if (r.OnGround) t.hipsY -= 0.07f * g; // turn load compresses the legs
                // arms out for balance with the load and in the air, capped at 80 degrees
                float bal = 0.2f * g + (r.OnGround ? 0 : 0.15f), cap = 80 * D2R;
                t.lShoulder.z = Mathf.Max(Mathf.Min(t.lShoulder.z, -cap), t.lShoulder.z - bal);
                t.rShoulder.z = Mathf.Min(Mathf.Max(t.rShoulder.z, cap), t.rShoulder.z + bal);
                // the upper body keeps facing the travel when the board slips sideways (a skid, or a hockey stop where the board
                // is across and the shoulders stay down the hill)
                float slip = 0;
                if (!r.OnGround) slip = -(float)r.BodyLead.Under;
                else if (r.Speed > 2)
                {
                    slip = Wrap(Mathf.Atan2((float)r.Vx, (float)r.Vy) - yaw);
                    float a = Mathf.Abs(slip);
                    // backwards: a snowboard takes no twist; skis, and a board turned on a rail or spun flat, hold the cap past 90 deg and fade
                    // to none by 135 deg (really backwards), so the chest does not pop back as he goes past square
                    if (a > Mathf.PI / 2 + SquareSlack)
                        slip = Board && !r.Grinding && !r.Triggers.Flat ? 0
                            : Mathf.Sign(slip) * (Mathf.PI / 2) * Mathf.Max(0, 1 - (a - Mathf.PI / 2) / (Mathf.PI / 4));
                }
                // BUG-034: a skier's hockey stop keeps the chest square to the fall line with the skis 84 deg across, so skis take
                // the full slip (to 90 deg); the snowboarder keeps 70 % up to 60 deg on top of the side-on stance
                float k = Board ? 0.7f : 1, twistCap = Board ? 1.05f : Mathf.PI / 2;
                twist += (Mathf.Clamp(-slip * k, -twistCap, twistCap) - twist) * Ease(Held(r) ? RailTwist : 6, dt);
            }
            else twist -= twist * Ease(6, dt);
            // BUG-056: the shoulders turn into the turn ahead of the drawn board (not through a brake's swing)
            float ahead = free && r.OnGround ? Wrap(yaw - yawF.x) * (1 - (float)r.BrakeAmt) + (float)r.TurnRate * LeadUpper : 0;
            yawLeadF.To(Mathf.Clamp(ahead, -YAW_LEAD_CAP, YAW_LEAD_CAP), BODY_RESPONSE + SwayTurn * Sway.Time * Sway.Wait, dt);
            // the skier splits the twist and the lead between the pelvis and the chest (SKI_HIP_TWIST); the snowboarder's twist
            // is all in the chest
            float hipShare = Board ? 0 : SKI_HIP_TWIST, hipYaw = Board ? HIP_YAW_SHARE : SKI_HIP_TWIST;
            // into a spin or a swing he goes ahead of the board, the head further round still; led by its own rate, so the pose's
            // ease below does not hold it back behind the board
            spinLeadF.To(free ? Mathf.Clamp((float)r.BodyLead.Chest, -YAW_LEAD_CAP, YAW_LEAD_CAP) : 0, SpinLag, dt);
            float led = yawLeadF.x + spinLeadF.x + spinLeadF.v / PoseEase;
            if (free) t.head.y -= (float)r.BodyLead.Head;
            t.hipsRot.y += twist * hipShare - led * hipYaw;
            t.torso.y += twist * (1 - hipShare);
            if (r.Grinding && balance.Now.Arms > 0) ChestOverBoard(t);
            t.torso.y -= led * (1 - hipYaw);
            // the spin's wind-up shows as the shoulders coiled the other way, as the charge's crouch shows the pop's
            if (free && r.OnGround) t.torso.y += COIL_TWIST * (float)r.SpinCharge;
            FirstPersonArms(t);
            Blend.Step(t, branch, Facing, r.Crashed > 0 ? 6 : r.SkateFoot > 0 && !r.Skating ? StrapEase : PoseEase, dt);
            pressRoll += (roll - pressRoll) * Ease(10, dt);
        }

        static void ChestOverBoard(Pose t)
        {
            float over = t.torso.y - Mathf.Clamp(t.torso.y, -SlideChest, SlideChest);
            t.torso.y -= over;
            t.head.y = Mathf.Clamp(t.head.y + over, -NeckMost, NeckMost);
        }
    }
}
