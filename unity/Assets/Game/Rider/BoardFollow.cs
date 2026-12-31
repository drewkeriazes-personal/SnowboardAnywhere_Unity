using System;

namespace SnowboardAnywhere.Game.RiderBody
{
    /// <summary>
    /// The drawn board's roll: a moment behind the edge going onto it, never further over than it coming off. The edge can
    /// leave faster than the board could follow smoothly, so the board starts back when the edge is about to.
    /// </summary>
    public static class BoardFollow
    {
        /// <summary>how far ahead (s) it reads the edge</summary>
        public const float Look = 0.12f;
        /// <summary>the most its speed changes (rad/s^2): 0.036 rad per frame^2 at 60 fps, a sway and not a jerk</summary>
        public const float Accel = 130;
        /// <summary>
        /// the lag onto an edge, times the lead chain's, coming off one (s) and through flat (s). His weight pulls the edge over faster
        /// and faster, so the board keeps close to it as soon as it is on its way
        /// </summary>
        const float OnLag = 1.5f, OffLag = 0.06f, FlatLag = 0.03f;
        /// <summary>the share of a held edge it rests at: the room it needs to start back as gently as the edge does</summary>
        const float Rest = 0.96f;
        /// <summary>asked for less edge than this (rad) he is coming to flat, so the board stops there</summary>
        const float Flat = 0.1f;
        /// <summary>about the fastest the sim rolls an edge (rad/s): what a board put back on its edge may carry on at</summary>
        const float EdgeRate = 12;

        /// <summary>
        /// Realistic on the snow: one frame of `roll` (rad) toward the edge as it is, `ahead` where it will be <see cref="Look"/> from now and `asked`
        /// where the stick sends it; `lag` the lead chain's (s) and `rate` its top speed onto an edge (rad/s)
        /// </summary>
        public static void Step(Follow roll, float edge, float ahead, float asked, float lag, float rate, float dt)
        {
            if (!float.IsFinite(edge)) edge = 0; // the follow would keep a NaN for good
            if (!float.IsFinite(ahead)) ahead = edge;
            if (lag < Follow.NoLag) { roll.Snap(edge); return; }
            if (!(dt > 0)) return;
            float was = roll.x;
            bool sameSide = edge * was >= 0;
            if (sameSide && edge * ahead <= 0) roll.Ease(0, Math.Min(FlatLag, OnLag * lag), dt, float.PositiveInfinity, Accel);
            else
            {
                bool off = sameSide && Math.Abs(ahead) < Math.Abs(edge);
                if (off) roll.Ease(Rest * ahead, Math.Min(OffLag, OnLag * lag), dt, float.PositiveInfinity, Accel);
                else roll.Ease(Rest * edge, OnLag * lag, dt, rate, Accel);
            }
            if (edge * roll.x > 0 && Math.Abs(roll.x) > Math.Abs(edge))
            {
                roll.x = edge;
                roll.v = Math.Max(-EdgeRate, Math.Min(EdgeRate, (edge - was) / dt));
            }
            else if (Math.Abs(asked) < Flat && sameSide && edge * roll.x < 0) roll.Snap(0);
        }

        /// <summary>
        /// Everything else (Classic, Arcade, skis, the air, a rail): `lag` behind, with a softer catch up as the edge comes off, so
        /// up to about 4 degrees further over. Those edges start at full speed, which nothing smooth can stay under
        /// </summary>
        public static void Loose(Follow roll, float edge, bool live, float lag, float rate, float dt)
        {
            roll.Spring(edge, lag, dt, rate);
            if (live && roll.x * edge >= 0 && Math.Abs(roll.x) > Math.Abs(edge)) roll.To(edge, lag / 4, dt);
        }
    }
}
