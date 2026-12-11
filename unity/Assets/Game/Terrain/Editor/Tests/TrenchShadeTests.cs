using System.IO;
using NUnit.Framework;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.Terrain.EditorTests
{
    /// <summary>
    /// The chunk vertices tell the shader how deep in a tree line's trench they are (TS Terrain.build: WORN_K x the depth
    /// over TRENCH_DEPTH, off rock, in the fraction of the mogul input's path), so it can shade the trench walls: on Vail's
    /// baked tree lines, on chunks of 8 m and finer only. Skipped without packs/vail.
    /// </summary>
    public sealed class TrenchShadeTests
    {
        [Test]
        public void TheTrenchDepthRidesInTheMogulPath()
        {
            string dir = Path.Combine(PackStream.DefaultPacksDir(), "vail");
            if (!File.Exists(Path.Combine(dir, "meta.json"))) Assert.Ignore($"no vail pack at {dir}");
            var pack = PackReader.Load(dir);
            var lines = pack.LoadTreeLines();
            if (lines == null) Assert.Ignore("this vail pack has no baked tree lines");
            var moguls = new TerrainMoguls(pack);
            var g = moguls.Ground;
            double bx = double.NaN, by = double.NaN, deepest = 0;
            foreach (var l in lines.Lines)
                for (int i = 0; i + 3 < l.P.Length; i += 4)
                {
                    double t = g.trenchAt(l.P[i], l.P[i + 1]);
                    if (t < deepest) { deepest = t; bx = l.P[i]; by = l.P[i + 1]; }
                }
            Assert.Less(deepest, -0.3, "a tree line's trench on Vail");
            double dug = System.Math.Min(1, -deepest / TreeLines.TRENCH_DEPTH);

            var v = moguls.Vertex(bx, by, 1, 0, out _);
            Assert.AreEqual(2, System.Math.Floor(v.y + 0.02), "the path stays the whole part: bumps in the geometry");
            Assert.AreEqual(Moguls.WORN_K * dug, v.y - 2, 1e-5, "the fraction is the depth");
            double halfRock = moguls.Vertex(bx, by, 4, 0.5, out _).y - 1; // a 4 m chunk: the bumps shaded only
            Assert.AreEqual(Moguls.WORN_K * dug * 0.5, halfRock, 1e-5, "half on half rock");
            Assert.AreEqual(1, moguls.Vertex(bx, by, 16, 0, out _).y, "none on a 16 m chunk");
        }
    }
}
