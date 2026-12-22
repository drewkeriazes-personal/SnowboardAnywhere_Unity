using System;
using System.Globalization;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.Ride
{
    /// <summary>
    /// The -pipeTest pipe: one halfpipe down the run with the most room inside the pack's bounds, as -parkTest's bare line,
    /// on that hill's own pitch, and the drop-in above it.
    /// </summary>
    public sealed class PipeTestLine
    {
        /// <summary>how far above the pipe the rider drops in (m): enough to come in at about 10 m/s on a superpipe's pitch</summary>
        const double Above = 40;

        /// <summary>null when no run has room for it</summary>
        public PipeShape Pipe { get; }
        public string Run { get; }
        /// <summary>what went wrong, bad knobs or no room; null when nothing did</summary>
        public string Problem { get; }

        PipeTestLine(PipeShape pipe, string run, string problem) { Pipe = pipe; Run = run; Problem = problem; }

        /// <summary>the pipe of `knobs` (<see cref="PipeSpec.Parse"/>; bad ones build the superpipe and say so) on `ground`</summary>
        public static PipeTestLine Lay(Features features, Box bounds, IGround ground, string knobs)
        {
            string problem = null;
            PipeSpec spec;
            try { spec = PipeSpec.Parse(knobs); }
            catch (FormatException e) { spec = PipeSpec.Superpipe; problem = e.Message; }
            var run = RunStart.Longest(features, bounds, ParkTestLine.Inset);
            if (run == null) return new PipeTestLine(null, null, "the pack has no named run inside its bounds");
            var pipe = PipeLine.Along(ground, run.Points, spec);
            return new PipeTestLine(pipe, run.Name, pipe != null ? problem : $"no pipe ({spec}) fits down {run.Name}");
        }

        /// <summary>pack x, y and heading (radians) above the pipe, facing down it</summary>
        public double[] DropIn()
        {
            Pipe.FromPlan(-Above, 0, out double dx, out double dy);
            return new[] { Pipe.X + dx, Pipe.Y + dy, Pipe.Heading };
        }

        /// <summary>where it is and what it is, for the console</summary>
        public string Text()
        {
            var at = DropIn();
            return string.Format(CultureInfo.InvariantCulture,
                "-pipeTest: a pipe on {0} at ({1:F0}, {2:F0}), pitch {3:F1} deg, {4}; drop in above it with -x {5:F0} -y {6:F0} -h {7:F0}",
                Run, Pipe.X, Pipe.Y, Math.Asin(Pipe.SinPitch) / Tuning.D2R, Pipe.Spec, at[0], at[1], at[2] / Tuning.D2R);
        }
    }
}
