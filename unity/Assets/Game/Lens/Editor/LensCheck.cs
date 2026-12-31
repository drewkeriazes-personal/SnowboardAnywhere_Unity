// U-58: GPU checks for the goggle lens, from the repo root on the GPU (batchmode without -quit or -nographics):
//   Unity.exe -batchmode -projectPath unity -logFile - -executeMethod SnowboardAnywhere.Game.Lens.EditorTools.LensCheck.Pixels
//     runs the lens shader's maths on fixtures/lens/lens.json's inputs for every lens and strength, with the C# uniforms, and
//     compares with TS's FRAG (tools/lens/lens_vectors.mjs). Exits 1 if any channel is off by more than 1e-4.
//   Unity.exe -batchmode -projectPath unity -logFile - -executeMethod SnowboardAnywhere.Game.Lens.EditorTools.LensCheck.Bench
//     -spot vail/china-bowl-north-rim [-view southwest] [-lens rose] [-bench 300] [-size 1280x720] [-time 12]
//     renders the spot's first view N times with the lens and logs the GPU median of the lens pass's three steps; exits 1
//     when the pass takes 1.5 ms or more (TS lenscheck.mjs's limit).
//   Unity.exe -batchmode -projectPath unity -logFile - -executeMethod SnowboardAnywhere.Game.Lens.EditorTools.LensCheck.Contrast
//     [-spot vail/china-bowl-north-rim] [-view <id>] [-size 1280x720] [-out shots/lens]
//     TS lenscheck.mjs's stills: the view through every lens in a storm and under overcast at 13:00, each the mean of 3
//     renders (LensContrast's snow contrast and mean luminance), written as <weather>_<lens>.png. Exits 1 unless in the
//     storm rose and yellow raise the contrast over 1.25 times no lens, and under both skies the mirrors (blue, purple,
//     green) are under 0.95 of no lens's luminance, clear is within 0.01 of it, and rose at strength 0.002 is too.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using SnowboardAnywhere.Game.EditorTools;
using SnowboardAnywhere.Game.Options;
using SnowboardAnywhere.Game.Sky;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Pack;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Profiling;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace SnowboardAnywhere.Game.Lens.EditorTools
{
    public static class LensCheck
    {
        static CommandArgs Args => CommandArgs.Current;

        const double Tol = 1e-4;
        /// <summary>the most the lens pass may take a frame on the GPU (ms), TS lenscheck.mjs's limit</summary>
        const double MaxPassMs = 1.5;
        /// <summary>the lenses TS lenscheck.mjs shoots, no lens first</summary>
        static readonly string[] Shot = { "off", "rose", "orange", "yellow", "green", "blue", "purple", "clear" };

        static string Repo => Path.GetFullPath(Path.Combine(Application.dataPath, "..", ".."));

        public static void Pixels()
        {
            int code = 1;
            try { code = CheckPixels(); } catch (Exception e) { Debug.LogException(e); }
            EditorApplication.Exit(code);
        }

        /// <summary>fixtures/lens/lens.json: the input pixels (three rows of RGB each) and what TS makes of them per lens and strength</summary>
        sealed class Fixture
        {
            public string Ts { get; set; }
            public double[][][] Inputs { get; set; }
            public LensRow[] Pixels { get; set; }
        }

        sealed class LensRow
        {
            public string Lens { get; set; }
            public float Strength { get; set; }
            public double[][] Out { get; set; }
        }

        static int CheckPixels()
        {
            var fx = JsonConvert.DeserializeObject<Fixture>(File.ReadAllText(Path.Combine(Repo, "fixtures", "lens", "lens.json")));
            int n = fx.Inputs.Length;
            var src = new Texture2D(n, 3, TextureFormat.RGBAFloat, false, true) { filterMode = FilterMode.Point };
            var px = new Color[n * 3];
            for (int i = 0; i < n; i++)
                for (int row = 0; row < 3; row++)
                {
                    var c = fx.Inputs[i][row];
                    px[row * n + i] = new Color((float)c[0], (float)c[1], (float)c[2], 1);
                }
            src.SetPixels(px);
            src.Apply(false);
            var rt = new RenderTexture(n, 1, 0, RenderTextureFormat.ARGBFloat, RenderTextureReadWrite.Linear);
            var read = new Texture2D(n, 1, TextureFormat.RGBAFloat, false, true);
            var pass = new LensPass();
            double worst = 0;
            int bad = 0;
            foreach (var r in fx.Pixels)
            {
                pass.Set(r.Lens, r.Strength);
                pass.SetUniforms(1280, 720);
                var cmd = new CommandBuffer { name = "SA Lens check" };
                cmd.SetRenderTarget(rt);
                Blitter.BlitTexture(cmd, new RenderTargetIdentifier(src), new Vector4(1, 1, 0, 0), pass.Material, 2);
                Graphics.ExecuteCommandBuffer(cmd);
                cmd.Release();
                RenderTexture.active = rt;
                read.ReadPixels(new Rect(0, 0, n, 1), 0, 0);
                RenderTexture.active = null;
                var got = read.GetPixels();
                double rowWorst = 0;
                for (int i = 0; i < n; i++)
                    for (int ch = 0; ch < 3; ch++) rowWorst = Math.Max(rowWorst, Math.Abs(got[i][ch] - r.Out[i][ch]));
                worst = Math.Max(worst, rowWorst);
                if (rowWorst > Tol) bad++;
                Debug.Log(string.Format(CultureInfo.InvariantCulture, "LensCheck: {0} at strength {1}: {2} pixels, worst error {3:G3}{4}",
                    r.Lens, r.Strength, n, rowWorst, rowWorst > Tol ? " FAIL" : ""));
            }
            CoreUtils.Destroy(pass.Material);
            Debug.Log(string.Format(CultureInfo.InvariantCulture, "LensCheck: {0} lens rows of {1} pixels against TS {2}: worst error {3:G3} (tolerance {4}, an 8-bit step is {5:G3}); {6}",
                fx.Pixels.Length, n, fx.Ts, worst, Tol, 1 / 255.0, bad == 0 ? "all ok" : $"{bad} FAILED"));
            return bad == 0 ? 0 : 1;
        }

        // EyePose is a struct, so Find would hand an unknown -view a zeroed pose and shoot the wrong place
        static EyePose SpotView(string spot, string view)
        {
            var poses = EyePose.FromSpot(Path.Combine(Repo, "docs", "compare", spot, "spot.json"));
            int i = view == null ? 0 : poses.FindIndex(p => p.id == view);
            return i >= 0 ? poses[i]
                : throw new ArgumentException($"no view '{view}' in {spot}; have {string.Join(", ", poses.Select(p => p.id))}");
        }

        public static void Bench()
        {
            try { StartBench(); }
            catch (Exception e) { Debug.LogException(e); EditorApplication.Exit(1); }
        }

        static void StartBench()
        {
            var o = RunOptions.Current;
            string spot = o.Spot.Length > 0 ? o.Spot : throw new ArgumentException("give -spot <pack>/<spot>");
            var pose = SpotView(spot, o.View);
            var (w, h) = Args.Size(1280, 720);
            int n = (int)Args.Number("-bench", 300);

            ShaderUtil.allowAsyncCompilation = false;
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene);
            var stream = PackStream.Open(spot.Split('/')[0]);
            var cam = StillCapture.MakeScene(stream, out var terrain, out _);
            EyeCamera.Place(cam, pose, terrain.GroundNow);
            StillCapture.Settle(terrain, cam);
            var lens = cam.gameObject.AddComponent<GoggleLens>();
            lens.Setting = o.Lens ?? "rose";
            var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { antiAliasing = 4 };

            var recs = LensPass.Samplers.Select(s => { var r = Recorder.Get(s.name); r.enabled = true; return r; }).ToArray();
            var ms = recs.Select(_ => new List<double>()).ToArray();
            var total = new List<double>();
            int tick = 0;
            EditorApplication.update += Step;

            void Step()
            {
                if (tick++ >= n + 10) // 10 warm-up renders
                {
                    EditorApplication.update -= Step;
                    Debug.Log(string.Format(CultureInfo.InvariantCulture,
                        "LensCheck: bench {0} renders at {1}x{2}, lens {3}: GPU median encode {4:F3} ms, mips {5:F3} ms, lens {6:F3} ms, the pass {7:F3} ms ({8} samples); GPU {9}",
                        n, rt.width, rt.height, lens.Worn, Median(ms[0]), Median(ms[1]), Median(ms[2]), Median(total), total.Count, SystemInfo.graphicsDeviceName));
                    rt.Release();
                    EditorApplication.Exit(total.Count > 0 && Median(total) < MaxPassMs ? 0 : 1);
                    return;
                }
                if (tick > 10 && recs.All(r => r.gpuElapsedNanoseconds > 0))
                {
                    for (int i = 0; i < recs.Length; i++) ms[i].Add(recs[i].gpuElapsedNanoseconds / 1e6);
                    total.Add(recs.Sum(r => r.gpuElapsedNanoseconds) / 1e6);
                }
                Object.DestroyImmediate(StillCapture.Render(cam, rt));
            }
        }

        public static void Contrast()
        {
            int code = 1;
            try { code = CheckContrast(); } catch (Exception e) { Debug.LogException(e); }
            EditorApplication.Exit(code);
        }

        static int CheckContrast()
        {
            var o = RunOptions.Current;
            string spot = o.Spot.Length > 0 ? o.Spot : "vail/china-bowl-north-rim";
            var pose = SpotView(spot, o.View);
            var (w, h) = Args.Size(1280, 720);
            string outDir = Path.GetFullPath(Path.Combine(Repo, Args.Get("-out") ?? Path.Combine("shots", "lens")));
            Directory.CreateDirectory(outDir);

            ShaderUtil.allowAsyncCompilation = false;
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene);
            var stream = PackStream.Open(spot.Split('/')[0]);
            var cam = StillCapture.MakeScene(stream, out var terrain, out var sky, 13);
            EyeCamera.Place(cam, pose, terrain.GroundNow);
            StillCapture.Settle(terrain, cam);
            var lens = cam.TryGetComponent<GoggleLens>(out var worn) ? worn : cam.gameObject.AddComponent<GoggleLens>();
            var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { antiAliasing = 4 };
            int fails = 0;
            void Check(string name, bool ok, string detail)
            {
                Debug.Log($"LensCheck: {(ok ? "ok  " : "FAIL")} {name}: {detail}");
                if (!ok) fails++;
            }
            string N(double v) => v.ToString("F4", CultureInfo.InvariantCulture);
            foreach (string weather in new[] { "storm", "overcast" })
            {
                sky.SetWeather(Weather.Parse(weather).Value, false);
                lens.Weather = weather;
                var res = Shot.ToDictionary(l => l, l => Shoot(cam, rt, lens, l, 1, outDir, $"{weather}_{l}"));
                foreach (var l in Shot)
                    Debug.Log($"LensCheck: {weather} {l,-7} contrast {N(res[l].Contrast)}  mean lum {N(res[l].Mean)}");
                // no lens again at the end; the baseline is the mean of the two
                double off = (res["off"].Contrast + Shoot(cam, rt, lens, "off", 1, outDir, $"{weather}_off_end").Contrast) / 2;
                double offLum = res["off"].Mean;
                // the storm is the gate; under overcast no lens alone drifts as much as a lens changes (TS), so it is printed
                foreach (var l in new[] { "rose", "yellow" })
                {
                    string vs = $"{N(res[l].Contrast)} vs {N(off)}";
                    if (weather == "storm")
                        Check($"{weather}: {l} raises the slope contrast over no lens", res[l].Contrast > off * 1.25, vs);
                    else Debug.Log($"LensCheck: info {weather}: {l} against no lens contrast {vs}; judge by eye from the stills");
                }
                foreach (var l in new[] { "blue", "purple", "green" })
                    Check($"{weather}: {l} mirror is darker than no lens", res[l].Mean < offLum * 0.95, $"{N(res[l].Mean)} vs {N(offLum)}");
                double clear = res["clear"].Mean;
                Check($"{weather}: clear matches no lens", Math.Abs(clear - offLum) < 0.01, $"{N(clear)} vs {N(offLum)}");
                double neutral = Shoot(cam, rt, lens, "rose", 0.002f, outDir, $"{weather}_neutral").Mean;
                Check($"{weather}: the lens pass at near-zero strength matches no lens", Math.Abs(neutral - offLum) < 0.01,
                    $"{N(neutral)} vs {N(offLum)}");
            }
            rt.Release();
            Debug.Log($"LensCheck: contrast at {spot} {pose.id}: {(fails == 0 ? "all ok" : $"{fails} FAILED")} (stills in {outDir})");
            return fails == 0 ? 0 : 1;
        }

        /// <summary>the view through <paramref name="lensName"/> at <paramref name="strength"/>: the mean of 3 renders, the last saved</summary>
        static LensContrast.Result Shoot(Camera cam, RenderTexture rt, GoggleLens lens, string lensName, float strength, string outDir,
            string label)
        {
            lens.Setting = lensName;
            lens.Strength = strength;
            double contrast = 0, mean = 0;
            for (int i = 0; i < 3; i++)
            {
                var tex = StillCapture.Render(cam, rt);
                var m = LensContrast.Measure(tex.GetRawTextureData(), tex.width, tex.height, 3, true);
                contrast += m.Contrast / 3;
                mean += m.Mean / 3;
                if (i == 2) File.WriteAllBytes(Path.Combine(outDir, label + ".png"), tex.EncodeToPNG());
                Object.DestroyImmediate(tex);
            }
            lens.Strength = 1;
            return new LensContrast.Result(contrast, mean);
        }

        static double Median(List<double> v)
        {
            if (v.Count == 0) return double.NaN;
            var s = v.OrderBy(x => x).ToList();
            return s[s.Count / 2];
        }
    }
}
