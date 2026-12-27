using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using SnowboardAnywhere.Game.Props;
using SnowboardAnywhere.Pack;

namespace SnowboardAnywhere.BuiltPreview
{
    /// <summary>every trail sign the rule finds at a resort, with its place, counted and listed for tools/signs/map.py</summary>
    static class Signs
    {
        /// <summary>a two-panel sign's width (m); the game measures each sign's own names</summary>
        const double Wide = 3;

        static string Tally<T>(IEnumerable<T> of) =>
            string.Join(", ", of.GroupBy(o => o).OrderBy(g => g.Key).Select(g => $"{g.Key} {g.Count()}"));

        public static void List(string packs, string slug, string to)
        {
            var pack = PackReader.Load(Path.Combine(packs, slug));
            pack.LoadAllTiles();
            var clock = Stopwatch.StartNew();
            var sites = TrailSignSites.Of(pack.Features);
            Console.WriteLine($"{slug}: {sites.Count} signs planned in {clock.ElapsedMilliseconds} ms "
                + $"({Tally(sites.Select(s => s.Reason))}), {sites.Sum(s => s.Panels.Count)} panels; panels a sign, how many: {Tally(sites.Select(s => s.Panels.Count))}");
            var place = new TrailSignPlace(pack.Features, slug, new PackGround(pack), Array.Empty<(double, double, double)>());
            var rows = new List<string>();
            clock.Restart();
            foreach (var s in sites)
            {
                bool ready = place.Find(s, Wide, out var spot);
                string kind = spot != null ? s.Reason.ToString() : ready ? "None" : "NoGround";
                var (x, y, h) = spot is TrailSignSpot at ? (at.X, at.Y, at.Heading) : (s.X, s.Y, s.Stations[0].Heading);
                rows.Add(FormattableString.Invariant($"{kind}\t{x:F1}\t{y:F1}\t{h * 180 / Math.PI:F0}\t{s.Panels.Count}\t{s.Id}"));
            }
            Console.WriteLine($"placed in {clock.ElapsedMilliseconds} ms: {Tally(rows.Select(r => r.Split('\t')[0]))}");
            File.WriteAllLines(Path.Combine(to, $"signs-{slug}.tsv"), rows);
        }
    }
}
