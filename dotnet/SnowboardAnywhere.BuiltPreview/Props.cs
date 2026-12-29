using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using SnowboardAnywhere.Game.Props;
using SnowboardAnywhere.Game.Roads;
using SnowboardAnywhere.Game.World.Built;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.BuiltPreview
{
    /// <summary>the park's rails and boxes and the two makes of bridge, for tools/built/preview.py</summary>
    static class Props
    {
        public static IEnumerable<(string name, BuiltMesh[] levels)> Pieces()
        {
            JibShape Rail(RailTop top, double x) =>
                JibShape.Build(JibType.Rail, JibProfile.Down, top == RailTop.Tube ? 7 : 11, x, 0, 0, 14, 0, 0, top);
            foreach (var (name, jib) in new[]
            {
                ("rail", Rail(RailTop.FlatBar, 1)), ("round", Rail(RailTop.Round, 2)), ("double", Rail(RailTop.Double, 3)),
                ("tube", Rail(RailTop.Tube, 0)),
                ("box", JibShape.Build(JibType.Box, JibProfile.Down, 7.3, 0, 0, 0, 14, 0, 0.9, RailTop.Round)),
            })
                yield return (name, BuiltDetail.Make(f => JibKit.Build(jib, f)));
            foreach (bool road in new[] { false, true })
            {
                var m = new BuiltMesh();
                BridgeKit.Add(m, new Deck { ay = -9, by = 9, bz = 0.6, hw = road ? 3 : 5 }, road);
                yield return (road ? "bridge_road" : "bridge_run", new[] { m });
            }
        }

        /// <summary>Vail's gateway on level snow, and its lettering as a flat mesh over SignFont.png ("print": true)</summary>
        public static void Gateway(string packs, string to, Action<BuiltMesh[]> write, Func<IEnumerable<float>, string> row)
        {
            var g = PackReader.Load(Path.Combine(packs, "vail")).Meta.Gateways[0];
            var font = SignFont.Parse(File.ReadAllText("unity/Assets/Game/Props/Resources/SignFont.json"));
            var kit = new GatewayKit(g.Span, g.Clearance, g.Text, g.Sub, font);
            write(BuiltDetail.Make(f => kit.Build(0, 0, f).mesh));
            var print = kit.Build(0, 0).print;
            File.WriteAllText(Path.Combine(to, "gateway_print.json"), "{\"print\":true,\"pos\":" + // each glyph a hair nearer than the last: Blender has no drawing order
                row(print.Pos.SelectMany((p, i) => new[] { p.X, p.Y, p.Z - i / 4 * 5e-5f }))
                + ",\"nrm\":" + row(print.Pos.SelectMany(p => new[] { 0f, 0, -1 })) + ",\"uv\":" + row(print.Uv.SelectMany(p => new[] { p.u, p.v }))
                + ",\"col\":" + row(print.Col.SelectMany(c => new[] { c.r, c.g, c.b, 0 })) + ",\"tri\":[" + string.Join(",", print.Tri) + "]}");
        }

        /// <summary>a 9 m rail and a 7.3 m box of every make, near and far, and all of the pack's tagged bridges</summary>
        public static void Cost(Features features)
        {
            foreach (var (name, levels) in Pieces().Where(p => p.levels.Length > 1))
                Console.WriteLine($"{name}: {string.Join(" / ", levels.Select(l => l.Tri.Count / 3))} triangles a level");
            var all = new BuiltMesh();
            int n = 0;
            void Add(double[][] p, double hw, bool road)
            {
                double[] a = p[0], b = p[^1];
                BridgeKit.Add(all, new Deck { ax = a[0], ay = a[1], az = a[2], bx = b[0], by = b[1], bz = b[2], hw = hw }, road);
                n++;
            }
            foreach (var r in features.Runs.Where(r => r.Bridge)) Add(r.Points, 5, false);
            foreach (var r in features.Roads.Where(r => r.Bridge)) Add(r.Points, 3, true);
            Console.WriteLine($"the pack's {n} tagged bridges: {all.Tri.Count / 3} triangles, {all.Pos.Count} vertices, one draw");
        }
    }
}
