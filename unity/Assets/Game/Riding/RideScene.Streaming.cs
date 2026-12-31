using SnowboardAnywhere.Game.Ride;
using SnowboardAnywhere.Game.World;

namespace SnowboardAnywhere.Game.Riding
{
    /// <summary>The ride scene's streaming round the focus and toward where it is heading (TS RideFrame.streaming)</summary>
    public sealed partial class RideScene
    {
        readonly Prefetch _prefetch = new Prefetch();

        /// <summary>the streaming focus (TS RideFrame fx, fy): the rider, or the camera when it is off the rider</summary>
        (double x, double y) Focus(bool onCamera)
        {
            if (!onCamera) return (Session.Rider.X, Session.Rider.Y);
            var (x, y, _) = WorldFrame.ToPack(_cam.transform.position);
            return (x, y);
        }

        /// <summary>
        /// The tiles round the focus, the corridor ahead and a ridden lift's top asked for, and the trees, rocks and shrubs
        /// streamed round the focus (the shrubs round the camera, as TS) and the look-ahead point. The shrubs stream before
        /// the day's snowpack reaches them, as in TS's frame. Tiles far from all of it are let go, as TS does while no chunk
        /// builds, but not where the rider was placed: a restart there would read them again in one frame.
        /// </summary>
        void StreamAhead(float dt, double fx, double fy)
        {
            var lift = Session.OnLift ? Session.Lift?.lift : null;
            _prefetch.Update(fx, fy, dt, lift?.top);
            using (FrameMarks.Of("tile requests"))
                foreach (var box in _prefetch.Boxes) Session.Request(box.MinX, box.MinY, box.MaxX, box.MaxY);
            if (!Terrain.Busy)
            {
                var rider = (Session.Rider.X, Session.Rider.Y);
                Session.Stream.LetGo((fx, fy), rider, Session.PlacedAt, lift != null ? (lift.top[0], lift.top[1]) : rider);
            }
            double ax = _prefetch.AheadX, ay = _prefetch.AheadY;
            // the forest ticks in Update, so it takes these from the next frame on
            Trees.SetStreamPoints(fx, fy, ax, ay);
            using (FrameMarks.Of("rocks")) Rocks.Update(fx, fy, ax, ay);
            var (cx, cy, _) = WorldFrame.ToPack(_cam.transform.position);
            Shrubs.NearRadius = Trees.NearRadius;
            using (FrameMarks.Of("shrubs")) Shrubs.Update(cx, cy, ax, ay);
        }
    }
}
