using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using SnowboardAnywhere.Game.Props;
using SnowboardAnywhere.Pack;

namespace SnowboardAnywhere.SignPlan
{
    /// <summary>every sign the game's rule asks for at a resort, stood by the game's rule, as the pack writes them</summary>
    public static class Planner
    {
        /// <param name="fixes">by sign id, as the game's hand file has them</param>
        /// <param name="trees">the drawn trees near the signs; null when they are not known</param>
        /// <param name="bowls">the ways into the bowls; null when they are not known</param>
        public static PlannedSigns Plan(Features features, string slug, IPropGround ground,
            IEnumerable<(double x, double y, double r)> keepOut, SignFont font, IReadOnlyDictionary<string, TrailSignFix> fixes,
            Func<IEnumerable<TrailSignSite>, SignTrees> trees = null, TrailGrading grading = TrailGrading.NorthAmerica,
            Func<BowlWays> bowls = null)
        {
            var plan = new PlannedSigns();
            var clock = Stopwatch.StartNew();
            double Lap() { double ms = clock.Elapsed.TotalMilliseconds; clock.Restart(); return ms; }
            var ways = bowls?.Invoke();
            var sites = TrailSignSites.Of(features, ways);
            plan.Took.Rule = Lap();
            var place = new TrailSignPlace(features, slug, ground, keepOut, trees?.Invoke(sites));
            plan.Took.Trees = Lap();
            var noPlace = new HashSet<string>();
            double Wide(TrailSignSite site) => new TrailSignKit(site.Panels, site.Stations[0].Comes, font, 1, grading).Wide;
            foreach (var site in sites)
            {
                fixes.TryGetValue(site.Id, out var fix);
                if (fix?.Hide == true) continue;
                double wide = Wide(site);
                clock.Restart();
                bool ready = place.Find(site, wide, fix, out var spot);
                var stood = spot is TrailSignSpot found ? place.WithBowls(site, found, Wide) : site;
                noPlace.UnionWith(site.Bowls.Select(p => p.Name).Except(stood.Panels.Select(p => p.Name)));
                double took = Lap();
                (plan.Took.Place, plan.Took.Slowest) = (plan.Took.Place + took, Math.Max(plan.Took.Slowest, took));
                if (spot is TrailSignSpot at)
                {
                    plan.TrailSigns.Signs.Add(Sign(stood, at));
                    if (fix?.X != null)
                        plan.FixWarnings.AddRange(place.Doubts(stood, at, Wide(stood))
                            .Select(w => new PlannedSigns.FixWarning { Id = site.Id, Why = w }));
                    continue;
                }
                noPlace.UnionWith(site.Panels.Select(p => p.Name));
                plan.TrailSigns.Left.Add(new PackTrailSignLeft
                {
                    Id = site.Id, X = Math.Round(site.X, 1), Y = Math.Round(site.Y, 1),
                    Why = ready ? place.Why(site, wide) : TrailSignLeftWhy.NoGround,
                });
            }
            plan.UnknownFixes.AddRange(fixes.Keys.Except(sites.Select(s => s.Id)).OrderBy(id => id, StringComparer.Ordinal));
            plan.Partly = place.Partly;
            Count(features, plan, noPlace, ways);
            return plan;
        }

        static void Count(Features features, PlannedSigns plan, ICollection<string> noPlace, BowlWays ways)
        {
            var signed = new HashSet<string>(plan.TrailSigns.Signs.SelectMany(s => s.Panels).Where(p => p.Kind == TrailPanelKind.Run)
                .Select(p => p.Name));
            foreach (var run in features.Runs.Where(RunLines.Signs).GroupBy(r => r.Name).OrderBy(g => g.Key, StringComparer.Ordinal))
            {
                plan.Runs.Named++;
                if (signed.Contains(run.Key)) { plan.Runs.Signed++; continue; }
                plan.Runs.Unsigned.Add(new PlannedSigns.UnsignedRun
                {
                    Name = run.Key,
                    Why = noPlace.Contains(run.Key) ? PlannedSigns.UnsignedWhy.NoPlace : Why(run, ways),
                });
            }
        }

        static PlannedSigns.UnsignedWhy Why(IGrouping<string, RunFeature> run, BowlWays ways)
        {
            var why = run.Select(RunLines.Why).ToList();
            if (why.Contains(null)) return PlannedSigns.UnsignedWhy.Other;
            var line = why.Min().Value;
            if (line != NoLine.Area || ways == null) return (PlannedSigns.UnsignedWhy)line;
            return ways.Why(run.Key) switch
            {
                BowlWhy.Lesson => PlannedSigns.UnsignedWhy.Lesson, BowlWhy.Climb => PlannedSigns.UnsignedWhy.Climb,
                BowlWhy.Far => PlannedSigns.UnsignedWhy.Far, BowlWhy.HasWay => PlannedSigns.UnsignedWhy.Other,
                _ => PlannedSigns.UnsignedWhy.Area,
            };
        }

        static PackTrailSign Sign(TrailSignSite site, TrailSignSpot at)
        {
            var sign = new PackTrailSign
            {
                Id = site.Id, Reason = site.Reason, X = Math.Round(at.X, 1), Y = Math.Round(at.Y, 1), Heading = Degrees(at.Heading),
            };
            sign.Panels.AddRange(site.Panels.Select(p => new PackTrailPanel
            {
                Name = p.Name, Kind = p.Kind, Difficulty = p.Difficulty, Groomed = p.Groomed,
                Leaves = Leaves(p.Leaves, at.Heading, sign.Heading),
            }));
            return sign;
        }

        static int Degrees(double radians) => Turned((int)Math.Round(radians * 180 / Math.PI));

        static int Turned(int degrees) => (degrees % 360 + 360) % 360;

        /// <summary>
        /// `leaves` in whole degrees, with the arrow the game draws before anything is rounded. Rounding both headings turns one
        /// from the other by a degree at most, and an arrow changes at a half degree (22.5), so a degree back is always enough.
        /// </summary>
        /// <param name="heading">the sign's (radians), and `rounded` as it is written (degrees)</param>
        public static int Leaves(double leaves, double heading, double rounded)
        {
            int arrow = TrailSignSites.Arrow(leaves, heading), near = Degrees(leaves);
            return new[] { near, near - 1, near + 1 }.Select(Turned)
                .First(d => TrailSignSites.Arrow(d * Math.PI / 180, rounded * Math.PI / 180) == arrow);
        }
    }
}
