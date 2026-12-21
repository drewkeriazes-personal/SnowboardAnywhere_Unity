using System;
using System.IO;
using NUnit.Framework;
using SnowboardAnywhere.Game.Snow.EditorTools;
using SnowboardAnywhere.Game.World;
using UnityEngine;
using UnityEngine.Rendering;

namespace SnowboardAnywhere.Game.Snow.EditorTests
{
    /// <summary>
    /// The bootprints check draws its stills as the game does, under the sky and its tone mapping, with no clipped white
    /// patch on the snow (the flat sun burned one into the same slope's tracks stills), and with the rider, spray and trees
    /// TS's walkcheck shoots on the game's page (SnowToolsRideTests.AssertDressed). No TS walk log is kept, so this
    /// replays TS's powder ride through the walk check: its keys and shots fit the walk log, with one on-board trace frame
    /// and no plants. On the GPU; ignored without packs/synth.
    /// </summary>
    public sealed class BootToolsWalkTests
    {
        /// <summary>one frame of TS's rider on the board (footU 0), so FootSteps lays no plant and the trace check passes</summary>
        const string OnBoard = "\"trace\": [{ \"f\": 0, \"dt\": 0.016667, \"x\": 0, \"y\": 0, \"z\": 0, \"heading\": 0, \"vx\": 0, \"vy\": 0, " +
            "\"sink\": 0, \"slopeDeg\": 0, \"slideSpeed\": 0, \"footU\": 0, \"onGround\": true, \"slipping\": false, " +
            "\"normal\": [0, 0, 1], \"strapState\": \"none\" }], \"plants\": [],";

        [Test]
        public void WalkStillsHaveNoClippedSnow()
        {
            string synth = Path.Combine(PackStream.DefaultPacksDir(), "synth");
            if (!File.Exists(Path.Combine(synth, "meta.json"))) Assert.Ignore($"no synth pack at {synth} (set SBA_PACKS)");
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) Assert.Ignore("needs a GPU (no -nographics)");
            string ride = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "fixtures", "snow", "powder-ride.json"));
            string keep = Environment.GetEnvironmentVariable("SBA_STILLS"); // set: keep the stills there
            string outDir = string.IsNullOrEmpty(keep)
                ? Path.Combine(Path.GetTempPath(), "sba-boots-" + Guid.NewGuid().ToString("N")) : Path.Combine(keep, "boots");
            Directory.CreateDirectory(outDir);
            string walk = Path.Combine(outDir, "walk.json");
            string text = File.ReadAllText(ride);
            File.WriteAllText(walk, "{" + OnBoard + text.Substring(text.IndexOf('{') + 1));
            try
            {
                var dressed = SnowToolsRideTests.Dressed("BootTools",
                    () => BootTools.Run(walk, outDir, SnowToolsRideTests.W, SnowToolsRideTests.H), out int code);
                Assert.AreEqual(0, code, "the walk check passes");
                SnowToolsRideTests.AssertDressed(dressed);
                var stills = Directory.GetFiles(outDir, "powder_*.png");
                Assert.That(stills.Length, Is.EqualTo(6), "a still at each of the log's six shots");
                foreach (string png in stills)
                {
                    double share = SnowToolsRideTests.ClippedShare(png);
                    TestContext.WriteLine($"{Path.GetFileName(png)}: {share:P2} of the lower 60 % clipped");
                    Assert.That(share, Is.LessThanOrEqualTo(SnowToolsRideTests.MaxClippedShare), Path.GetFileName(png));
                }
            }
            finally
            {
                SnowToolsRideTests.ResetDay();
                if (string.IsNullOrEmpty(keep) && Directory.Exists(outDir)) Directory.Delete(outDir, true);
            }
        }
    }
}
