using System;
using System.Collections.Generic;

namespace SnowboardAnywhere.Sim
{
    /// <summary>
    /// A line of park jumps laid down a run's downhill polyline (pack metres, x and y of each point): a test line until
    /// the packs carry where the real parks are. Each jump goes where the hill under it is an even grade it can be built on,
    /// the run runs straight for its length and there are no moguls; otherwise the line moves on down the run.
    /// </summary>
    public static class JumpLine
    {
        /// <summary>the run-in before the first jump, and the flat between one jump's end and the next one's run-in</summary>
        public const double FirstRunIn = 60, Gap = 30;
        /// <summary>how far up the hill a line whose first jump is of `size` is dropped into from a stand (m)</summary>
        public static double DropIn(JumpSize size) => size == JumpSize.Large ? 70 : 40;
        /// <summary>how far the line moves down the run after a spot that does not fit</summary>
        internal const double Step = 5;
        /// <summary>the most the run may turn over a jump's length (radians)</summary>
        const double MaxTurn = 10 * Math.PI / 180;
        /// <summary>the most mogul amplitude under a built feature (m)</summary>
        internal const double MaxMoguls = 0.05;
        /// <summary>
        /// how far the ground may stray from an even grade under a jump, as a share of its length: the roughest spot in Vail's
        /// and Breckenridge's parks is 3.8%
        /// </summary>
        const double MaxUneven = 0.04;

        /// <summary>the jumps of `sizes`, in order, down `line` on `ground`; fewer when the run runs out first</summary>
        public static List<JumpShape> Along(IGround ground, IReadOnlyList<double[]> line, params JumpSize[] sizes)
        {
            var path = new Path(line);
            var jumps = new List<JumpShape>();
            double d = FirstRunIn;
            foreach (var size in sizes)
            {
                JumpShape jump = null;
                while (jump == null && d < path.Length)
                {
                    jump = Fit(ground, path, d, size, jumps.Count > 0 ? jumps[^1] : null);
                    if (jump == null) d += Step;
                }
                if (jump == null) break;
                jumps.Add(jump);
                d += jump.EndS + Gap;
            }
            return jumps;
        }

        /// <summary>the jump of `size` whose run-in starts `d` m down the path, or null when it does not fit there</summary>
        static JumpShape Fit(IGround ground, Path path, double d, JumpSize size, JumpShape above)
        {
            path.At(d, out double x, out double y, out double heading);
            var jump = At(ground, x, y, heading, size, out _, above);
            if (jump == null || d + jump.EndS > path.Length) return null;
            path.At(d + jump.EndS, out _, out _, out double endHeading);
            if (Math.Abs(Math.IEEERemainder(endHeading - heading, 2 * Math.PI)) > MaxTurn) return null;
            var line = new double[1];
            for (double s = 0; s <= jump.EndS; s++)
            {
                jump.PointAt(s, out double px, out double py);
                if (ground.mogulAmp(px, py, false, line) > MaxMoguls) return null;
            }
            return Uneven(ground, jump) || Uneven(ground, Meant(ground, x, y, heading, size, out _)) ? null : jump;
        }

        static bool Uneven(IGround ground, JumpShape jump)
        {
            double top = ground.groundHeight(jump.X, jump.Y), fall = Math.Tan(jump.HillDeg * Math.PI / 180);
            for (double s = 0; s <= jump.EndS; s++)
            {
                jump.PointAt(s, out double px, out double py);
                if (Math.Abs(ground.groundHeight(px, py) - top + fall * s) > MaxUneven * jump.EndS) return true;
            }
            return false;
        }

        /// <summary>the jump of `size` before it is fitted to its speed: null when the hill does not stand it</summary>
        static JumpShape Meant(IGround ground, double x, double y, double heading, JumpSize size, out double hillDeg)
        {
            double ahead = 40;
            JumpShape jump = null;
            hillDeg = double.NaN;
            for (int pass = 0; pass < 3; pass++) // the grade over a guess at its length, then over the jump's own
            {
                hillDeg = Grade(ground, x, y, heading, ahead);
                jump = JumpShape.Build(size, x, y, heading, hillDeg);
                if (jump == null) return null;
                ahead = jump.EndS;
            }
            return jump;
        }

        /// <summary>
        /// The jump of `size` whose run-in starts at (x, y) heading `heading` (radians clockwise from north), built on the
        /// hill's grade there over its own length and with the speeds for that ground; null when the hill is too flat or too
        /// steep for it (<see cref="JumpShape.Build"/>) or so rough that no speed clears it;
        /// `hillDeg` is the grade it was built on, or the last one tried. It is built for the speed a rider brings
        /// (<see cref="JumpFit"/>): off `above`, the jump before it in its line, or from a stand
        /// <see cref="DropIn"/> m up the hill; and to end within `room` m, with its lip near `lipHeight` m
        /// over the hill where the speed leaves a choice (NaN: any).
        /// </summary>
        public static JumpShape At(IGround ground, double x, double y, double heading, JumpSize size, out double hillDeg,
            JumpShape above = null, double room = double.PositiveInfinity, double lipHeight = double.NaN)
        {
            var jump = Meant(ground, x, y, heading, size, out hillDeg);
            if (jump == null) return null;
            double flow = Arrival(ground, x, y, heading, above, DropIn(size), false), top = ground.groundHeight(x, y);
            double ux = Math.Sin(heading), uy = Math.Cos(heading);
            for (int pass = 0; pass < 3; pass++) // the grade over the last one's length
            {
                double hill = hillDeg = Grade(ground, x, y, heading, jump.EndS), fall = Math.Tan(hill * Math.PI / 180);
                var spec = JumpFit.For(size, hill, flow, room, s => ground.groundHeight(x + ux * s, y + uy * s) - top + fall * s,
                    lipHeight);
                jump = JumpShape.Build(size, spec, x, y, heading, hill);
                if (jump == null) return null;
            }
            jump.MeetGround(ground);
            jump.Flow(flow, Arrival(ground, x, y, heading, above, DropIn(size), true));
            return double.IsNaN(jump.ClearSpeed) ? null : jump;
        }

        /// <summary>
        /// The speed over the map (m/s) at (x, y) of a rider who points it, pumping as he does by himself or, `timed`, as well as he
        /// can: off the end of `above` as he rode it so, or, with none within <see cref="JumpShape.MaxJoin"/>, from `stand` m up
        /// the hill
        /// </summary>
        static double Arrival(IGround ground, double x, double y, double heading, JumpShape above, double stand,
            bool timed)
        {
            double sx = x - Math.Sin(heading) * stand, sy = y - Math.Cos(heading) * stand, v2 = 0;
            if (above != null)
            {
                above.LaneEnd(out double ex, out double ey);
                if (Geom2D.Length(x - ex, y - ey) <= JumpShape.MaxJoin) { sx = ex; sy = ey; v2 = above.EndSquare(timed); }
            }
            int n = Math.Max(1, (int)Math.Round(Geom2D.Length(x - sx, y - sy)));
            double ux = (x - sx) / n, uy = (y - sy) / n; // about a metre
            var pump = new PumpGlide();
            pump.Start(0, n, PumpTune.Real, timed);
            for (int i = 0; i < pump.Count; i++)
                pump[i] = ground.groundHeight(sx + ux * pump.Along(i), sy + uy * pump.Along(i));
            double z = ground.groundHeight(sx, sy);
            for (int i = 1; i <= n; i++)
            {
                double below = ground.groundHeight(sx + ux * i, sy + uy * i);
                v2 = pump.Over(JumpGlide.Down(v2, z - below), i - 1, 1);
                z = below;
            }
            return Math.Sqrt(v2);
        }

        /// <summary>the hill's grade downhill along `heading` over `length` m from (x, y), degrees</summary>
        internal static double Grade(IGround ground, double x, double y, double heading, double length)
        {
            double drop = ground.groundHeight(x, y) - ground.groundHeight(x + Math.Sin(heading) * length, y + Math.Cos(heading) * length);
            return Math.Atan2(drop, length) * 180 / Math.PI;
        }

        /// <summary>a polyline walked by distance</summary>
        public sealed class Path
        {
            readonly IReadOnlyList<double[]> _p;
            readonly double[] _at;
            public readonly double Length;

            public Path(IReadOnlyList<double[]> p)
            {
                _p = p;
                _at = new double[p.Count];
                for (int i = 1; i < p.Count; i++) _at[i] = _at[i - 1] + Geom2D.Length(p[i][0] - p[i - 1][0], p[i][1] - p[i - 1][1]);
                Length = p.Count > 0 ? _at[p.Count - 1] : 0;
            }

            public void At(double d, out double x, out double y, out double heading)
            {
                int i = 1;
                while (i < _p.Count - 1 && _at[i] < d) i++;
                double[] a = _p[i - 1], b = _p[i];
                double seg = _at[i] - _at[i - 1], f = seg > 0 ? (d - _at[i - 1]) / seg : 0;
                x = a[0] + (b[0] - a[0]) * f; y = a[1] + (b[1] - a[1]) * f;
                heading = Math.Atan2(b[0] - a[0], b[1] - a[1]);
            }
        }
    }
}
