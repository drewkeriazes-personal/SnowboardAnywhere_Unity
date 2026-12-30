using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using SnowboardAnywhere.Game.Options;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Game.Terrain;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Debug = UnityEngine.Debug;

namespace SnowboardAnywhere.Game.Trees.Measure
{
    /// <summary>
    /// The forest's GPU cost in a player. For each view (-views: a JSON list of {id, x, y, h, pitch, fov, eye}, as
    /// Assets/Game/Terrain/Editor/views.json; -spots: spot.json files) the eye camera
    /// sits at the pose, the terrain and the trees settle, then 3 s of warm-up and -hold s (default 10) each with the trees,
    /// with the trees under -before's switches when given (-before "-noocclusion"; several sets with a ; between are the passes
    /// before, before2 and so on), and without them, taken in turns of 1 s so another process's load on a shared GPU lands on every pass alike (-density the Trees setting, default 1;
    /// -noocclusion: every tree in view drawn; -noshadowreach: every LOD0 and LOD1 tree in the shadow distance casts); per
    /// pass the median and 15th percentile of FrameTimingManager's
    /// GPU and CPU frame times and the trees drawn per LOD. The ground is the game's terrain (as StillCapture's), so the
    /// occlusion sees the hills. -midcards sets TreeRenderer.midCards (2000: no one-quad cards) and
    /// -closetrees TreeRenderer.closeTrees (0: LOD0 from the camera), -nocloseorder its
    /// closeOrder off, -fullcasters its fullCasters (2000: every shadow from the full cards). JSON to -out. Packs: -packs,
    /// else SBA_PACKS. -pack the slug. For the whole run: -nosunshadows, the trees without their shadow pass (#102's 5 ms target
    /// is that number), and -cascades, the sun's shadow maps (default the asset's 1; the game's Medium and High draw 2).
    /// </summary>
    public sealed class TreesMeasure : MonoBehaviour
    {
        static CommandArgs Args => CommandArgs.Current;

        public TreeRenderer trees;
        public TerrainLod terrain;
        public Camera cam;
        public float warmup = 3, hold = 10;
        readonly FrameTiming[] timing = new FrameTiming[1];

        static List<EyePose> Views()
        {
            var poses = new List<EyePose>();
            if (Args.Get("-views") is string vf)
                foreach (Dictionary<string, object> v in (List<object>)Json.Parse(File.ReadAllText(vf)))
                    poses.Add(new EyePose { id = (string)v["id"], x = (double)v["x"], y = (double)v["y"], h = (double)v["h"], pitch = (double)v["pitch"], fov = (double)v["fov"], eye = (double)v["eye"] });
            if (Args.Get("-spots") is string sf)
                foreach (var f in sf.Split(';'))
                    foreach (var p in EyePose.FromSpot(f)) { var q = p; q.id = $"{Path.GetFileName(Path.GetDirectoryName(f))}/{p.id}"; poses.Add(q); }
            return poses;
        }

        IEnumerator Start()
        {
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = -1;
            hold = (float)Args.Number("-hold", hold);
            if (Args.Has("-nosunshadows")) RenderSettings.sun.shadows = LightShadows.None;
            if (GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset urp)
                urp.shadowCascadeCount = (int)Args.Number("-cascades", urp.shadowCascadeCount);
            var after = Switches.Of(trees).With(Args);
            after.Apply(trees);
            var passes = new List<Pass> { new Pass("after", true, after) };
            if (Args.Get("-before") is string b)
            {
                foreach (string set in b.Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    var words = set.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                    passes.Add(new Pass(passes.Count == 1 ? "before" : $"before{passes.Count}", true, after.With(new CommandArgs(words))));
                }
            }
            passes.Add(new Pass("off", false, after));
            trees.density = (float)Args.Number("-density", trees.density); // the Trees setting (U-46: 0.6 Medium draws the clumps)
            var stream = PackStream.Open(RunOptions.Current.PackOr("vail"));
            terrain.maxBuilds = int.MaxValue;
            terrain.Init(stream);
            var load = Stopwatch.StartNew();
            trees.Init(stream.Reader);
            var sb = new StringBuilder("{\n");
            sb.Append($"  \"gpu\": \"{SystemInfo.graphicsDeviceName}\", \"api\": \"{SystemInfo.graphicsDeviceType}\", \"size\": \"{Screen.width}x{Screen.height}\", \"pack\": \"{stream.Reader.Meta.Build}\",\n  \"views\": [\n");
            var views = Views();
            for (int vi = 0; vi < views.Count; vi++)
            {
                var v = views[vi];
                EyeCamera.Place(cam, v, stream.GroundNow);
                var settle = Stopwatch.StartNew();
                while (!(terrain.Settled && trees.Settled) && settle.Elapsed.TotalSeconds < 300) { terrain.Tick(cam.transform.position); yield return null; }
                if (vi == 0) Debug.Log($"[trees measure] first view settled {load.ElapsedMilliseconds} ms after load start");
                passes[0].Set(trees);
                for (var t = Stopwatch.StartNew(); t.Elapsed.TotalSeconds < warmup;) yield return null;
                foreach (var p in passes) p.Clear();
                for (int round = 0; round < Mathf.Max(1, Mathf.RoundToInt(hold / Chunk)); round++)
                    foreach (var p in passes)
                    {
                        p.Set(trees);
                        for (var t = Stopwatch.StartNew(); t.Elapsed.TotalSeconds < Settle;) yield return null;
                        for (var t = Stopwatch.StartNew(); t.Elapsed.TotalSeconds < Chunk;)
                        {
                            yield return null;
                            FrameTimingManager.CaptureFrameTimings();
                            if (FrameTimingManager.GetLatestTimings(1, timing) == 1)
                            {
                                if (timing[0].gpuFrameTime > 0) p.Gpu.Add(timing[0].gpuFrameTime);
                                if (timing[0].cpuFrameTime > 0) p.Cpu.Add(timing[0].cpuFrameTime);
                            }
                        }
                        if (p.Trees) { p.Drawn = trees.DrawnPerLod(); p.Mid = trees.DrawnMid(); p.Close = trees.DrawnClose(); }
                    }
                for (int pi = 0; pi < passes.Count; pi++)
                {
                    var p = passes[pi];
                    var n = p.Drawn;
                    string line = string.Format(CultureInfo.InvariantCulture,
                        "    {{ \"id\": \"{0}\", \"pass\": \"{14}\", \"trees\": {1}, \"gpuMs\": {2:F3}, \"gpuP15\": {3:F3}, \"cpuMs\": {4:F3}, \"frames\": {5}, \"lod0\": {6}, \"lod1\": {7}, \"lod2\": {8}, \"impostors\": {9}, \"lod0Mid\": {13}, \"close\": {15}, \"liveTrees\": {10}, \"bufferMB\": {11:F1}, \"clumps\": {12} }}",
                        v.id, p.Trees ? "true" : "false", Pct(p.Gpu, 0.5), Pct(p.Gpu, 0.15), Pct(p.Cpu, 0.5), p.Gpu.Count,
                        n[0], n[1], n[2], n[3], trees.LiveTrees, trees.BufferBytes / 1048576.0, p.Trees && trees.Clumps != null ? trees.Clumps.Count : 0,
                        p.Mid, p.Name, p.Close);
                    Debug.Log("[trees measure] " + line.Trim());
                    sb.Append(line).Append(vi == views.Count - 1 && pi == passes.Count - 1 ? "\n" : ",\n");
                }
                passes[0].Set(trees);
            }
            sb.Append("  ]\n}\n");
            File.WriteAllText(Args.Get("-out") ?? Path.Combine(Application.dataPath, "..", "trees-measure.json"), sb.ToString());
            Application.Quit();
        }

        /// <summary>s a pass draws before its frames count (the occlusion reads the frame before), and s it counts in each turn</summary>
        const float Settle = 0.25f, Chunk = 1;

        /// <summary>the renderer switches a pass draws with: the run's own, then -before's over them for the before pass</summary>
        readonly struct Switches
        {
            readonly bool occlusion, shadowReach, closeOrder;
            readonly float midCards, closeTrees, fullCasters;

            Switches(bool occlusion, bool shadowReach, bool closeOrder, float midCards, float closeTrees, float fullCasters)
            {
                this.occlusion = occlusion; this.shadowReach = shadowReach; this.closeOrder = closeOrder; this.midCards = midCards;
                this.closeTrees = closeTrees; this.fullCasters = fullCasters;
            }

            public static Switches Of(TreeRenderer t) => new Switches(t.occlusion, t.shadowReach, t.closeOrder,
                t.midCards, t.closeTrees, t.fullCasters);

            public Switches With(CommandArgs a) => new Switches(
                occlusion && !a.Has("-noocclusion"), shadowReach && !a.Has("-noshadowreach"), closeOrder && !a.Has("-nocloseorder"),
                (float)a.Number("-midcards", midCards), (float)a.Number("-closetrees", closeTrees),
                (float)a.Number("-fullcasters", fullCasters));

            public void Apply(TreeRenderer t)
            {
                t.occlusion = occlusion; t.shadowReach = shadowReach; t.closeOrder = closeOrder; t.midCards = midCards;
                t.closeTrees = closeTrees; t.fullCasters = fullCasters;
            }
        }

        /// <summary>one of a view's passes, measured in turns with the others: the trees under the run's switches, under
        /// -before's, or none</summary>
        sealed class Pass
        {
            public readonly string Name;
            public readonly bool Trees;
            readonly Switches switches;
            public readonly List<double> Gpu = new List<double>(), Cpu = new List<double>();
            public long[] Drawn = new long[4];
            public long Mid, Close;

            public Pass(string name, bool trees, Switches switches) { Name = name; Trees = trees; this.switches = switches; }

            public void Set(TreeRenderer t) { switches.Apply(t); t.drawTrees = Trees; }
            public void Clear() { Gpu.Clear(); Cpu.Clear(); Drawn = new long[4]; Mid = 0; }
        }

        static double Pct(List<double> v, double p) { if (v.Count == 0) return -1; var s = v.OrderBy(x => x).ToList(); return s[(int)(p * (s.Count - 1))]; }
    }
}
