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
                    jump = Fit(ground, path, d, size);
                    if (jump == null) d += Step;
                }
                if (jump == null) break;
                jumps.Add(jump);
                d += jump.EndS + Gap;
            }
            return jumps;
        }

        /// <summary>the jump of `size` whose run-in starts `d` m down the path, or null when it does not fit there</summary>
        static JumpShape Fit(IGround ground, Path path, double d, JumpSize size)
        {
            path.At(d, out double x, out double y, out double heading);
            var jump = At(ground, x, y, heading, size, out _);
            if (jump == null || d + jump.EndS > path.Length) return null;
            path.At(d + jump.EndS, out _, out _, out double endHeading);
            if (Math.Abs(Math.IEEERemainder(endHeading - heading, 2 * Math.PI)) > MaxTurn) return null;
            var line = new double[1];
            double top = ground.groundHeight(x, y), fall = Math.Tan(jump.HillDeg * Math.PI / 180);
            for (double s = 0; s <= jump.EndS; s++)
            {
                jump.PointAt(s, out double px, out double py);
                if (ground.mogulAmp(px, py, false, line) > MaxMoguls) return null;
                if (Math.Abs(ground.groundHeight(px, py) - top + fall * s) > MaxUneven * jump.EndS) return null;
            }
            return jump;
        }

        /// <summary>
        /// The jump of `size` whose run-in starts at (x, y) heading `heading` (radians clockwise from north), built on the
        /// hill's grade there over its own length and with the speeds for that ground; null when the hill is too flat or too
        /// steep for it (<see cref="JumpShape.Build"/>) or so rough that no speed clears it;
        /// `hillDeg` is the grade it was built on, or the last one tried
        /// </summary>
        public static JumpShape At(IGround ground, double x, double y, double heading, JumpSize size, out double hillDeg)
        {
            double ahead = 40;
            JumpShape jump = null;
            hillDeg = double.NaN;
            for (int pass = 0; pass < 2; pass++) // the grade over a guess at its length, then over the jump's own
            {
                hillDeg = Grade(ground, x, y, heading, ahead);
                jump = JumpShape.Build(size, x, y, heading, hillDeg);
                if (jump == null) return null;
                ahead = jump.EndS;
            }
            jump.MeetGround(ground);
            return double.IsNaN(jump.ClearSpeed) ? null : jump;
        }

        /// <summary>the hill's grade downhill along `heading` over `length` m from (x, y), degrees</summary>
        internal static double Grade(IGround ground, double x, double y, double heading, double length)
        {
            double drop = ground.groundHeight(x, y) - ground.groundHeight(x + Math.Sin(heading) * length, y + Math.Cos(heading) * length);
            return Math.Atan2(drop, length) * 180 / Math.PI;
        }

        /// <summary>a polyline walked by distance</summary>
        internal sealed class Path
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
