using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.Ride
{
    /// <summary>
    /// The -parkTest line: a Small, a Medium and a Large down one named run (bare: the longest with room for all three), on the part
    /// of the run inside the pack's bounds, where the map and the 1 m terrain are (<see cref="RunStart.Inside"/>). The
    /// drop-in is the top of that part, 6 m back up its first leg, 60 m of run-in above the first jump.
    /// </summary>
    public sealed class ParkTestLine
    {
        /// <summary>how far inside the bounds the line stays (m): past the edge's last 1 m tiles, a Large's sides and the drop-in</summary>
        public const double Inset = 30;
        static readonly JumpSize[] Sizes = { JumpSize.Small, JumpSize.Medium, JumpSize.Large };

        /// <summary>the run's part the jumps went down, its drop-in on top; null when there is none</summary>
        public RunStart Line { get; }
        public IReadOnlyList<JumpShape> Jumps { get; }
        /// <summary>why the line has fewer than all three jumps; null when it has them</summary>
        public string Problem { get; }

        ParkTestLine(RunStart line, IReadOnlyList<JumpShape> jumps, string problem)
        {
            Line = line; Jumps = jumps; Problem = problem;
        }

        /// <summary>
        /// The line down the run named <paramref name="name"/> (empty: the longest inside the bounds with room for every jump)
        /// on `ground`. `load` brings in the fine snow round a point (pack metres): at boot a run's moguls and 1 m heights are
        /// not there yet.
        /// </summary>
        public static ParkTestLine Lay(Features features, Box bounds, IGround ground, string name, Action<double, double> load)
        {
            var none = new JumpShape[0];
            if (name.Length > 0)
            {
                var run = RunStart.Find(features, name);
                if (run == null) return new ParkTestLine(null, none, $"no run named {name}");
                var part = run.Inside(bounds, Inset);
                if (part == null)
                    return new ParkTestLine(null, none, $"{name} never comes inside the pack's bounds, so there is no ground to build on");
                return Down(part, ground, load);
            }
            ParkTestLine best = null;
            foreach (var run in RunStart.LongestFirst(features, bounds, Inset))
            {
                var line = Down(run, ground, load);
                if (line.Problem == null) return line;
                if (best == null || line.Jumps.Count > best.Jumps.Count) best = line;
            }
            return best ?? new ParkTestLine(null, none, "the pack has no named run inside its bounds");
        }

        static ParkTestLine Down(RunStart line, IGround ground, Action<double, double> load)
        {
            foreach (var p in line.Points) load(p[0], p[1]);
            var jumps = JumpLine.Along(ground, line.Points, Sizes);
            for (int i = 1; i < jumps.Count; i++) jumps[i].JoinLane(jumps[i - 1]);
            string problem = jumps.Count == Sizes.Length ? null
                : string.Format(CultureInfo.InvariantCulture, "only {0} of {1} jumps fit on the {2:F0} m of {3} inside the pack's bounds",
                    jumps.Count, Sizes.Length, line.Length, line.Name);
            return new ParkTestLine(line, jumps, problem);
        }

        /// <summary>the -x -y -h that drop in above the jumps, for the console</summary>
        public string DropInText() => string.Format(CultureInfo.InvariantCulture,
            "-parkTest: drop in above the jumps on {0} with -x {1:F0} -y {2:F0} -h {3:F0} (the ride starts there unless -x or -y is given)",
            Line.Name, Line.X, Line.Y, Line.Heading * 180 / Math.PI);

        /// <summary>each jump's size, place, hill, lip and the speed that clears it, for the console</summary>
        public string JumpsText()
        {
            const string Each = "{0} at ({1:F0}, {2:F0}) on {3:F1} deg, lip {4:F1} m, clear at {5:F1} m/s";
            var c = CultureInfo.InvariantCulture;
            return string.Format(c, "-parkTest: {0} jump(s) down {1}: {2}", Jumps.Count, Line.Name,
                string.Join("; ", Jumps.Select(j => string.Format(c, Each, j.Size, j.X, j.Y, j.HillDeg, j.LipHeight, j.ClearSpeed))));
        }
    }
}
