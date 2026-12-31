using System;
using System.Collections.Generic;
using System.Linq;

namespace SnowboardAnywhere.Sim.Tests
{
    /// <summary>Ghosts to lay a path from, on a plane falling toward +y.</summary>
    static class GhostRuns
    {
        /// <summary>down the fall line at <paramref name="v"/> m/s, winding 1.5 m either side, 10 samples a second</summary>
        public static GhostSample[] Winding(double v, double seconds) => Enumerable.Range(0, (int)(seconds * 10) + 1)
            .Select(i => new GhostSample { t = i * 0.1, x = 1.5 * Math.Sin(v * i / 200), y = v * i * 0.1, f = 1 }).ToArray();

        /// <summary>a rider's hands: down x = 0 at first, so the path passes under him, then in turns back and forth across it</summary>
        public static void Hands(Input i, Rider r)
        {
            double weave = r.Steps < 480 ? 0 : 0.5 * Math.Sin(r.Steps * Tuning.Step * 1.5);
            double back = Math.Max(-0.4, Math.Min(0.4, 0.06 * r.X));
            i.Steer = Math.Max(-1, Math.Min(1, 2 * Math.IEEERemainder(weave - back - r.Heading, 2 * Math.PI)));
            i.Skate = r.Speed < 3;
        }

        /// <summary>25 m down, a turn round 2.5 m (so each side's bank crosses the other side's path), 25 m back, at 5 m/s</summary>
        public static GhostSample[] Hairpin()
        {
            var s = new List<GhostSample>();
            void Add(double x, double y) => s.Add(new GhostSample { t = s.Count * 0.1, x = x, y = y });
            for (double y = 0; y > -25; y -= 0.5) Add(0, y);
            for (double a = 0; a < Math.PI; a += 0.2) Add(2.5 - 2.5 * Math.Cos(a), -25 - 2.5 * Math.Sin(a));
            for (double y = -25; y < 0; y += 0.5) Add(5, y);
            return s.ToArray();
        }
    }
}
