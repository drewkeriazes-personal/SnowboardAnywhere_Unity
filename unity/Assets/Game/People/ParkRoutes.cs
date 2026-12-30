using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.People
{
    /// <summary>
    /// The ways down the parks for other riders, planned once from what was built: each line of jumps from its drop-in, on into the
    /// next line below it, clear of everything else, with a way round every jump that leaves before its run-in. A jump nobody could
    /// get round is on no route. Engine-free.
    /// </summary>
    public sealed class ParkRoutes
    {
        /// <summary>
        /// two jumps of a line are one run of jumps when the second starts within Aside of the first's line, this far on at most
        /// (m)
        /// </summary>
        const double Aside = 10, Apart = 250;
        /// <summary>
        /// a line of jumps goes on into another of its park that starts this far below its end (m), and this far to a side a
        /// metre
        /// </summary>
        const double OnMin = 15, OnMax = 700, OnSide = 0.5;
        /// <summary>a line this close below another is ridden from the one above only (m)</summary>
        const double Shared = 120;

        readonly ParkGround _ground;
        readonly List<ParkRoute> _all = new List<ParkRoute>();
        readonly List<string> _problems = new List<string>();

        public IReadOnlyList<ParkRoute> All => _all;
        /// <summary>the jumps on no route and why, for the log</summary>
        public IReadOnlyList<string> Problems => _problems;

        public ParkRoutes(ParkGround ground)
        {
            _ground = ground;
            var clock = Stopwatch.StartNew();
            foreach (var site in ground.Sites) Plan(site);
            PlannedMs = clock.Elapsed.TotalMilliseconds;
        }

        /// <summary>a run of jumps one below another on one line</summary>
        sealed class Thread
        {
            public string Name;
            public readonly List<JumpShape> Jumps = new List<JumpShape>();
            public Thread Next;
            public bool Fed;
            public JumpShape Last => Jumps[Jumps.Count - 1];
        }

        void Plan(ParkSite site)
        {
            var threads = new List<Thread>();
            foreach (var row in site.Lines)
            {
                var own = new List<Thread>();
                foreach (var jump in row.Jumps)
                {
                    var on = own.Find(t => Ahead(t.Last, jump, out double gap, out double side) && gap < Apart && Math.Abs(side) < Aside);
                    if (on == null) own.Add(on = new Thread { Name = $"{site.Name} / {row.Name}" });
                    on.Jumps.Add(jump);
                }
                threads.AddRange(own);
            }
            foreach (var t in threads)
            {
                double least = OnMax;
                foreach (var o in threads)
                    if (o != t && Ahead(t.Last, o.Jumps[0], out double gap, out double side) && gap > OnMin && gap < least
                        && Math.Abs(side) < Aside + OnSide * gap)
                    {
                        least = gap;
                        t.Next = o;
                    }
                if (t.Next != null && least < Shared) t.Next.Fed = true;
            }
            var settled = new HashSet<JumpShape>(); // the jumps that are on a route, or can be on none
            foreach (var t in threads) if (!t.Fed) Add(site, t, 0, settled);
            // what was to be ridden from above, where there is no way down to it from there, starts a route of its own
            foreach (var t in threads)
                for (int i; (i = t.Jumps.FindIndex(j => !settled.Contains(j))) >= 0;) Add(site, t, i, settled);
        }

        /// <summary>whether `next` starts past the end of `jump`: how far on, and how far to the right of its line</summary>
        public static bool Ahead(JumpShape jump, JumpShape next, out double gap, out double side)
        {
            jump.Local(next.X, next.Y, out double s, out side);
            gap = s - jump.EndS;
            return gap > -1;
        }

        /// <summary>
        /// The route down a line from its jump `from`, and on down the lines below it as far as there is a way. A jump of its own line
        /// with no way round is left out and the rest are planned without it; one further down only ends the route above its line, which
        /// is then tried by itself
        /// </summary>
        void Add(ParkSite site, Thread first, int from, HashSet<JumpShape> done)
        {
            string name = first.Name;
            if (from > 0) name += string.Format(CultureInfo.InvariantCulture, " from jump {0}", from + 1);
            var own = first.Jumps.GetRange(from, first.Jumps.Count - from);
            var below = new List<Thread>();
            for (var next = first.Next; next != null; next = next.Next) below.Add(next);
            while (own.Count > 0)
            {
                var jumps = own.Concat(below.SelectMany(t => t.Jumps)).ToList();
                var draft = new ParkDraft(_ground, site, jumps);
                Drafts++;
                if (draft.Make(name, _problems) is ParkRoute route)
                {
                    _all.Add(route);
                    done.UnionWith(jumps);
                    return;
                }
                // the jump it cannot have: the one it is stuck at, or the next where there is no way on
                int bad = draft.Stuck + (draft.NoWayOn ? 1 : 0);
                if (bad >= own.Count)
                {
                    int keep = 0;
                    for (int n = own.Count; keep < below.Count && n + below[keep].Jumps.Count <= bad; keep++) n += below[keep].Jumps.Count;
                    below.RemoveRange(keep, below.Count - keep);
                }
                else if (draft.NoWayOn)
                {
                    own.RemoveRange(bad, own.Count - bad);
                    below.Clear();
                }
                else
                {
                    done.Add(own[bad]);
                    _problems.Add(string.Format(CultureInfo.InvariantCulture, "{0}: jump {1} is left out, {2}", name,
                        first.Jumps.IndexOf(own[bad]) + 1, draft.Why));
                    own.RemoveAt(bad);
                }
            }
            _problems.Add(name + ": no route");
        }

        /// <summary>how many tries the planning took, and how long (ms)</summary>
        public int Drafts { get; private set; }
        public double PlannedMs { get; private set; }

        /// <summary>one line for the log</summary>
        public string Text()
        {
            var routes = _all.Select(r => string.Format(CultureInfo.InvariantCulture, "{0} ({1} jumps, {2:F0} m)",
                r.Name, r.Stops.Sum(s => s.Jumps.Count), r.End - r.Start));
            return string.Format(CultureInfo.InvariantCulture, "[park riders] {0} routes, planned in {1:F0} ms and {2} tries: {3}",
                _all.Count, PlannedMs, Drafts, string.Join("; ", routes));
        }
    }
}
