using System;
using System.IO;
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
    /// with no tone mapping the sun's sheen burned a block of the slope to white. On the GPU; ignored without packs/synth.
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
                Assert.AreEqual(0, SnowTools.Run(ride, outDir, W, H), "the ride replays");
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
