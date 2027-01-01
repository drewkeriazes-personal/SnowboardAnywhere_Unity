using UnityEngine;
using static SnowboardAnywhere.Game.RiderBody.RigMath;
using SimRider = SnowboardAnywhere.Sim.Rider;

namespace SnowboardAnywhere.Game.RiderBody
{
    /// <summary>
    /// The balancing (<see cref="BalanceBody"/>) laid on the blended pose: Settle moves the hips by it and the feet stay pinned,
    /// the waist bends against it, and the arms answer over their carriage and the press's own wobble.
    /// </summary>
    public sealed partial class RiderView
    {
        /// <summary>an arm is raised no higher than this and dropped no nearer the body (rad from hanging)</summary>
        const float ArmHighest = 150 * D2R, ArmLowest = 10 * D2R;

        readonly BalanceBody balance = new BalanceBody();
        /// <summary>the waist's bend against his balance, in the pelvis's frame</summary>
        Quaternion waist = Quaternion.identity;

        /// <summary>Settings > Reduce motion</summary>
        public bool CalmBalance { set => balance.Calm = value; }

        /// <summary>how his balance moves him this frame</summary>
        public BalanceBody.Pose Balancing => balance.Now;

        /// <summary>the knees and the waist, before the hips are held over the deck</summary>
        void BalanceShift(Pose p, SimRider r, float dt, bool free)
        {
            balance.ChestStays = Sway.Wait;
            balance.Step(r.BodyWeight, Facing, free, dt);
            var b = balance.Now;
            p.hipsY -= b.Drop;
            // the pelvis faces the toes: + about its x lifts the chest back, and + about its z rolls it to the nose
            waist = Euler(-(b.Pitch + Sway.Chest), 0, b.Roll);
        }

        void BalanceReach(Pose p)
        {
            var b = balance.Now;
            // abduction is - for the left arm and + for the right
            p.lShoulder.z = -Reach(-p.lShoulder.z, (b.LeftArm + b.LeftOut) * FpDamp);
            p.rShoulder.z = Reach(p.rShoulder.z, (b.RightArm + b.RightOut) * FpDamp);
            p.lShoulder.x += (b.Swing + b.LeftFront) * FpDamp; p.rShoulder.x += (b.Swing + b.RightFront) * FpDamp;
        }

        /// <summary>an arm out by `more`, within its limits unless the pose has it past them already</summary>
        static float Reach(float at, float more) => Mathf.Clamp(at + more, Mathf.Min(at, ArmLowest), Mathf.Max(at, ArmHighest));
    }
}
