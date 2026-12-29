using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.EngineFree.Tests;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Pack;

namespace SnowboardAnywhere.Game.Trees.Tests
{
    /// <summary>
    /// The forest check's number (docs/dev/testing.md > Forest check): the crown cover the game draws on High round each
    /// point of fixtures/forest/&lt;pack&gt;.json, built by the production generator, inside the band round the lidar's canopy share stored
    /// there. A missing pack is ignored, so CI (synth only) never runs the Vail case; tools/office/check.mjs does.
    /// </summary>
    public class ForestCoverTests
    {
        /// <summary>the Forest setting on High (Settings.ApplyQuality): every stem the stands hold</summary>
        const double High = 1;
        /// <summary>the most of the cover the lift lines may take: a cut line is narrow, so more means the cut is too wide</summary>
        const double LiftShare = 0.02;

        static IEnumerable<string> Packs() => Directory.GetFiles(Path.Combine(Repo.Root, "fixtures", "forest"), "*.json")
            .Select(Path.GetFileNameWithoutExtension).OrderBy(s => s, StringComparer.Ordinal);

        [TestCaseSource(nameof(Packs))]
        public void DrawnCoverOnHighIsTheLidarCanopy(string slug)
        {
            string file = Path.Combine(Repo.Root, "fixtures", "forest", slug + ".json");
            var fx = (Dictionary<string, object>)Json.Parse(File.ReadAllText(file));
            string dir = Path.Combine(Repo.Packs, slug);
            if (!File.Exists(Path.Combine(dir, "meta.json"))) Assert.Ignore($"no {slug} pack at {dir} (set SBA_PACKS)");
            // the band is the stands' against the lidar's trees; the lift lines cut from them are held to their own share below
            var pack = PackReader.Load(dir);
            TreeGenerator gen = new TreeGenerator(pack, Repo.Contract, liftCut: false), shipped = new TreeGenerator(pack, Repo.Contract);
            Assert.That(gen.Pack.Meta.Stands, Is.Not.Null, $"{slug}: a pack without stands draws no stems to hold against the lidar");
            var fails = new List<string>();
            foreach (Dictionary<string, object> p in (List<object>)fx["points"])
            {
                double x = (double)p["x"], y = (double)p["y"];
                var lidar = (Dictionary<string, object>)p["lidar"];
                var band = (Dictionary<string, object>)p["band"];
                var cells = CellsWithin(gen, x, y, band.Keys.Max(Metres)).ToList();
                var cut = CellsWithin(shipped, x, y, band.Keys.Max(Metres)).ToList();
                foreach (var kv in band)
                {
                    var (lo, hi) = ((double)((List<object>)kv.Value)[0], (double)((List<object>)kv.Value)[1]);
                    double drawn = CrownCover.Around(cells, x, y, Metres(kv.Key)), share = (double)lidar[kv.Key];
                    string line = $"{slug} {p["name"]} within {kv.Key} m: drawn {drawn:F4}, band {lo} to {hi}, "
                        + $"lidar {share} ({(drawn / share - 1) * 100:+0.00;-0.00}%)";
                    TestContext.WriteLine(line);
                    if (drawn < lo || drawn > hi) fails.Add(line);
                    double lifts = 1 - CrownCover.Around(cut, x, y, Metres(kv.Key)) / drawn;
                    TestContext.WriteLine($"  the lift lines take {lifts * 100:F2}% of it");
                    if (lifts < 0 || lifts > LiftShare) fails.Add($"{line}: the lift lines take {lifts * 100:F2}%");
                }
            }
            Assert.That(fails, Is.Empty, $"{slug} ({gen.Pack.Meta.Build}): the drawn crown cover is outside the lidar's band");
        }

        static double Metres(string radius) => double.Parse(radius, System.Globalization.CultureInfo.InvariantCulture);

        /// <summary>every cell with trees that reaches within r of (x, y), built at High as the stream builds a near cell</summary>
        static IEnumerable<TreeCell> CellsWithin(TreeGenerator gen, double x, double y, double r)
        {
            var inst = gen.Pack.Meta.Instances;
            foreach (var (cx, cy) in gen.Cells())
            {
                double minX = inst.MinX + cx * inst.CellSize, minY = inst.MinY + cy * inst.CellSize;
                if (RecordCells.SquareDistance(minX, minY, inst.CellSize, x, y) <= r * r)
                    yield return gen.Build(cx, cy, High, trim: false);
            }
        }
    }
}
