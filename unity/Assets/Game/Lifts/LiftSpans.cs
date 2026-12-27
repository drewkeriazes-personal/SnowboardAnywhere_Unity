using System;
using System.Collections.Generic;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Game.World.Built;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.Lifts
{
    /// <summary>
    /// a carrier a camera needs: its grip in Unity space, the way it travels (unit, east and north), which rope it is on, and
    /// the levels to draw it at
    /// </summary>
    public struct SeenCarrier
    {
        public float X, Y, Z, East, North;
        public int Side, Levels;
    }

    /// <summary>
    /// Which of a lift's carriers a camera needs, without working out the rest. The line is cut into stretches, each in a ball: one
    /// out of view is passed over whole, and the carriers on the others follow from their even spacing round the loop. Most of
    /// them are far off, where a whole stretch draws at one level. Where they are is <see cref="LiftRuntime.CarrierAt"/>'s.
    /// </summary>
    public sealed class LiftSpans
    {
        /// <summary>a stretch is at least this long, but for the last (m)</summary>
        const double Long = 160;

        readonly struct Span
        {
            public readonly double From, To, X, Y, Z, Radius;
            /// <summary>the first piece of cable in it</summary>
            public readonly int Piece;

            public Span(double from, double to, double x, double y, double z, double radius, int piece)
            {
                From = from; To = to; X = x; Y = y; Z = z; Radius = radius; Piece = piece;
            }
        }

        readonly LiftRuntime _lift;
        readonly List<Span> _spans = new List<Span>();

        /// <summary>for the line as it is built now: a rebuilt one needs its own</summary>
        public LiftSpans(LiftRuntime lift)
        {
            _lift = lift;
            var (curve, cum) = (lift.curve, lift.cum);
            double wide = Math.Max(Math.Abs(lift.RopeAt(1)), Math.Abs(lift.RopeAt(-1)));
            for (int first = 0, last; first < curve.Length - 1; first = last)
            {
                last = first + 1;
                while (last < curve.Length - 1 && cum[last] - cum[first] < Long) last++;
                double[] lo = (double[])curve[first].Clone(), hi = (double[])curve[first].Clone();
                for (int i = first + 1; i <= last; i++)
                    for (int k = 0; k < 3; k++)
                    {
                        lo[k] = Math.Min(lo[k], curve[i][k]);
                        hi[k] = Math.Max(hi[k], curve[i][k]);
                    }
                double dx = hi[0] - lo[0], dy = hi[1] - lo[1], dz = hi[2] - lo[2];
                var middle = WorldFrame.Point((lo[0] + hi[0]) / 2, (lo[1] + hi[1]) / 2, (lo[2] + hi[2]) / 2);
                _spans.Add(new Span(cum[first], cum[last], middle.X, middle.Y, middle.Z,
                    Math.Sqrt(dx * dx + dy * dy + dz * dz) / 2 + wide + 0.01, first));
            }
        }

        /// <summary>
        /// The carriers `view` needs at `time`, but for `hidden` (-1: none), each reaching `reach` m from its grip, into `seen`
        /// from the start (it grows as it must). Returns how many
        /// </summary>
        public int See(BuiltView view, double time, int hidden, double reach, ref SeenCarrier[] seen)
        {
            var l = _lift;
            double loop = 2 * l.length;
            double start = ((time * l.speed + l.offset + l.shift) % loop + loop) % loop;
            // how often the row of carriers can pass the loop's end
            int laps = (int)((start + l.nCarriers * l.spacing) / loop);
            int n = 0;
            foreach (var s in _spans)
            {
                int levels = view.LevelsIn(s.X, s.Y, s.Z, s.Radius, reach);
                if (levels == 0) continue;
                for (int side = 1; side >= -1; side -= 2)
                {
                    double off = l.RopeAt(side);
                    // the stretch on this rope, as distances round the loop
                    double from = side > 0 ? s.From : loop - s.To, to = side > 0 ? s.To : loop - s.From;
                    int piece = s.Piece;
                    for (int lap = 0; lap <= laps; lap++)
                    {
                        double zero = start - lap * loop;
                        int i = Math.Max(0, (int)Math.Ceiling((from - zero) / l.spacing));
                        int end = Math.Min(l.nCarriers, (int)Math.Ceiling((to - zero) / l.spacing));
                        for (; i < end; i++)
                        {
                            if (i == hidden) continue;
                            double at = zero + i * l.spacing;
                            piece = At(side > 0 ? at : loop - at, piece, out double x, out double y, out double z,
                                out double alongX, out double alongY);
                            var p = WorldFrame.Point(x + alongY * off, y - alongX * off, z);
                            int own = levels > 0 ? levels : view.Levels(p.X, p.Y, p.Z, reach);
                            if (own == 0) continue;
                            if (n == seen.Length) Array.Resize(ref seen, Math.Max(64, 2 * n));
                            ref var c = ref seen[n++];
                            (c.X, c.Y, c.Z, c.Side, c.Levels) = (p.X, p.Y, p.Z, side, own);
                            double unit = side / Math.Max(1e-9, Geom2D.Length(alongX, alongY));
                            (c.East, c.North) = ((float)(alongX * unit), (float)(alongY * unit));
                        }
                    }
                }
            }
            return n;
        }

        /// <summary>
        /// the cable d m from station a and the way it runs there, as <see cref="LiftRuntime.OnRope"/> has them, looking from
        /// the piece of cable the last one was on; returns this one's
        /// </summary>
        int At(double d, int piece, out double x, out double y, out double z, out double alongX, out double alongY)
        {
            var cum = _lift.cum;
            while (piece > 0 && cum[piece] > d) piece--;
            while (piece < cum.Length - 2 && cum[piece + 1] <= d) piece++;
            double[] a = _lift.curve[piece], b = _lift.curve[piece + 1];
            double t = (d - cum[piece]) / Math.Max(1e-6, cum[piece + 1] - cum[piece]);
            x = a[0] + (b[0] - a[0]) * t; y = a[1] + (b[1] - a[1]) * t; z = a[2] + (b[2] - a[2]) * t;
            (a, b) = (_lift.along[piece], _lift.along[piece + 1]);
            alongX = a[0] + (b[0] - a[0]) * t; alongY = a[1] + (b[1] - a[1]) * t;
            return piece;
        }
    }
}
