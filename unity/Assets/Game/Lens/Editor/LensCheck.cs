// U-58: GPU checks for the goggle lens, from the repo root on the GPU (batchmode without -quit or -nographics):
//   Unity.exe -batchmode -projectPath unity -logFile - -executeMethod SnowboardAnywhere.Game.Lens.EditorTools.LensCheck.Pixels
//     runs the lens shader's maths on fixtures/lens/lens.json's inputs for every lens and strength, with the C# uniforms, and
//     compares with TS's FRAG (tools/lens/lens_vectors.mjs). Exits 1 if any channel is off by more than 1e-4.
//   Unity.exe -batchmode -projectPath unity -logFile - -executeMethod SnowboardAnywhere.Game.Lens.EditorTools.LensCheck.Bench
//     -spot vail/china-bowl-north-rim [-view southwest] [-lens rose] [-bench 300] [-size 1280x720] [-time 12]
//     renders the spot's first view N times with the lens and logs the GPU median of the lens pass's three steps.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using SnowboardAnywhere.Game.EditorTools;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Pack;
using UnityEditor;
using UnityEngine;
using UnityEngine.Profiling;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace SnowboardAnywhere.Game.Lens.EditorTools
{
    public static class LensCheck
    {
        const double Tol = 1e-4;

        static string Repo => Path.GetFullPath(Path.Combine(Application.dataPath, "..", ".."));

        public static void Pixels()
        {
            int code = 1;
            try { code = CheckPixels(); } catch (Exception e) { Debug.LogException(e); }
            EditorApplication.Exit(code);
        }

        static float F(object o) => (float)(double)o;

        static int CheckPixels()
        {
            var fx = (Dictionary<string, object>)Json.Parse(File.ReadAllText(Path.Combine(Repo, "fixtures", "lens", "lens.json")));
            var inputs = (List<object>)fx["inputs"];
            int n = inputs.Count;
            var src = new Texture2D(n, 3, TextureFormat.RGBAFloat, false, true) { filterMode = FilterMode.Point };
            var px = new Color[n * 3];
            for (int i = 0; i < n; i++)
                for (int row = 0; row < 3; row++)
                {
                    var c = (List<object>)((List<object>)inputs[i])[row];
                    px[row * n + i] = new Color(F(c[0]), F(c[1]), F(c[2]), 1);
                }
            src.SetPixels(px);
            src.Apply(false);
            var rt = new RenderTexture(n, 1, 0, RenderTextureFormat.ARGBFloat, RenderTextureReadWrite.Linear);
            var read = new Texture2D(n, 1, TextureFormat.RGBAFloat, false, true);
            var pass = new LensPass();
            double worst = 0;
            int bad = 0;
            foreach (Dictionary<string, object> r in (List<object>)fx["pixels"])
            {
                string lens = (string)r["lens"];
                float k = F(r["strength"]);
                pass.Set(lens, k);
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
                var want = (List<object>)r["out"];
                double rowWorst = 0;
                for (int i = 0; i < n; i++)
                {
                    var w = (List<object>)want[i];
                    for (int ch = 0; ch < 3; ch++) rowWorst = Math.Max(rowWorst, Math.Abs(got[i][ch] - (double)w[ch]));
                }
                worst = Math.Max(worst, rowWorst);
                if (rowWorst > Tol) bad++;
                Debug.Log(string.Format(CultureInfo.InvariantCulture, "LensCheck: {0} at strength {1}: {2} pixels, worst error {3:G3}{4}",
                    lens, k, n, rowWorst, rowWorst > Tol ? " FAIL" : ""));
            }
            CoreUtils.Destroy(pass.Material);
            Debug.Log(string.Format(CultureInfo.InvariantCulture, "LensCheck: {0} lens rows of {1} pixels against TS {2}: worst error {3:G3} (tolerance {4}, an 8-bit step is {5:G3}); {6}",
                ((List<object>)fx["pixels"]).Count, n, fx["ts"], worst, Tol, 1 / 255.0, bad == 0 ? "all ok" : $"{bad} FAILED"));
            return bad == 0 ? 0 : 1;
        }

        public static void Bench()
        {
            try { StartBench(); }
            catch (Exception e) { Debug.LogException(e); EditorApplication.Exit(1); }
        }

        static void StartBench()
        {
            string spot = StillCapture.Arg("-spot") ?? throw new ArgumentException("give -spot <pack>/<spot>");
            var poses = EyePose.FromSpot(Path.Combine(Repo, "docs", "compare", spot, "spot.json"));
            var pose = poses.Find(p => p.id == (StillCapture.Arg("-view") ?? poses[0].id));
            string[] wh = (StillCapture.Arg("-size") ?? "1280x720").Split('x');
            int n = (int)StillCapture.Num("-bench", 300);

            ShaderUtil.allowAsyncCompilation = false;
            UnityEditor.SceneManagement.EditorSceneManager.NewScene(UnityEditor.SceneManagement.NewSceneSetup.EmptyScene);
            var stream = PackStream.Open(spot.Split('/')[0], StillCapture.Arg("-packs"));
            var cam = StillCapture.MakeScene(stream, out var terrain);
            EyeCamera.Place(cam, pose, stream.GroundNow);
            StillCapture.Settle(terrain, cam);
            var lens = cam.gameObject.AddComponent<GoggleLens>();
            lens.Setting = StillCapture.Arg("-lens") ?? "rose";
            var rt = new RenderTexture(int.Parse(wh[0]), int.Parse(wh[1]), 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { antiAliasing = 4 };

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
                    EditorApplication.Exit(total.Count > 0 ? 0 : 1);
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

        static double Median(List<double> v)
        {
            if (v.Count == 0) return double.NaN;
            var s = v.OrderBy(x => x).ToList();
            return s[s.Count / 2];
        }
    }
}
