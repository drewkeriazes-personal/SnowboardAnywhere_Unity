// Eye-camera stills of compare spots or one pose, from the command line, on the GPU (batchmode without -quit or
// -nographics, the project closed in the Editor). The core builds the camera, sky, terrain and buildings and checks
// each pose; every feature on top is a StillStep in its own editor folder. Options and output:
// docs/dev/world.md > World frame, pack streaming and still capture.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using SnowboardAnywhere.Game.Cameras;
using SnowboardAnywhere.Game.Lens;
using SnowboardAnywhere.Game.Options;
using SnowboardAnywhere.Game.Riding;
using SnowboardAnywhere.Game.Sky;
using SnowboardAnywhere.Game.Trees;
using SnowboardAnywhere.Game.Vfx;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Game.World.Built;
using SnowboardAnywhere.Game.Terrain;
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
        public const string TerrainMaterial = "Assets/Game/Terrain/Terrain.mat";
        /// <summary>the most a read-back pose may differ from the asked one: metres (float steps at a few km) and degrees</summary>
        const double TolM = 1e-3, TolDeg = 1e-3;

        static CommandArgs Args => CommandArgs.Current;
        static GameOptions Options => RunOptions.Current;

        public static void Run()
        {
            Debug.Log($"StillCapture: options {Options}; {string.Join("; ", Options.Warnings)}");
            int code = 0;
            List<StillConditions> conditions;
            try { conditions = StillConditions.Parse(Args.Get("-quality"), Args.Get("-newsnow"), Options); }
            catch (ArgumentException e) { Debug.LogException(e); conditions = new List<StillConditions>(); code = 1; }
            foreach (string spot in Options.Spot.Split(','))
                foreach (var c in conditions)
                    try { code |= Capture(spot.Length > 0 ? spot : null, c); } catch (Exception e) { Debug.LogException(e); code = 1; }
            if (Application.isBatchMode) EditorApplication.Exit(code);
        }

        /// <summary>every <see cref="StillStep"/> in the project, fresh, in the order they run</summary>
        public static List<StillStep> Steps() => TypeCache.GetTypesDerivedFrom<StillStep>()
            .Where(t => !t.IsAbstract)
            .Select(t => (StillStep)Activator.CreateInstance(t))
            .OrderBy(s => s.Order).ThenBy(s => s.GetType().FullName, StringComparer.Ordinal)
            .ToList();

        /// <summary>one spot (or the -x -y -h pose) under one -quality and -newsnow pairing (null: the usual still)</summary>
        static int Capture(string spot, StillConditions conditions)
        {
            string repo = Path.GetFullPath(Path.Combine(Application.dataPath, "..", ".."));
            string compare = Args.Get("-compare"); // <compare>/<spot>/spot.json instead of docs/compare/<pack>/<spot>/
            var at = GameOptions.SpotAt(spot, Options.Pack, Options.View, (pk, sp) => // -spot in the TS form too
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
                if (poses.Count == 0 && view != null && Options.Spot.Contains(","))
                {
                    Debug.Log($"StillCapture: {spot} has no view {view}, skipped");
                    return 0;
                }
                if (poses.Count == 0) throw new ArgumentException($"{spot} has no view {view}");
                outDir = Path.Combine("docs", "compare", "unity", spot);
            }
            else if (Args.Get("-poses") is string list) // a view list (TS aerial.mjs and views.mjs)
            {
                slug = Options.PackOr(null) ?? throw Required("-pack");
                poses = EyePose.FromList(Path.Combine(repo, list));
                outDir = Path.Combine("docs", "compare", "unity", slug, Path.GetFileNameWithoutExtension(list));
            }
            else
            {
                slug = Options.PackOr(null) ?? throw Required("-pack");
                var p = new EyePose
                {
                    x = Options.X ?? throw Required("-x"), y = Options.Y ?? throw Required("-y"), h = Options.H ?? throw Required("-h"),
                    pitch = Options.Pitch ?? 0, fov = Options.Fov ?? 75, eye = Options.Eye ?? 1.7,
                };
                p.id = string.Format(CultureInfo.InvariantCulture, "{0}_{1}_{2}", p.x, p.y, p.h);
                poses = new List<EyePose> { p };
                outDir = Path.Combine("docs", "compare", "unity", slug);
            }
            outDir = Path.GetFullPath(Path.Combine(repo, Args.Get("-out") ?? outDir));
            Directory.CreateDirectory(outDir);
            var (w, h) = Args.Size(1280, 720);

            ShaderUtil.allowAsyncCompilation = false; // no placeholder shaders in the still
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var stream = PackStream.Open(slug);
            Debug.Log($"StillCapture: pack {stream.Reader.Dir} build {stream.Reader.Meta.Build}, frame origin {WorldFrame.Origin}");
            var cam = MakeScene(stream, out var terrain, out var sky);
            var scene = new StillScene(stream, cam, terrain, sky) { Conditions = conditions };
            Object.FindFirstObjectByType<Buildings.Buildings>()?.Fill(scene.Standing);
            if (conditions != null)
            {
                Debug.Log($"StillCapture: {conditions}: trees {conditions.Trees}, forest {conditions.Forest}, "
                    + $"shadows {conditions.Shadows}, new snow {conditions.SnowCover}");
                ApplyConditions(sky, conditions);
            }
            var steps = Steps();
            Debug.Log($"StillCapture: steps {string.Join(", ", steps.Select(s => s.GetType().Name))}");
            foreach (var step in steps) step.Setup(scene);
            var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { antiAliasing = 4 };
            int code = 0;
            sky.CloudTime = Args.Number("-cloudtime", 0);
            sky.CloudShadows = !Options.NoCloudShade;
            sky.SkySides = !Options.NoSkySide;
            sky.BrightSide = Options.BrightSide;
            foreach (var asked in poses)
            {
                scene.View = asked;
                var pose = asked.chase != null ? ChaseStill.Eye(new GroundNow(terrain), asked) : asked;
                if (asked.chase != null)
                    Debug.Log($"StillCapture: {asked.id} chase camera behind a rider at {asked} at {asked.chase} m/s: {pose}");
                string weather = Options.Cover ?? pose.weather ?? "scattered";
                var cover = Weather.Parse(weather) ?? throw new ArgumentException($"unknown weather {weather}");
                sky.SetWeather(cover, Options.ValleyFog);
                SetSkiLines(sky, conditions?.SnowCover ?? 0); // a storm has none
                Debug.Log($"StillCapture: weather {weather}{(sky.ValleyFog ? " with valley fog" : "")}, cloud time {sky.CloudTime} s");
                if (cam.TryGetComponent<GoggleLens>(out var lens)) lens.Weather = Weather.Names[(int)cover]; // what Auto reads
                scene.Ground = EyeCamera.Place(cam, pose, terrain.GroundNow);
                foreach (var step in steps) step.PlaceEye(scene, pose);
                if (!Check(pose, cam, scene.Ground, w, h)) code = 1;
                Settle(terrain, cam);
                Object.FindFirstObjectByType<Buildings.Buildings>()?.Settle(cam.transform.position);
                foreach (var step in steps) step.Settle(scene, pose);
                foreach (var step in steps) step.BeforeRender(scene, pose);
                var tex = Still(cam, rt);
                foreach (var step in steps) step.AfterRender(scene, pose);
                string png = Path.Combine(outDir, $"eye-{pose.id}{conditions?.Suffix}.png");
                File.WriteAllBytes(png, tex.EncodeToPNG());
                File.WriteAllBytes(Path.ChangeExtension(png, ".jpg"), tex.EncodeToJPG(90));
                Object.DestroyImmediate(tex);
                Debug.Log($"StillCapture: wrote {png} and .jpg ({w}x{h})");
            }
            rt.Release();
            return code;
        }

        /// <summary>the sun's shadows as Settings > Shadows and Detail set them and the day's new snow, for a -quality and -newsnow pairing</summary>
        public static void ApplyConditions(SkyRig sky, StillConditions conditions)
        {
            sky.Sun.shadows = UI.GraphicsApply.SunShadows(conditions.Shadows, null).Item1;
            UI.GraphicsApply.ShadowMaps(conditions.Quality);
            DrawDay(sky, Day(Args), conditions.SnowCover);
            BuiltLook.Plain = !conditions.Look.BuiltDetail;
            Object.FindFirstObjectByType<Buildings.Buildings>().Detailed = conditions.Look.BuiltDetail;
        }

        /// <summary>Settings > Snow conditions for the stills (-snowday fresh, mid or spring), TS's mid-season day when not given</summary>
        public static Sim.SnowDay Day(CommandArgs args) => Sim.WireText.ParseOr(args.Get("-snowday"), Sim.SnowDay.mid);

        /// <summary>the day's snow on the terrain as the ride scene draws it (RideScene.ApplyDaySnow, sky's hour, calm wind)</summary>
        public static void DrawDay(SkyRig sky, Sim.SnowDay day, double newSnow)
        {
            double hour = sky.Clock.Hour(DateTime.UtcNow);
            SetIce(sky, day, newSnow);
            TerrainLook.SetSnowCover(newSnow, FallingSnow.CalmWind.x, FallingSnow.CalmWind.y);
            TerrainLook.SetSkied(DaySnow.Skied(hour, day, newSnow), DaySnow.Spring(day));
            SetSkiLines(sky, newSnow);
            TerrainLook.SetSnowpack(Sim.Snowpack.snowpackState(sky.Clock.Month, day, newSnow, Options.SnowDepth));
        }

        static void SetSkiLines(SkyRig sky, double newSnow)
        {
            var (from, to) = new SkiLineDay().At(sky.Clock.Hour(DateTime.UtcNow), sky.Cover);
            SkiLineMap.SetDay(from, to, newSnow);
        }

        /// <summary>the ice of the day, the whole mountain's height taken for the resort's (RideScene takes the top lift's)</summary>
        static void SetIce(SkyRig sky, Sim.SnowDay day, double newSnow)
        {
            var world = new Sim.SnowWorld();
            DaySnow.SetWorld(world, sky.Clock.Hour(DateTime.UtcNow), sky.Cover, newSnow, day, sky.Light.ValleyY,
                2 * sky.Light.ViewerAlt - sky.Light.ValleyY);
            TerrainLook.SetIce(world);
        }

        /// <summary>the ridden ground with its tiles loaded as it is read (TerrainLod.GroundNow), for a chase view's run-in</summary>
        public sealed class GroundNow : Sim.IGround
        {
            readonly TerrainLod terrain;
            readonly Sim.IGround sim;

            public GroundNow(TerrainLod t)
            {
                terrain = t;
                sim = t.Moguls.Ground;
            }

            public double groundHeight(double x, double y, double z = double.NaN) => terrain.GroundNow(x, y);
            public double[] groundNormal(double x, double y, double[] o = null, double z = double.NaN) => sim.groundNormal(x, y, o, z);
            public double mogulAmp(double x, double y, bool render, double[] line) => sim.mogulAmp(x, y, render, line);
            public double wornAt(double x, double y) => sim.wornAt(x, y);
            public double[] maskSample(double x, double y, double[] o) => sim.maskSample(x, y, o);
            public double[] exposureAt(double x, double y, double[] o) => sim.exposureAt(x, y, o);
            public int coarseFallbacks => sim.coarseFallbacks;
            public bool physicsSampling { get => sim.physicsSampling; set => sim.physicsSampling = value; }
        }

        static ArgumentException Required(string option) =>
            new ArgumentException($"give -spot <pack>/<spot> or -pack <slug> -x -y -h ({option} is missing)");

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

        /// <summary>the eye camera, terrain and buildings under U-11's flat sun and fill, with no sky pass and so no tone mapping:
        /// for renders that measure rather than show (the seam check's clear-colour holes, tests comparing two renders) and
        /// for saved bench scenes, which can't carry a SkyRig. A still meant to look as the game does takes the sky overload.</summary>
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

        /// <summary>the same under U-56's sky (-time, -month), which sets the sun, the ambient probe the terrain shader reads,
        /// and the haze; -lens adds the goggle lens (-helmet: the helmet cam's untinted view). <paramref name="hour"/> is the
        /// local hour to use when -time is not given (null: the pack's own sun).</summary>
        public static Camera MakeScene(PackStream stream, out TerrainLod terrain, out SkyRig sky, double? hour = null)
        {
            var cam = Eye();
            hour = Options.TimeNow ? null : Options.Hour ?? hour;
            sky = SkyRig.Create(stream.Reader.Meta, Options.TimeNow, hour, (int)Args.Number("-month", 2));
            Debug.Log(string.Format(CultureInfo.InvariantCulture, "StillCapture: sun azimuth {0:F4} elevation {1:F4} (time {2}, month {3}, hour {4:F2}, UTC offset {5})",
                sky.Light.Azimuth, sky.Light.Elevation,
                Options.TimeNow ? "now" : hour?.ToString(CultureInfo.InvariantCulture) ?? "pack",
                sky.Clock.Month, sky.Clock.Hour(DateTime.UtcNow), sky.Clock.UtcOffset));
            terrain = Ground(stream);
            // the groomers skied out by the hour on TS's default conditions (mid-winter, no new snow), as TS's session
            // start draws its first frame: the old tracks and the corduroy show as in the TS stills
            TerrainLook.SetSkied(DaySnow.Skied(sky.Clock.Hour(DateTime.UtcNow), Sim.SnowDay.mid, 0), DaySnow.Spring(Sim.SnowDay.mid));
            SetIce(sky, Sim.SnowDay.mid, 0);
            SetSkiLines(sky, 0);
            if (Options.Lens != null) // Capture sets its Weather per view
            {
                var lens = cam.gameObject.AddComponent<GoggleLens>();
                lens.Setting = Options.Lens;
                lens.ThroughGoggles = !Args.Has("-helmet");
                lens.Glare = !Options.NoGoggleGlare;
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
            TerrainRelief.SetFarRock(WinterRockMap.Parse(Options.FarRock));
            new GameObject("Buildings").AddComponent<Buildings.Buildings>().Build(stream.Reader.Features, stream.Reader.Meta.Slug);
            return terrain;
        }

        const string TreesDir = "Assets/Game/Trees/Shaders/";

        /// <summary>U-45's forest for this pack, drawn for the eye camera; -density sets the Trees setting (1 High, 0.6 Medium)</summary>
        public static TreeRenderer MakeTrees(SnowboardAnywhere.Pack.PackReader pack, Camera cam)
        {
            var t = new GameObject("Trees").AddComponent<TreeRenderer>();
            t.cull = AssetDatabase.LoadAssetAtPath<ComputeShader>(TreesDir + "TreeCull.compute");
            t.nearShader = AssetDatabase.LoadAssetAtPath<Shader>(TreesDir + "TreeNear.shader");
            t.farShader = AssetDatabase.LoadAssetAtPath<Shader>(TreesDir + "TreeFar.shader");
            t.clumpShader = AssetDatabase.LoadAssetAtPath<Shader>(TreesDir + "Clumps.shader");
            t.clumpBakeShader = AssetDatabase.LoadAssetAtPath<Shader>(TreesDir + "ClumpBake.shader");
            t.rockShader = AssetDatabase.LoadAssetAtPath<Shader>(TreesDir + "Rocks.shader");
            t.terrainMaterial = AssetDatabase.LoadAssetAtPath<Material>(TerrainMaterial);
            t.targetCamera = cam;
            t.uploadBudget = 0;
            t.wind = 0;
            t.density = (float)Args.Number("-density", t.density);
            t.occlusion = !Args.Has("-noocclusion");
            t.midCards = (float)Args.Number("-midcards", t.midCards);
            t.closeTrees = (float)Args.Number("-closetrees", t.closeTrees);
            t.fullCasters = (float)Args.Number("-fullcasters", t.fullCasters);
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
                if (terrain.SettledWithLines) return;
                if ((DateTime.UtcNow - t0).TotalSeconds > 600) throw new TimeoutException("terrain not settled after 600 s");
                if (terrain.Tiles.Pending > 0 || terrain.Busy) Thread.Sleep(1);
            }
        }

        /// <summary>
        /// The view drawn twice, the second kept. The first frame drawn of a scene has glowing materials wrong (their glow
        /// missing, or a stray blue: the park signs came out yellow or violet), and the trees' occlusion reads the frame
        /// before, which was another view's.
        /// </summary>
        public static Texture2D Still(Camera cam, RenderTexture rt)
        {
            Object.DestroyImmediate(Render(cam, rt));
            return Render(cam, rt);
        }

        public static Texture2D Render(Camera cam, RenderTexture rt)
        {
            CameraPicture.Render(cam, rt);
            var prev = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
            tex.Apply();
            RenderTexture.active = prev;
            return tex;
        }
    }
}
