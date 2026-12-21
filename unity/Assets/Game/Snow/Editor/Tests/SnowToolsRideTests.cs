using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using NUnit.Framework;
using SnowboardAnywhere.Game.Snow.EditorTools;
using SnowboardAnywhere.Game.Terrain;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Sim;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace SnowboardAnywhere.Game.Snow.EditorTests
{
    /// <summary>
    /// The tracks check draws its stills as the game does, under the sky and its tone mapping: TS's powder ride
    /// (fixtures/snow/powder-ride.json) replayed on synth leaves no clipped white patch on the snow. Under the old flat sun
    /// with no tone mapping the sun's sheen burned a block of the slope to white. Each still has what TS's trailcheck
    /// shoots on the game's page: the rider in the frame, the spray and the powder hold in the carve, and the trees. On the
    /// GPU; ignored without packs/synth.
    /// </summary>
    public sealed class SnowToolsRideTests
    {
        internal const int W = 960, H = 720; // TS trailcheck's viewport
        /// <summary>a channel at or over this is clipped highlight, not lit snow (TS's powder stills have none below the horizon)</summary>
        internal const byte Clipped = 250;
        /// <summary>the most of the snow below the horizon that may be clipped</summary>
        internal const double MaxClippedShare = 0.002;

        [Test]
        public void PowderStillsHaveNoClippedSnow()
        {
            string synth = Path.Combine(PackStream.DefaultPacksDir(), "synth");
            if (!File.Exists(Path.Combine(synth, "meta.json"))) Assert.Ignore($"no synth pack at {synth} (set SBA_PACKS)");
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) Assert.Ignore("needs a GPU (no -nographics)");
            string ride = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "fixtures", "snow", "powder-ride.json"));
            string keep = Environment.GetEnvironmentVariable("SBA_STILLS"); // set: keep the stills there
            string outDir = string.IsNullOrEmpty(keep)
                ? Path.Combine(Path.GetTempPath(), "sba-tracks-" + Guid.NewGuid().ToString("N")) : Path.Combine(keep, "tracks");
            try
            {
                var dressed = Dressed("SnowTools", () => SnowTools.Run(ride, outDir, W, H), out int code);
                Assert.AreEqual(0, code, "the ride replays");
                AssertDressed(dressed);
                var stills = Directory.GetFiles(outDir, "powder_*.png");
                Assert.That(stills.Length, Is.EqualTo(6), "a still at each of the log's six shots");
                foreach (string png in stills)
                {
                    double share = ClippedShare(png);
                    TestContext.WriteLine($"{Path.GetFileName(png)}: {share:P2} of the lower 60 % clipped");
                    Assert.That(share, Is.LessThanOrEqualTo(MaxClippedShare), Path.GetFileName(png));
                }
            }
            finally
            {
                ResetDay();
                if (string.IsNullOrEmpty(keep) && Directory.Exists(outDir)) Directory.Delete(outDir, true);
            }
        }

        /// <summary>what one still was dressed with (ReplayDressing.Report)</summary>
        internal struct Dress
        {
            public string Shot;
            public double U, V, Depth, Hold;
            /// <summary>the viewport box the drawn body spans</summary>
            public double MinU, MaxU, MinV, MaxV;
            public int Spray;
            public long Trees;
        }

        /// <summary>
        /// <paramref name="run"/>'s exit code, and the dressed line <paramref name="tool"/> logs for each still
        /// ("&lt;tool&gt;: &lt;mode&gt; &lt;shot&gt; dressed: rider at viewport (u, v, depth m) spanning u a..b v c..d, spray N
        /// live, hold k, trees L live D drawn")
        /// </summary>
        internal static List<Dress> Dressed(string tool, Func<int> run, out int code)
        {
            var re = new Regex("^" + tool + @": \S+ (\S+) dressed: rider at viewport \(([-\d.]+), ([-\d.]+), ([-\d.]+) m\) "
                + @"spanning u ([-\d.]+)\.\.([-\d.]+) v ([-\d.]+)\.\.([-\d.]+), spray (\d+) live, hold ([-\d.]+), trees (\d+) live");
            var got = new List<Dress>();
            double D(Group g) => double.Parse(g.Value, CultureInfo.InvariantCulture);
            void Read(string line, string _, LogType __)
            {
                var m = re.Match(line);
                if (!m.Success) return;
                got.Add(new Dress
                {
                    Shot = m.Groups[1].Value, U = D(m.Groups[2]), V = D(m.Groups[3]), Depth = D(m.Groups[4]),
                    MinU = D(m.Groups[5]), MaxU = D(m.Groups[6]), MinV = D(m.Groups[7]), MaxV = D(m.Groups[8]),
                    Spray = int.Parse(m.Groups[9].Value), Hold = D(m.Groups[10]), Trees = long.Parse(m.Groups[11].Value),
                });
            }
            Application.logMessageReceived += Read;
            try { code = run(); }
            finally { Application.logMessageReceived -= Read; }
            return got;
        }

        /// <summary>
        /// the powder ride's six stills each show the rider in front of the camera with some of its drawn body in the frame
        /// (02_mid_carve frames the trench and leaves the root just past the right edge, as TS's shot does); the carve throws spray
        /// and holds the powder ahead of the board (40 cm of new snow under it in the log); the forest is up round the run
        /// </summary>
        internal static void AssertDressed(List<Dress> dressed)
        {
            Assert.That(dressed.Count, Is.EqualTo(6), "a dressed line for each of the six shots");
            long trees = 0;
            foreach (var d in dressed)
            {
                TestContext.WriteLine($"{d.Shot}: rider at ({d.U:F3}, {d.V:F3}, {d.Depth:F2} m) spanning u {d.MinU:F3}.."
                    + $"{d.MaxU:F3} v {d.MinV:F3}..{d.MaxV:F3}, spray {d.Spray}, hold {d.Hold:F2}, trees {d.Trees}");
                Assert.That(d.MinU < 1 && d.MaxU > 0, d.Shot + $": the rider's body across the frame (u {d.MinU}..{d.MaxU})");
                Assert.That(d.MinV < 1 && d.MaxV > 0, d.Shot + $": the rider's body up the frame (v {d.MinV}..{d.MaxV})");
                Assert.That(d.Depth, Is.GreaterThan(0), d.Shot + ": the rider in front of the camera");
                trees = Math.Max(trees, d.Trees);
            }
            var carve = dressed.Find(d => d.Shot == "02_mid_carve");
            Assert.That(carve.Spray, Is.GreaterThan(0), "spray in the carve");
            Assert.That(carve.Hold, Is.GreaterThan(0), "the powder held ahead of the board in the carve");
            Assert.That(trees, Is.GreaterThan(0), "trees live round the run");
        }

        /// <summary>the run sets the terrain's weather globals for the whole editor: back to TS's clear mid-winter day, and an
        /// empty scene</summary>
        internal static void ResetDay()
        {
            TerrainLook.SetSnowCover(0, 1, 0);
            TerrainLook.SetSkied(0);
            TerrainLook.SetSnowpack(Snowpack.snowpackState(2, SnowDay.mid, 0));
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene);
        }

        /// <summary>the share of the lower 60 % of the still (the snow in every shot) with all three channels clipped</summary>
        internal static double ClippedShare(string png)
        {
            var t = new Texture2D(2, 2);
            t.LoadImage(File.ReadAllBytes(png));
            var px = t.GetPixels32();
            int rows = t.height * 3 / 5, n = 0; // texture rows run bottom up
            for (int i = 0; i < rows * t.width; i++)
                if (px[i].r >= Clipped && px[i].g >= Clipped && px[i].b >= Clipped) n++;
            double share = (double)n / (rows * t.width);
            Object.DestroyImmediate(t);
            return share;
        }
    }
}
