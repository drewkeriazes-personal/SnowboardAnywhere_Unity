using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using SnowboardAnywhere.Game.Props;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.BuiltPreview
{
    /// <summary>every trail sign the rule finds at a resort, with its place, counted and listed for tools/signs/map.py</summary>
    static class Signs
    {
        static string Tally<T>(IEnumerable<T> of) =>
            string.Join(", ", of.GroupBy(o => o).OrderBy(g => g.Key).Select(g => $"{g.Key} {g.Count()}"));

        /// <returns>1 when a sign has no place or a hand fix matches none, else 0: the program's exit code</returns>
        public static int List(string packs, string slug, string to)
        {
            var pack = PackReader.Load(Path.Combine(packs, slug));
            pack.LoadAllTiles();
            var clock = Stopwatch.StartNew();
            var sites = TrailSignSites.Of(pack.Features);
            Console.WriteLine($"{slug} {pack.Meta.Build}: {sites.Count} signs planned in {clock.ElapsedMilliseconds} ms "
                + $"({Tally(sites.Select(s => s.Reason))}), {sites.Sum(s => s.Panels.Count)} panels; panels a sign, how many: {Tally(sites.Select(s => s.Panels.Count))}");
            var font = SignFont.Parse(File.ReadAllText(Path.Combine("unity/Assets/Game/Props/Resources/SignFont.json")));
            var gates = TrialSigns.Layout(Courses.buildCourses(pack.Features, PackContract.Load("unity/Assets/StreamingAssets").Course));
            var ground = new PackGround(pack);
            var place = new TrailSignPlace(pack.Features, slug, ground, TrailSignPlace.KeepOut(pack.Meta, gates));
            var book = TrailSignBook.For(File.ReadAllText("unity/Assets/Game/Props/Resources/TrailSigns.json"), slug, Console.WriteLine);
            var rows = new List<string>();
            clock.Restart();
            foreach (var s in sites)
            {
                bool ready = place.Find(s, new TrailSignKit(s.Panels, s.Stations[0].Comes, font).Wide, book.Fixes.GetValueOrDefault(s.Id), out var spot);
                string kind = spot != null ? s.Reason.ToString() : !ground.OnMap(s.X, s.Y) ? "OffMap" : ready ? "None" : "NoGround";
                var (x, y, h) = spot is TrailSignSpot at ? (at.X, at.Y, at.Heading) : (s.X, s.Y, s.Stations[0].Comes);
                rows.Add(FormattableString.Invariant($"{kind}\t{x:F1}\t{y:F1}\t{h * 180 / Math.PI:F0}\t{s.Panels.Count}\t{s.Id}"));
            }
            Console.WriteLine($"placed in {clock.ElapsedMilliseconds} ms: {Tally(rows.Select(r => r.Split('\t')[0]))}");
            File.WriteAllLines(Path.Combine(to, $"signs-{slug}.tsv"), rows);
            var wrong = rows.Where(r => r.StartsWith("No"))
                .Concat(book.Unknown(sites.Select(s => s.Id).ToHashSet()).Select(id => $"no sign to fix: {id}")).ToList();
            foreach (string w in wrong) Console.Error.WriteLine(w);
            return wrong.Count == 0 ? 0 : 1;
        }
    }
}
