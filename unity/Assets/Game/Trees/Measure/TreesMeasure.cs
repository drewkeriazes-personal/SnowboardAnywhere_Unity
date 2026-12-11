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
using Debug = UnityEngine.Debug;

namespace SnowboardAnywhere.Game.Trees.Measure
{
    /// <summary>
    /// U-45: the forest's GPU cost in a player, as U-14's SpikeMeasure (FEAT-406) measures it. For each view (-views: a
    /// JSON list of {id, x, y, h, pitch, fov, eye}, U-14's Spike/Measure/views.json; -spots: spot.json files) the eye camera
    /// sits at the pose, the terrain and the trees settle, then 3 s of warm-up and a hold of
    /// -hold s (default 10) with the trees and one without (-density the Trees setting, default 1; -noocclusion: every tree in
    /// view drawn); per hold the median and 15th percentile of FrameTimingManager's
    /// GPU and CPU frame times and the trees drawn per LOD. The ground is the game's terrain (as StillCapture's), so the
    /// occlusion sees the hills (since 4x MSAA it reads the depth the SSAO prepass draws, which U-11's spike terrain is not
    /// in). -midcards sets TreeRenderer.midCards (2000: no one-quad cards), -ssaoreach TreeRenderer.ssaoReach (1e8: every tree in the
    /// SSAO prepass). JSON to -out. Packs: -packs, else SBA_PACKS. -pack the slug.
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
            trees.occlusion = !Args.Has("-noocclusion");
            trees.midCards = (float)Args.Number("-midcards", trees.midCards);
            trees.ssaoReach = (float)Args.Number("-ssaoreach", trees.ssaoReach);
            trees.density = (float)Args.Number("-density", trees.density); // the Trees setting (U-46: 0.6 Medium draws the clumps)
            var stream = PackStream.Open(Args.Get("-pack") ?? "vail", Args.Get("-packs"));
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
                for (int pass = 0; pass < 2; pass++)
                {
                    trees.drawTrees = pass == 0;
                    for (var t = Stopwatch.StartNew(); t.Elapsed.TotalSeconds < warmup;) yield return null;
                    var gpu = new List<double>(); var cpu = new List<double>();
                    for (var t = Stopwatch.StartNew(); t.Elapsed.TotalSeconds < hold;)
                    {
                        yield return null;
                        FrameTimingManager.CaptureFrameTimings();
                        if (FrameTimingManager.GetLatestTimings(1, timing) == 1)
                        {
                            if (timing[0].gpuFrameTime > 0) gpu.Add(timing[0].gpuFrameTime);
                            if (timing[0].cpuFrameTime > 0) cpu.Add(timing[0].cpuFrameTime);
                        }
                    }
                    var n = pass == 0 ? trees.DrawnPerLod() : new long[4];
                    string line = string.Format(CultureInfo.InvariantCulture,
                        "    {{ \"id\": \"{0}\", \"trees\": {1}, \"gpuMs\": {2:F3}, \"gpuP15\": {3:F3}, \"cpuMs\": {4:F3}, \"frames\": {5}, \"lod0\": {6}, \"lod1\": {7}, \"lod2\": {8}, \"impostors\": {9}, \"lod0Mid\": {13}, \"liveTrees\": {10}, \"bufferMB\": {11:F1}, \"clumps\": {12} }}",
                        v.id, pass == 0 ? "true" : "false", Pct(gpu, 0.5), Pct(gpu, 0.15), Pct(cpu, 0.5), gpu.Count,
                        n[0], n[1], n[2], n[3], trees.LiveTrees, trees.BufferBytes / 1048576.0, pass == 0 && trees.Clumps != null ? trees.Clumps.Count : 0,
                        pass == 0 ? trees.DrawnMid() : 0);
                    Debug.Log("[trees measure] " + line.Trim());
                    sb.Append(line).Append(vi == views.Count - 1 && pass == 1 ? "\n" : ",\n");
                }
                trees.drawTrees = true;
            }
            sb.Append("  ]\n}\n");
            File.WriteAllText(Args.Get("-out") ?? Path.Combine(Application.dataPath, "..", "trees-measure.json"), sb.ToString());
            Application.Quit();
        }

        static double Pct(List<double> v, double p) { if (v.Count == 0) return -1; var s = v.OrderBy(x => x).ToList(); return s[(int)(p * (s.Count - 1))]; }
    }
}
