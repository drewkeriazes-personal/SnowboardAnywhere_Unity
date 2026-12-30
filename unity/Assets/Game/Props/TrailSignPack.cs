using System;
using System.Collections.Generic;
using System.Linq;
using SnowboardAnywhere.Pack;

namespace SnowboardAnywhere.Game.Props
{
    /// <summary>the trail signs a pack carries, as the signs <see cref="TrailSigns"/> stands: each with its place already found</summary>
    public static class TrailSignPack
    {
        const double Deg = Math.PI / 180;

        /// <summary>a sign with no panel is left out: there is nothing to draw</summary>
        public static IEnumerable<(TrailSignSite site, TrailSignSpot spot)> Read(TrailSignsBlock block) =>
            block.Signs.Where(s => s.Panels.Count > 0).Select(s =>
            {
                var spot = new TrailSignSpot(s.X, s.Y, s.Heading * Deg);
                (double, double) Up(double back) => (s.X - Math.Sin(spot.Heading) * back, s.Y - Math.Cos(spot.Heading) * back);
                var site = new TrailSignSite
                {
                    Id = s.Id, Reason = s.Reason,
                    Stations = new[] { new TrailStation(s.X, s.Y, spot.Heading, Up(TrailSignSites.ReadFrom), Up(TrailSignSites.ReadLast)) },
                    Panels = s.Panels.Select(p => new TrailPanel
                    {
                        Name = p.Name, Kind = p.Kind, Difficulty = p.Difficulty, Groomed = p.Groomed, Leaves = p.Leaves * Deg,
                    }).ToList(),
                };
                return (site, spot);
            });
    }
}
