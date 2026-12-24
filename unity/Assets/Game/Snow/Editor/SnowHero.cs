// The snow's hero views on Vail: one groomer beside open snow with a fresh track through both, and a groomer in the trees'
// shade. Rides each spot on the sim, so the tracks are the game's own, then shoots each view as the snow was before
// (every new term off, TS's midday, the old low sun, no glare) and as it is, at the same pose and hour. From the repo
// root, on the GPU (no -quit, no -nographics):
//   "C:\Program Files\Unity\Hub\Editor\6000.3.29f1\Editor\Unity.exe" -batchmode -projectPath unity
//     -executeMethod SnowboardAnywhere.Game.Snow.EditorTools.SnowHero.Shoot -logFile - -out <dir>
//     [-views noon,low,dawn,close,powder,shade] [-size 1920x1080] [-each] [-cost <renders>]
// Writes <view>-before.png and <view>-after.png; -each adds <view>-no-<term>.png for every new term; -cost times each of
// those looks, a frame at a time, in turn. Logs "SnowHero:" lines: the snow over the sky it stands against (linear, before
// tone mapping), and with -cost the milliseconds each term adds at that size.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using SnowboardAnywhere.Game.EditorTools;
using SnowboardAnywhere.Game.Options;
using SnowboardAnywhere.Game.Ride;
using SnowboardAnywhere.Game.Sky;
using SnowboardAnywhere.Game.Terrain;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Sim;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using Debug = UnityEngine.Debug;
using Object = UnityEngine.Object;

namespace SnowboardAnywhere.Game.Snow.EditorTools
{
    public static class SnowHero
    {
        const float Dt = 1 / 60f;
        const string Pack = "vail";
        /// <summary>every term this look added, and the sparkle that replaced the old glints</summary>
        const TerrainTerm Added = TerrainTerm.TrackLight | TerrainTerm.TrenchShadow | TerrainTerm.ShadowEdge | TerrainTerm.SnowDetail
            | TerrainTerm.CorduroyRibs | TerrainTerm.SnowIce | TerrainTerm.Glints;

        /// <summary>where the rider starts (pack m), the heading down the run (deg), and the keys: steer held for
        /// frames, tucked or not</summary>
        sealed class Spot
        {
            public double X, Y, Heading;
            public (int steer, int frames, bool tuck)[] Keys;
        }

        /// <summary>a camera on a spot: metres down the run, right of it and over the snow, and the snow it looks at</summary>
        sealed class View
        {
            public string Name;
            public Spot Spot;
            public double Hour, Along, Right, Up, ToAlong, ToRight;
        }

        /// <summary>one way to draw a view: the terms left out, and whether the midday sky, the low sun and the glare are on</summary>
        sealed class Look
        {
            public string Name;
            public TerrainTerm Off;
            public bool Midday = true, LowSun = true, Glare = true;
        }

        /// <summary>a 36 m groomer with open powder on both sides: a carve each way on it, then off its left edge into the powder</summary>
        static readonly Spot Ridge = new Spot
        {
            X = -540, Y = 310, Heading = 132,
            Keys = new[] { (0, 120, true), (-1, 20, false), (0, 40, false), (1, 40, false), (-1, 60, false), (0, 150, false) },
        };
        /// <summary>a narrower groomer with tall trees close on its left, which the morning sun stands behind</summary>
        static readonly Spot Timber = new Spot
        {
            X = -2040, Y = 390, Heading = 146,
            Keys = new[] { (0, 120, true), (1, 8, false), (0, 40, false), (-1, 14, false), (0, 130, false) },
        };
        static readonly View[] Views =
        {
            new View { Name = "noon", Spot = Ridge, Hour = 12.5, Along = 5, Right = 1, Up = 2.4, ToAlong = 24, ToRight = -7 },
            new View { Name = "low", Spot = Ridge, Hour = 16.25, Along = 5, Right = 1, Up = 2.4, ToAlong = 24, ToRight = -7 },
            new View { Name = "dawn", Spot = Ridge, Hour = 8.25, Along = 5, Right = 1, Up = 2.4, ToAlong = 24, ToRight = -7 },
            new View { Name = "close", Spot = Ridge, Hour = 14, Along = 9.5, Right = 0.5, Up = 1.1, ToAlong = 13, ToRight = -4 },
            new View { Name = "powder", Spot = Ridge, Hour = 14, Along = 31, Right = -13, Up = 1.7, ToAlong = 41, ToRight = -20 },
            new View { Name = "shade", Spot = Timber, Hour = 9, Along = 6, Right = 2, Up = 1.9, ToAlong = 16, ToRight = 0 },
        };

        static CommandArgs Args => CommandArgs.Current;

        public static void Shoot()
        {
            int code = 1;
            try
            {
                var (w, h) = Args.Size(1920, 1080);
                string only = Args.Get("-views");
                var views = Views.Where(v => only == null || only.Split(',').Contains(v.Name)).ToList();
                if (views.Count == 0)
                    throw new ArgumentException($"-views {only}: not one of {string.Join(", ", Views.Select(v => v.Name))}");
                string outDir = Path.GetFullPath(Args.Get("-out") ?? "shots/snow-hero");
                Directory.CreateDirectory(outDir);
                ShaderUtil.allowAsyncCompilation = false;
                foreach (var spot in views.GroupBy(v => v.Spot)) Run(spot.Key, spot.ToList(), outDir, w, h);
                code = 0;
            }
            catch (Exception e) { Debug.LogException(e); }
            finally { TerrainTerms.Set(TerrainTerm.None); }
            if (Application.isBatchMode) EditorApplication.Exit(code);
        }

        static List<Look> Looks(bool each)
        {
            var looks = new List<Look>
            {
                new Look { Name = "before", Off = Added, Midday = false, LowSun = false, Glare = false },
                new Look { Name = "after" },
            };
            if (!each) return looks;
            foreach (TerrainTerm t in Enum.GetValues(typeof(TerrainTerm)))
                if (t != TerrainTerm.None && (Added & t) != 0) looks.Add(new Look { Name = $"no-{t}", Off = t });
            looks.Add(new Look { Name = "no-Midday", Midday = false });
            looks.Add(new Look { Name = "no-LowSun", LowSun = false });
            looks.Add(new Look { Name = "no-Glare", Glare = false });
            return looks;
        }

        /// <summary>ride the spot once, then shoot its views on the tracks it left</summary>
        static void Run(Spot spot, List<View> views, string outDir, int w, int h)
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var cam = SnowTools.SkyScene(views[0].Hour, out var terrain, out var sky, Pack);
            var session = new RideSession(PackStream.Open(Pack));
            var deform = new SnowDeform();
            var tracks = SnowTools.Tracks(session.Ground, deform);
            session.Place(spot.X, spot.Y, spot.Heading * Math.PI / 180, true);
            using var dress = new ReplayDressing(cam, sky, terrain, session);
            var input = new Sim.Input();
            foreach (var (steer, frames, tuck) in spot.Keys)
                for (int k = 0; k < frames; k++)
                {
                    input.Steer = steer;
                    input.Tuck = tuck;
                    session.Tick(Dt, input);
                    dress.Frame(Dt, input);
                    SnowTrail.Frame(tracks, deform, session.Rider, Dt);
                }
            var r = session.Rider;
            Debug.Log(F("SnowHero: rode to x {0:F1} y {1:F1} at {2:F1} m/s on {3}, {4} track sections",
                r.X, r.Y, r.Speed, r.Snow.kind, tracks.Sections));

            var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { antiAliasing = 4 };
            foreach (var view in views)
            {
                sky.Clock.SetTime(false, view.Hour);
                sky.ApplyClock();
                StillCapture.DrawDay(sky, SnowDay.mid, 0);
                Aim(cam, session.Ground, spot, view);
                Dent(deform, spot, view);
                StillCapture.Settle(terrain, cam);
                dress.Settle();
                foreach (var look in Looks(Args.Has("-each")))
                {
                    Dress(sky, look);
                    var tex = StillCapture.Still(cam, rt);
                    string png = Path.Combine(outDir, $"{view.Name}-{look.Name}.png");
                    File.WriteAllBytes(png, tex.EncodeToPNG());
                    Object.DestroyImmediate(tex);
                    if (!look.Name.StartsWith("no-", StringComparison.Ordinal))
                        Debug.Log(F("SnowHero: {0} {1}: sun {2:F1} deg, sunlit snow over the sky 7.5 deg up {3:F2}",
                            view.Name, look.Name, sky.Light.Elevation, SnowOverSky(cam, sky, w, h)));
                    Debug.Log($"SnowHero: wrote {png}");
                }
                if (Args.Has("-cost")) Cost(view, cam, sky, rt, (int)Args.Number("-cost", 60));
            }
            Dress(sky, new Look());
            rt.Release();
            tracks.Dispose();
            deform.Dispose();
        }

        static void Dress(SkyRig sky, Look look)
        {
            TerrainTerms.Set(look.Off);
            sky.Glare = look.Glare;
            if (sky.Light.Midday == look.Midday && sky.Light.LowSun == look.LowSun) return;
            sky.Light.Midday = look.Midday;
            sky.Light.LowSun = look.LowSun;
            sky.ApplyClock();
        }

        /// <summary>
        /// the snow window round what the view looks at: it follows the rider, who has ridden on out of it. The game's
        /// camera is never that far from the rider
        /// </summary>
        static void Dent(SnowDeform deform, Spot spot, View view)
        {
            double a = spot.Heading * Math.PI / 180, dx = Math.Sin(a), dy = Math.Cos(a);
            double along = (view.Along + view.ToAlong) / 2, right = (view.Right + view.ToRight) / 2;
            deform.Update(spot.X + dx * along + dy * right, spot.Y + dy * along - dx * right, 0, 0);
        }

        static void Aim(Camera cam, DemGround ground, Spot spot, View view)
        {
            double a = spot.Heading * Math.PI / 180, dx = Math.Sin(a), dy = Math.Cos(a);
            Vector3 At(double along, double right, double up)
            {
                double x = spot.X + dx * along + dy * right, y = spot.Y + dy * along - dx * right;
                return WorldFrame.ToUnity(x, y, ground.groundHeight(x, y) + up);
            }
            var eye = At(view.Along, view.Right, view.Up);
            cam.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(At(view.ToAlong, view.ToRight, 0) - eye));
        }

        /// <summary>
        /// the brighter snow of the frame's lower half (its 90th percentile, the light before the atmosphere pass hazes and
        /// tone maps it) over the sky 7.5 deg up across the sun, as luminance
        /// </summary>
        static double SnowOverSky(Camera cam, SkyRig sky, int w, int h)
        {
            var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGBHalf, RenderTextureReadWrite.Linear);
            sky.enabled = false; // its pass is not queued
            Object.DestroyImmediate(StillCapture.Render(cam, rt));
            sky.enabled = true;
            var back = AsyncGPUReadback.Request(rt, 0, TextureFormat.RGBAFloat);
            back.WaitForCompletion();
            var px = back.GetData<Color>();
            var lum = new List<float>();
            for (int y = 0; y < h / 2; y += 4)
                for (int x = 0; x < w; x += 4) lum.Add(Lum(px[y * w + x]));
            lum.Sort();
            rt.Release();
            int row = (int)((0.5 + 0.5 * Math.Sqrt(7.5 / 90)) * Scattering.SkyH), at = (row * Scattering.SkyW + Scattering.SkyW / 2) * 4;
            var s = sky.Light.SkyView;
            return lum[(int)(0.9 * lum.Count)] / Lum(new Color(s[at], s[at + 1], s[at + 2]));
        }

        static float Lum(Color c) => 0.2126f * c.r + 0.7152f * c.g + 0.0722f * c.b;

        /// <summary>
        /// Each look rendered in turn and waited on (Render reads the picture back, so the CPU and the GPU take turns and a
        /// term's GPU time shows whole), the median of <paramref name="renders"/> each
        /// </summary>
        static void Cost(View view, Camera cam, SkyRig sky, RenderTexture rt, int renders)
        {
            var looks = Looks(true);
            var ms = looks.Select(_ => new List<double>()).ToArray();
            for (int k = 0; k < renders + 3; k++)
                for (int i = 0; i < looks.Count; i++)
                {
                    Dress(sky, looks[i]);
                    var clock = Stopwatch.StartNew();
                    Object.DestroyImmediate(StillCapture.Render(cam, rt));
                    if (k >= 3) ms[i].Add(clock.Elapsed.TotalMilliseconds); // the first few warm up
                }
            double Median(List<double> v) { v.Sort(); return v[v.Count / 2]; }
            double before = Median(ms[0]), after = Median(ms[1]);
            Debug.Log(F("SnowHero: cost {0} {1}x{2}: before {3:F2} ms, after {4:F2} ms, so all of it {5:F2} ms; GPU {6}",
                view.Name, rt.width, rt.height, before, after, after - before, SystemInfo.graphicsDeviceName));
            for (int i = 2; i < looks.Count; i++)
                Debug.Log(F("SnowHero: cost {0} {1}: {2:F2} ms", view.Name, looks[i].Name.Substring(3), after - Median(ms[i])));
        }

        static string F(string f, params object[] a) => string.Format(CultureInfo.InvariantCulture, f, a);
    }
}
