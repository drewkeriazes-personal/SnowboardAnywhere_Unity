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
        /// <summary>the flattest hill a pipe goes on (degrees): a rider stops in one flatter</summary>
        const double HillMin = 5;

        /// <summary>
        /// The first pipe of `spec` that fits down `line` on `ground` (pack metres, x and y of each point), on the hill's own
        /// grade over its length: the run straight there, no moguls, and a hill a pipe can go on; null when there is none.
        /// </summary>
        public static PipeShape Along(IGround ground, IReadOnlyList<double[]> line, PipeSpec spec)
        {
            var path = new JumpLine.Path(line);
            for (double d = RunIn; d + spec.Length + RunOut < path.Length; d += JumpLine.Step)
            {
                path.At(d, out double x, out double y, out _);
                path.At(d + spec.Length, out double x1, out double y1, out _);
                double heading = Math.Atan2(x1 - x, y1 - y);
                if (!Clear(ground, path, d, spec.Length, x, y, heading)) continue;
                double hill = JumpLine.Grade(ground, x, y, heading, Geom2D.Length(x1 - x, y1 - y));
                if (!(hill >= HillMin)) continue;
                var pipe = PipeShape.Build(spec, x, y, ground.groundHeight(x, y), heading, hill);
                if (pipe != null) return pipe;
            }
            return null;
        }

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
