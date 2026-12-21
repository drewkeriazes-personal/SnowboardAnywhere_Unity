using System;
using System.Globalization;
using System.IO;
using System.Linq;
using SnowboardAnywhere.Game.EditorTools;
using SnowboardAnywhere.Game.Options;
using SnowboardAnywhere.Game.Sky;
using SnowboardAnywhere.Game.Terrain;
using SnowboardAnywhere.Game.World;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace SnowboardAnywhere.Game.Trees.EditorTools
{
    /// <summary>
    /// Port of game/tools/canopy_clip.mjs's frames: the eye camera glides down a path at riding speed through the far forest
    /// handover, looking at a fixed point, one frame a step, as JPEGs for tools/canopy_clip.mjs to encode and measure. The
    /// scene is StillCapture's (sky, terrain, buildings, the forest at -quality), streamed in round the start, then each
    /// frame ticks the terrain and trees once under the game's own per-frame caps, so what pops in a ride pops here. The
    /// workers still get more wall time per frame than in play (a frame here takes longer than 1/fps), so a count of pops
    /// is a floor. Batchmode on the GPU, the project closed in the Editor:
    ///   Unity.exe -batchmode -projectPath unity -executeMethod SnowboardAnywhere.Game.Trees.EditorTools.CanopyClip.Run
    ///     -pack vail -out &lt;frames dir&gt; [-quality high] [-speed 25] [-seconds 20] [-fps 30] [-size 1280x720]
    ///     [-path "x,y;x,y;..."] [-look x,y,z] [-eye 1.7] [-time 12] [-cover clear] -logFile -
    /// </summary>
    public static class CanopyClip
    {
        /// <summary>The Slot (features.json), from just below the Back Bowls sign down past the corner toward Sun Up (TS's default)</summary>
        const string SlotPath = "-690,470;-686,445;-675,401;-650,372;-589,353;-547,317;-517,287;-480,240;-399,198;-360,171;-314,133;-237,51;-181,-50";
        /// <summary>the middle of the Sun Up Express, which the eye keeps looking at</summary>
        const string SunUp = "430,-65,3250";
        const double Pitch = -3, Fov = 50;

        static CommandArgs Args => CommandArgs.Current;

        public static void Run()
        {
            int code = 1;
            try { code = Shoot(); } catch (Exception e) { Debug.LogException(e); }
            if (Application.isBatchMode) EditorApplication.Exit(code);
        }

        static double[][] Points(string text) =>
            text.Split(';').Select(p => p.Split(',').Select(v => double.Parse(v, CultureInfo.InvariantCulture)).ToArray()).ToArray();

        static int Shoot()
        {
            string outDir = Args.Get("-out") ?? throw new ArgumentException("give -out <frames dir>");
            Directory.CreateDirectory(outDir);
            var path = new ClipPath(Points(Args.Get("-path") ?? SlotPath));
            var look = Points(Args.Get("-look") ?? SunUp)[0];
            double speed = Args.Number("-speed", 25), seconds = Args.Number("-seconds", 20), fps = Args.Number("-fps", 30), eye = Args.Number("-eye", 1.7);
            var (w, h) = Args.Size(1280, 720);
            var conditions = StillConditions.Parse(Args.Get("-quality") ?? "high", null, RunOptions.Current)[0];

            ShaderUtil.allowAsyncCompilation = false;
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var stream = PackStream.Open(RunOptions.Current.PackOr("vail"));
            var cam = StillCapture.MakeScene(stream, out var terrain, out var sky, Args.Number("-time", 12));
            terrain.maxBuilds = TerrainLod.DefaultMaxBuilds; // the game's per-frame cap (StillCapture lifts it)
            string weather = Args.Get("-cover") ?? "clear";
            sky.SetWeather(Weather.Parse(weather) ?? throw new ArgumentException($"unknown weather {weather}"), false);
            sky.Sun.shadows = UI.GraphicsApply.SunShadows(conditions.Shadows, null).Item1;
            StillCapture.DrawDay(sky, Sim.SnowDay.mid, conditions.SnowCover);
            var trees = StillCapture.MakeTrees(stream.Reader, cam);
            (trees.density, trees.forest, trees.castShadows) = (conditions.Trees, conditions.Forest, conditions.Shadows);
            var (load, melt, ghost) = conditions.TreeSnow(sky);
            (trees.snowLoad, trees.snowMelt, trees.snowGhost) = ((float)load, (float)melt, (float)ghost);
            Debug.Log($"CanopyClip: pack {stream.Reader.Dir} build {stream.Reader.Meta.Build}, {conditions}, {weather}, "
                + $"{speed} m/s for {seconds} s at {fps} fps over {path.Length:F0} m, {w}x{h}");

            EyePose Pose(double d)
            {
                var (x, y) = path.At(d);
                double hd = Math.Atan2(look[0] - x, look[1] - y) * 180 / Math.PI;
                return new EyePose { id = "clip", x = x, y = y, h = (hd + 360) % 360, pitch = Pitch, fov = Fov, eye = eye };
            }

            // the clip starts with the tiles and trees round the first pose in, as TS waited for its streams to go quiet
            EyeCamera.Place(cam, Pose(0), terrain.GroundNow);
            StillCapture.Settle(terrain, cam);
            StillCapture.SettleTrees(trees, cam);
            trees.uploadBudget = TreeRenderer.DefaultUploadBudget; // the game's per-frame cap from here (MakeTrees lifts it)

            var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { antiAliasing = 4 };
            int n = (int)Math.Round(seconds * fps);
            var t0 = DateTime.UtcNow;
            try
            {
                for (int i = 0; i < n; i++)
                {
                    EyeCamera.Place(cam, Pose(i / fps * speed), terrain.GroundNow);
                    terrain.Tick(cam.transform.position);
                    trees.Tick(cam.transform.position);
                    var tex = StillCapture.Render(cam, rt);
                    File.WriteAllBytes(Path.Combine(outDir, $"f{i:D5}.jpg"), tex.EncodeToJPG(92));
                    Object.DestroyImmediate(tex);
                }
            }
            finally { rt.Release(); }
            Debug.Log(string.Format(CultureInfo.InvariantCulture, "CanopyClip: {0} frames in {1:F0} s, {2:F0} m of {3:F0} m route, into {4}",
                n, (DateTime.UtcNow - t0).TotalSeconds, Math.Min(path.Length, seconds * speed), path.Length, outDir));
            return 0;
        }

        /// <summary>a polyline in pack metres, read by distance along it</summary>
        sealed class ClipPath
        {
            readonly double[][] pts;
            readonly double[] cum;
            public double Length => cum[cum.Length - 1];

            public ClipPath(double[][] points)
            {
                if (points.Length < 2) throw new ArgumentException("a clip path needs two points");
                pts = points;
                cum = new double[points.Length];
                for (int i = 1; i < points.Length; i++)
                    cum[i] = cum[i - 1] + Math.Sqrt(Sq(points[i][0] - points[i - 1][0]) + Sq(points[i][1] - points[i - 1][1]));
            }

            static double Sq(double v) => v * v;

            /// <summary>the point d m along, held at the end (TS at(): clamped just short of the end)</summary>
            public (double x, double y) At(double d)
            {
                d = Math.Min(d, Length - 1e-3);
                int k = 1;
                while (k < pts.Length - 1 && d > cum[k]) k++;
                double t = (d - cum[k - 1]) / (cum[k] - cum[k - 1]);
                return (pts[k - 1][0] + (pts[k][0] - pts[k - 1][0]) * t, pts[k - 1][1] + (pts[k][1] - pts[k - 1][1]) * t);
            }
        }
    }
}
