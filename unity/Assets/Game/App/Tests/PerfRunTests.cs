using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Game.Options;
using SnowboardAnywhere.Game.Vfx;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Pack;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace SnowboardAnywhere.Game.App.Tests
{
    /// <summary>
    /// `-perf` through Main.unity, as tools/perf_budgets.mjs runs the player: the eye camera is held at each view of a
    /// compare spot with the menu away, the ride stands and then tucks whatever the devices read, and the report has a
    /// row per view and per ride window in the shape the tool reads; `-perfAblate` hides each group at each view and
    /// draws it again after. The times need a presented frame, so only the
    /// player on the GPU fills them. Play mode, with packs/vail (SBA_PACKS or packs/ beside the checkout).
    /// </summary>
    public sealed class PerfRunTests
    {
        const string Spot = "born-free";
        static readonly string[] StatKeys = { "median", "p15", "p95", "max", "n" };

        string _dir;

        [SetUp]
        public void TestProfile()
        {
            App.TestProfile = true;
            string name = "sba-perf-test-" + System.Guid.NewGuid().ToString("N");
            _dir = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), name)).FullName;
        }

        [TearDown]
        public void PlayerProfile()
        {
            App.TestProfile = false;
            RunOptions.Current = null;
            Directory.Delete(_dir, true);
        }

        [UnityTest, Timeout(900000)]
        public IEnumerator HoldsEachViewThenRidesAndWritesTheReport()
        {
            if (!File.Exists(Path.Combine(PackStream.DefaultPacksDir(), "vail", "meta.json")))
                Assert.Ignore("no vail pack (set SBA_PACKS)");
            string repo = Path.GetFullPath(Path.Combine(Application.dataPath, "..", ".."));
            string spotJson = Path.Combine(repo, "docs", "compare", "vail", Spot, "spot.json");
            var poses = EyePose.FromSpot(spotJson);
            string report = Path.Combine(_dir, "perf.json");
            RunOptions.Current = GameOptions.Parse(new[]
            {
                "-perf", report, "-perfSpots", spotJson, "-perfPreset", "low", "-perfHold", "0.5", "-perfRide", "1", "-perfAblate",
            });
            SceneManager.LoadScene("Main");
            yield return null;
            var app = Object.FindAnyObjectByType<App>();
            var cam = Camera.main;

            var held = new HashSet<string>();
            var tucks = new List<bool>();
            for (float t0 = Time.realtimeSinceStartup; !File.Exists(report);)
            {
                Assert.Less(Time.realtimeSinceStartup - t0, 840, "the run writes its report");
                yield return null;
                if (app.Menu == null || !app.Menu.ready) continue;
                if (app.State == AppState.Menu && !app.Menu.shown)
                {
                    // the menu's drifting shot places the camera every frame: the held view has to win
                    var (x, y, _) = WorldFrame.ToPack(cam.transform.position);
                    var (h, pitch, _) = WorldFrame.HeadingPitchRoll(cam.transform.rotation);
                    var at = poses.FirstOrDefault(p => System.Math.Abs(p.x - x) < 0.01 && System.Math.Abs(p.y - y) < 0.01
                        && System.Math.Abs(Mathf.DeltaAngle((float)p.h, (float)h)) < 0.01 && System.Math.Abs(p.pitch - pitch) < 0.01);
                    Assert.NotNull(at.id, $"the eye camera is at a view of {Spot} while the menu is away (x {x} y {y} h {h})");
                    held.Add(at.id);
                }
                else if (app.State == AppState.Ride && (tucks.Count == 0 || tucks[tucks.Count - 1] != app.Scene.Driver.Tuck))
                    tucks.Add(app.Scene.Driver.Tuck);
            }
            Assert.That(held, Is.EquivalentTo(poses.Select(p => p.id)), "every view was held");
            Assert.That(tucks.Take(2), Is.EqualTo(new[] { false, true }), "the ride stands, then tucks");

            var json = (Dictionary<string, object>)Json.Parse(File.ReadAllText(report));
            TestContext.WriteLine(File.ReadAllText(report));
            Assert.That($"{json["tool"]} {json["engine"]} {json["pack"]} {json["preset"]}", Is.EqualTo("perf unity vail low"));
            var views = Rows(json, "views");
            Assert.That(views.Select(v => $"{v["spot"]}/{v["view"]}"), Is.EqualTo(poses.Select(p => $"{Spot}/{p.id}")));
            var ride = Rows(json, "ride");
            Assert.That(ride.Select(v => $"{v["spot"]}/{v["view"]}"), Is.EqualTo(new[] { "ride/stand", "ride/tuck" }));
            foreach (var row in views.Concat(ride))
            {
                string id = $"{row["spot"]}/{row["view"]}";
                Assert.AreEqual(true, row["settled"], $"{id} settled");
                Assert.Greater((double)((Dictionary<string, object>)row["frameMs"])["n"], 0, $"{id}: frames were timed");
                foreach (string stat in new[] { "gpuMs", "cpuMs", "cpuMainMs", "cpuRenderMs" })
                    Assert.That(((Dictionary<string, object>)row[stat]).Keys, Is.SupersetOf(StatKeys), $"{id} {stat}");
                foreach (string count in new[] { "drawCalls", "batches", "setPassCalls", "triangles", "vertices" })
                    Assert.GreaterOrEqual((double)row[count], 0, $"{id}: the {count} counter is read");
                Assert.Greater((double)row["chunks"], 0, $"{id}: terrain chunks");
                Assert.Greater((double)row["totalUsedMB"], 0, $"{id}: memory used");
                Assert.Greater((double)row["gcUsedMB"], 0, $"{id}: managed heap used");
                Assert.AreEqual(4, ((List<object>)row["treesDrawn"]).Count, $"{id}: trees drawn per LOD");
            }
            Assert.Greater((double)ride[1]["speedKmh"], (double)ride[0]["speedKmh"], "the tuck is faster than standing");

            var load = (Dictionary<string, object>)json["load"];
            double simReady = (double)load["simReadyMs"], menuLive = (double)load["menuLiveMs"];
            Assert.That(simReady, Is.GreaterThan(0).And.LessThan(menuLive), "sim ready, then menu live");
            var steps = ((List<object>)load["steps"]).Cast<Dictionary<string, object>>().Select(s => (string)s["step"]).ToList();
            Assert.That(steps, Is.SupersetOf(new[]
                { "open the resort", "sky", "terrain", "rider", "menu ghosts", "menu and screens", "apply settings" }));
            Assert.AreEqual("stream until settled", steps.Last(), "the menu's own step ends the load, once");
            Assert.That(Tiles(load).Select(t => (string)t["set"]), Has.Member("fine"), "the start's fine tiles landed before the menu went live");
            foreach (var row in views.Concat(ride)) Assert.That(row.ContainsKey("tiles"), $"{row["spot"]}/{row["view"]} has its tile window");

            foreach (var view in views)
            {
                var groups = Rows(view, "ablation").Select(w => (string)w["group"]).ToList();
                Assert.AreEqual("(all drawn)", groups[0], "the window with everything drawn comes first");
                Assert.That(groups, Is.SupersetOf(new[] { "Terrain", "Trees", "Snow VFX" }), $"{view["view"]}: the groups");
                // Low turns the sun's shadows off (Settings.ApplyQuality): no pass to time
                Assert.That(groups, Has.None.EqualTo("(shadow pass)"), "no shadow pass at Low");
                Assert.That(groups, Has.None.EqualTo("Music").And.None.EqualTo("Piste lines"), "a child with nothing drawn is no group");
            }
            Assert.That(ride.SelectMany(r => (List<object>)r["ablation"]), Is.Empty, "the ride is not ablated");
            // everything hidden is drawn again
            Assert.IsTrue(cam.GetUniversalAdditionalCameraData().renderShadows, "the shadow pass is back");
            Assert.IsTrue(app.Scene.Trees.drawTrees, "the trees are drawn again");
            Assert.IsTrue(app.Scene.GetComponentInChildren<SnowVfx>().enabled, "the snow effects are drawn again");
            Assert.That(app.Scene.GetComponentsInChildren<Renderer>(true).Where(r => r.forceRenderingOff).Select(r => r.name), Is.Empty,
                "no renderer is left hidden");
        }

        /// <summary>
        /// `-perfTerms` at one view (the first of born-free, so the run stays short): the shipped shader's window, then each
        /// term off between two shipped windows, the shadow lookups left out at Low (no sun shadows), and the shipped shader
        /// back after. Batchmode presents no frame, so the costs are not checked here; tools/test_perf_budgets.py has those.
        /// </summary>
        [UnityTest, Timeout(900000)]
        public IEnumerator TimesEachTerrainTermBetweenTheShippedShader()
        {
            if (!File.Exists(Path.Combine(PackStream.DefaultPacksDir(), "vail", "meta.json")))
                Assert.Ignore("no vail pack (set SBA_PACKS)");
            string repo = Path.GetFullPath(Path.Combine(Application.dataPath, "..", ".."));
            var pose = EyePose.FromSpot(Path.Combine(repo, "docs", "compare", "vail", Spot, "spot.json"))[0];
            string spotJson = Path.Combine(Directory.CreateDirectory(Path.Combine(_dir, Spot)).FullName, "spot.json");
            File.WriteAllText(spotJson, string.Format(System.Globalization.CultureInfo.InvariantCulture,
                "{{\"views\": [{{\"id\": \"{0}\", \"x\": {1}, \"y\": {2}, \"h\": {3}, \"pitch\": {4}, \"fov\": {5}}}]}}",
                pose.id, pose.x, pose.y, pose.h, pose.pitch, pose.fov));
            string report = Path.Combine(_dir, "perf.json");
            RunOptions.Current = GameOptions.Parse(new[]
            {
                "-perf", report, "-perfSpots", spotJson, "-perfPreset", "low", "-perfHold", "0.5", "-perfRide", "0.5", "-perfTerms",
            });
            SceneManager.LoadScene("Main");
            bool switched = false;
            for (float t0 = Time.realtimeSinceStartup; !File.Exists(report);)
            {
                Assert.Less(Time.realtimeSinceStartup - t0, 840, "the run writes its report");
                yield return null;
                switched |= Shader.IsKeywordEnabled("_TERRAIN_TERMS");
            }
            Assert.IsTrue(switched, "the term variants were drawn");
            Assert.IsFalse(Shader.IsKeywordEnabled("_TERRAIN_TERMS"), "the shipped shader is back");
            Assert.AreEqual(0, Shader.GetGlobalInteger("_TerrainTermsOff"), "no term is left off");

            var json = (Dictionary<string, object>)Json.Parse(File.ReadAllText(report));
            var view = Rows(json, "views").Single();
            var windows = Rows(view, "terms").Select(w => (string)w["group"]).ToList();
            TestContext.WriteLine(string.Join(", ", windows));
            Assert.That(windows.Where((_, i) => i % 2 == 0), Is.All.EqualTo("(shipped)"), "the shipped shader before and after each term");
            var terms = windows.Where((_, i) => i % 2 == 1).ToList();
            Assert.AreEqual("all detail off (plain standard snow)", terms[0], "TS's first row first");
            Assert.That(terms, Has.Count.EqualTo(25).And.Member("snow bump normal (3 fbm2G)").And.Member("sky visibility (baked AO)")
                .And.Member("sky shade (rider, trees, built)")
                .And.Member("far relief (the mountains past the resort)").And.Member("mountain shade")
                .And.Member("ski lines"));
            Assert.That(terms, Has.None.StartsWith("shadow lookups"), "Low has no sun shadows: no lookup to time");
            Assert.AreEqual("(shipped)", windows.Last(), "the last term has its after window");
            Assert.That(Rows(json, "ride").SelectMany(r => (List<object>)r["terms"]), Is.Empty, "the ride is not timed by term");
            Assert.That(Rows(view, "ablation"), Is.Empty, "no ablation was asked for");
        }

        static IEnumerable<Dictionary<string, object>> Tiles(Dictionary<string, object> window) =>
            ((List<object>)window["tiles"]).Cast<Dictionary<string, object>>();

        static List<Dictionary<string, object>> Rows(Dictionary<string, object> json, string key) =>
            ((List<object>)json[key]).Cast<Dictionary<string, object>>().ToList();
    }
}
