// FEAT-450 (U-61): stills of the rider at the fixed sim states in fixtures/rider-states.json, from the toe side and the
// heel side, to judge beside the TS stills of the same states (tools/ts_rider_stills.mjs). From the repo root, on the
// GPU (batchmode without -quit or -nographics; the project must not be open in the Editor):
//   "C:\Program Files\Unity\Hub\Editor\6000.3.29f1\Editor\Unity.exe" -batchmode -projectPath unity -executeMethod SnowboardAnywhere.Game.RiderBody.EditorTools.RiderStills.Run -logFile -
//     [-size 960x720] [-out docs/compare/unity/rider]
// Writes unity-<state>-<toe|heel>.png and .jpg, and logs each state's worst boot-to-binding gap. No pack: the rider
// stands on a flat plane at the origin, and only the rider is drawn (the crash states step the sim on a plane and draw
// the slope, FEAT-451).
using System;
using System.Globalization;
using System.IO;
using SnowboardAnywhere.Game.EditorTools;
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
        [Serializable] class State
        {
            public string name;
            public float speed, edge, lateralG, turnRate, hardCarve, jumpCharge, lean, pressBalance;
            public bool tuck, pressing, goofy, @switch;
            /// <summary>the frame `switch` turns over at (the ease after a 180), and the frame the rider leaves the snow at (the pop); 0 for neither</summary>
            public int flipAt, popAt;
            /// <summary>FEAT-451: a crash on a `deg` plane, shot `frames` frames in, with the tumble's random pinned to `tumble`</summary>
            public bool crash;
            public float deg, tumble;
            public int frames;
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
            string outDir = Path.GetFullPath(Path.Combine(repo, StillCapture.Arg("-out") ?? Path.Combine("docs", "compare", "unity", "rider")));
            Directory.CreateDirectory(outDir);
            string[] wh = (StillCapture.Arg("-size") ?? "960x720").Split('x');
            int w = int.Parse(wh[0]), h = int.Parse(wh[1]);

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
            var rider = new Rider(new PlaneGround(0), null);
            int code = 0;
            foreach (var s in states)
            {
                var root = new GameObject("rider " + s.name).transform;
                var view = new RiderView(root);
                Vector3 at = Vector3.zero;
                float lookY = 0.9f;
                GameObject slope = null;
                if (s.crash)
                {
                    var cr = Crash(s, view, out slope);
                    at = WorldFrame.ToUnity(cr.x, cr.y, cr.z);
                    lookY = 0.5f;
                    Debug.Log(string.Format(CultureInfo.InvariantCulture, "RiderStills: {0} sim at y {1:F2} m, speed {2:F2} m/s, crashed {3}, ragdoll {4}, recover {5:F2} s",
                        s.name, cr.y, cr.speed, cr.crashed > 0, view.ragdoll.active, view.ragdoll.recoverT));
                }
                else
                {
                    rider.reset(0, 0, 0);
                    rider.z = 0; rider.vy = rider.speed = s.speed; rider.edge = rider.edgeTarget = s.edge;
                    rider.lateralG = s.lateralG; rider.turnRate = s.turnRate;
                    rider.goofy = s.goofy; rider.@switch = s.@switch; rider.onGround = true;
                    rider.hardCarve = s.hardCarve; rider.jumpCharge = s.jumpCharge; rider.lean = rider.leanTarget = s.lean;
                    rider.pressing = s.pressing; rider.pressBalance = s.pressBalance; rider.pressDir = s.pressing ? Math.Sign(s.lean) : 0;
                    for (int i = 0; i < 60; i++)
                    {
                        if (s.flipAt > 0 && i == s.flipAt) rider.@switch = !rider.@switch; // the ease after a 180
                        if (s.popAt > 0 && i == s.popAt) rider.onGround = false; // the pop
                        view.Update(rider, 1 / 60f, s.tuck, false);
                    }
                    Debug.Log(string.Format(CultureInfo.InvariantCulture, "RiderStills: {0} foot gap {1:F4} m, lean {2:F3} rad, flex {3:F3}, tip {4:F3} rad",
                        s.name, view.footGap, view.leanAngle, view.flex, view.tip));
                    if (view.footGap > 0.01f) code = 1;
                }
                // TS tools/rider.mjs's side view: 3.2 m off the toe (+1) or heel (-1) side, 0.8 m ahead, at hip height
                foreach (var (side, label) in new[] { (1, "toe"), (-1, "heel") })
                {
                    // the rig's own toe or heel side: drawn turned round (switch or goofy) that is the heading's other side
                    cam.transform.position = at + new Vector3(side * view.fl * 3.2f, 1.2f, 0.8f);
                    cam.transform.LookAt(at + new Vector3(0, lookY, 0));
                    var tex = StillCapture.Render(cam, rt);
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
            Debug.Log($"RiderStills: wrote {states.Length * 2} stills to {outDir}");
            return code;
        }

        /// <summary>
        /// FEAT-451: a fresh rider on an exact `deg` plane (groomed, fall line 1) rides 30 frames straight down at `speed`,
        /// crashes, and runs `frames` frames of sim and view; a white slope is drawn under it. Returns the rider.
        /// </summary>
        static Rider Crash(State s, RiderView view, out GameObject slope)
        {
            var r = new Rider(new PlaneGround(s.deg), null) { fallLine = 1 };
            r.surface.groomed = 1;
            r.reset(0, 0, 0);
            double tn = Math.Tan(s.deg * Math.PI / 180);
            r.vy = r.speed = s.speed; r.vz = -tn * s.speed;
            var input = new SnowboardAnywhere.Sim.Input();
            for (int i = 0; i < 30; i++) { r.update(1 / 60.0, input); view.Update(r, 1 / 60f, false, false); }
            view.ragdoll.random = () => s.tumble;
            r.crash(1.3);
            for (int i = 0; i < s.frames; i++) { r.update(1 / 60.0, input); view.Update(r, 1 / 60f, false, false); }
            // the snow: 40 m across, 160 m down the fall line, centred 60 m north of the start
            slope = GameObject.CreatePrimitive(PrimitiveType.Plane);
            slope.transform.SetPositionAndRotation(WorldFrame.ToUnity(0, 60, -tn * 60), Quaternion.Euler(s.deg, 0, 0));
            slope.transform.localScale = new Vector3(4, 1, 16);
            var m = new Material(Resources.Load<Material>("RiderLit")) { color = Color.white };
            slope.GetComponent<Renderer>().sharedMaterial = m;
            return r;
        }
    }
}
