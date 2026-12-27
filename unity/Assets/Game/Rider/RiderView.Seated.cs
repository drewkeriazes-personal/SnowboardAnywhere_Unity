using UnityEngine;

namespace SnowboardAnywhere.Game.RiderBody
{
    /// <summary>
    /// The rider seated on a chair or in a gondola (TS RiderView.update's `seated` and `boardStowed`, riderView/BodyPose,
    /// BoardFlex and Limbs): facing the heading (never drawn turned round), no lean, no board roll, flex or tip, the seated
    /// pose with no balance layer on top, the legs by FK, and the gear hung from the feet (the board from the front foot,
    /// the back foot free, as a rider sits on a chair). Back on the snow the gear goes back under the bindings before the
    /// boots are pinned. In a gondola the board rides in the cabin's rack (RiderChair), so the rig's own is hidden.
    /// </summary>
    public sealed partial class RiderView
    {
        /// <summary>this frame is drawn seated (set by Update)</summary>
        bool seated;
        /// <summary>the gear was hung from the feet last frame, so it goes back under the bindings first</summary>
        bool wasSeated;

        /// <summary>the board is off the feet, in the gondola's rack: the rig's own is hidden (TS boardStowed)</summary>
        public bool BoardStowed { get; set; }

        /// <summary>the seated pose of the gear drawn</summary>
        Pose SeatedPose => Board ? Poses.BoardSeated : Poses.SkiSeated;

        /// <summary>the rig's board shown unless stowed; again after a gear change rebuilds the rig</summary>
        void ShowBoard()
        {
            if (Rig.board.gameObject.activeSelf == BoardStowed) Rig.board.gameObject.SetActive(!BoardStowed);
        }

        /// <summary>
        /// the gear and the boots after FK: seated the gear hangs from the feet (0 gap); on the snow, the gear back under
        /// the bindings if it hung last frame, then the boots pinned to them, or a skating one to its own spot. Returns the worst gap (m).
        /// </summary>
        float FeetOnGear(Vector3 lPole, Vector3 rPole, bool boots)
        {
            if (seated)
            {
                Rig.HangCarriersFromFeet();
                wasSeated = true;
                return 0;
            }
            if (wasSeated) { Rig.RestCarriers(); wasSeated = false; }
            var (left, leftBoot) = BootAt(0);
            var (right, rightBoot) = BootAt(1);
            return RiderIK.SolveLegs(Rig, left, right, leftBoot, rightBoot, lPole, rPole, limit: boots ? Boot : (RiderIK.BootLimit?)null);
        }
    }
}
