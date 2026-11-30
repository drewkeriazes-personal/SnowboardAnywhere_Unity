// FEAT-429 (U-40): a still from the eye camera, from the command line. From the repo root, on the GPU (batchmode without
// -quit or -nographics; the project must not be open in the Editor):
//   "C:\Program Files\Unity\Hub\Editor\6000.3.29f1\Editor\Unity.exe" -batchmode -projectPath unity -executeMethod SnowboardAnywhere.Game.EditorTools.StillCapture.Run -logFile -
//     -spot vail/back-bowls-campbells [-view east]            every view of docs/compare/<pack>/<spot>/spot.json, or one
//     | -pack vail -spot china-bowl-north-rim/southwest         the same in the TS ?spot= form (GameOptions, U-80)
//       (U-91: a comma list of spots of one pack, shot one after another in this Editor; -compare <dir> reads <dir>/<spot>/spot.json, relative to the repo;
//       with -view, a spot in the list that lacks that view is skipped)
//     | -pack vail -x -620 -y 93.9 -h 99.7 [-pitch -9.6] [-fov 75] [-eye 1.7]   or one pose
//     [-size 1280x720] [-out <dir>] [-packs <dir>] [-roadsOnSnow] [-time <hour>|now] [-month 2]   the sun as TS ?time= (U-56; default the pack's sun)
//     [-weather <cover>] [-valleyfog] [-cloudtime 0]   the weather as TS ?weather= and ?valleyfog (U-57; default the view's,
//     else the spot's, else scattered), and the seconds of wind the cumulus are at
//     [-nomoguls] [-debugMoguls]   moguls (U-43): TS's default season (February, 7.36 m of creep, full size); -nomoguls is
// TS ?nomoguls, -debugMoguls TS ?debug=moguls (amplitude tint: green bumps in the geometry, red shader only). The eye
// sits over the ground with the bumps.
//     [-lens auto|rose|orange|yellow|green|blue|purple|clear|off [-helmet]]   the goggle lens (U-58; Auto reads the weather
//     above, -helmet shoots the helmet cam's untinted view)
// Writes eye-<view>.png and eye-<view>.jpg (quality 90, the committed copy, as TS shoot_spots.mjs) into -out (default
// docs/compare/unity/<pack>/<spot>/, or docs/compare/unity/<pack>/ for a pose). Logs "StillCapture:" lines with the pose
// asked for and the pose the camera is at, read back through WorldFrame; exits 1 if they differ (or anything throws).
// Packs: -packs, else SBA_PACKS, else packs/ beside the checkout's folder. The ground is U-41's TerrainLod; the pack's
// buildings (U-53) and U-54's roads (-roadsOnSnow: the "Roads and trails on snow" setting, default off as in TS) and
// bridges stand on it.
// Lifts (U-52): built on the ground a rider at the eye would get, carriers at time 0, no markers (as TS's eye camera).
// Trees (U-45): the production TreeRenderer at the TS High setting, settled before each still; -notrees leaves them out,
// -treedump <dir> writes the card atlas and the impostor atlases there.
// -density <k> sets the Trees setting (0.6 Medium: the far forest past 6 km is U-46's clumps).
// Tree wells (U-48): round the eye, from those trees, in TS's default February snowpack; -nowells leaves them out,
// -hidetrees keeps the trees (and their wells) but does not draw them, to see the wells under the boughs.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Threading;
using SnowboardAnywhere.Game.Lens;
using SnowboardAnywhere.Game.Lifts;
using SnowboardAnywhere.Game.Options;
using SnowboardAnywhere.Game.Props;
using SnowboardAnywhere.Game.Sky;
using SnowboardAnywhere.Game.Trees;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Game.Terrain;
using SnowboardAnywhere.Game.Roads;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Object = UnityEngine.Object;

namespace SnowboardAnywhere.Game.EditorTools
{
    public static class StillCapture
    {
        public const string TerrainMaterial = "Assets/Game/Terrain/Terrain.mat", BuildingsMaterial = "Assets/Game/Buildings/Buildings.mat";
        /// <summary>the most a read-back pose may differ from the asked one: metres (float steps at a few km) and degrees</summary>
        const double TolM = 1e-3, TolDeg = 1e-3;

        public static void Run()
        {
            Debug.Log($"StillCapture: options {GameOptions.Current}; {string.Join("; ", GameOptions.Current.Warnings)}");
            int code = 0;
            foreach (string spot in (Arg("-spot") ?? "").Split(','))
                try { code |= Capture(spot.Length > 0 ? spot : null); } catch (Exception e) { Debug.LogException(e); code = 1; }
            if (Application.isBatchMode) EditorApplication.Exit(code);
        }

        static int Capture(string spot)
        {
            string repo = Path.GetFullPath(Path.Combine(Application.dataPath, "..", ".."));
            string compare = Arg("-compare"); // U-91: <compare>/<spot>/spot.json instead of docs/compare/<pack>/<spot>/
            var at = GameOptions.SpotAt(spot, GameOptions.Current.Pack, Arg("-view"), (pk, sp) => // U-80: -spot in the TS form too
                Directory.Exists(compare != null ? Path.Combine(repo, compare, sp) : Path.Combine(repo, "docs", "compare", pk, sp)));
            spot = at?.Folder;
            string view = at?.View, slug;
            List<EyePose> poses;
            string outDir;
            if (spot != null)
            {
                slug = spot.Split('/')[0];
                poses = EyePose.FromSpot(Path.Combine(repo, compare ?? Path.Combine("docs", "compare", slug), spot.Substring(slug.Length + 1), "spot.json"));
                if (view != null) poses = poses.FindAll(p => p.id == view);
                if (poses.Count == 0 && view != null && Arg("-spot").Contains(",")) { Debug.Log($"StillCapture: {spot} has no view {view}, skipped"); return 0; }
                if (poses.Count == 0) throw new ArgumentException($"{spot} has no view {view}");
                outDir = Path.Combine("docs", "compare", "unity", spot);
            }
            else
            {
                slug = Arg("-pack") ?? throw new ArgumentException("give -spot <pack>/<spot> or -pack <slug> -x -y -h");
                var p = new EyePose { x = Num("-x", null), y = Num("-y", null), h = Num("-h", null), pitch = Num("-pitch", 0), fov = Num("-fov", 75), eye = Num("-eye", 1.7) };
                p.id = string.Format(CultureInfo.InvariantCulture, "{0}_{1}_{2}", p.x, p.y, p.h);
                poses = new List<EyePose> { p };
                outDir = Path.Combine("docs", "compare", "unity", slug);
            }
            outDir = Path.GetFullPath(Path.Combine(repo, Arg("-out") ?? outDir));
            Directory.CreateDirectory(outDir);
            string[] wh = (Arg("-size") ?? "1280x720").Split('x');
            int w = int.Parse(wh[0]), h = int.Parse(wh[1]);

            ShaderUtil.allowAsyncCompilation = false; // no placeholder shaders in the still
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var stream = PackStream.Open(slug, Arg("-packs"));
            Debug.Log($"StillCapture: pack {stream.Reader.Dir} build {stream.Reader.Meta.Build}, frame origin {WorldFrame.Origin}");
            var cam = MakeScene(stream, out var terrain, out var sky);
            terrain.SetMoguls(Flag("-nomoguls") ? 0 : 1, TerrainMoguls.SeasonCreep(2, DateTime.UtcNow.Year));
            TerrainLod.SetMogulDebug(Flag("-debugMoguls"));
            var trees = Flag("-notrees") ? null : MakeTrees(stream.Reader, cam);
            if (trees != null && !Flag("-nowells")) terrain.SetTrees(new TreeCellSource(stream.Reader, () => trees.Stream?.Cells));
            if (trees != null) trees.drawTrees = !Flag("-hidetrees");
            var bridges = new GameObject("Bridges").AddComponent<Bridges>();
            bridges.Init(stream.Reader);
            var roads = new GameObject("Roads").AddComponent<Roads.Roads>();
            roads.decks = bridges.Decks;
            roads.Init(terrain, Array.IndexOf(Environment.GetCommandLineArgs(), "-roadsOnSnow") >= 0);
            var lifts = new LiftNetwork(stream) { CarrierTime = 0 };
            lifts.Markers.SetActive(false);
            var lines = new LiftLines(stream, lifts.All, null);
            var props = new WorldProps(stream.Reader, null); // U-55: signs, rope, landmarks (trial gates stay off, as in TS)
            var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { antiAliasing = 4 };
            int code = 0;
            sky.CloudTime = Num("-cloudtime", 0);
            foreach (var pose in poses)
            {
                string weather = Arg("-weather") ?? pose.weather ?? "scattered";
                var cover = Weather.Parse(weather) ?? throw new ArgumentException($"unknown weather {weather}");
                sky.SetWeather(cover, Array.IndexOf(Environment.GetCommandLineArgs(), "-valleyfog") >= 0);
                Debug.Log($"StillCapture: weather {weather}{(sky.ValleyFog ? " with valley fog" : "")}, cloud time {sky.CloudTime} s");
                if (cam.TryGetComponent<GoggleLens>(out var lens)) lens.Weather = Weather.Names[(int)cover]; // what Auto reads
                double ground = EyeCamera.Place(cam, pose, terrain.GroundNow);
                if (trees != null) SettleTrees(trees, cam);
                if (terrain.Wells != null)
                {
                    terrain.Wells.Follow(pose.x, pose.y); // as TS's detached camera: the wells follow the eye
                    ground = EyeCamera.Place(cam, pose, terrain.GroundNow);
                    Debug.Log($"StillCapture: {pose.id} wells: {terrain.Wells.Sim.count} round ({terrain.Wells.Sim.x0}, {terrain.Wells.Sim.y0})");
                }
                if (!Check(pose, cam, ground, w, h)) code = 1;
                Settle(terrain, cam);
                roads.Tick(cam.transform.position);
                var (px, py, _) = WorldFrame.ToPack(cam.transform.position);
                bridges.Maintain(1, px, py); // the creek-bed dips under the now loaded fine tiles
                lifts.Settle(pose.x, pose.y);
                while (lines.Maintain(pose.x, pose.y)) { stream.Apply(); Thread.Sleep(2); }
                LoadMask(stream.Reader.Mask, pose.x, pose.y);
                props.Maintain(0, pose.x, pose.y, pose.x, pose.y);
                if (trees != null) SettleTrees(trees, cam);
                if (trees != null && Arg("-treedump") is string dump) { trees.Kit.Dump(dump); trees.Clumps?.Dump(dump); }
                var tex = Render(cam, rt);
                if (trees != null)
                {
                    var n = trees.DrawnPerLod();
                    Debug.Log($"StillCapture: {pose.id} trees: {trees.LiveTrees} in {trees.LiveCells} cells, drawn lod0 {n[0]} lod1 {n[1]} lod2 {n[2]} impostors {n[3]}, buffers {trees.BufferBytes / 1048576.0:F1} MB"
                        + (trees.Clumps != null ? $", clumps {trees.Clumps.Count} ({trees.Clumps.BakedTrees} trees baked)" : "") + $", canopy {trees.Canopy:F2}");
                }
                string png = Path.Combine(outDir, $"eye-{pose.id}.png");
                File.WriteAllBytes(png, tex.EncodeToPNG());
                File.WriteAllBytes(Path.ChangeExtension(png, ".jpg"), tex.EncodeToJPG(90));
                Object.DestroyImmediate(tex);
                Debug.Log($"StillCapture: wrote {png} and .jpg ({w}x{h})");
            }
            rt.Release();
            return code;
        }

        /// <summary>log the pose asked for beside the pose the camera is at, read back through the frame; false if they differ</summary>
        static bool Check(EyePose want, Camera cam, double ground, int w, int h)
        {
            var (got, roll) = EyeCamera.Measure(cam, ground);
            double dh = Math.Abs(((got.h - want.h) % 360 + 540) % 360 - 180);
            double dm = Math.Max(Math.Abs(got.x - want.x), Math.Max(Math.Abs(got.y - want.y), Math.Abs(got.eye - Math.Max(EyeCamera.MinEye, want.eye))));
            double dd = Math.Max(dh, Math.Max(Math.Abs(got.pitch - want.pitch), Math.Max(Math.Abs(got.fov - want.fov), Math.Abs(roll))));
            bool ok = dm <= TolM && dd <= TolDeg;
            Debug.Log(string.Format(CultureInfo.InvariantCulture,
                "StillCapture: {0} asked {1}; camera x {2:F4} y {3:F4} eye {4:F4} m over ground {5:F3} m, h {6:F4} pitch {7:F4} roll {8:F4} vfov {9:F4} " +
                "(hfov {10:F2} at {11}x{12}), near {13} far {14}; worst error {15:G3} m, {16:G3} deg: {17}",
                want.id, want, got.x, got.y, got.eye, ground, got.h, got.pitch, roll, got.fov,
                Camera.VerticalToHorizontalFieldOfView(cam.fieldOfView, (float)w / h), w, h, cam.nearClipPlane, cam.farClipPlane, dm, dd, ok ? "pose ok" : "POSE MISMATCH"));
            return ok;
        }

        /// <summary>the eye camera, terrain and buildings under U-11's flat sun and fill (the snow, boot and terrain tools' stills)</summary>
        public static Camera MakeScene(PackStream stream, out TerrainLod terrain)
        {
            var cam = Eye();
            cam.backgroundColor = new Color(0.42f, 0.62f, 0.88f);
            var sun = new GameObject("Sun", typeof(Light)).GetComponent<Light>();
            sun.type = LightType.Directional;
            sun.color = new Color(1, 0.97f, 0.92f);
            sun.transform.rotation = Quaternion.Euler(32, 330, 0);
            // ambient: U-11's flat sky fill as the ambient probe, which the terrain shader reads (SampleSH)
            var sh = new SphericalHarmonicsL2();
            sh.AddAmbientLight(new Color(0.42f, 0.48f, 0.6f) * 0.8f);
            RenderSettings.ambientMode = AmbientMode.Custom;
            RenderSettings.ambientProbe = sh;
            terrain = Ground(stream);
            return cam;
        }

        /// <summary>the same under U-56's sky, which sets the sun, the ambient probe the terrain shader reads, and the haze</summary>
        public static Camera MakeScene(PackStream stream, out TerrainLod terrain, out SkyRig sky)
        {
            var cam = Eye();
            sky = SkyRig.Create(stream.Reader.Meta, Arg("-time"), (int)Num("-month", 2)); // U-56
            Debug.Log(string.Format(CultureInfo.InvariantCulture, "StillCapture: sun azimuth {0:F4} elevation {1:F4} (time {2}, month {3}, hour {4:F2}, UTC offset {5})",
                sky.Light.Azimuth, sky.Light.Elevation, Arg("-time") ?? "pack", sky.Clock.Month, sky.Clock.Hour(DateTime.UtcNow), sky.Clock.UtcOffset));
            terrain = Ground(stream);
            if (Arg("-lens") != null) // U-58; Capture sets its Weather per view
            {
                var lens = cam.gameObject.AddComponent<GoggleLens>();
                lens.Setting = Arg("-lens");
                lens.ThroughGoggles = !Flag("-helmet");
                Debug.Log($"StillCapture: lens {lens.Setting}{(lens.ThroughGoggles ? "" : " (helmet cam)")}");
            }
            return cam;
        }

        static Camera Eye()
        {
            var cam = new GameObject("Eye camera", typeof(Camera)) { tag = "MainCamera" }.GetComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            return cam;
        }

        static TerrainLod Ground(PackStream stream)
        {
            var terrain = new GameObject("Terrain").AddComponent<TerrainLod>();
            terrain.material = AssetDatabase.LoadAssetAtPath<Material>(TerrainMaterial);
            terrain.maxBuilds = int.MaxValue;
            terrain.Init(stream);
            var buildings = new GameObject("Buildings").AddComponent<Buildings.Buildings>(); // U-53
            buildings.material = AssetDatabase.LoadAssetAtPath<Material>(BuildingsMaterial);
            buildings.Build(stream.Reader.Features);
            return terrain;
        }

        const string TreesDir = "Assets/Game/Trees/Shaders/";

        /// <summary>U-45's forest for this pack, drawn for the eye camera</summary>
        public static TreeRenderer MakeTrees(SnowboardAnywhere.Pack.PackReader pack, Camera cam)
        {
            var t = new GameObject("Trees").AddComponent<TreeRenderer>();
            t.cull = AssetDatabase.LoadAssetAtPath<ComputeShader>(TreesDir + "TreeCull.compute");
            t.nearShader = AssetDatabase.LoadAssetAtPath<Shader>(TreesDir + "TreeNear.shader");
            t.farShader = AssetDatabase.LoadAssetAtPath<Shader>(TreesDir + "TreeFar.shader");
            t.bakeShader = AssetDatabase.LoadAssetAtPath<Shader>(TreesDir + "TreeBake.shader");
            t.clumpShader = AssetDatabase.LoadAssetAtPath<Shader>(TreesDir + "Clumps.shader");
            t.clumpBakeShader = AssetDatabase.LoadAssetAtPath<Shader>(TreesDir + "ClumpBake.shader");
            t.targetCamera = cam;
            t.uploadBudget = 0;
            t.wind = 0;
            if (Arg("-density") is string k) t.density = float.Parse(k, CultureInfo.InvariantCulture); // the TS Trees setting (1 High, 0.6 Medium)
            t.Init(pack);
            return t;
        }

        /// <summary>stream, build and upload every tree cell in reach of the camera</summary>
        public static void SettleTrees(TreeRenderer trees, Camera cam)
        {
            var t0 = DateTime.UtcNow;
            do
            {
                trees.Tick(cam.transform.position);
                if ((DateTime.UtcNow - t0).TotalSeconds > 600) throw new TimeoutException("trees not settled after 600 s");
                Thread.Sleep(2);
            } while (!trees.Settled);
            Debug.Log($"StillCapture: trees settled in {(DateTime.UtcNow - t0).TotalMilliseconds:F0} ms");
        }

        public static void Settle(TerrainLod terrain, Camera cam)
        {
            var t0 = DateTime.UtcNow;
            while (true)
            {
                terrain.Tick(cam.transform.position);
                if (terrain.Settled) return;
                if ((DateTime.UtcNow - t0).TotalSeconds > 600) throw new TimeoutException("terrain not settled after 600 s");
                if (terrain.Tiles.Pending > 0 || terrain.Busy) Thread.Sleep(1);
            }
        }

        /// <summary>the surface mask tiles within 1 km, now (the SLOW signs move to the groomed edge once it is in)</summary>
        static void LoadMask(SnowboardAnywhere.Pack.MaskSet m, double x, double y)
        {
            if (m == null) return;
            for (double v = y - 1000; v <= y + 1000; v += m.Size)
                for (double u = x - 1000; u <= x + 1000; u += m.Size)
                {
                    int tx = (int)Math.Floor((u - m.Meta.MinX) / m.Size), ty = (int)Math.Floor((v - m.Meta.MinY) / m.Size);
                    if (m.Contains(u, v) && !m.Has(u, v)) m.LoadTile(tx, ty);
                }
        }

        public static Texture2D Render(Camera cam, RenderTexture rt)
        {
            var req = new UniversalRenderPipeline.SingleCameraRequest { destination = rt };
            if (RenderPipeline.SupportsRenderRequest(cam, req)) RenderPipeline.SubmitRenderRequest(cam, req);
            else { cam.targetTexture = rt; cam.Render(); cam.targetTexture = null; }
            var prev = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
            tex.Apply();
            RenderTexture.active = prev;
            return tex;
        }

        public static string Arg(string name)
        {
            var a = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(a, name);
            return i >= 0 && i + 1 < a.Length ? a[i + 1] : null;
        }

        public static bool Flag(string name) => Array.IndexOf(Environment.GetCommandLineArgs(), name) >= 0;

        public static double Num(string name, double? fallback)
        {
            string s = Arg(name);
            if (s != null) return double.Parse(s, CultureInfo.InvariantCulture);
            return fallback ?? throw new ArgumentException($"{name} is required");
        }
    }
}
