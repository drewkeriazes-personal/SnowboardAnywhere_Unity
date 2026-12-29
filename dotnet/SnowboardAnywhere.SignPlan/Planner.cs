using System;
using System.Collections.Generic;
using System.Linq;
using SnowboardAnywhere.Game.Props;
using SnowboardAnywhere.Pack;

namespace SnowboardAnywhere.SignPlan
{
    /// <summary>every sign the game's rule asks for at a resort, stood by the game's rule, as the pack writes them</summary>
    public static class Planner
    {
        /// <param name="fixes">by sign id, as the game's hand file has them</param>
        public static PlannedSigns Plan(Features features, string slug, IPropGround ground,
            IEnumerable<(double x, double y, double r)> keepOut, SignFont font, IReadOnlyDictionary<string, TrailSignFix> fixes)
        {
            var plan = new PlannedSigns();
            var lines = RunLines.Of(features);
            var sites = TrailSignSites.Of(features, lines);
            var place = new TrailSignPlace(features, slug, ground, keepOut);
            foreach (var site in sites)
            {
                fixes.TryGetValue(site.Id, out var fix);
                if (fix?.Hide == true) continue;
                bool ready = place.Find(site, new TrailSignKit(site.Panels, site.Stations[0].Comes, font).Wide, fix, out var spot);
                if (spot is TrailSignSpot at) plan.TrailSigns.Signs.Add(Sign(site, at));
                else plan.TrailSigns.Left.Add(new PackTrailSignLeft
                {
                    Id = site.Id,
                    Why = !ground.OnMap(site.X, site.Y) ? TrailSignLeftWhy.OffMap
                        : ready ? TrailSignLeftWhy.NoRoom : TrailSignLeftWhy.NoGround,
                });
            }
            plan.UnknownFixes.AddRange(fixes.Keys.Except(sites.Select(s => s.Id)).OrderBy(id => id, StringComparer.Ordinal));
            plan.Runs.Named = lines.Select(l => l.Name).Distinct().Count();
            plan.Runs.Signed = plan.TrailSigns.Signs.SelectMany(s => s.Panels).Where(p => p.Kind == TrailPanelKind.Run)
                .Select(p => p.Name).Distinct().Count();
            return plan;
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
