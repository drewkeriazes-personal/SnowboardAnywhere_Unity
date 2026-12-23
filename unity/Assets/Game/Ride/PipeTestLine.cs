using System;
using System.Globalization;
using System.Linq;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.Ride
{
    /// <summary>
    /// The -pipeTest pipe: one halfpipe down a named run inside the pack's bounds, where the hill is nearest a real pipe's
    /// pitch (<see cref="PipeLine.BestHill"/>) and has no moguls, and the drop-in above it.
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

        /// <summary>
        /// The pipe of `knobs` (<see cref="PipeSpec.Parse"/>; bad ones build the superpipe and say so) on `ground`. `load` brings
        /// in the fine snow round a point (pack metres): a run is picked on what is loaded, then loaded and measured again,
        /// since the moguls and the 1 m heights are not there at boot.
        /// </summary>
        public static PipeTestLine Lay(Features features, Box bounds, IGround ground, string knobs, Action<double, double> load)
        {
            string problem = null;
            PipeSpec spec;
            try { spec = PipeSpec.Parse(knobs); }
            catch (FormatException e) { spec = PipeSpec.Superpipe; problem = e.Message; }
            var runs = features.Runs.Select(r => r.Name).Where(n => !string.IsNullOrEmpty(n)).Distinct()
                .Select(n => RunStart.Find(features, n)?.Inside(bounds, ParkTestLine.Inset)).Where(r => r != null)
                .Select(r => (run: r, pipe: PipeLine.Along(ground, r.Points, spec))).Where(r => r.pipe != null)
                .OrderBy(r => PipeLine.OffBest(r.pipe.HillDeg)).ToList();
            foreach (var (run, _) in runs)
            {
                foreach (var p in run.Points) load(p[0], p[1]);
                var pipe = PipeLine.Along(ground, run.Points, spec);
                if (pipe != null) return new PipeTestLine(pipe, run.Name, problem);
            }
            return new PipeTestLine(null, null, $"no pipe ({spec}) fits down a named run inside the pack's bounds");
        }

        /// <summary>pack x, y and heading (radians) above a pipe, facing down it</summary>
        public static double[] DropIn(PipeShape pipe)
        {
            pipe.FromPlan(-Above, 0, out double dx, out double dy);
            return new[] { pipe.X + dx, pipe.Y + dy, pipe.Heading };
        }

        /// <summary>where a pipe is and what it is, for the console</summary>
        public static string Text(string what, PipeShape pipe)
        {
            var at = DropIn(pipe);
            return string.Format(CultureInfo.InvariantCulture,
                "-pipeTest: {0} at ({1:F0}, {2:F0}), pitch {3:F1} deg, {4}; drop in above it with -x {5:F0} -y {6:F0} -h {7:F0}",
                what, pipe.X, pipe.Y, pipe.HillDeg, pipe.Spec, at[0], at[1], at[2] / Tuning.D2R);
        }
    }
}
