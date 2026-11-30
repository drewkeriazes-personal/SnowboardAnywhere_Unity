// U-47: a scripted ride past two trees with the snow off their boughs, as stills and a frame strip, on the GPU. From the repo
// root (batchmode without -quit or -nographics; the project must not be open in the Editor):
//   "C:\Program Files\Unity\Hub\Editor\6000.3.29f1\Editor\Unity.exe" -batchmode -projectPath unity -executeMethod SnowboardAnywhere.Game.EditorTools.TreeSnowCapture.Run -logFile -
//     [-pack vail] [-x -1568 -y 1608] [-size 960x540] [-out <dir>] [-packs <dir>]
// It finds two snow-holding conifers near (x, y) that an eye camera sees clear of other trunks, then at 60 fps drives
// TreeSnowShed with a stand-in rider: a brush along the first tree's near crown at 10 m/s, a slam into the second's trunk at
// 8 m/s (lastHit "wall"), then five minutes in 1 s steps away from both. Stills at set moments (shot-<n>-<what>.jpg) and
// strip.jpg go to -out (default docs/compare/unity/<pack>/tree-snow/). The particles are drawn by PuffPreview, a stand-in
// for U-50's spray: white balls on a drag-and-settle path, not the spray's look. The day is after a storm (load 1).
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using SnowboardAnywhere.Game.Trees;
using SnowboardAnywhere.Game.Trees.Kit;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Pack;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace SnowboardAnywhere.Game.EditorTools
{
    public static class TreeSnowCapture
    {
        const double Dt = 1 / 60.0;

        public static void Run()
        {
            int code = 1;
            try { code = Capture(); } catch (Exception e) { Debug.LogException(e); }
            if (Application.isBatchMode) EditorApplication.Exit(code);
        }

        struct Tree { public double X, Y, Z, H, Cr; public int Species; }

        static int Capture()
        {
            string repo = Path.GetFullPath(Path.Combine(Application.dataPath, "..", ".."));
            string slug = StillCapture.Arg("-pack") ?? "vail";
            double cx = StillCapture.Num("-x", -1568), cy = StillCapture.Num("-y", 1608);
            string outDir = Path.GetFullPath(Path.Combine(repo, StillCapture.Arg("-out") ?? Path.Combine("docs", "compare", "unity", slug, "tree-snow")));
            Directory.CreateDirectory(outDir);
            string[] wh = (StillCapture.Arg("-size") ?? "960x540").Split('x');
            int w = int.Parse(wh[0]), h = int.Parse(wh[1]);

            ShaderUtil.allowAsyncCompilation = false;
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var stream = PackStream.Open(slug, StillCapture.Arg("-packs"));
            var cam = StillCapture.MakeScene(stream, out var terrain);
            var trees = StillCapture.MakeTrees(stream.Reader, cam);
            trees.snowLoad = 1; trees.snowMelt = 0; // after a storm (TS treeSnowState(1, 'fresh', Feb))
            cam.transform.position = WorldFrame.ToUnity(cx, cy, stream.GroundNow(cx, cy) + 2);
            StillCapture.SettleTrees(trees, cam);

            var (a, b, eye) = Pick(trees.Stream, stream, cx, cy);
            double ga = stream.GroundNow(a.X, a.Y), gb = stream.GroundNow(b.X, b.Y), ge = stream.GroundNow(eye.x, eye.y);
            var look = WorldFrame.ToUnity((a.X + b.X) / 2, (a.Y + b.Y) / 2, (ga + gb) / 2 + 5);
            cam.transform.position = WorldFrame.ToUnity(eye.x, eye.y, ge + 1.7);
            cam.transform.rotation = Quaternion.LookRotation(look - cam.transform.position);
            cam.fieldOfView = 60;
            cam.nearClipPlane = 0.1f;
            var f = cam.transform.forward;
            Debug.Log(string.Format(CultureInfo.InvariantCulture,
                "TreeSnowCapture: tree A species {0} at {1:F1} {2:F1} h {3:F1} cr {4:F2}; tree B species {5} at {6:F1} {7:F1} h {8:F1} cr {9:F2}; eye {10:F1} {11:F1} heading {12:F1} pitch {13:F1} (TS ?x={10:F1}&y={11:F1}&h={12:F1}&pitch={13:F1}&fov=60&cam=eye)",
                a.Species, a.X, a.Y, a.H, a.Cr, b.Species, b.X, b.Y, b.H, b.Cr, eye.x, eye.y, Mathf.Atan2(f.x, f.z) * Mathf.Rad2Deg, Mathf.Asin(f.y) * Mathf.Rad2Deg));
            StillCapture.Settle(terrain, cam);
            StillCapture.SettleTrees(trees, cam);

            var puffs = new PuffPreview(stream.GroundNow);
            var shed = new GameObject("Tree snow").AddComponent<TreeSnowShed>();
            shed.trees = trees; shed.Puffs = puffs;
            var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { antiAliasing = 4 };
            var stills = new List<(string label, Texture2D tex)>();
            double clock = 0;
            void Shot(string what)
            {
                var tex = StillCapture.Render(cam, rt);
                string label = $"{stills.Count + 1:D2}-{what}";
                File.WriteAllBytes(Path.Combine(outDir, $"shot-{label}.jpg"), tex.EncodeToJPG(90));
                stills.Add((label, tex));
                var s = shed.Brush;
                Debug.Log(string.Format(CultureInfo.InvariantCulture, "TreeSnowCapture: {0} at {1:F2} s: {2} particles live, {3} out in all; A {4:F3} B {5:F3} of its near-side snow left; {6} trees drawn shaken",
                    label, clock, puffs.Live, s.Total, s.Left(a.X, a.Y), s.Left(b.X, b.Y), s.ShownCount));
            }
            void Step(BrushRider r, double dt)
            {
                clock += dt;
                shed.Step(r, dt);
                puffs.Advance(dt);
            }
            var away = new BrushRider { X = eye.x, Y = eye.y, Z = ge, LastHit = "" };
            Step(away, Dt);
            Shot("before");

            // the brush: along A's crown on the camera's side, 0.75 of its radius out, at 10 m/s
            double ux = b.X - a.X, uy = b.Y - a.Y, ul = Math.Sqrt(ux * ux + uy * uy);
            ux /= ul; uy /= ul;
            double nx = eye.x - a.X, ny = eye.y - a.Y, side = nx * -uy + ny * ux >= 0 ? 1 : -1;
            double px = -uy * side, py = ux * side, off = 0.75 * a.Cr;
            var r = new BrushRider { LastHit = "", Vx = -ux * 10, Vy = -uy * 10 };
            double t0 = clock;
            var marks = new Queue<(double t, string what)>(new[] { (0.25, "brush"), (0.6, "brush-puff"), (1.2, "brush-cloud"), (3.0, "brushed") });
            for (double s = 6; s > -6; s -= 10 * Dt)
            {
                r.X = a.X + px * off + ux * s; r.Y = a.Y + py * off + uy * s; r.Z = stream.GroundNow(r.X, r.Y);
                Step(r, Dt);
                while (marks.Count > 0 && clock - t0 >= marks.Peek().t) Shot(marks.Dequeue().what);
            }
            while (marks.Count > 0) { Step(away, Dt); while (marks.Count > 0 && clock - t0 >= marks.Peek().t) Shot(marks.Dequeue().what); }

            // the slam: into B's trunk at 8 m/s, then 2 m/s back toward the camera after the bounce
            double tr = Math.Max(0.15, 0.02 * b.H) + 0.4;
            var slam = new BrushRider { X = b.X + px * tr, Y = b.Y + py * tr, Z = gb, Vx = px * 2, Vy = py * 2, LastHit = "wall", HitSpeed = 8 };
            t0 = clock;
            marks = new Queue<(double, string)>(new[] { (0.12, "slam"), (0.5, "slam-shake"), (1.2, "slam-cloud"), (3.0, "slammed") });
            while (marks.Count > 0)
            {
                Step(slam, Dt);
                slam.LastHit = ""; slam.HitSpeed = 0; slam.X += px * 2 * Dt; slam.Y += py * 2 * Dt;
                while (marks.Count > 0 && clock - t0 >= marks.Peek().t) Shot(marks.Dequeue().what);
            }

            // regrowth: the rider gone, a second at a time
            t0 = clock;
            foreach (int at in new[] { 60, 120, 180, 240 })
            {
                while (clock - t0 < at - 1e-6) Step(away, 1);
                Shot($"regrow-{at}s");
            }
            WriteStrip(stills, Path.Combine(outDir, "strip.jpg"), 4);
            foreach (var s in stills) Object.DestroyImmediate(s.tex);
            puffs.Dispose();
            rt.Release();
            return shed.Brush.Total > 0 && shed.Brush.Left(a.X, a.Y) >= 1 && shed.Brush.Left(b.X, b.Y) >= 1 ? 0 : 1;
        }

        /// <summary>two conifers 8 to 20 m apart near (cx, cy), and an eye 18 m off their line that sees both clear of other trunks</summary>
        static (Tree a, Tree b, (double x, double y) eye) Pick(TreeStream stream, PackStream pack, double cx, double cy)
        {
            var all = new List<Tree>();
            foreach (var c in stream.Cells.Values)
                for (int i = 0; i < c.Count; i++)
                {
                    int o = i * PackReader.RecordFloats;
                    double x = c.Records[o], y = c.Records[o + 1];
                    if (Math.Abs(x - cx) < 400 && Math.Abs(y - cy) < 400)
                        all.Add(new Tree { X = x, Y = y, Z = c.Records[o + 2], H = c.Records[o + 3], Cr = c.Crown[i], Species = c.Species[i] });
                }
            bool Good(Tree t) => (t.Species == 0 || t.Species == 3 || t.Species == 9) && t.H > 11 && t.H < 22;
            bool Clear(double x0, double y0, double x1, double y1, Tree a, Tree b)
            {
                foreach (var t in all)
                {
                    if (t.X == a.X && t.Y == a.Y || t.X == b.X && t.Y == b.Y) continue;
                    double dx = x1 - x0, dy = y1 - y0, l2 = dx * dx + dy * dy;
                    double k = Math.Max(0, Math.Min(1, ((t.X - x0) * dx + (t.Y - y0) * dy) / l2));
                    double ex = x0 + k * dx - t.X, ey = y0 + k * dy - t.Y;
                    if (ex * ex + ey * ey < (t.Cr + 1.5) * (t.Cr + 1.5)) return false;
                }
                return true;
            }
            all.Sort((p, q) => ((p.X - cx) * (p.X - cx) + (p.Y - cy) * (p.Y - cy)).CompareTo((q.X - cx) * (q.X - cx) + (q.Y - cy) * (q.Y - cy)));
            foreach (var a in all)
            {
                if (!Good(a)) continue;
                foreach (var b in all)
                {
                    double dx = b.X - a.X, dy = b.Y - a.Y, d = Math.Sqrt(dx * dx + dy * dy);
                    if (!Good(b) || d < 8 || d > 20) continue;
                    foreach (int s in new[] { 1, -1 })
                    {
                        double ex = (a.X + b.X) / 2 - dy / d * 18 * s, ey = (a.Y + b.Y) / 2 + dx / d * 18 * s;
                        if (Math.Abs(pack.GroundNow(ex, ey) - pack.GroundNow(a.X, a.Y)) > 4) continue;
                        if (Clear(ex, ey, a.X, a.Y, a, b) && Clear(ex, ey, b.X, b.Y, a, b) && Clear(a.X, a.Y, b.X, b.Y, a, b)) return (a, b, (ex, ey));
                    }
                }
            }
            throw new InvalidOperationException($"no clear pair of conifers within 400 m of {cx}, {cy}");
        }

        /// <summary>the stills in a grid, `cols` across, at half size</summary>
        static void WriteStrip(List<(string label, Texture2D tex)> stills, string path, int cols)
        {
            int w = stills[0].tex.width / 2, h = stills[0].tex.height / 2, rows = (stills.Count + cols - 1) / cols;
            var strip = new Texture2D(w * cols, h * rows, TextureFormat.RGB24, false);
            var px = new Color32[w * cols * h * rows];
            for (int n = 0; n < stills.Count; n++)
            {
                var src = stills[n].tex.GetPixels32();
                int sw = stills[n].tex.width, ox = n % cols * w, oy = (rows - 1 - n / cols) * h;
                for (int y = 0; y < h; y++)
                    for (int x = 0; x < w; x++)
                        px[(oy + y) * w * cols + ox + x] = src[y * 2 * sw + x * 2];
            }
            strip.SetPixels32(px);
            strip.Apply();
            File.WriteAllBytes(path, strip.EncodeToJPG(90));
            Object.DestroyImmediate(strip);
            Debug.Log($"TreeSnowCapture: wrote {path} ({stills.Count} stills: {string.Join(", ", stills.ConvertAll(s => s.label))})");
        }

        /// <summary>
        /// A stand-in for U-50's spray: keeps what TreeBrush emits and draws each particle as a white ball moving on a drag
        /// path toward a settling speed (clumps fall at 3.5 m/s, clouds hang), stopped at the snow it left from.
        /// </summary>
        sealed class PuffPreview : IPuffSink, IDisposable
        {
            struct P { public Vector3 p0, v0; public double t0, life, size, floor; public int kind; }
            readonly List<P> ps = new List<P>();
            readonly Mesh ball = Resources.GetBuiltinResource<Mesh>("New-Sphere.fbx");
            readonly Material[] mats = { Make(0.95f), Make(0.4f) };
            readonly List<Matrix4x4>[] draw = { new List<Matrix4x4>(), new List<Matrix4x4>() };
            readonly Func<double, double, double> ground;
            double time;

            public PuffPreview(Func<double, double, double> ground)
            {
                this.ground = ground;
                RenderPipelineManager.beginCameraRendering += Draw;
            }

            static Material Make(float alpha)
            {
                var m = new Material(Shader.Find("Universal Render Pipeline/Unlit")) { hideFlags = HideFlags.DontSave, enableInstancing = true };
                m.SetColor("_BaseColor", new Color(0.95f, 0.97f, 1, alpha));
                m.SetFloat("_Surface", 1);
                m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha); m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha); m.SetFloat("_ZWrite", 0);
                m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                m.renderQueue = (int)RenderQueue.Transparent;
                return m;
            }

            public int Live => ps.Count;

            public void Emit(double x, double y, double z, double vx, double vy, double vz, double life, double size, int kind) =>
                ps.Add(new P { p0 = WorldFrame.ToUnity(x, y, z), v0 = WorldFrame.Dir(vx, vy, vz), t0 = time, life = life, size = size, kind = kind, floor = WorldFrame.ToUnity(x, y, ground(x, y)).y });

            public void Commit() { }

            public void Advance(double dt)
            {
                time += dt;
                ps.RemoveAll(p => time - p.t0 > p.life);
                foreach (var l in draw) l.Clear();
                foreach (var p in ps)
                {
                    float t = (float)(time - p.t0), k = p.kind == 0 ? 2.5f : 1.2f, age = (float)(t / p.life);
                    var vt = p.kind == 0 ? new Vector3(0, -3.5f, 0) : new Vector3(0.2f, -0.15f, 0);
                    var pos = p.p0 + vt * t + (p.v0 - vt) * ((1 - Mathf.Exp(-k * t)) / k);
                    pos.y = Mathf.Max(pos.y, (float)p.floor);
                    float s = (float)p.size * (p.kind == 0 ? 1 - 0.5f * age : 1 + 1.5f * age);
                    draw[p.kind].Add(Matrix4x4.TRS(pos, Quaternion.identity, Vector3.one * s));
                }
            }

            void Draw(ScriptableRenderContext ctx, Camera cam)
            {
                for (int k = 0; k < 2; k++)
                    for (int i = 0; i < draw[k].Count; i += 1023)
                        Graphics.RenderMeshInstanced(new RenderParams(mats[k]) { camera = cam }, ball, 0, draw[k], Math.Min(1023, draw[k].Count - i), i);
            }

            public void Dispose()
            {
                RenderPipelineManager.beginCameraRendering -= Draw;
                foreach (var m in mats) Object.DestroyImmediate(m);
            }
        }
    }
}
