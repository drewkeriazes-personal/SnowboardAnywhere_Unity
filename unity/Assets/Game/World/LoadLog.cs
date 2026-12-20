using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;

namespace SnowboardAnywhere.Game.World
{
    /// <summary>One named part of a load: when it started and how long it took, ms on the load's clock.</summary>
    public readonly struct LoadStep
    {
        public readonly string Name;
        public readonly double StartMs, Ms;

        public LoadStep(string name, double startMs, double ms)
        {
            Name = name;
            StartMs = startMs;
            Ms = ms;
        }
    }

    /// <summary>
    /// A load's named steps, timed in ms from the player's launch: what the `App: load:` line and the `-perf` report
    /// print (docs/dev/testing.md > Perf budgets). Port of game/src/core/loadSteps.ts, whose `load: &lt;step&gt;`
    /// measures sat on the page's performance timeline; here the App owns one log per load and hands it to the parts
    /// that build.
    /// </summary>
    public sealed class LoadLog
    {
        readonly List<LoadStep> _steps = new List<LoadStep>();
        /// <summary>the Stopwatch timestamp of ms 0</summary>
        readonly long _origin;

        /// <param name="msSinceLaunch">how long the player has run when the log is made (0: the clock starts now)</param>
        public LoadLog(double msSinceLaunch)
        {
            _origin = Stopwatch.GetTimestamp() - (long)(msSinceLaunch * Stopwatch.Frequency / 1000);
        }

        public IReadOnlyList<LoadStep> Steps => _steps;
        public double NowMs => (Stopwatch.GetTimestamp() - _origin) * 1000.0 / Stopwatch.Frequency;
        /// <summary>the Stopwatch timestamp of a time on this log's clock (to cut the tile log at it)</summary>
        public long TimestampAt(double ms) => _origin + (long)(ms * Stopwatch.Frequency / 1000);

        /// <summary>a step from <paramref name="startMs"/> to now</summary>
        public void Add(string step, double startMs) => _steps.Add(new LoadStep(step, startMs, NowMs - startMs));

        /// <summary>each step as `name start +ms`, whole ms, for the log</summary>
        public override string ToString() => string.Join(", ",
            _steps.Select(s => string.Format(CultureInfo.InvariantCulture, "{0} {1:F0} +{2:F0}", s.Name, s.StartMs, s.Ms)));

        /// <summary><paramref name="build"/> timed as a step; one that throws is timed too, and the throw passes on</summary>
        public void Timed(string step, Action build)
        {
            double t0 = NowMs;
            try { build(); }
            finally { Add(step, t0); }
        }
    }
}
