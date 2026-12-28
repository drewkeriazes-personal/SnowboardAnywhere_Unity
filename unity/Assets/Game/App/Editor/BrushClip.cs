// A rider past real trees in the chase camera, as frames: the shipped game in play mode (its App, ride, camera, trees, snow),
// at a fixed 60 frames a second, from given starts straight down the hill. From the repo root, on the GPU (batchmode without
// -quit or -nographics; the project must not be open in the Editor):
//   "C:\Program Files\Unity\Hub\Editor\6000.3.29f1\Editor\Unity.exe" -batchmode -projectPath unity -logFile - -mute
//     -executeMethod SnowboardAnywhere.Game.App.EditorTools.BrushClip.Run -pack vail
//     -out <folder> -starts "x,y,heading;..." [-secs 8] [-from 0] [-every 2] [-size 1280x720] [-fovRide 90] [-time 12]
// Writes <start>/f00000.jpg every -every frames, and <start>/brush.csv: a row per frame with the crown he is in and `moved`,
// the share of the picture (per thousand) the brushed boughs changed, from the same frame drawn again with them still.
using System;
using System.Collections;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using SnowboardAnywhere.Game.EditorTools;
using SnowboardAnywhere.Game.Options;
using SnowboardAnywhere.Game.Trees.Kit;
using SnowboardAnywhere.Game.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace SnowboardAnywhere.Game.App.EditorTools
{
    public static class BrushClip
    {
        const string Flag = "BrushClip";
        /// <summary>a colour step (0..255, summed over r, g and b) that counts as a changed pixel</summary>
        const int Changed = 40;
        const double LoadSeconds = 540;
        static readonly string[] Movers = { "_TreeNudgeN", "_TreeShakeN" };

        static IEnumerator _steps;
        static int _frame = -1;

        public static void Run()
        {
            ShaderUtil.allowAsyncCompilation = false;
            EditorSceneManager.OpenScene("Assets/Scenes/Main.unity");
            SessionState.SetBool(Flag, true);
            EditorApplication.EnterPlaymode();
        }

        /// <summary>play mode reloads the scripts, so the run picks itself up here, before the scene wakes</summary>
        [InitializeOnLoadMethod]
        static void Resume()
        {
            if (!SessionState.GetBool(Flag, false) || !EditorApplication.isPlayingOrWillChangePlaymode) return;
            SessionState.EraseBool(Flag);
            App.TestProfile = true;
            _steps = Steps();
            EditorApplication.update += Tick;
        }

        static void Tick()
        {
            if (!Application.isPlaying) return;
            // one step a drawn frame: the ride, the camera and the trees have all run
            if (Time.frameCount == _frame) return;
            _frame = Time.frameCount;
            int code = 0;
            try { if (_steps.MoveNext()) return; }
            catch (Exception e) { Debug.LogException(e); code = 1; }
            EditorApplication.update -= Tick;
            EditorApplication.Exit(code);
        }

        static IEnumerator Steps()
        {
            var args = CommandArgs.Current;
            string dir = Path.GetFullPath(args.Get("-out") ?? throw new ArgumentException("BrushClip: -out <folder>"));
            string[] starts = (args.Get("-starts") ?? throw new ArgumentException("BrushClip: -starts x,y,heading;...")).Split(';');
            int frames = (int)(args.Number("-secs", 8) * 60), first = (int)(args.Number("-from", 0) * 60), every = (int)args.Number("-every", 2);
            var (w, h) = args.Size(1280, 720);
            var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { antiAliasing = 4 };
            double from = EditorApplication.timeSinceStartup;
            App app = null;
            while (app == null || app.Menu == null || !app.Menu.ready)
            {
                if (EditorApplication.timeSinceStartup - from > LoadSeconds) throw new TimeoutException("BrushClip: the menu never went live");
                yield return null;
                app = Object.FindAnyObjectByType<App>();
            }
            app.Settings["fov"] = args.Number("-fovRide", 90);
            app.Settings["seeThroughTrees"] = false;
            app.Settings["snowDay"] = "fresh";
            app.SettingChanged("snowDay");
            foreach (string start in starts)
            {
                string[] at = start.Split(',');
                var bad = RunOptions.Current.Apply(new[] { "-x", at[0], "-y", at[1], "-h", at[2] }, true);
                if (bad.Count > 0) throw new ArgumentException(string.Join("; ", bad));
                Ride(app);
                for (int quiet = 0; quiet < 5;)
                {
                    yield return null;
                    quiet = app.Scene.Terrain.Settled && app.Scene.Trees.Settled ? quiet + 1 : 0;
                }
                app.BackToMenu(); // he slid off while the hill streamed in: from the top again
                yield return null;
                Time.captureDeltaTime = 1f / 60;
                Ride(app);
                yield return null;
                var ride = Clip(app, Path.Combine(dir, $"{at[0]}_{at[1]}_{at[2]}"), frames, first, every, rt);
                while (ride.MoveNext()) yield return null;
                Time.captureDeltaTime = 0;
                app.BackToMenu();
                yield return null;
            }
            rt.Release();
        }

        static void Ride(App app)
        {
            foreach (var ui in Object.FindObjectsByType<UIDocument>(FindObjectsSortMode.None))
                if (ui.rootVisualElement != null) ui.rootVisualElement.style.display = DisplayStyle.Flex;
            app.Menu.Pick(Mode.free);
            var b = app.Menu.el.Q<Button>("ride");
            b.Focus();
            using var e = NavigationSubmitEvent.GetPooled();
            e.target = b;
            b.SendEvent(e);
        }

        static IEnumerator Clip(App app, string dir, int frames, int first, int every, RenderTexture rt)
        {
            Directory.CreateDirectory(dir);
            // the trees are what these are for: no readouts, no notices
            foreach (var ui in Object.FindObjectsByType<UIDocument>(FindObjectsSortMode.None))
                if (ui.rootVisualElement != null) ui.rootVisualElement.style.display = DisplayStyle.None;
            var scene = app.Scene;
            var r = scene.Session.Rider;
            var crowns = new TreeCrowns(scene.Trees.Stream.Cells, scene.Session.Pack.Meta.Instances);
            var hit = new CrownHit();
            var csv = new StringBuilder("frame,x,y,z,speed,crashed,treeX,treeY,height,crown,overlap,moved\n");
            for (int f = 0; f < frames; f++)
            {
                yield return null;
                bool touch = crowns.CrownContact(r.X, r.Y, r.Z, hit);
                double moved = 0;
                if (f >= first && f % every == 0)
                {
                    var cam = scene.Rig.camera;
                    var shown = StillCapture.Render(cam, rt);
                    var were = Movers.Select(Shader.GetGlobalFloat).ToArray();
                    if (were.Any(n => n > 0))
                    {
                        foreach (string m in Movers) Shader.SetGlobalFloat(m, 0);
                        var still = StillCapture.Render(cam, rt);
                        for (int i = 0; i < Movers.Length; i++) Shader.SetGlobalFloat(Movers[i], were[i]);
                        moved = Moved(shown, still);
                        File.WriteAllBytes(Path.Combine(dir, $"s{f:D5}.jpg"), still.EncodeToJPG(92));
                        Object.DestroyImmediate(still);
                    }
                    File.WriteAllBytes(Path.Combine(dir, $"f{f:D5}.jpg"), shown.EncodeToJPG(92));
                    Object.DestroyImmediate(shown);
                }
                csv.Append(string.Format(CultureInfo.InvariantCulture, "{0},{1:F2},{2:F2},{3:F2},{4:F1},{5:F1},", f, r.X, r.Y, r.Z, r.Speed, r.Crashed));
                csv.Append(touch ? string.Format(CultureInfo.InvariantCulture, "{0:F1},{1:F1},{2:F1},{3:F1},{4:F2}", hit.X, hit.Y, hit.H, hit.Cr, hit.Overlap) : ",,,,");
                csv.Append(string.Format(CultureInfo.InvariantCulture, ",{0:F1}\n", moved));
            }
            File.WriteAllText(Path.Combine(dir, "brush.csv"), csv.ToString());
            Debug.Log($"BrushClip: {frames} frames into {dir}");
        }

        /// <summary>the share of pixels, per thousand, that differ between two draws of one frame</summary>
        static double Moved(Texture2D a, Texture2D b)
        {
            var p = a.GetRawTextureData<byte>();
            var q = b.GetRawTextureData<byte>();
            int n = 0;
            for (int i = 0; i + 2 < p.Length; i += 3)
                if (Math.Abs(p[i] - q[i]) + Math.Abs(p[i + 1] - q[i + 1]) + Math.Abs(p[i + 2] - q[i + 2]) > Changed) n++;
            return 1000.0 * n / (p.Length / 3);
        }
    }
}
