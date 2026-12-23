using System;
using System.Collections.Generic;
using System.Linq;
using SnowboardAnywhere.Game.Buildings;
using SnowboardAnywhere.Game.World.Built;
using SnowboardAnywhere.Pack;

namespace SnowboardAnywhere.BuiltPreview
{
    /// <summary>
    /// Real spots of the packs to look at: each the buildings within reach of a named one, set on level ground (the preview has
    /// no terrain) with that building's first corner at the origin. `name`-near is the woodwork of the ones close by.
    /// </summary>
    static class Places
    {
        static readonly (string name, string slug, string at, double reach, bool level)[] Spots =
        {
            ("building", "vail", "Wall Street Building", 1, true),
            ("vail", "vail", "Wall Street Building", 260, true),
            ("breckenridge", "breckenridge", "The Gold Pan Saloon", 260, true),
            ("lodge", "vail", "Two Elk Lodge", 1, false),
            ("nest", "vail", "Eagle", 1, false),
        };

        public static IEnumerable<(string name, BuiltMesh mesh)> All(Func<string, Features> pack)
        {
            foreach (var (name, slug, at, reach, level) in Spots)
            {
                var f = pack(slug);
                var from = f.Buildings.First(b => b.Name != null && b.Name.StartsWith(at));
                var near = f.Buildings.Where(b => b == from || Off(b, from) < reach).ToList();
                if (level) foreach (var b in near) (b.ZBase, b.ZMax) = (0, 0);
                var town = new BuildingMesh(level ? near : f.Buildings, Shelters.Find(f.Buildings, Shelters.Stations(f.Lifts)),
                    new BigLodgeRule(), BuildingDress.RegionOf(slug));
                var here = town.Plans.Where(p => near.Any(b => b.Points[0][0] == p.Points[0][0] && b.Points[0][1] == p.Points[0][1]
                    || b.Points[^1][0] == p.Points[0][0] && b.Points[^1][1] == p.Points[0][1])).ToList();
                var origin = (from.Points[0][0], from.Points[0][1], from.ZMax ?? from.ZBase);
                BuiltMesh mesh = new BuiltMesh(), shapes = new BuiltMesh();
                foreach (var p in here) new BuildingKit(p, mesh, origin).Whole(shapes);
                mesh.Append(shapes);
                yield return (name, mesh);
                yield return (name + "-near", BuildingMesh.Near(here.Where(p => Math.Abs(p.Points[0][0] - origin.Item1) < 110
                    && Math.Abs(p.Points[0][1] - origin.Item2) < 110).ToList(), origin));
            }
        }

        static double Off(BuildingFeature a, BuildingFeature b) => Math.Sqrt(Math.Pow(a.Points[0][0] - b.Points[0][0], 2)
            + Math.Pow(a.Points[0][1] - b.Points[0][1], 2));
    }
}
