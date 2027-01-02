// FEAT-450 (U-61): stills of the rider at the fixed sim states in fixtures/rider-states.json, from the toe side and the
// heel side, to judge beside the TS stills of the same states (tools/ts_rider_stills.mjs). From the repo root, on the
// GPU (batchmode without -quit or -nographics; the project must not be open in the Editor):
//   "C:\Program Files\Unity\Hub\Editor\6000.3.29f1\Editor\Unity.exe" -batchmode -projectPath unity -executeMethod SnowboardAnywhere.Game.RiderBody.EditorTools.RiderStills.Run -logFile -
//     [-size 960x720] [-out docs/compare/unity/rider] [-model v4] [-only squat,tuck] [-farbody] [-skis]
// -model draws the modelled rider (Settings > Rider model) instead of Original, and local, friend or mate one of the
// people in his own clothes, with two views of his face (face, face-close); -only shoots those states;
// -farbody draws the body he has from 17 m on; -skis puts him on skis, on snow, and adds the close views of them
// (gear, gear-tip, gear-side, gear-top). Not with the crash and skating states, which are the board's.
// Writes unity-<state>-<toe|heel|back|chase>.png and .jpg (back: from behind and above, as the close camera; chase: from
// where the chase camera rides at speed), and logs each state's worst boot-to-binding gap. No pack: the rider
// stands on a flat plane at the origin, and only the rider is drawn (the crash and skating states step the sim on a plane
// and draw its snow).
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using SnowboardAnywhere.Game.EditorTools;
using SnowboardAnywhere.Game.Options;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Sim;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace SnowboardAnywhere.Game.RiderBody.EditorTools
{
    public static class RiderStills
    {
        static CommandArgs Args => CommandArgs.Current;

        [Serializable] class State
        {
            public string name;
            public float speed, edge, lateralG, turnRate, hardCarve, jumpCharge, lean, pressBalance, squat;
            public bool tuck, pressing, goofy, @switch;
            /// <summary>the frame `switch` turns over at (the ease after a 180), and the frame the rider leaves the snow at (the pop); 0 for neither</summary>
            public int flipAt, popAt;
            /// <summary>
            /// a crash on a `deg` plane, shot `frames` frames in, with the tumble's random pinned to `tumble`; a held state runs
            /// the view `frames` frames (60 when left out), long enough for the arms to settle into their carriage
            /// </summary>
            public bool crash;
            public float deg, tumble;
            public int frames;
            /// <summary>where on the hill (m east) a held state stands, which seeds the arms' draws (ArmCarriage)</summary>
            public float x;
            /// <summary>
            /// Unclip, On or Clip: he skates on the flat, by the button or, `glide`, by himself, and is shot in that state once
            /// `share` of it has run (of the foot's way out or in, or of the stroke), on his third stroke or later
            /// </summary>
            public string skate;
            /// <summary>he rides one edge, then steers to this side (+1 his toes, -1 his heels) and is shot `frames` frames later</summary>
            public int swing;
            public float share;
            public bool glide;
        }
        [Serializable] class States { public State[] states; }

        /// <summary>the background the TS tool clears to, so the two read alike</summary>
        public static readonly Color Backdrop = new Color(0.85f, 0.88f, 0.92f);

        public static void Run()
        {
            int code = 1;
            try { code = Capture(); } catch (Exception e) { Debug.LogException(e); }
            if (Application.isBatchMode) EditorApplication.Exit(code);
        }

        static int Capture()
        {
            string repo = Path.GetFullPath(Path.Combine(Application.dataPath, "..", ".."));
            var states = JsonUtility.FromJson<States>(File.ReadAllText(Path.Combine(repo, "fixtures", "rider-states.json"))).states;
            string outDir = Path.GetFullPath(Path.Combine(repo, Args.Get("-out") ?? Path.Combine("docs", "compare", "unity", "rider")));
            Directory.CreateDirectory(outDir);
            var (w, h) = Args.Size(960, 720);

            ShaderUtil.allowAsyncCompilation = false;
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var cam = new GameObject("Rider camera", typeof(Camera)).GetComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = Backdrop;
            cam.fieldOfView = 70;
            cam.nearClipPlane = 0.05f;
            var sun = new GameObject("Sun", typeof(Light)).GetComponent<Light>();
            sun.type = LightType.Directional;
            sun.color = new Color(1, 0.97f, 0.92f);
            sun.transform.rotation = Quaternion.Euler(40, 300, 0);
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.45f, 0.48f, 0.55f);
            var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { antiAliasing = 4 };
            bool skis = Args.Has("-skis");
            var rider = new Rider(new PlaneGround(0), null) { Discipline = skis ? Discipline.Ski : Discipline.Board };
            var look = RiderLook.FromOutfit(new Outfit { ["model"] = Args.Get("-model") ?? "original" });
            var only = Args.Get("-only")?.Split(',');
            if (only != null) states = Array.FindAll(states, st => Array.IndexOf(only, st.name) >= 0);
            int code = 0, shot = 0;
            foreach (var s in states)
            {
                var root = new GameObject("rider " + s.name).transform;
                var view = new RiderView(root);
                if (RiderPeople.Of(look.Model) is RiderPerson person) view.Wear(person);
                else view.SetLook(look);
                if (Args.Has("-farbody")) view.Rig.body.GetComponent<LODGroup>().ForceLOD(1);
                Vector3 at = Vector3.zero;
                float lookY = 0.9f;
                GameObject slope = null;
                if (s.crash)
                {
                    var cr = Crash(s, view, out slope);
                    at = WorldFrame.ToUnity(cr.X, cr.Y, cr.Z);
                    lookY = 0.5f;
                    Debug.Log(string.Format(CultureInfo.InvariantCulture, "RiderStills: {0} sim at y {1:F2} m, speed {2:F2} m/s, crashed {3}, ragdoll {4}, recover {5:F2} s",
                        s.name, cr.Y, cr.Speed, cr.Crashed > 0, view.Tumble.active, view.Tumble.recoverT));
                }
                else if (s.swing != 0)
                {
                    var wr = Swinging(s, view, out slope);
                    at = WorldFrame.ToUnity(wr.X, wr.Y, wr.Z);
                    Debug.Log(string.Format(CultureInfo.InvariantCulture, "RiderStills: {0} board {1:F2}, body {2:F2}, chest {3:F2} rad, foot gap {4:F4} m",
                        s.name, view.BoardRollDrawn, view.LeanAngle, view.Sway.Chest, view.FootGap));
                }
                else if (!string.IsNullOrEmpty(s.skate))
                {
                    var sr = Skating(s, view, out slope);
                    at = WorldFrame.ToUnity(sr.X, sr.Y, sr.Z);
                    Debug.Log(string.Format(CultureInfo.InvariantCulture,
                        "RiderStills: {0} {1}, foot {2:F2}, phase {3:F2}, speed {4:F2} m/s, foot gap {5:F4} m",
                        s.name, sr.Skate, sr.SkateFoot, sr.SkatePhase, sr.Speed, view.FootGap));
                }
                else
                {
                    if (skis) slope = Snow(0);
                    rider.Reset(s.x, 0, 0);
                    at = WorldFrame.ToUnity(s.x, 0, 0);
                    rider.Z = 0; rider.Vy = rider.Speed = s.speed; rider.Edge = rider.EdgeTarget = s.edge;
                    rider.LateralG = s.lateralG; rider.TurnRate = s.turnRate;
                    rider.Goofy = s.goofy; rider.Switch = s.@switch; rider.OnGround = true;
                    rider.HardCarve = s.hardCarve; rider.JumpCharge = s.jumpCharge; rider.Lean = rider.LeanTarget = s.lean;
                    rider.Squat = s.squat; rider.Pressing = s.pressing; rider.PressBalance = s.pressBalance; rider.PressDir = s.pressing ? Math.Sign(s.lean) : 0;
                    for (int i = 0, n = s.frames > 0 ? s.frames : 60; i < n; i++)
                    {
                        if (s.flipAt > 0 && i == s.flipAt) rider.Switch = !rider.Switch; // the ease after a 180
                        if (s.popAt > 0 && i == s.popAt) rider.OnGround = false; // the pop
                        view.Update(rider, 1 / 60f, s.tuck, false);
                    }
                    Debug.Log(string.Format(CultureInfo.InvariantCulture, "RiderStills: {0} foot gap {1:F4} m, lean {2:F3} rad, flex {3:F3}, tip {4:F3} rad",
                        s.name, view.FootGap, view.LeanAngle, view.flex, view.tip));
                    if (view.FootGap > 0.01f) code = 1;
                }
                // TS tools/rider.mjs's side view: 3.2 m off the toe (+1) or heel (-1) side, 0.8 m ahead, at hip height; then
                // from 3 m behind and 1 m over the head, and from ChaseCamera's Chase framing.
                // The rig's own toe or heel side: drawn turned round (switch or goofy) that is the heading's other side
                float toe = view.Facing * 3.2f;
                var hip = new Vector3(0, lookY, 0);
                var views = new List<(string label, Vector3 from, Vector3 to)>
                {
                    ("toe", new Vector3(toe, 1.2f, 0.8f), hip), ("heel", new Vector3(-toe, 1.2f, 0.8f), hip),
                    ("back", new Vector3(0, 2.6f, -3), new Vector3(0, 1.2f, 0)), ("chase", new Vector3(0, 4, -4.5f), new Vector3(0, 1, 10)),
                };
                if (look.Model.IsPerson())
                {
                    var head = view.Rig[RiderRig.B.Head];
                    Vector3 face = head.TransformPoint(0, 0.1f, 0) - at;
                    foreach (var (label, off) in new[] { ("face", 2f), ("face-close", 0.7f) })
                        views.Add((label, face + off * (head.forward * 0.95f + head.right * 0.3f), face));
                }
                if (skis)
                {
                    views.Add(("gear", new Vector3(0.75f, 0.65f, 1.25f), new Vector3(0, 0.03f, 0.1f)));
                    views.Add(("gear-tip", new Vector3(0.5f, 0.22f, 1.35f), new Vector3(0, 0.03f, 0.65f)));
                    views.Add(("gear-side", new Vector3(1.35f, 0.16f, 0), new Vector3(0, 0.08f, 0)));
                    views.Add(("gear-top", new Vector3(0.01f, 1.5f, 0.6f), new Vector3(0, 0, 0.1f)));
                }
                foreach (var (label, from, to) in views)
                {
                    shot++;
                    cam.transform.position = at + from;
                    cam.transform.LookAt(at + to);
                    var tex = StillCapture.Still(cam, rt);
                    string png = Path.Combine(outDir, $"unity-{s.name}-{label}.png");
                    File.WriteAllBytes(png, tex.EncodeToPNG());
                    File.WriteAllBytes(Path.ChangeExtension(png, ".jpg"), tex.EncodeToJPG(90));
                    Object.DestroyImmediate(tex);
                }
                view.Destroy();
                Object.DestroyImmediate(root.gameObject);
                if (slope) { Object.DestroyImmediate(slope.GetComponent<Renderer>().sharedMaterial); Object.DestroyImmediate(slope); }
            }
            rt.Release();
            Debug.Log($"RiderStills: wrote {shot} stills to {outDir}");
            return code;
        }

        /// <summary>
        /// FEAT-451: a fresh rider on an exact `deg` plane (groomed, fall line 1) rides 30 frames straight down at `speed`,
        /// crashes, and runs `frames` frames of sim and view; a white slope is drawn under it. Returns the rider.
        /// </summary>
        static Rider Crash(State s, RiderView view, out GameObject slope)
        {
            var r = new Rider(new PlaneGround(s.deg), null) { FallLine = 1 };
            r.Surface.Groomed = 1;
            r.Reset(0, 0, 0);
            double tn = Math.Tan(s.deg * Math.PI / 180);
            r.Vy = r.Speed = s.speed; r.Vz = -tn * s.speed;
            var input = new SnowboardAnywhere.Sim.Input();
            for (int i = 0; i < 30; i++) { r.Update(1 / 60.0, input); view.Update(r, 1 / 60f, false, false); }
            view.Tumble.random = () => s.tumble;
            r.Crash(1.3);
            for (int i = 0; i < s.frames; i++) { r.Update(1 / 60.0, input); view.Update(r, 1 / 60f, false, false); }
            slope = Snow(s.deg);
            return r;
        }

        /// <summary>he goes from edge to edge on a groomed 10 degrees, the swing starting as he crosses the fall line</summary>
        static Rider Swinging(State s, RiderView view, out GameObject slope)
        {
            const float deg = 10;
            var g = new PlaneGround(deg);
            var r = new Rider(g, null) { SnowTriggers = SnowTriggers.Dig };
            r.Surface.Groomed = 1;
            r.Reset(0, 0, 0);
            r.Vy = r.Speed = s.speed;
            view.Ground = g;
            var input = new SnowboardAnywhere.Sim.Input { Steer = s.swing };
            for (int i = 0; i < 40 + 60 + s.frames; i++)
            {
                if (i == 40) input.Steer = -s.swing;
                if (i == 100) input.Steer = s.swing;
                r.Update(1 / 60.0, input);
                view.Update(r, 1 / 60f, false, false);
            }
            slope = Snow(deg);
            return r;
        }

        /// <summary>he skates on the flat from `speed` until the state's moment, by the player's input alone</summary>
        static Rider Skating(State s, RiderView view, out GameObject slope)
        {
            var g = new PlaneGround(0);
            var r = new Rider(g, null) { SkateTune = SkateTune.Real, JumpMode = JumpMode.Real, Goofy = s.goofy };
            r.Surface.Groomed = 1;
            r.Reset(0, 0, 0);
            r.Switch = s.@switch;
            r.Vy = r.Speed = s.speed;
            view.Ground = g;
            var want = (SkateState)Enum.Parse(typeof(SkateState), s.skate);
            var input = new SnowboardAnywhere.Sim.Input();
            int strokes = 0;
            r.SkateStroked += () => strokes++;
            for (int i = 0; i < 60 * 30; i++)
            {
                bool lets = want == SkateState.Clip && strokes >= 3 && r.SkatePhase >= 0.6;
                bool pushes = i >= 30 && !lets && r.Skate != SkateState.Clip;
                input.Skate = pushes && !s.glide;
                input.Ahead = pushes && s.glide ? 1 : 0;
                r.Update(1 / 60.0, input);
                view.Update(r, 1 / 60f, false, false);
                if (r.Skate != want) continue;
                double ran = want == SkateState.On ? r.SkatePhase : want == SkateState.Clip ? 1 - r.SkateFoot : r.SkateFoot;
                if (want == SkateState.On && (strokes < 3 || s.glide && !r.SkateGliding || ran > s.share + 0.1)) continue;
                if (ran >= s.share - 1e-6) break;
            }
            for (int i = 0; s.glide && i < 20; i++) { r.Update(1 / 60.0, input); view.Update(r, 1 / 60f, false, false); }
            slope = Snow(0);
            return r;
        }

        /// <summary>the snow: 40 m across, 160 m down the fall line, centred 60 m north of the start</summary>
        static GameObject Snow(float deg)
        {
            var slope = GameObject.CreatePrimitive(PrimitiveType.Plane);
            var at = WorldFrame.ToUnity(0, 60, -Math.Tan(deg * Math.PI / 180) * 60);
            slope.transform.SetPositionAndRotation(at, Quaternion.Euler(deg, 0, 0));
            slope.transform.localScale = new Vector3(4, 1, 16);
            var m = new Material(Resources.Load<Material>("RiderLit")) { color = Color.white };
            slope.GetComponent<Renderer>().sharedMaterial = m;
            return slope;
        }
    }
}
