using System;
using System.Collections.Generic;
using System.Linq;
using SnowboardAnywhere.Game.Buildings;
using SnowboardAnywhere.Game.Lifts;
using SnowboardAnywhere.Game.World.Built;
using SnowboardAnywhere.Pack;

namespace SnowboardAnywhere.BuiltPreview
{
    /// <summary>
    /// The triangles a view would draw with the look on every building and lift in the pack, by level at each one's distance
    /// </summary>
    static class Cost
    {
        /// <summary>a 60 degree view</summary>
        static readonly double TanHalf = Math.Tan(Math.PI / 6);

        /// <summary>every building of a pack, and the woodwork round the busiest spot in it</summary>
        public static void Village(string slug, Features f)
        {
            var town = new BuildingMesh(f.Buildings, Shelters.Find(f.Buildings, Shelters.Stations(f.Lifts)), new BigLodgeRule(),
                BuildingDress.RegionOf(slug));
            var cells = town.Cells();
            const double Size = BuildingMesh.TileSize;
            var tiles = town.Binned(Size).Select(b => ((b.key.x + 0.5) * Size, (b.key.y + 0.5) * Size,
                count: BuildingMesh.Near(b.plans, town.Middle(b.key, Size)).Tri.Count / 3)).ToList();
            var rings = tiles.Select(at => tiles.Where(t => Math.Sqrt((t.Item1 - at.Item1) * (t.Item1 - at.Item1)
                + (t.Item2 - at.Item2) * (t.Item2 - at.Item2)) < NearTiles.Shown).ToList()).ToList();
            // what a 60 degree view, 91.5 across, can see of a ring: a square counts if any of it may be in sight
            int seen = 0;
            for (int i = 0; i < tiles.Count; i++)
                for (double turn = 0; turn < 2 * Math.PI; turn += Math.PI / 12)
                    seen = Math.Max(seen, rings[i].Count(t =>
                    {
                        double dx = t.Item1 - tiles[i].Item1, dy = t.Item2 - tiles[i].Item2, away = Math.Sqrt(dx * dx + dy * dy);
                        double off = Math.Abs(Math.IEEERemainder(Math.Atan2(dy, dx) - turn, 2 * Math.PI));
                        return away < Size || off < 45.75 * Math.PI / 180 + Math.Asin(Size * 0.707 / away);
                    }));
            Console.WriteLine($"{slug}: {town.Plans.Count:N0} buildings in {cells.Count} cells, {cells.Sum(c => c.Mesh.Tri.Count / 3):N0} "
                + $"triangles ({cells.Sum(c => c.Plain / 3):N0} on Low), {cells.Sum(c => c.Mesh.Pos.Count):N0} vertices; woodwork at worst "
                + $"{rings.Max(r => r.Sum(t => t.count)):N0} triangles, {rings.Max(r => r.Count)} tiles all round, {seen} draws in view");
        }

        /// <summary>
        /// Every lift in the pack (`contract`: the folder of the shipped contract), as LiftCarriers gathers it: the worst view
        /// from any lift's foot, middle or top, in eight directions, 16:9, main and shadow passes
        /// </summary>
        public static void Lifts(Features features, string contract)
        {
            const double Shadows = 460, Wide = 46; // the PC's shadow distance (m), half the view across (degrees)
            var made = new Dictionary<string, BuiltMesh[]>();
            BuiltMesh[] Piece(string key, Func<double, BuiltMesh> make) =>
                made.TryGetValue(key, out var p) ? p : made[key] = BuiltDetail.Make(make);
            var rule = PackContract.Load(contract).LiftTowers;
            var lifts = new List<(LiftRuntime run, List<(BuiltMesh[] piece, double x, double y)> at)>();
            foreach (var f in features.Lifts.Where(f => f.Stations.Length > 1))
            {
                // no ground: the pack's own towers, and none added where the snow comes near the rope
                var run = LiftRuntime.Build(f, (x, y) => double.NaN, rule);
                if (run.nCarriers == 0) continue;
                bool surface = run.Station == StationKind.Surface;
                var at = run.towers.Select(t => (Piece($"{surface} {t[3]} {run.gauge}", d => surface ? LiftKit.SurfaceTower(t[3], d)
                    : LiftKit.Tower(t[3], d, run.gauge / 2)), t[0], t[1])).ToList();
                foreach (var s in new[] { f.Stations[0], f.Stations[^1] })
                    at.Add((Piece($"{run.Station}", d => LiftKit.Station(run.Station, d)), s[0], s[1]));
                bool cabin = run.Station == StationKind.Gondola;
                var carrier = surface ? Piece("tow", d => LiftKit.Tow(false, d)) : cabin ? Piece("cabin", LiftKit.CabinShell)
                    : Piece($"{run.seats} seats", d => LiftKit.Chair(run.seats, d));
                var p = new double[3];
                for (int k = 0; k < run.nCarriers; k++)
                {
                    run.CarrierAt(k, 0, p);
                    at.Add((carrier, p[0], p[1]));
                    // one level: a far copy is not drawn at all
                    if (cabin) at.Add((Piece("glass", d => d > 0 ? new BuiltMesh() : LiftKit.CabinGlass()), p[0], p[1]));
                }
                lifts.Add((run, at));
            }
            (long triangles, int draws, string where) most = (0, 0, ""), busiest = (0, 0, "");
            foreach (var (run, _) in lifts)
                foreach (var eye in new[] { run.bottom, run.curve[run.curve.Length / 2], run.top })
                    for (int turn = 0; turn < 360; turn += 45)
                    {
                        long triangles = 0;
                        var draws = new HashSet<(BuiltMesh[], int, bool)>();
                        double Away(double x, double y) => Math.Sqrt((x - eye[0]) * (x - eye[0]) + (y - eye[1]) * (y - eye[1]));
                        bool Ahead(double x, double y) =>
                            Math.Abs(Math.IEEERemainder(Math.Atan2(x - eye[0], y - eye[1]) * 180 / Math.PI - turn, 360)) < Wide;
                        foreach (var (_, at) in lifts)
                        {
                            if (!at.Any(a => Ahead(a.x, a.y) || Away(a.x, a.y) < Shadows)) continue;
                            foreach (var (piece, x, y) in at)
                                for (int level = 0; level < piece.Length; level++)
                                {
                                    if (piece[level].Tri.Count == 0 || !BuiltDetail.Drawn(level, Away(x, y), TanHalf)) continue;
                                    foreach (bool shadow in new[] { false, true })
                                    {
                                        if (shadow && (BuiltDetail.From(level, TanHalf) > Shadows || piece[1].Tri.Count == 0)) continue;
                                        triangles += piece[level].Tri.Count / 3;
                                        draws.Add((piece, level, shadow));
                                    }
                                }
                        }
                        var view = (triangles, draws.Count, $"{run.feature.Name}, {eye[0]:F0} {eye[1]:F0} toward {turn}");
                        if (triangles > most.triangles) most = view;
                        if (draws.Count > busiest.draws) busiest = view;
                    }
            Console.WriteLine($"{lifts.Count} lifts: most triangles {most.triangles:N0} in {most.draws} draws ({most.where}), "
                + $"most draws {busiest.draws} for {busiest.triangles:N0} ({busiest.where})");
        }

        static void Say(string what, List<(BuiltMesh[] levels, double x, double y)> at, double x, double y)
        {
            long all = 0, drawn = 0, farthest = 0;
            var count = new int[BuiltDetail.Levels];
            foreach (var (levels, px, py) in at)
            {
                double d = Math.Sqrt((px - x) * (px - x) + (py - y) * (py - y));
                int level = BuiltDetail.At(d, TanHalf);
                all += levels[0].Tri.Count / 3;
                drawn += levels[level].Tri.Count / 3;
                farthest += levels[^1].Tri.Count / 3;
                count[level]++;
            }
            Console.WriteLine($"{what}: all near {all:N0}, all farthest {farthest:N0}, by distance {drawn:N0} "
                + $"({string.Join("/", count)} a level)");
        }
    }
}
