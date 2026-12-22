using System;
using System.Collections.Generic;

namespace SnowboardAnywhere.Sim
{
    /// <summary>Finds a test pipe its place down a run, until the packs' own pipes are built.</summary>
    public static class PipeLine
    {
        /// <summary>the run-in above the pipe and the run-out below it (m), and how far the run may bend off the pipe's line (m)</summary>
        public const double RunIn = 60, RunOut = 40;
        const double MaxBend = 4;
        /// <summary>the pitch superpipes are cut at (degrees): steeper feeds every air, flatter starves them</summary>
        public const double BestHill = 18;
        /// <summary>the flattest hill a pipe goes on (degrees): a rider stops in one flatter</summary>
        const double HillMin = 5;

        /// <summary>
        /// The pipe of `spec` down `line` on `ground` (pack metres, x and y of each point) where the hill's own grade over its
        /// length is nearest <see cref="BestHill"/>: the run straight there, no moguls, and a hill a pipe can go on; null
        /// when there is none.
        /// </summary>
        public static PipeShape Along(IGround ground, IReadOnlyList<double[]> line, PipeSpec spec)
        {
            var path = new JumpLine.Path(line);
            PipeShape best = null;
            for (double d = RunIn; d + spec.Length + RunOut < path.Length; d += JumpLine.Step)
            {
                path.At(d, out double x, out double y, out _);
                path.At(d + spec.Length, out double x1, out double y1, out _);
                double heading = Math.Atan2(x1 - x, y1 - y);
                if (!Clear(ground, path, d, spec.Length, x, y, heading)) continue;
                double hill = JumpLine.Grade(ground, x, y, heading, Geom2D.Length(x1 - x, y1 - y));
                if (!(hill >= HillMin) || best != null && OffBest(hill) >= OffBest(best.HillDeg)) continue;
                best = PipeShape.Build(spec, x, y, ground.groundHeight(x, y), heading, hill) ?? best;
            }
            return best;
        }

        /// <summary>how far a grade is from the best (degrees)</summary>
        public static double OffBest(double hill) => Math.Abs(hill - BestHill);

        static bool Clear(IGround ground, JumpLine.Path path, double from, double length, double x, double y, double heading)
        {
            var line = new double[1];
            for (double d = 0; d <= length; d += JumpLine.Step)
            {
                path.At(from + d, out double px, out double py, out _);
                double bend = (px - x) * Math.Cos(heading) - (py - y) * Math.Sin(heading);
                if (!(Math.Abs(bend) <= MaxBend) || ground.mogulAmp(px, py, false, line) > JumpLine.MaxMoguls) return false;
            }
            return true;
        }
    }
}
