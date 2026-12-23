using System;
using System.Collections.Generic;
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
            JibShape Rail(RailTop top, double x, JibProfile k = JibProfile.Down) =>
                JibShape.Build(JibType.Rail, k, top == RailTop.Tube ? 7 : 11, x, 0, 0, 14, 0, 0, top);
            foreach (var (name, jib) in new[]
            {
                ("rail", Rail(RailTop.FlatBar, 1)), ("round", Rail(RailTop.Round, 2)), ("double", Rail(RailTop.Double, 3)),
                ("tube", Rail(RailTop.Tube, 0)), ("rainbow", Rail(RailTop.Round, 0, JibProfile.Rainbow)),
                ("box", JibShape.Build(JibType.Box, JibProfile.Down, 7.3, 0, 0, 0, 14, 0, 0.9, RailTop.Round)),
                ("box_kink", JibShape.Build(JibType.Box, JibProfile.DownFlatDown, 10, 1, 0, 0, 14, 0, 0.5, RailTop.Round)),
            })
                yield return (name, BuiltDetail.Make(f => JibKit.Build(jib, f)));
            foreach (bool road in new[] { false, true })
            {
                var m = new BuiltMesh();
                BridgeKit.Add(m, new Deck { ay = -9, by = 9, bz = 0.6, hw = road ? 3 : 5 }, road);
                yield return (road ? "bridge_road" : "bridge_run", new[] { m });
            }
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
