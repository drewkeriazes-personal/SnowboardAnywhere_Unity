using System;
using System.Globalization;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.Ride
{
    /// <summary>The -pumpTest rollers: a row down a gentle stretch of a named run with no moguls, and the drop-in above it.</summary>
    public sealed class PumpTestLine
    {
        /// <summary>how far above the rollers the rider drops in (m): he comes onto them at about 9 m/s on their hill</summary>
        const double Above = 50;

        /// <summary>null when there is no room for them</summary>
        public RollerShape Rollers { get; }
        public string Run { get; }
        /// <summary>why there are none; null when there are</summary>
        public string Problem { get; }

        PumpTestLine(RollerShape rollers, string run, string problem) { Rollers = rollers; Run = run; Problem = problem; }

        /// <summary>
        /// Down the run named <paramref name="name"/> (empty: the longest inside the bounds with room for them) on `ground`. `load`
        /// brings in the fine snow round a point (pack metres): at boot a run's moguls and 1 m heights are not there yet.
        /// </summary>
        public static PumpTestLine Lay(Features features, Box bounds, IGround ground, string name, Action<double, double> load)
        {
            if (name.Length > 0)
            {
                var run = RunStart.Find(features, name)?.Inside(bounds, ParkTestLine.Inset);
                return run == null ? new PumpTestLine(null, null, $"no run named {name} inside the pack's bounds")
                    : Down(run, ground, load) ?? new PumpTestLine(null, null, $"{name} has no straight, gentle stretch for them");
            }
            foreach (var run in RunStart.LongestFirst(features, bounds, ParkTestLine.Inset))
                if (Down(run, ground, load) is { } line) return line;
            return new PumpTestLine(null, null, "no named run has a straight, gentle stretch for them");
        }

        static PumpTestLine Down(RunStart run, IGround ground, Action<double, double> load)
        {
            foreach (var p in run.Points) load(p[0], p[1]);
            var rollers = RollerShape.Along(ground, run.Points);
            return rollers != null ? new PumpTestLine(rollers, run.Name, null) : null;
        }

        /// <summary>pack x, y and heading (radians) above the rollers, facing down them</summary>
        public double[] DropIn()
        {
            Rollers.PointAt(-Above, out double x, out double y);
            return new[] { x, y, Rollers.Heading };
        }

        /// <summary>where they are, for the console</summary>
        public string Text()
        {
            var at = DropIn();
            return string.Format(CultureInfo.InvariantCulture,
                "-pumpTest: {0} rollers of {1:F0} m, {2:F1} m high, on {3} at ({4:F0}, {5:F0}); "
                + "drop in above them with -x {6:F0} -y {7:F0} -h {8:F0}",
                Rollers.Count, Rollers.Wave, Rollers.Height, Run, Rollers.X, Rollers.Y, at[0], at[1], at[2] / Tuning.D2R);
        }
    }
}
