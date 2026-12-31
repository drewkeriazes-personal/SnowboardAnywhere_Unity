using SnowboardAnywhere.Game.Buildings;
using SnowboardAnywhere.Game.Lifts;
using SnowboardAnywhere.Game.RiderBody;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Sim;
using UnityEngine;

namespace SnowboardAnywhere.Game.Riding
{
    /// <summary>
    /// The ride scene's lifts (TS World.ts and RideFrame.streaming): the lifts and their lift lines, the lift ride, the
    /// rider's own chair or gondola cabin under them while they ride (TS RiderChair, BUG-058), the line keeping step with
    /// them with its carrier at the rider hidden, and the ride carrying on behind the map (TS RideFrame's `hold` drive).
    /// </summary>
    public sealed partial class RideScene
    {
        RiderChair _chair;
        /// <summary>the rider's own chair or gondola cabin (null if it failed to build, or the lifts did)</summary>
        public RiderChair Chair => _chair;
        /// <summary>the frame the rider was last drawn, so the chair's swing goes on the drawn rider once</summary>
        int _drawnFrame = -1;

        /// <summary>
        /// U-52: the lifts and the lift lines, whose ropes are walls the setting switches; the session's lift ride on them,
        /// its boarding zone the gold ring (-boardRange sets both, TS Session.ts) and a maze's corral (TS FEAT-073)
        /// </summary>
        void BuildLifts(PackStream stream)
        {
            var feed = Session.Colliders;
            double range = _options.BoardRange ?? LiftRide.BOARD_RANGE;
            // each shown once the ground under it is real, its stations kept under the shelters the pack has over them
            _lifts = new LiftNetwork(stream, transform, range, Terrain.GroundReady,
                new StationRoofs(stream.Reader.Features, ShippedContract.Value.BigLodge).Over);
            var walls = new LiftLineColliders { Wall = feed.Wall, SetWall = feed.SetWall, Blocked = feed.Collider.blocked };
            _liftLines = new LiftLines(stream, _lifts.All, walls, transform);
            var buildings = stream.Reader.Features.Buildings;
            var ride = new LiftRide(Session.RiderGround, buildings, _lifts, feed.Collider.blocked) { boardRange = range };
            ride.gate = (l, x, y) => _liftLines.InGate((LiftRuntime)l, x, y);
            Session.Lift = ride;
        }

        /// <summary>the rider's own chair or cabin, the rack's board in the rider's board material</summary>
        void BuildChair()
        {
            if (_lifts == null) return;
            _chair = new RiderChair(transform, _view.Rig.mats[(int)RiderRig.M.Board]);
        }

        /// <summary>
        /// A frame behind the map (TS RideFrame's `hold` drive, MapFlow.Frame): no physics step, but a lift ride carries on
        /// with the rider drawn on it and the lift's sounds going on; off a lift the rider is drawn where they stand. With the
        /// free camera off the rider nothing rides (TS onLift is !detached and ...).
        /// </summary>
        public void Held(double dt)
        {
            if (Detached) { Session.Hold(dt); return; }
            bool carried = Session.OnLift;
            Driver.Carry(dt);
            if (carried) HearRider(); // the frame it lets the rider off at the top too, for its chime
            DrawRider((float)dt, false, false, Driver.LiftAirborne);
            _riderSounds.treeThump = 0; // the last ridden frame's, already heard
            _riderSounds.onLift = Session.OnLift;
            _riderSounds.chairPassed = Session.OnLift && Session.Steps.TowerPassed;
        }

        /// <summary>
        /// TS RiderChair.update: the rider's own chair under them on the lift carrying them (riding, or behind the map),
        /// swinging the rider drawn this frame with it. Before the camera, so first person looks from the swung head.
        /// </summary>
        void SeatRider(RideView view)
        {
            if (_chair == null) return;
            var r = Session.Rider;
            var lift = CarriedLift(view);
            r.ApplyRenderPose(); // the chair under him as he is drawn
            try { _chair.Update(lift, r.X, r.Y, r.Z, r.Heading, lift != null ? Session.Lift.cableAt(Session.Steps.Alpha) : 0, _elapsed); }
            finally { r.RestoreSimPose(); }
            if (_drawnFrame != Time.frameCount) return;
            _chair.SwayRider(_view.Group);
            _drawnFrame = -1; // once per drawn frame
        }

        /// <summary>the chair or gondola carrying the rider in this view, or null</summary>
        LiftRuntime CarriedLift(RideView view) =>
            (view == RideView.Riding || view == RideView.Held) && Driver.LiftAirborne ? (LiftRuntime)Session.Lift.lift : null;

        /// <summary>
        /// TS RideFrame.streaming's lifts: the carried line's carriers keep step with the rider with the one at the rider
        /// hidden (BUG-058), then the lifts and lift lines rebuilt round the focus
        /// </summary>
        void LiftFrame(RideView view, float dt, double fx, double fy)
        {
            using var mark = FrameMarks.Of("lifts");
            var lift = CarriedLift(view);
            // without a chair of its own the rider keeps the line's carrier under them
            Vector3? hide = lift != null && _chair != null ? Session.Pose.Position : (Vector3?)null;
            _lifts?.Update(_elapsed, hide, lift, lift != null ? Session.Lift.upAt(Session.Steps.Alpha) : 0);
            _lifts?.Maintain(dt, fx, fy);
            _liftLines?.Maintain(fx, fy);
        }
    }
}
