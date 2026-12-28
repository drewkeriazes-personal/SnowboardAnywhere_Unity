using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using SnowboardAnywhere.Game.Cameras;
using SnowboardAnywhere.Game.EditorTools;
using SnowboardAnywhere.Game.Options;
using SnowboardAnywhere.Game.Ride;
using SnowboardAnywhere.Game.Sky;
using SnowboardAnywhere.Game.Terrain;
using SnowboardAnywhere.Game.Vfx;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Sim;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace SnowboardAnywhere.Game.Snow.EditorTools
{
    /// <summary>
    /// The board's spray on a scripted hard carve, in powder, on a groomer and on ice, each shot from the same three views:
    /// the chase camera, against the sun, and across it. The ride and the cameras do not read the spray, so two checkouts
    /// shoot the same frames. Three more scenes: the same carve in a storm, the camera riding with him so the flakes streak, and in
    /// sunny snow from all three views, a bare ridge in a strong wind on a clear day, and an open Back Bowls ridge at 9:30 in sunny
    /// snow from a rider's eye, across a gust and the lull after it.
    /// On the GPU, with the project closed in the Editor (no -quit, no -nographics):
    /// <c>Unity.exe -batchmode -projectPath unity -executeMethod SnowboardAnywhere.Game.Snow.EditorTools.SprayStills.Run
    /// -logFile - -out &lt;dir&gt; [-only powder] [-time 14] [-weather clear] [-size 1920x1080] [-bench 40]</c>.
    /// Needs the Vail pack. Writes <c>spray-powder-chase.png</c> and so on, and a "SprayStills:" line for each with the
    /// carve and the snow in the air. -bench then rides each carve again and times its views
    /// with the snow effects off and on. Exit 1 when the rider fell, a carve threw no snow,
    /// a ridge gave none in its wind or one gave some in a lull.
    /// </summary>
    public static class SprayStills
    {
        const float Dt = 1 / 60f;
        /// <summary>the carve: tuck to this speed (m/s), a turn one way, then the hard one the still catches (frames)</summary>
        const double CarveFrom = 14;
        /// <summary>renders a view, off and on each: Unity frees what a render took only when the editor's frame ends, and about
        /// 1,900 in this one frame ran an 8 GB card out of memory</summary>
        const int MostBench = 60;
        const int Warm = 10;
        const int FirstTurn = 20, Carve = 31, Longest = 1500;
        const double DefaultHour = 14, ChaseFov = 68;
        const float SideDistance = 6.5f, EyeHeight = 1.3f, LookHeight = 0.8f, SideFov = 50;

        static CommandArgs Args => CommandArgs.Current;

        /// <summary>one carve: the snow held under the board, and a place on Vail that looks like it</summary>
        sealed class Scene
        {
            public string Name;
            public double X, Y, HeadingDeg, NewSnow;
            /// <summary>squat drives the edge in; ice does not hold that and he falls</summary>
            public bool Hard = true;
            public HeldSnow Snow;
            /// <summary>the weather, or null for -weather</summary>
            public Cover? Cover;
            /// <summary>the wind over the canopy (m/s), or null for the weather's</summary>
            public double? Wind;
            /// <summary>only the chase camera, or no ride at all: the ridge at X, Y from along it and from under it</summary>
            public bool ChaseOnly, Ridge;
            /// <summary>the ridge's views at each of these times of the ride's gusting wind (s), or null</summary>
            public double[] Times;
            /// <summary>the local hour without -time</summary>
            public double Hour = DefaultHour;
        }

        static readonly Scene[] Scenes =
        {
            new Scene { Name = "powder", X = -734, Y = 1728, HeadingDeg = 20, NewSnow = 1, Snow = new HeldSnow { Powder = 1, Depth = 0.35 } },
            new Scene { Name = "groomer", X = -3420, Y = 2317, HeadingDeg = 321, Snow = new HeldSnow { Groomed = 1, Depth = 0.025 } },
            new Scene { Name = "ice", X = 3676, Y = -72, HeadingDeg = 180, Hard = false, Snow = new HeldSnow { Ice = 1, Depth = 0.004 } },
            new Scene
            {
                Name = "flakes", X = -734, Y = 1728, HeadingDeg = 20, NewSnow = 1, Snow = new HeldSnow { Powder = 1, Depth = 0.35 },
                Cover = Cover.Storm, ChaseOnly = true,
            },
            new Scene
            {
                Name = "sunnysnow", X = -734, Y = 1728, HeadingDeg = 20, NewSnow = 0.6, Snow = new HeldSnow { Powder = 1, Depth = 0.27 },
                Cover = Cover.SunnySnow,
            },
            new Scene
            {
                Name = "ridge", X = -4020, Y = -3460, NewSnow = 1, Snow = new HeldSnow { Powder = 1, Depth = 0.35 }, Wind = 8, Ridge = true,
            },
            // the first gust lifts snow from about 5 s to 19 s, at its top at 12; at 46 the lull still holds and the next gust's snow is being looked for
            new Scene
            {
                Name = "gust", X = 800, Y = -600, Hour = 9.5, NewSnow = 0.6, Snow = new HeldSnow { Powder = 1, Depth = 0.27 },
                Cover = Cover.SunnySnow, Ridge = true, Times = new[] { 6.5, 9, 12, 12.25, 16, 46 },
            },
        };

        /// <summary>one kind of snow everywhere, so a still shows that kind and not the day's mix</summary>
        sealed class HeldSnow : ISnowPatch
        {
            public double Groomed, Powder, Ice, Depth;

            public void Apply(double x, double y, SnowState snow, SurfaceInfo surface)
            {
                (snow.groomed, snow.powder, snow.ice, snow.depth) = (Groomed, Powder, Ice, Depth);
                snow.chop = snow.slush = snow.rock = 0;
            }

            public double Bank(double x, double y) => 0;
        }

        public static void Run()
        {
            int code = 1;
            try { code = Shoot(Path.GetFullPath(Args.Get("-out") ?? "."), Args.Get("-only")); }
            catch (Exception e) { Debug.LogException(e); }
            if (Application.isBatchMode) EditorApplication.Exit(code);
        }

        static int Shoot(string dir, string only)
        {
            Directory.CreateDirectory(dir);
            ShaderUtil.allowAsyncCompilation = false;
            var (w, h) = Args.Size(1920, 1080);
            var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB)
                { antiAliasing = 4, hideFlags = HideFlags.HideAndDontSave }; // each carve opens a new scene, which destroys what is not kept
            int shot = 0;
            bool ok = true;
            int bench = Math.Min(MostBench, (int)Args.Number("-bench", 0));
            // every still first: timing takes hundreds of renders, and a run that dies in them has its pictures
            foreach (int frames in bench > 0 ? new[] { 0, bench } : new[] { 0 })
                foreach (var scene in Scenes)
                {
                    if (only != null && only != scene.Name) continue;
                    ok &= Shoot(scene, dir, rt, frames);
                    shot++;
                }
            Object.DestroyImmediate(rt);
            if (shot == 0) Debug.LogError($"SprayStills: no carve named {only}");
            return ok && shot > 0 ? 0 : 1;
        }

        /// <summary>the carve ridden, and its views shot, or timed over <paramref name="bench"/> renders each</summary>
        static bool Shoot(Scene s, string dir, RenderTexture rt, int bench)
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            string pack = RunOptions.Current.PackOr("vail");
            var cam = StillCapture.MakeScene(PackStream.Open(pack), out var terrain, out var sky, s.Hour);
            sky.CloudTime = 0;
            sky.SetWeather(s.Cover ?? Weather.Parse(RunOptions.Current.Cover ?? "clear").Value, false);
            cam.nearClipPlane = 0.1f;
            StillCapture.DrawDay(sky, SnowDay.mid, s.NewSnow);

            var session = new RideSession(PackStream.Open(pack));
            var deform = new SnowDeform();
            var tracks = new SnowTracks(session.Ground, Load("Tracks"), Load("Stamp"), deform);
            using var dress = new ReplayDressing(cam, sky, terrain, session);
            try
            {
                session.Place(s.X, s.Y, s.HeadingDeg * Tuning.D2R, s.Snow.Groomed > 0);
                var r = session.Rider;
                r.SnowPatch = s.Snow;
                var vfx = Object.FindAnyObjectByType<SnowVfx>();
                vfx.Stand = session.Pack.CanopyAt;
                vfx.Rock = SnowVfx.RockOf(session.Ground);
                if (s.Wind != null || s.Times != null) vfx.Snow.Clock = new WindClock { ForcedSpeed = s.Wind };
                if (s.Ridge) dress.Frame(Dt, new Sim.Input());
                else Ride(s, session, tracks, deform, dress);
                bool ok = r.Crashed <= 0;
                foreach (var (view, pose, time) in Shots(s, session, sky))
                {
                    for (; time != null && vfx.Snow.Clock.Time < time; vfx.Advance(Dt)) vfx.Snow.Clock.Advance(Dt);
                    if (s.ChaseOnly && view != "chase") continue;
                    pose(cam);
                    vfx.Motion.Held = view == "chase" ? WorldFrame.Dir(r.Vx, r.Vy, r.Vz) : Vector3.zero;
                    StillCapture.Settle(terrain, cam);
                    dress.Settle();
                    vfx.LookAtRidges(cam, true);
                    if (bench > 0)
                    {
                        Bench($"{s.Name} {view}", cam, rt, vfx, bench);
                        continue;
                    }
                    string png = Path.Combine(dir, $"spray-{s.Name}-{view}.png");
                    var still = StillCapture.Still(cam, rt);
                    File.WriteAllBytes(png, still.EncodeToPNG());
                    Object.DestroyImmediate(still);
                    int live = Live(vfx.Spray);
                    bool windy = s.Ridge && RidgeSnow.Lift(vfx.Snow.Clock.RidgeSpeed(sky.Drawn)) > 0;
                    ok &= s.Ridge ? vfx.Ridges.Count > 0 == windy && (s.Times == null || vfx.Ridges.LowCount > 0 == windy) : live > 0;
                    Debug.Log(string.Format(CultureInfo.InvariantCulture,
                        "SprayStills: {0} {1}: {2:F1} m/s, edge {3:F0} deg, hard carve {4:F2}, skid {5:F2}, {6} in the air, "
                        + "{10} crests, {11} wisps, sun {7:F0} deg up, crashed {8}; wrote {9}",
                        s.Name, view, r.Speed, r.Edge / Tuning.D2R, r.HardCarve, r.Skid, live, sky.Light.Elevation, r.Crashed > 0, png,
                        vfx.Ridges.Count, vfx.Ridges.LowCount));
                }
                return ok;
            }
            finally
            {
                tracks.Dispose();
                deform.Dispose();
            }
        }

        /// <summary>the scene's views, each at every one of its times</summary>
        static IEnumerable<(string view, Action<Camera> pose, double? time)> Shots(Scene s, RideSession session, SkyRig sky)
        {
            if (s.Times == null)
            {
                foreach (var (view, pose) in s.Ridge ? RidgeViews(s, session) : Views(session, sky)) yield return (view, pose, null);
                yield break;
            }
            foreach (double t in s.Times)
                foreach (var (view, pose) in SpurViews(s, session))
                    yield return (string.Format(CultureInfo.InvariantCulture, "{0}-{1}s", view, t), pose, t);
        }

        static void Ride(Scene s, RideSession session, SnowTracks tracks, SnowDeform deform, ReplayDressing dress)
        {
            var r = session.Rider;
            var input = new Sim.Input { Tuck = true };
            int carving = 0;
            for (int i = 0; i < Longest && carving <= FirstTurn + Carve && r.Crashed <= 0; i++)
            {
                if (carving > 0 || r.Speed > CarveFrom)
                {
                    carving++;
                    input.Tuck = false;
                    input.Squat = s.Hard;
                    input.Steer = carving <= FirstTurn ? -1 : 1;
                }
                session.Tick(Dt, input);
                dress.Frame(Dt, input);
                SnowTrail.Frame(tracks, deform, r, Dt);
            }
        }

        /// <summary>the chase camera behind the way he travels, then an eye beside him looking into the sun and one across it</summary>
        static IEnumerable<(string, Action<Camera>)> Views(RideSession session, SkyRig sky)
        {
            var r = session.Rider;
            double travel = Math.Atan2(r.Vx, r.Vy);
            var chase = ChaseStill.Frame(session.Ground, r.X, r.Y, travel / Tuning.D2R, r.Speed, (float)ChaseFov);
            yield return ("chase", cam =>
            {
                cam.fieldOfView = chase.Fov;
                cam.transform.SetPositionAndRotation(chase.Position.ToVector3(),
                    Quaternion.LookRotation(chase.Target.ToVector3() - chase.Position.ToVector3()));
            });
            var sun = sky.SunDir;
            sun = new Vector3(sun.x, 0, sun.z).normalized;
            yield return ("backlit", cam => Beside(cam, session, -sun));
            // of the two sides across the sun, the one the spray trails toward
            var across = new Vector3(sun.z, 0, -sun.x);
            if (Vector3.Dot(across, new Vector3((float)r.Vx, 0, (float)r.Vy)) > 0) across = -across;
            yield return ("side", cam => Beside(cam, session, across));
        }

        /// <summary>the ridge from beside its crest, looking along it, and from the lee under it</summary>
        static IEnumerable<(string, Action<Camera>)> RidgeViews(Scene s, RideSession session)
        {
            yield return ("along", From(s, session, 60, (-60, -230, 12), (10, 60, 6)));
            yield return ("below", From(s, session, 60, (260, -120, 6), (0, 20, 6)));
        }

        /// <summary>a spur that runs north at x 0, across the wind: on its crest looking down it into the morning sun and up it with
        /// the sun behind, then its plume from the lee</summary>
        static IEnumerable<(string, Action<Camera>)> SpurViews(Scene s, RideSession session)
        {
            yield return ("down", From(s, session, ChaseFov, (-14, 80, 2.4), (-2, -10, 1)));
            yield return ("up", From(s, session, ChaseFov, (-4, -60, 2.4), (-10, 40, 1)));
            yield return ("lee", From(s, session, 60, (120, -20, 4), (-5, 70, 4)));
        }

        /// <summary>an eye looking at a point, each metres east and north of the scene's place and up from the ground there</summary>
        static Action<Camera> From(Scene s, RideSession session, double fov, (double East, double North, double Up) from,
            (double East, double North, double Up) to) => cam =>
        {
            Vector3 At((double East, double North, double Up) p)
            {
                double x = s.X + p.East, y = s.Y + p.North;
                return WorldFrame.ToUnity(x, y, session.Ground.groundHeight(x, y) + p.Up);
            }
            cam.fieldOfView = (float)fov;
            cam.transform.SetPositionAndRotation(At(from), Quaternion.LookRotation(At(to) - At(from)));
        };

        static void Beside(Camera cam, RideSession session, Vector3 way)
        {
            var r = session.Rider;
            var at = WorldFrame.ToUnity(r.X, r.Y, r.Z);
            var eye = at + way * SideDistance;
            var (x, y, _) = WorldFrame.ToPack(eye);
            eye.y = Mathf.Max(at.y, WorldFrame.ToUnity(x, y, session.Ground.groundHeight(x, y)).y) + EyeHeight;
            cam.fieldOfView = SideFov;
            cam.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(at + Vector3.up * LookHeight - eye));
        }

        static int Live(Spray spray)
        {
            int n = 0;
            foreach (var p in spray.Records) if (p.Life > 0 && spray.Time - p.Born < p.Life) n++;
            return n;
        }

        /// <summary>the view rendered with the snow effects off and on in turn, each waited on through a readback: the medians and their difference</summary>
        static void Bench(string view, Camera cam, RenderTexture rt, SnowVfx vfx, int frames)
        {
            var ms = new[] { new List<double>(), new List<double>() };
            var request = new UnityEngine.Rendering.Universal.UniversalRenderPipeline.SingleCameraRequest { destination = rt };
            var clock = new System.Diagnostics.Stopwatch();
            for (int i = 0; i < 2 * (Warm + frames); i++)
            {
                int on = i % 2;
                vfx.gameObject.SetActive(on == 1);
                clock.Restart();
                RenderPipeline.SubmitRenderRequest(cam, request);
                AsyncGPUReadback.Request(rt, 0, 0, 1, 0, 1, 0, 1).WaitForCompletion();
                if (i >= 2 * Warm) ms[on].Add(clock.Elapsed.TotalMilliseconds);
            }
            vfx.gameObject.SetActive(true);
            foreach (var list in ms) list.Sort();
            double off = ms[0][ms[0].Count / 2], with = ms[1][ms[1].Count / 2];
            Debug.Log(string.Format(CultureInfo.InvariantCulture,
                "SprayStills: bench {0}: {1:F3} ms without the snow in the air, {2:F3} ms with, {3:F3} ms its own ({4} frames each, {5}x{6}, {7})",
                view, off, with, with - off, frames, rt.width, rt.height, SystemInfo.graphicsDeviceName));
        }

        static Material Load(string shader) =>
            new Material(AssetDatabase.LoadAssetAtPath<Shader>($"Assets/Game/Snow/{shader}.shader") ?? throw new FileNotFoundException(shader));
    }
}
