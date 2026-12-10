using System.Collections;
using System.IO;
using NUnit.Framework;
using SnowboardAnywhere.Game.Ride;
using SnowboardAnywhere.Game.World;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace SnowboardAnywhere.Game.PlayModeTests
{
    /// <summary>
    /// U-90: the game in play mode, frame by frame, as the player runs it (an error logged in any frame fails the test).
    /// Run with `node tools/unity_tests.mjs`. The ride needs packs/synth (SBA_PACKS); without it that test is skipped.
    /// </summary>
    public sealed class RidePlayTests
    {
        [TearDown]
        public void ResetFrameTime() => Time.captureDeltaTime = 0;

        [UnityTest]
        public IEnumerator MainSceneRuns()
        {
            App.App.TestProfile = true; // a fresh saves folder: the App writes the last pack ridden (BUG-202)
            try
            {
                yield return SceneManager.LoadSceneAsync("Main");
                for (int i = 0; i < 30; i++) yield return null;
                Assert.That(Camera.main, Is.Not.Null, "Main has a main camera");
            }
            finally { App.App.TestProfile = false; }
        }

        [UnityTest]
        public IEnumerator RiderDropsDownTheFallLine()
        {
            if (!File.Exists(Path.Combine(PackStream.DefaultPacksDir(), "synth", "meta.json"))) Assert.Ignore("no synth pack (set SBA_PACKS)");
            Time.captureDeltaTime = 1f / 60;
            var actions = InputActionAsset.FromJson(File.ReadAllText(Path.Combine(Application.dataPath, "Game", "Ride", "Ride.inputactions")));
            var go = new GameObject("Rider");
            go.SetActive(false);
            var driver = go.AddComponent<RideDriver>();
            driver.PackSlug = "synth";
            driver.RunName = "Fall Line";
            driver.Actions = actions;
            go.SetActive(true);
            try
            {
                yield return null; // Start places the rider at the top of the run
                Assert.That(driver.enabled, Is.True, "the driver opened synth and found Fall Line");
                double z0 = driver.Session.Rider.Z;
                for (int i = 0; i < 120; i++) yield return null;
                Assert.That(driver.Session.Rider.Z, Is.LessThan(z0 - 0.5), "two seconds with no input carry the rider down the hill");
            }
            finally
            {
                Object.Destroy(go);
                Object.Destroy(actions);
            }
        }
    }
}
