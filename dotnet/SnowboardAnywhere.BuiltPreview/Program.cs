using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using SnowboardAnywhere.Game.Buildings;
using SnowboardAnywhere.Game.Lifts;
using SnowboardAnywhere.Game.Props;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Game.World.Built;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.BuiltPreview
{
    /// <summary>
    /// dotnet run --project dotnet/SnowboardAnywhere.BuiltPreview -- &lt;packs folder&gt; &lt;out folder&gt;: pieces of Vail and
    /// Breckenridge (<see cref="Places"/>), the lifts' pieces and a rail as JSON, and the tables they are drawn with
    /// </summary>
    static class Program
    {
        static int Main(string[] args)
        {
            if (args.Length < 2) { Console.Error.WriteLine("usage: BuiltPreview <packs folder> <out folder> [--cost | --signs <slug>]"); return 2; }
            Directory.CreateDirectory(args[1]);
            int signs = Array.IndexOf(args, "--signs");
            if (signs > 0) { Signs.List(args[0], args[signs + 1], args[1]); return 0; }
            Features Pack(string slug) => Features.Parse(File.ReadAllText(Path.Combine(args[0], slug, "features.json")));
            var features = Pack("vail");
            foreach (var (name, mesh) in Places.All(Pack)) Write(args[1], name, mesh);
            Write(args[1], "tower", BuiltDetail.Make(f => LiftKit.Tower(11, f)));
            Write(args[1], "chair", BuiltDetail.Make(f => LiftKit.Chair(4, f)));
            Write(args[1], "cabin", BuiltDetail.Make(LiftKit.CabinShell));
            Write(args[1], "cabin_glass", LiftKit.CabinGlass());
            foreach (StationKind k in Enum.GetValues(typeof(StationKind)))
                Write(args[1], $"{k}_station".ToLowerInvariant(), BuiltDetail.Make(f => LiftKit.Station(k, f)));
            Write(args[1], "gondola_tower", BuiltDetail.Make(f => LiftKit.Tower(14, f, LiftRuntime.GONDOLA_GAUGE / 2)));
            Write(args[1], "sheltered_station", BuiltDetail.Make(f => LiftKit.Sheltered(3.5, -5.5, f)));
            Write(args[1], "surface_tower", BuiltDetail.Make(f => LiftKit.SurfaceTower(4.5, f)));
            Write(args[1], "tbar", BuiltDetail.Make(f => LiftKit.Tow(true, f)));
            Write(args[1], "platter", BuiltDetail.Make(f => LiftKit.Tow(false, f)));
            Write(args[1], "carpet", LiftKit.Carpet(Enumerable.Range(0, 6).Select(i => new Float3(0, 0, 4 * i)).ToList()));
            foreach (var (name, levels) in Props.Pieces()) Write(args[1], name, levels);
            Props.Gateway(args[0], args[1], levels => Write(args[1], "gateway", levels), Row);
            File.WriteAllText(Path.Combine(args[1], "levels.json"), "[" + string.Join(",", Enumerable.Range(0, BuiltDetail.Levels)
                .Select(i => BuiltDetail.Finest(i).ToString(CultureInfo.InvariantCulture))) + "]");
            if (args.Contains("--cost"))
            {
                foreach (string slug in new[] { "vail", "breckenridge" }) Cost.Village(slug, Pack(slug));
                Cost.Lifts(features, "unity/Assets/StreamingAssets");
                Props.Cost(features);
            }
            File.WriteAllText(Path.Combine(args[1], "paints.json"), Row(Facade.Paints.SelectMany(p => new[] { p.Trim, p.Sash, p.Leaf })
                .SelectMany(c => new[] { c.R, c.G, c.B })));
            File.WriteAllText(Path.Combine(args[1], "surfaces.json"), "[" + string.Join(",", Enumerable.Range(0,
                BuiltSurfaces.Count).Select(i =>
            {
                var l = BuiltSurfaces.Look((Surface)i);
                string name = i < BuiltSurfaces.Textures.Length ? BuiltSurfaces.Textures[i] : ((Surface)i).ToString().ToLowerInvariant();
                return FormattableString.Invariant($"{{\"name\":\"{name}\",\"repeat\":{l.Repeat},\"metallic\":{l.Metallic},\"relief\":{l.Relief},\"roughness\":{l.Roughness}}}");
            })) + "]");
            return 0;
        }

        /// <summary>the near mesh as `name`, the far ones as `name`-1 on</summary>
        static void Write(string dir, string name, BuiltMesh[] levels)
        {
            for (int i = 0; i < levels.Length; i++) Write(dir, i == 0 ? name : $"{name}-{i}", levels[i]);
        }

        static string Row(IEnumerable<float> v) => "[" + string.Join(",", v.Select(x => x.ToString("G7", CultureInfo.InvariantCulture)))
            + "]";

        static void Write(string dir, string name, BuiltMesh m)
        {
            var walls = m.Walls.Concat(Enumerable.Repeat(default(Facade), m.Walls.Count > 0 ? m.Pos.Count - m.Walls.Count : 0));
            string grid = m.Walls.Count == 0 ? "" : ",\"grid\":" + Row(walls.SelectMany(w => w.Bay > 0
                ? new[] { (float)w.Bay, (float)w.High, w.Code, w.Ends } : new float[4]));
            File.WriteAllText(Path.Combine(dir, name + ".json"), "{\"pos\":" + Row(m.Pos.SelectMany(p => new[] { p.X, p.Y, p.Z }))
                + ",\"nrm\":" + Row(m.Nrm.SelectMany(p => new[] { p.X, p.Y, p.Z })) + ",\"uv\":" + Row(m.Uv.SelectMany(p => new[] { p.u,
                    p.v }))
                + ",\"col\":" + Row(m.Col.SelectMany(c => new[] { c.r, c.g, c.b, c.a })) + ",\"tri\":[" + string.Join(",", m.Tri) + "]" + grid + "}");
            Console.WriteLine($"{name}: {m.Tri.Count / 3} triangles, {m.Pos.Count} vertices");
        }
    }
}
