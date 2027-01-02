// FEAT-449 (U-60): see-through trees and the first person body beside TS, on one scripted ride. tools/ts_seethrough.mjs
// records the ride in the TS game (treefadecheck's spot and moves on Vail: a tall tree on the fall line, ridden down
// toward it in the chase camera, then past its crown, then straight at it, then in first person and the helmet cam): per
// frame the rider, the camera and TS's fade uniforms, and at each shot the TS stills (fade on and off) and every near
// tree's fade. This replays that trace in Unity on the GPU (batchmode without -quit; the project closed in the Editor):
//   "C:\Program Files\Unity\Hub\Editor\6000.3.29f1\Editor\Unity.exe" -batchmode -projectPath unity -executeMethod SnowboardAnywhere.Game.Cameras.EditorTools.SeeThroughStills.Run -logFile -
//     [-trace <ts-seethrough.json>] [-tsground] [-out <dir>] [-packs <dir>]   (default trace fixtures/seethrough/, out docs/compare/unity/seethrough/)
// Each frame it sets TS's camera pose, runs TreeFade.Update on TS's rider (with the strength TS had going in, so TS's
// one-frame resets replay) and compares the globals with TS's uniforms; the rider body is posed from TS's render pose,
// for first person in fp and helmet. At each shot it reads the fade of TS's trees back from the GPU through
// TreeFadeProbe.compute (TreeFade.hlsl itself), writes unity-<shot>.jpg and unity-<shot>-off.jpg (the fade at 0) and
// fades-<shot>.csv beside TS's numbers, and logs the worst differences. Exits 1 if a point is off by more than 1 cm, or
// the strength or a fade by more than 1e-3. -tsground takes the look-ahead point's ground from TS's answers in the trace
// (TS Pack.groundHeight has the tree wells and the trench, U-48 and U-22): the driver and the shader alone against TS.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using SnowboardAnywhere.Game.EditorTools;
using SnowboardAnywhere.Game.Options;
using SnowboardAnywhere.Game.RiderBody;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Sim;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace SnowboardAnywhere.Game.Cameras.EditorTools
{
    public static class SeeThroughStills
    {
        static CommandArgs Args => CommandArgs.Current;

        const string Probe = "Assets/Game/Camera/Editor/TreeFadeProbe.compute";
        /// <summary>pass marks: a fade (0..1) and the strength, and the run's points (m; TS's are doubles uploaded as float32 at a few km)</summary>
        const double Tol = 1e-3, TolM = 0.01;

#pragma warning disable 0649 // filled by JsonUtility
        [Serializable] class Trace { public Frame[] frames; public Shot[] shots; }
        [Serializable] class Frame { public float dt, kBefore; public double[] gh; public bool on; public string mode; public SimPose sim; public RiderPose rp; public Cam cam; public Uniforms u; }
        [Serializable] class SimPose { public double x, y, z, vx, vy; }
        [Serializable] class RiderPose { public double x, y, z, vx, vy, vz, heading, boardYaw, edge, speed, lateralG, turnRate; public double[] normal, hands; public bool onGround; }
        [Serializable] class Cam { public double[] p, q; public float fov, near, far; }
        [Serializable] class Uniforms { public double[] rider, next, ahead, aheadSlow; public float k; }
        [Serializable] class Shot { public string label; public int onFrame, offFrame; public Fades fades; }
        [Serializable] class Fades { public int frame; public Tree[] trees; }
        [Serializable] class Tree { public double[] @base; public double h, crown, crownFade, trunkFade; public bool spot; }
#pragma warning restore 0649

        public static void Run()
        {
            int code = 1;
            try { code = Replay(); } catch (Exception e) { Debug.LogException(e); }
            if (Application.isBatchMode) EditorApplication.Exit(code);
        }

        /// <summary>a TS three.js point (x, y, -north) in Unity's frame</summary>
        static Vector3 U(double[] p) => WorldFrame.ToUnity(p[0], -p[2], p[1]);

        static int Replay()
        {
            string repo = Path.GetFullPath(Path.Combine(Application.dataPath, "..", ".."));
            string tracePath = Path.Combine(repo, Args.Get("-trace") ?? Path.Combine("fixtures", "seethrough", "ts-seethrough.json"));
            var trace = JsonUtility.FromJson<Trace>(File.ReadAllText(tracePath));
            string outDir = Path.GetFullPath(Path.Combine(repo, Args.Get("-out") ?? Path.Combine("docs", "compare", "unity", "seethrough")));
            Directory.CreateDirectory(outDir);
            const int w = 1280, h = 720;

            ShaderUtil.allowAsyncCompilation = false;
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var stream = PackStream.Open("vail");
            var cam = StillCapture.MakeScene(stream, out var terrain, out _);
            cam.aspect = (float)w / h;
            var trees = StillCapture.MakeTrees(stream.Reader, cam);
            var sim = new Rider(new DemGround(stream.Reader), null);
            var view = new RiderView(new GameObject("ride").transform);
            var fade = new TreeFade();
            var probe = AssetDatabase.LoadAssetAtPath<ComputeShader>(Probe);
            var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { antiAliasing = 4 };
            var at = new Dictionary<int, (Shot s, string what)>();
            foreach (var s in trace.shots) { at[s.fades.frame] = (s, "fades"); at[s.onFrame] = (s, "on"); at[s.offFrame] = (s, "off"); }

            bool tsGround = Args.Has("-tsground");
            double worstU = 0, worstK = 0, worstFade = 0;
            int worstUAt = -1, misses = 0;
            for (int i = 0; i < trace.frames.Length; i++)
            {
                var f = trace.frames[i];
                cam.transform.SetPositionAndRotation(U(f.cam.p), new Quaternion((float)-f.cam.q[0], (float)-f.cam.q[1], (float)f.cam.q[2], (float)f.cam.q[3]));
                cam.fieldOfView = f.cam.fov;
                // TS drew the body again with its close near plane in first person; the game's one camera uses it there
                bool firstPerson = f.mode == "fp" || f.mode == "helmet";
                cam.nearClipPlane = firstPerson ? CameraRig.FirstPersonNear : f.cam.near;
                cam.farClipPlane = f.cam.far;
                fade.k = f.kBefore;
                fade.Update(cam, f.sim.x, f.sim.y, f.sim.z, f.sim.vx, f.sim.vy, tsGround ? (x, y) => TsGround(f.gh, x, y, stream, ref misses) : (Func<double, double, double>)stream.GroundNow, f.dt, f.on);
                worstK = Math.Max(worstK, Math.Abs(fade.k - f.u.k));
                if (fade.k > 0)
                {
                    double d = Math.Max(Math.Max((fade.rider - U(f.u.rider)).magnitude, (fade.next - U(f.u.next)).magnitude),
                        Math.Max((fade.ahead - U(f.u.ahead)).magnitude, (fade.aheadSlow - U(f.u.aheadSlow)).magnitude));
                    if (d > worstU) { worstU = d; worstUAt = i; }
                }
                SetPose(sim, f.rp);
                view.FirstPerson = firstPerson;
                view.HelmetCam = f.mode == "helmet";
                view.Update(sim, f.dt, false, false);
                if (!at.TryGetValue(i, out var hit)) continue;
                if (hit.what == "fades") worstFade = Math.Max(worstFade, CompareFades(hit.s, probe, cam, fade, outDir));
                else
                {
                    StillCapture.Settle(terrain, cam);
                    StillCapture.SettleTrees(trees, cam);
                    var tex = StillCapture.Still(cam, rt);
                    string jpg = Path.Combine(outDir, $"unity-{hit.s.label}{(hit.what == "off" ? "-off" : "")}.jpg");
                    File.WriteAllBytes(jpg, tex.EncodeToJPG(90));
                    Object.DestroyImmediate(tex);
                    Debug.Log($"SeeThroughStills: frame {i} ({f.mode}, fade {fade.k:F3}) wrote {jpg}; {Bones(view, f.rp.hands)}");
                }
            }
            rt.Release();
            view.Destroy();
            Debug.Log(string.Format(CultureInfo.InvariantCulture,
                "SeeThroughStills: {0} frames, the look-ahead on {5} ground ({6} answers not found in the trace); fade globals against TS: worst point {1:G3} m (frame {2}), worst strength {3:G3}; worst tree fade {4:G3}",
                trace.frames.Length, worstU, worstUAt, worstK, worstFade, tsGround ? "TS's" : "Unity's", misses));
            return worstU <= TolM && worstK <= Tol && worstFade <= Tol ? 0 : 1;
        }

        /// <summary>-tsground: TS's own answer for the look-ahead point (TS Pack.groundHeight: the trench, wells and moguls in), recorded that frame</summary>
        static double TsGround(double[] gh, double x, double y, PackStream stream, ref int misses)
        {
            for (int i = 0; i + 2 < gh.Length; i += 3)
                if (Math.Abs(gh[i] - x) < 1e-6 && Math.Abs(gh[i + 1] - y) < 1e-6) return gh[i + 2];
            misses++;
            return stream.GroundNow(x, y);
        }

        /// <summary>how far the drawn hands and head are from TS's (three.js frame, m)</summary>
        static string Bones(RiderView view, double[] ts)
        {
            var sb = new StringBuilder("hands and head vs TS:");
            int k = 0;
            foreach (var b in new[] { RiderRig.B.LeftHand, RiderRig.B.RightHand, RiderRig.B.Head })
            {
                var (x, y, z) = WorldFrame.ToPack(view.Rig[b].position);
                double d = Math.Sqrt((x - ts[k]) * (x - ts[k]) + (z - ts[k + 1]) * (z - ts[k + 1]) + (-y - ts[k + 2]) * (-y - ts[k + 2]));
                sb.AppendFormat(CultureInfo.InvariantCulture, " {0} {1:F3} m", b, d);
                k += 3;
            }
            return sb.ToString();
        }

        /// <summary>the rider at TS's render pose, for the body</summary>
        static void SetPose(Rider r, RiderPose p)
        {
            r.X = p.x; r.Y = p.y; r.Z = p.z; r.Vx = p.vx; r.Vy = p.vy; r.Vz = p.vz;
            r.Heading = p.heading; r.BoardYaw = p.boardYaw; r.Edge = p.edge; r.Speed = p.speed; r.LateralG = p.lateralG; r.TurnRate = p.turnRate;
            r.OnGround = p.onGround;
            for (int k = 0; k < 3; k++) r.Normal[k] = p.normal[k];
        }

        /// <summary>TS's trees through TreeFade.hlsl on the GPU with this frame's globals and view; the worst difference</summary>
        static double CompareFades(Shot s, ComputeShader cs, Camera cam, TreeFade fade, string outDir)
        {
            var ts = s.fades.trees;
            int n = ts.Length;
            var tb = new ComputeBuffer(n, 16);
            var cb = new ComputeBuffer(n, 4);
            var fb = new ComputeBuffer(n, 8);
            try
            {
                var t4 = new Vector4[n];
                var cr = new float[n];
                for (int i = 0; i < n; i++) { var b = U(ts[i].@base); t4[i] = new Vector4(b.x, b.y, b.z, (float)ts[i].h); cr[i] = (float)ts[i].crown; }
                tb.SetData(t4);
                cb.SetData(cr);
                int kernel = cs.FindKernel("Probe");
                cs.SetBuffer(kernel, "_Trees", tb);
                cs.SetBuffer(kernel, "_Crowns", cb);
                cs.SetBuffer(kernel, "_Fades", fb);
                cs.SetInt("_Count", n);
                cs.SetMatrix("_ProbeView", cam.worldToCameraMatrix);
                cs.SetVector("_TreeFadeRider", fade.rider);
                cs.SetVector("_TreeFadeNext", fade.next);
                cs.SetVector("_TreeFadeAhead", fade.ahead);
                cs.SetVector("_TreeFadeAheadSlow", fade.aheadSlow);
                cs.SetFloat("_TreeFadeK", fade.k);
                cs.Dispatch(kernel, (n + 63) / 64, 1, 1);
                var got = new Vector2[n];
                fb.GetData(got);
                double worst = 0;
                int faded = 0;
                var csv = new StringBuilder("x,y,h,crown,ts_crown_fade,unity_crown_fade,ts_trunk_fade,unity_trunk_fade,spot\n");
                string spot = "not in TS's LOD0";
                for (int i = 0; i < n; i++)
                {
                    var t = ts[i];
                    worst = Math.Max(worst, Math.Max(Math.Abs(got[i].x - t.crownFade), Math.Abs(got[i].y - t.trunkFade)));
                    if (t.crownFade > 0.01 || got[i].x > 0.01) faded++;
                    csv.AppendLine(string.Format(CultureInfo.InvariantCulture, "{0:F2},{1:F2},{2:F3},{3:F3},{4:F5},{5:F5},{6:F5},{7:F5},{8}",
                        t.@base[0], -t.@base[2], t.h, t.crown, t.crownFade, got[i].x, t.trunkFade, got[i].y, t.spot ? 1 : 0));
                    if (t.spot) spot = string.Format(CultureInfo.InvariantCulture, "TS {0:F4}, Unity {1:F4}", t.crownFade, got[i].x);
                }
                File.WriteAllText(Path.Combine(outDir, $"fades-{s.label}.csv"), csv.ToString());
                Debug.Log(string.Format(CultureInfo.InvariantCulture, "SeeThroughStills: {0}: {1} trees within 70 m, {2} faded; the spot tree's crown fade {3}; worst difference {4:G3}",
                    s.label, n, faded, spot, worst));
                return worst;
            }
            finally { tb.Release(); cb.Release(); fb.Release(); }
        }
    }
}
