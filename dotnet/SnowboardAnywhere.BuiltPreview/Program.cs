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
    /// dotnet run --project dotnet/SnowboardAnywhere.BuiltPreview -- &lt;features.json&gt; &lt;out folder&gt;: the hero building,
    /// tower, chair and rail as JSON, and the table of surfaces they are drawn with
    /// </summary>
    static class Program
    {
        static int Main(string[] args)
        {
            if (args.Length < 2) { Console.Error.WriteLine("usage: BuiltPreview <features.json> <out folder>"); return 2; }
            Directory.CreateDirectory(args[1]);
            var features = Features.Parse(File.ReadAllText(args[0]));
            var dressed = new List<DressedBuilding>();
            BuildingMesh.Cells(features, new Dictionary<BuildingFeature, Shelter>(), null, new BigLodgeRule(), dressed);
            Write(args[1], "building", dressed[0].Mesh);
            Write(args[1], "tower", LiftKit.Tower(11));
            Write(args[1], "chair", LiftKit.Chair(4));
            var rail = JibShape.Build(JibType.Rail, JibProfile.Down, 11, 0, 0, 0, 14, 0, 0, RailTop.FlatBar);
            Write(args[1], "rail", RailKit.FlatBar(rail, (rail.X, rail.Y, rail.TopAt(0, out _))));
            File.WriteAllText(Path.Combine(args[1], "surfaces.json"), "[" + string.Join(",", Enumerable.Range(0,
                BuiltSurfaces.Count).Select(i =>
            {
                var l = BuiltSurfaces.Look((Surface)i);
                string name = i < BuiltSurfaces.Textures.Length ? BuiltSurfaces.Textures[i] : ((Surface)i).ToString().ToLowerInvariant();
                return FormattableString.Invariant($"{{\"name\":\"{name}\",\"repeat\":{l.Repeat},\"metallic\":{l.Metallic},\"relief\":{l.Relief},\"roughness\":{l.Roughness}}}");
            })) + "]");
            return 0;
        }

        static void Write(string dir, string name, BuiltMesh m)
        {
            string Row(IEnumerable<float> v) => "[" + string.Join(",", v.Select(x => x.ToString("G7", CultureInfo.InvariantCulture)))
                + "]";
            File.WriteAllText(Path.Combine(dir, name + ".json"), "{\"pos\":" + Row(m.Pos.SelectMany(p => new[] { p.X, p.Y, p.Z }))
                + ",\"nrm\":" + Row(m.Nrm.SelectMany(p => new[] { p.X, p.Y, p.Z })) + ",\"uv\":" + Row(m.Uv.SelectMany(p => new[] { p.u,
                    p.v }))
                + ",\"col\":" + Row(m.Col.SelectMany(c => new[] { c.r, c.g, c.b, c.a })) + ",\"tri\":[" + string.Join(",", m.Tri) + "]}");
            Console.WriteLine($"{name}: {m.Tri.Count / 3} triangles, {m.Pos.Count} vertices");
        }
    }
}
