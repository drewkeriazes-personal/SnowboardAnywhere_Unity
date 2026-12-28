using System;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.Trees.Kit
{
    /// <summary>
    /// Where the rider's body went in the last two seconds, for the boughs it brushed to swing back from (TreeNudge.hlsl): the
    /// body now, then points behind it, newest first, each with its age and how hard it pushes. A trail rather than the
    /// rider's position and velocity alone: at 15 m/s a bough settles 15 m behind, round a turn the velocity does not know of.
    /// </summary>
    public sealed class BoughTrail
    {
        /// <summary>the points the shader reads, the body's own among them (TreeNudge.hlsl TREE_NUDGE_MAX)</summary>
        public const int Max = 10;
        /// <summary>s between the points kept, and the age past which a bough has settled</summary>
        public const double Every = 0.2, Settled = 1.8;
        /// <summary>the body's middle over the board (m)</summary>
        const double Middle = 0.9;
        /// <summary>the push of a rider standing in the boughs, and the speed (m/s) of the full push</summary>
        const double StillPush = 0.35, FullSpeed = 8;
        /// <summary>a move over this (m), and over 3 times what the speed explains, is a restart or a jump in a replay</summary>
        const double Jump = 3;

        /// <summary>a point of the trail: pack metres, age (s), the way the rider went (unit, or 0 when still), the push 0..1</summary>
        public struct Point { public double X, Y, Z, Age, DirX, DirY, Push; }

        readonly Point[] points = new Point[Max];
        public int Count { get; private set; }
        public Point this[int i] => points[i];
        /// <summary>the body was in the trail at the last step, so the next one carries on from it</summary>
        bool riding;
        double sinceKept;

        /// <summary>
        /// a frame of dt s with the rider at r; active false (on a lift, a free camera, no ride) adds nothing, and the boughs
        /// already pushed settle
        /// </summary>
        public void Step(in BrushRider r, double dt, bool active)
        {
            for (int i = 0; i < Count; i++) points[i].Age += dt;
            while (Count > 0 && points[Count - 1].Age > Settled) Count--;
            double speed = Geom2D.Length(r.Vx, r.Vy, r.Vz);
            // a NaN in the sim never reaches the vertices
            if (!active || !double.IsFinite(r.X + r.Y + r.Z + speed)) { riding = false; return; }
            double push = StillPush + (1 - StillPush) * Math.Min(1, speed / FullSpeed);
            var body = new Point { X = r.X, Y = r.Y, Z = r.Z + Middle, Push = push };
            double flat = Geom2D.Length(r.Vx, r.Vy);
            if (flat > 0.1) (body.DirX, body.DirY) = (r.Vx / flat, r.Vy / flat);
            if (Count > 0)
            {
                double moved = Geom2D.Length(body.X - points[0].X, body.Y - points[0].Y, body.Z - points[0].Z);
                if (moved > Math.Max(Jump, 3 * speed * dt)) Count = 0;
            }
            sinceKept += dt;
            // the body's own point moves with it; every so often it stays behind as a point of the trail
            bool keep = Count == 0 || !riding || sinceKept >= Every;
            if (keep)
            {
                Count = Math.Min(Max, Count + 1);
                Array.Copy(points, 0, points, 1, Count - 1);
                sinceKept = 0;
            }
            points[0] = body;
            riding = true;
        }
    }
}
