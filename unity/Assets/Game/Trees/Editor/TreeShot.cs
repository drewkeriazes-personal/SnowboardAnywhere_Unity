using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using SnowboardAnywhere.Game.EditorTools;
using SnowboardAnywhere.Game.Options;
using SnowboardAnywhere.Game.Trees.Kit;
using SnowboardAnywhere.Game.World;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace SnowboardAnywhere.Game.Trees.EditorTools
{
    /// <summary>
    /// The tree kit on its own (port of game/tools/treeshot.mjs): stills of the shipped forest renderer (its shaders, LOD
    /// bands, snow and impostors) with trees and shrubs placed by hand on a snow plane under the game's noon sky, the pack's
    /// own forest streamed nowhere; then the kit's budget table (TreeKitBudget), exiting 1 on a break. Stills:
    ///   lineup.png              every species x variant, a 1.8 m rider post and a 5 m grid; front light, then back light
    ///   lods-&lt;species&gt;.png      LOD0 | LOD1 | LOD2 | impostor, each at a distance inside its band, framed the same by lens
    ///   distance.png            a row from 20 m to 2 km through the real bands
    ///   lineup-snow-&lt;l&gt;.png     the lineup at snow load 0.5, 1 and as snow ghosts
    ///   shrubs.png              every shrub mesh under 0, 0.5 and 1.5 m of snow
    ///   close-&lt;subject&gt;.png    one tree as a rider passes it, near and a little farther (columns), at snow load 0, 0.35, 0.7
    ///                           and 1 (rows), at the game's pixels a degree
    ///   close-brushed.png       a snowy spruce at rest, then as a rider brushes past it and 0.15 and 0.35 s after
    /// Batchmode on the GPU, the project closed in the Editor:
    ///   Unity.exe -batchmode -projectPath unity -executeMethod SnowboardAnywhere.Game.Trees.EditorTools.TreeShot.Run
    ///     [-pack vail] [-out docs/compare/unity/treeshot] [-only lineup,lods,distance,snow,shrubs,close] -logFile -
    /// </summary>
    public static class TreeShot
    {
        /// <summary>TS treeshot's heights per species (m)</summary>
        static readonly double[] Height = { 18, 14, 2.2, 15, 20, 24, 9, 15, 18, 20 };
        /// <summary>a height per shrub kind (m): willow, juniper, sagebrush, young conifer, Gambel oak</summary>
        static readonly double[] ShrubHeight = { 1.6, 0.8, 0.9, 2, 2.2 };
        const int W = 1600;
        const string AllShots = "lineup,lods,distance,snow,shrubs,close";

        static CommandArgs Args => CommandArgs.Current;

        public static void Run()
        {
            int code = 1;
            try { code = Shoot(); } catch (Exception e) { Debug.LogException(e); }
            if (Application.isBatchMode) EditorApplication.Exit(code);
        }

        sealed class Scene
        {
            public Camera Cam;
            public TreeRenderer Trees;
            public GameObject Snow, Grid, Rider;
            /// <summary>pack metres of the Unity origin, where everything stands; the ghost lineup's ground</summary>
            public double X, Y, Z, GhostZ;
            public readonly List<(int, int, int)> Keys = new List<(int, int, int)>();
            public string OutDir;
        }

        static int Shoot()
        {
            string repo = Path.GetFullPath(Path.Combine(Application.dataPath, "..", ".."));
            var only = (Args.Get("-only") ?? AllShots).Split(',');
            var s = new Scene { OutDir = Path.GetFullPath(Path.Combine(repo, Args.Get("-out") ?? "docs/compare/unity/treeshot")) };
            Directory.CreateDirectory(s.OutDir);
            ShaderUtil.allowAsyncCompilation = false;
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var stream = PackStream.Open(RunOptions.Current.PackOr("vail"));
            s.Cam = StillCapture.MakeScene(stream, out var terrain, out _, 12);
            // the kit alone: no ground or buildings from the pack, a snow plane instead
            terrain.gameObject.SetActive(false);
            GameObject.Find("Buildings")?.SetActive(false);
            s.Cam.nearClipPlane = 0.5f; s.Cam.farClipPlane = 20000;
            (s.X, s.Y, s.Z) = WorldFrame.ToPack(new Float3(0, 0, 0));
            s.Trees = StillCapture.MakeTrees(stream.Reader, s.Cam);
            s.Trees.occlusion = false; // the terrain's ridges are not drawn here
            s.Trees.knobs.Clumps = false;
            s.Trees.SetStreamPoints(1e8, 1e8, 1e8, 1e8); // no cell of the pack's forest in reach
            s.GhostZ = s.Trees.GhostBand.hi + 30;
            Props(s);

            if (only.Contains("lineup")) Write(s, "lineup.png", Lineup(s, 0, false));
            if (only.Contains("lods"))
                for (int sp = 0; sp < TreeSpecies.All.Length; sp++) Write(s, $"lods-{Slug(TreeSpecies.All[sp].Name)}.png", Lods(s, sp));
            if (only.Contains("distance")) Write(s, "distance.png", Distance(s));
            if (only.Contains("snow"))
            {
                Write(s, "lineup-snow-0.5.png", Lineup(s, 0.5f, false));
                Write(s, "lineup-snow-1.png", Lineup(s, 1, false));
                Write(s, "lineup-snow-ghost.png", Lineup(s, 1, true));
            }
            if (only.Contains("shrubs")) Write(s, "shrubs.png", ShrubRows(s));
            if (only.Contains("close"))
            {
                foreach (var c in CloseUps) Write(s, $"close-{c.Name}.png", Close(s, c));
                Write(s, "close-brushed.png", Brushed(s));
            }

            var kit = KitFile.Read(File.ReadAllBytes(Path.Combine(Path.GetDirectoryName(Application.dataPath), TreeKitBake.AssetPath)));
            Debug.Log("TreeShot: " + TreeKitBudget.Table(kit));
            var breaks = TreeKitBudget.Breaks(kit);
            foreach (var b in breaks) Debug.LogError($"TreeShot: budget broken: {b}");
            Debug.Log(breaks.Count == 0 ? "TreeShot: all budgets met" : $"TreeShot: {breaks.Count} budget(s) broken");
            return breaks.Count == 0 ? 0 : 1;
        }

        static string Slug(string name) => new string(name.ToLowerInvariant().Select(c => c >= 'a' && c <= 'z' ? c : '-').ToArray());

        static Material Lit(Color c)
        {
            var m = new Material(Shader.Find("Universal Render Pipeline/Lit")) { color = c };
            m.SetFloat("_Smoothness", 0.15f);
            return m;
        }

        static GameObject Box(Transform parent, Vector3 centre, Vector3 size, Material m)
        {
            var b = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Object.DestroyImmediate(b.GetComponent<Collider>());
            b.transform.SetParent(parent, false);
            b.transform.localPosition = centre; b.transform.localScale = size;
            b.GetComponent<Renderer>().sharedMaterial = m;
            return b;
        }

        /// <summary>the snow plane (6 km), a 5 m grid standing behind the lineup and a 1.8 m rider post</summary>
        static void Props(Scene s)
        {
            s.Snow = GameObject.CreatePrimitive(PrimitiveType.Plane);
            s.Snow.transform.localScale = new Vector3(600, 1, 600);
            s.Snow.GetComponent<Renderer>().sharedMaterial = Lit(new Color(0.93f, 0.95f, 1f));
            s.Grid = new GameObject("grid");
            var line = Lit(new Color(0.25f, 0.27f, 0.3f));
            for (int y = 0; y <= 25; y += 5) Box(s.Grid.transform, new Vector3(0, y, 0), new Vector3(125, 0.08f, 0.08f), line);
            for (int x = -60; x <= 60; x += 5) Box(s.Grid.transform, new Vector3(x, 12.5f, 0), new Vector3(0.08f, 25, 0.08f), line);
            s.Rider = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            s.Rider.transform.localScale = new Vector3(0.5f, 0.9f, 0.5f);
            s.Rider.GetComponent<Renderer>().sharedMaterial = Lit(new Color(0.8f, 0.15f, 0.1f));
        }

        /// <summary>these instances drawn, and nothing else placed before</summary>
        static void Place(Scene s, int layer, TreeGpu[] instances)
        {
            foreach (var k in s.Keys) s.Trees.Remove(k);
            s.Keys.Clear();
            if (instances.Length == 0) return;
            var min = instances[0].Pos; var max = min;
            foreach (var t in instances)
            {
                min = new Float3(Mathf.Min(min.X, t.Pos.X), Mathf.Min(min.Y, t.Pos.Y), Mathf.Min(min.Z, t.Pos.Z));
                max = new Float3(Mathf.Max(max.X, t.Pos.X), Mathf.Max(max.Y, t.Pos.Y), Mathf.Max(max.Z, t.Pos.Z));
            }
            var pad = new Float3(30, 30, 30);
            var key = (layer, -100000, -100000);
            s.Trees.Put(key, instances, new InstanceBounds(min - pad, max + pad));
            s.Keys.Add(key);
        }

        /// <summary>a tree of species sp, variant v at (east, north) m from the origin, on ground z,
        /// its crown the contract's ratio</summary>
        static TreeGpu Tree(Scene s, int sp, int v, double east, double north, double z, double h) =>
            TreeGpu.Single(s.X + east, s.Y + north, z, h, ShippedContract.Value.Species.CrownRatio[sp] * h, 0, sp, v);

        static Texture2D Render(Scene s, int w, int h)
        {
            StillCapture.SettleTrees(s.Trees, s.Cam);
            var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { antiAliasing = 4 };
            try { return StillCapture.Render(s.Cam, rt); }
            finally { rt.Release(); }
        }

        /// <summary>the camera at (east, up, north) m from the origin, looking at another such point, with this vertical fov</summary>
        static void Aim(Scene s, Vector3 from, Vector3 at, float fov)
        {
            s.Cam.transform.position = from; s.Cam.transform.LookAt(at); s.Cam.fieldOfView = fov;
        }

        /// <summary>
        /// every species (12 m apart) x variant (a strip each), front light then back light: the sun is in the south at noon,
        /// so from the south it lights the trees' faces and from the north it backs them
        /// </summary>
        static Texture2D Lineup(Scene s, float load, bool ghost)
        {
            (s.Trees.snowLoad, s.Trees.snowMelt, s.Trees.snowGhost) = (load, 0, ghost ? 1 : 0);
            double z = ghost ? s.GhostZ : s.Z;
            float y0 = (float)(z - s.Z);
            const int StripH = 330;
            int n = TreeSpecies.All.Length;
            var o = new Texture2D(W, StripH * TreeSpecies.Variants * 2, TextureFormat.RGB24, false);
            s.Snow.transform.position = new Vector3(0, y0, 0);
            for (int side = 0; side < 2; side++)
            {
                float dir = side == 0 ? -1 : 1; // the camera south, then north of the line
                s.Grid.transform.position = new Vector3(0, y0, -dir * 12);
                s.Rider.transform.position = new Vector3(-59, y0 + 0.9f, 0); // beside the first tree, inside the frame's 62.5 m
                for (int v = 0; v < TreeSpecies.Variants; v++)
                {
                    Place(s, InstanceLayer.Tree, Enumerable.Range(0, n)
                        .Select(sp => Tree(s, sp, v, (sp - (n - 1) / 2.0) * 12, 0, z, Height[sp])).ToArray());
                    Aim(s, new Vector3(0, y0 + 12, dir * 90), new Vector3(0, y0 + 12, 0), 16.3f);
                    Paste(o, Render(s, W, StripH), 0, o.height - StripH * (side * TreeSpecies.Variants + v + 1));
                }
            }
            s.Grid.transform.position = s.Rider.transform.position = new Vector3(0, -1000, 0);
            s.Snow.transform.position = Vector3.zero;
            return o;
        }

        /// <summary>
        /// LOD0 | LOD1 | LOD2 | impostor of one species, each from a distance inside that LOD's band at High, the lens narrowed
        /// so the tree fills the panel alike. LOD1 draws only once LOD0 ends short of it, so its panel sets -lod0 10 m.
        /// </summary>
        static Texture2D Lods(Scene s, int sp)
        {
            (s.Trees.snowLoad, s.Trees.snowMelt, s.Trees.snowGhost) = (0, 0, 0);
            double h = Height[sp];
            int pw = W / 4, ph = 600;
            var o = new Texture2D(W, ph, TextureFormat.RGB24, false);
            var shots = new (double d, double? lod0)[] { (60, null), (200, 10), (900, null), (2500, null) };
            for (int i = 0; i < shots.Length; i++)
            {
                s.Trees.knobs.Lod0Reach = shots[i].lod0;
                Place(s, InstanceLayer.Tree, new[] { Tree(s, sp, 0, 0, 0, s.Z, h) });
                float fov = (float)(2 * Math.Atan(0.6 * h / shots[i].d) * 180 / Math.PI);
                Aim(s, new Vector3(0, (float)h / 2, -(float)shots[i].d), new Vector3(0, (float)h / 2, 0), fov);
                Paste(o, Render(s, pw, ph), i * pw, 0);
            }
            s.Trees.knobs.Lod0Reach = null;
            return o;
        }

        /// <summary>TS's row: every 12% farther from 20 m to 2 km, zig-zagging sideways so each shows, the real bands choosing</summary>
        static Texture2D Distance(Scene s)
        {
            (s.Trees.snowLoad, s.Trees.snowMelt, s.Trees.snowGhost) = (0, 0, 0);
            int[] cycle = { 0, 3, 5, 4, 1 };
            var row = new List<TreeGpu>();
            int i = 0;
            for (double d = 20; d <= 2000; d *= 1.12, i++)
            {
                int sp = cycle[i % cycle.Length];
                row.Add(Tree(s, sp, i % 4, (i % 2 == 1 ? 1 : -1) * (6 + d * 0.1), d, s.Z, Height[sp]));
            }
            Place(s, InstanceLayer.Tree, row.ToArray());
            Aim(s, new Vector3(0, 2, 0), new Vector3(0, 6, 200), 40);
            return Render(s, W, 900);
        }

        /// <summary>every shrub mesh 3 m apart, a strip per snow depth (0, 0.5, 1.5 m), each buried as the game buries it</summary>
        static Texture2D ShrubRows(Scene s)
        {
            (s.Trees.snowLoad, s.Trees.snowMelt, s.Trees.snowGhost) = (0.35f, 0, 0);
            double[] depths = { 0, 0.5, 1.5 };
            const int StripH = 300;
            var o = new Texture2D(W, StripH * depths.Length, TextureFormat.RGB24, false);
            ShowEveryShrub();
            for (int k = 0; k < depths.Length; k++)
            {
                var row = new List<TreeGpu>();
                for (int m = 0; m < ShrubKit.MeshCount; m++)
                {
                    if (Shrub(s, m, (m - (ShrubKit.MeshCount - 1) / 2.0) * 3, depths[k]) is TreeGpu shrub) row.Add(shrub);
                }
                Place(s, InstanceLayer.Shrub, row.ToArray());
                Aim(s, new Vector3(0, 2.5f, -30), new Vector3(0, 0.8f, 0), 22);
                Paste(o, Render(s, W, StripH), 0, o.height - StripH * (k + 1));
            }
            return o;
        }

        /// <summary>the shrubs' band is a live Shrubs' to set (Shrubs.ShowBand); here every shrub is in it</summary>
        static void ShowEveryShrub() => Shader.SetGlobalVector("_ShrubBand", new Vector4(-2, -1, 1e8f, 1e8f + 1));

        /// <summary>shrub mesh m at its kind's height, east m from the origin, under depth m of snow; null: nothing shows</summary>
        static TreeGpu? Shrub(Scene s, int m, double east, double depth, double crownRatio = 0)
        {
            int kind = Array.FindLastIndex(ShrubKit.FirstMesh, f => f <= m), young = ShrubKit.YoungMesh(m);
            double h = ShrubHeight[kind], crown = young >= 0
                ? ShippedContract.Value.Species.CrownRatio[ShrubKit.YoungSpecies[young / TreeSpecies.Variants]] * h * 1.35
                : kind == ShrubKit.Willow ? Math.Min(ShrubKit.Kinds[kind].Radius * h, 0.35 * h) : ShrubKit.Kinds[kind].Radius * h;
            var look = new ShrubLook { Kind = kind, Mesh = m, Crown = crownRatio > 0 ? crownRatio * h : crown, Tint = 1, Jitter = 1 };
            var bury = ShrubKit.Bury(kind, h, depth);
            if (bury.Visible < Shrubs.MinShow) return null;
            return Shrubs.Stage(WorldFrame.Point(s.X + east, s.Y, s.Z + bury.Visible - h), h, look, bury);
        }

        /// <summary>a tree to look at up close: a kit species, or a shrub mesh when Shrub is set; the camera's distances (m)</summary>
        sealed class CloseUp
        {
            public string Name;
            public int Species, Shrub = -1;
            /// <summary>the height the camera looks at (m)</summary>
            public float At = 2.4f;
            public float[] From;
        }

        /// <summary>crown radius / height of the middle young conifer of Vail's shrub records (ShrubKit.Look)</summary>
        const double MidYoungCrown = 0.26;

        static readonly CloseUp[] CloseUps =
        {
            new CloseUp { Name = "spruce", Species = 0, From = new[] { 5f, 9f } },
            new CloseUp { Name = "lodgepole", Species = 4, From = new[] { 3f, 8f } },
            new CloseUp { Name = "aspen", Species = 1, From = new[] { 3f, 8f } },
            new CloseUp { Name = "fir", Species = 3, From = new[] { 5f, 9f } },
            new CloseUp { Name = "young-spruce", Shrub = 7, At = 1, From = new[] { 3f, 6f } },
            new CloseUp { Name = "young-pine", Shrub = 9, At = 1, From = new[] { 3f, 6f } },
        };

        /// <summary>
        /// one tree from a rider's eye, from the south-west: lit by the noon sun, the side the calm wind blows on to its left.
        /// 800 px over 32 degrees is what a 1080p screen gives at the ride's field of view
        /// </summary>
        static Texture2D Close(Scene s, CloseUp c)
        {
            const int Px = 800;
            float[] loads = { 0, 0.35f, 0.7f, 1 };
            var o = new Texture2D(Px * c.From.Length, Px * loads.Length, TextureFormat.RGB24, false);
            ShowEveryShrub();
            s.Grid.SetActive(false); s.Rider.SetActive(false); // both stand where the tree does
            if (c.Shrub < 0) Place(s, InstanceLayer.Tree, new[] { Tree(s, c.Species, 0, 0, 0, s.Z, Height[c.Species]) });
            else if (Shrub(s, c.Shrub, 0, 0, MidYoungCrown) is TreeGpu shrub) Place(s, InstanceLayer.Shrub, new[] { shrub });
            for (int l = 0; l < loads.Length; l++)
            {
                (s.Trees.snowLoad, s.Trees.snowMelt, s.Trees.snowGhost) = (loads[l], 0, 0);
                for (int d = 0; d < c.From.Length; d++)
                {
                    Aim(s, new Vector3(-0.6f * c.From[d], 1.7f, -0.8f * c.From[d]), new Vector3(0, c.At, 0), 32);
                    Paste(o, Render(s, Px, Px), d * Px, o.height - Px * (l + 1));
                }
            }
            return o;
        }

        /// <summary>a spruce whose near side a rider passes at 12 m/s, going north: at rest, beside them, then behind them</summary>
        static Texture2D Brushed(Scene s)
        {
            const int Px = 600;
            var o = new Texture2D(Px * 4, Px, TextureFormat.RGB24, false);
            (s.Trees.snowLoad, s.Trees.snowMelt, s.Trees.snowGhost) = (0.35f, 0, 0);
            Place(s, InstanceLayer.Tree, new[] { Tree(s, 0, 0, 0, 0, s.Z, Height[0]) });
            Aim(s, new Vector3(-3, 1.7f, -5), new Vector3(-0.8f, 1.2f, 0), 40);
            float[] since = { -1, 0, 0.15f, 0.35f };
            for (int k = 0; k < since.Length; k++)
            {
                var trail = new BoughTrail();
                for (int f = 0; since[k] >= 0 && f <= 90; f++)
                    {
                    double t = f / 60.0 - 1.5 + since[k];
                    trail.Step(new BrushRider { X = s.X - 1.7, Y = s.Y + 12 * t, Z = s.Z, Vy = 12 }, 1 / 60.0, true);
                }
                TreeSnowShed.Show(trail);
                Paste(o, Render(s, Px, Px), k * Px, 0);
            }
            TreeSnowShed.Show(new BoughTrail());
            return o;
        }

        static void Paste(Texture2D dst, Texture2D src, int x, int y)
        {
            dst.SetPixels32(x, y, src.width, src.height, src.GetPixels32());
            Object.DestroyImmediate(src);
        }

        static void Write(Scene s, string name, Texture2D tex)
        {
            tex.Apply();
            string png = Path.Combine(s.OutDir, name);
            File.WriteAllBytes(png, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            Debug.Log($"TreeShot: wrote {png}");
        }
    }
}
