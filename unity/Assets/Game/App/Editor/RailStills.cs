// Stills of a rider grinding a rail and a box: 50-50, boardslide, and the nose and tail presses and slides, each dropped
// onto the jib and ridden through the real sim, drawn by the real rider view, jib mesh and balance meter. From the repo root,
// on the GPU (batchmode without -quit or -nographics; the project must not be open in the Editor):
//   "C:\Program Files\Unity\Hub\Editor\6000.3.29f1\Editor\Unity.exe" -batchmode -projectPath unity -logFile -
//     -executeMethod SnowboardAnywhere.Game.App.EditorTools.RailStills.Run
//     -out <folder> [-size 960x720] [-only tailslide,nosepress] [-secs 0.8] [-switch] [-shapes] [-tip]
// Writes <rail|box>-<trick>-<side|behind|low|whole>.png, with -shapes one set per width and make of jib (Shapes),
// with -tip each trick again as he balances it (Tips): <rail|box>-<trick>-<left|right|lean|save>-<side|...>.png. No pack: a white deck at the jib's stand, nothing else.
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using SnowboardAnywhere.Game.EditorTools;
using SnowboardAnywhere.Game.Options;
using SnowboardAnywhere.Game.Props;
using SnowboardAnywhere.Game.RiderBody;
using SnowboardAnywhere.Game.UI;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Sim;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UIElements;
using B = SnowboardAnywhere.Game.RiderBody.RiderRig.B;
using Object = UnityEngine.Object;

namespace SnowboardAnywhere.Game.App.EditorTools
{
    public static class RailStills
    {
        /// <summary>a trick's name, the board's turn to the travel (deg) and the end held (+1 nose, -1 tail)</summary>
        static readonly (string name, double turn, int end)[] Tricks =
        {
            ("50-50", 0, 0), ("nosepress", 0, 1), ("tailpress", 0, -1),
            ("boardslide", -85, 0), ("noseslide", -85, 1), ("tailslide", -85, -1),
        };
        /// <summary>each width and make a park has, at a length of its own</summary>
        static IEnumerable<(string name, JibShape jib)> Shapes()
        {
            foreach (var (name, type, kind, length, width, top) in new[]
            {
                ("rail-round", JibType.Rail, JibProfile.DownFlatDown, 12.0, 0.0, RailTop.Round),
                ("rail-flat-bar", JibType.Rail, JibProfile.Flat, 9, 0, RailTop.FlatBar),
                ("rail-double", JibType.Rail, JibProfile.FlatDown, 9, 0, RailTop.Double),
                ("rail-tube", JibType.Rail, JibProfile.UpDown, 9, 0, RailTop.Tube),
                ("box-narrow", JibType.Box, JibProfile.Flat, 8.5, 0.3, RailTop.Round),
                ("box-usual", JibType.Box, JibProfile.Kinked, 9, 0, RailTop.Round),
                ("box-butter", JibType.Box, JibProfile.Flat, 8, 0.7, RailTop.Round),
                ("box-dance-floor", JibType.Box, JibProfile.Flat, 7.3, 1.2, RailTop.Round),
                ("box-rainbow", JibType.Box, JibProfile.Rainbow, 8, 0, RailTop.Round),
            })
                yield return (name, JibShape.Build(type, kind, length, 0, 0, 0, 0, 0, width, top));
        }

        /// <summary>each moment of his balancing: the balance and the stick (+ to the right of his travel) held for half a second</summary>
        static readonly (string name, double balance, double stick)[] Tips =
        {
            ("", double.NaN, 0), ("-left", -0.85, 0), ("-right", 0.85, 0), ("-lean", 0, 1), ("-save", 0.8, -1),
        };

        /// <summary>the meter's bottom this far over the head (m), as RideHud places it</summary>
        const float OverHead = 0.4f;
        const double Dt = 1 / 60.0;
        static readonly Color Sky = new Color(0.62f, 0.74f, 0.88f);

        static IEnumerator _steps;

        public static void Run()
        {
            _steps = Steps();
            EditorApplication.update += Tick;
        }

        static void Tick()
        {
            int code = 0;
            try { if (_steps.MoveNext()) { EditorApplication.QueuePlayerLoopUpdate(); return; } }
            catch (Exception e) { Debug.LogException(e); code = 1; }
            EditorApplication.update -= Tick;
            if (Application.isBatchMode) EditorApplication.Exit(code);
        }

        static IEnumerator Steps()
        {
            var args = CommandArgs.Current;
            string dir = Path.GetFullPath(args.Get("-out") ?? throw new ArgumentException("RailStills: -out <folder>"));
            Directory.CreateDirectory(dir);
            var (w, h) = args.Size(960, 720);
            var only = args.Get("-only")?.Split(',');
            double secs = double.Parse(args.Get("-secs") ?? "0.8", System.Globalization.CultureInfo.InvariantCulture);
            bool sw = Environment.GetCommandLineArgs().Contains("-switch");
            ShaderUtil.allowAsyncCompilation = false;
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var cam = new GameObject("camera", typeof(Camera)).GetComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = Sky;
            cam.fieldOfView = 50;
            cam.nearClipPlane = 0.05f;
            var sun = new GameObject("sun", typeof(Light)).GetComponent<Light>();
            sun.type = LightType.Directional;
            sun.color = new Color(1, 0.97f, 0.92f);
            sun.shadows = LightShadows.Soft;
            sun.transform.rotation = Quaternion.Euler(50, 60, 0);
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.45f, 0.48f, 0.55f);
            var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { antiAliasing = 4 };
            var ui = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            var panel = ScriptableObject.CreateInstance<PanelSettings>();
            panel.targetTexture = ui;
            panel.clearColor = true;
            var doc = new GameObject("hud", typeof(UIDocument)).GetComponent<UIDocument>();
            doc.panelSettings = panel;
            var meter = new BalanceMeter();
            meter.el.style.position = Position.Absolute;
            doc.rootVisualElement.Add(meter.el);
            bool first = true;
            var tips = Environment.GetCommandLineArgs().Contains("-tip") ? Tips : Tips.Take(1).ToArray();
            var all = Environment.GetCommandLineArgs().Contains("-shapes") ? Shapes()
                : new[] { JibType.Rail, JibType.Box }.Select(t => (t.ToString(), JibShape.Build(t, JibProfile.Flat, 14, 0, 0, 0, 0, 0)));
            foreach (var (type, jib) in all)
            {
                var jibs = new ParkJibs(new[] { jib });
                var deck = Deck((float)(jib.TopAt(7, out _) - jib.StandAt(7)));
                foreach (var (trick, turn, end) in Tricks)
                foreach (var tip in tips)
                {
                    if (only != null && !only.Contains(trick)) continue;
                    string name = trick + tip.name;
                    var root = new GameObject(name).transform;
                    var view = new RiderView(root);
                    var r = Ride(jib, view, turn, end, sw, secs, tip.balance, tip.stick);
                    var at = WorldFrame.ToUnity(r.X, r.Y, r.Z);
                    Report($"{type} {name}", view, at);
                    foreach (var (shot, from, look) in new[]
                    {
                        ("side", new Vector3(4.1f, 1.1f, 0.5f), new Vector3(0, 1.05f, 0)),
                        ("behind", new Vector3(0.4f, 1.7f, -4.1f), new Vector3(0, 1.05f, 0)),
                        ("low", new Vector3(0.5f, 0.25f, 1.7f), new Vector3(0, 0.1f, 0)),
                        ("whole", new Vector3(3.2f, 2.2f, -9.5f), new Vector3(0, 0.2f, 0)),
                    })
                    {
                        cam.transform.position = at + from;
                        cam.transform.LookAt(at + look);
                        var v = cam.WorldToViewportPoint(view.Rig[B.Head].position + Vector3.up * OverHead);
                        var over = new Vector2(v.x * w, (1 - v.y) * h);
                        meter.Hide(); // so it starts over this shot's head
                        meter.Update(Dt, shot == "side" || shot == "behind" ? BalanceReading.Of(r) : default, over, new Vector2(w, h));
                        for (int i = 0; i < 4; i++) yield return null; // the panel lays out, then draws
                        // a run's first frame can come out tinted
                        if (first) { Object.DestroyImmediate(StillCapture.Render(cam, rt)); first = false; }
                        var tex = StillCapture.Render(cam, rt);
                        Over(tex, ui);
                        File.WriteAllBytes(Path.Combine(dir, $"{type}-{name}-{shot}.png".ToLowerInvariant()), tex.EncodeToPNG());
                        Object.DestroyImmediate(tex);
                    }
                    view.Destroy();
                    Object.DestroyImmediate(root.gameObject);
                }
                Object.DestroyImmediate(jibs.root);
                Object.DestroyImmediate(deck);
            }
            Debug.Log("RailStills: wrote " + dir);
        }

        /// <summary>
        /// dropped onto the jib and ridden `secs`, the end held and the balance steered, or held at `balance` with the stick at
        /// `stick` for the last half second; the view drawn every frame
        /// </summary>
        static Rider Ride(JibShape jib, RiderView view, double turn, int end, bool sw, double secs, double balance, double stick)
        {
            var r = new Rider(new PlaneGround(0), null) { Jibs = new[] { jib } };
            r.Reset(0, 1, turn * Math.PI / 180);
            r.Switch = sw;
            r.Z = jib.TopAt(1, out _) + 0.12; r.Vy = 6; r.Vz = -0.5; r.OnGround = false; r.Lean = end;
            var input = new Sim.Input { Lean = end, PressButton = end };
            for (double t = 0; t < secs; t += Dt)
            {
                bool held = !double.IsNaN(balance) && t > secs - 0.5;
                input.Steer = held ? stick : Math.Max(-1, Math.Min(1, -3 * r.Rail.Balance));
                if (held) r.Rail.Balance = balance;
                r.Update(Dt, input);
                view.Update(r, (float)Dt, false, false);
            }
            if (!r.Grinding) throw new InvalidOperationException("RailStills: he is not on the jib");
            return r;
        }

        /// <summary>where the drawn board and body are against the jib's top under the rider (m): across + to the camera's side</summary>
        static void Report(string what, RiderView view, Vector3 at)
        {
            string P(Vector3 p) { p -= at; return $"({p.x:F2}, {p.y:F2}, {p.z:F2})"; }
            Debug.Log($"RailStills: {what}: hips {P(view.Rig[B.Hips].position)}, "
                + $"head {P(view.Rig[B.Head].position)}, board {P(view.Rig.board.position)}, "
                + $"feet {P(view.Rig.ankleL.position)} {P(view.Rig.ankleR.position)}, "
                + $"tip {view.tip * Mathf.Rad2Deg:F1} deg, flex {view.flex:F2}, foot gap {view.FootGap:F3}");
        }

        static GameObject Deck(float y)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Plane);
            go.transform.position = new Vector3(0, y, 7);
            go.transform.localScale = new Vector3(4, 1, 4);
            go.GetComponent<Renderer>().sharedMaterial = new Material(Resources.Load<Material>("RiderLit")) { color = Color.white };
            return go;
        }

        /// <summary>lays the panel's texture over the still</summary>
        static void Over(Texture2D still, RenderTexture ui)
        {
            var was = RenderTexture.active;
            RenderTexture.active = ui;
            var top = new Texture2D(ui.width, ui.height, TextureFormat.RGBA32, false);
            top.ReadPixels(new Rect(0, 0, ui.width, ui.height), 0, 0);
            RenderTexture.active = was;
            Color[] a = still.GetPixels(), b = top.GetPixels();
            for (int i = 0; i < a.Length; i++) a[i] = b[i] + a[i] * (1 - b[i].a);
            still.SetPixels(a);
            still.Apply();
            Object.DestroyImmediate(top);
        }
    }
}
