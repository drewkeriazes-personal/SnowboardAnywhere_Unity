using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Pack;
using UnityEngine;
using UnityEngine.Rendering;
using Debug = UnityEngine.Debug;

namespace SnowboardAnywhere.Game.Trees
{
    /// <summary>
    /// U-46 (TS world/trees/clumps.ts ClumpCanopy, FEAT-292): the far forest past the drawn trees as clump impostors, on the
    /// Trees settings that end the trees short of 9 km (Medium and below: <see cref="Clumps.Band"/>). The bake (once, on
    /// the main thread, a few hundred draws): the 8 stand patches from <see cref="Clumps.Patch"/> drawn from the kit's LOD0 at
    /// 5 elevations into albedo, normal + depth and snow atlases (960 x 1536, 192 px tiles); the albedo and snow mips are
    /// built on the pool from an async read-back (<see cref="Clumps.Mips"/>), the normal's on the GPU. Placement runs on one pool
    /// worker per 1 km block (<see cref="Clumps.PlaceBlock"/>) over the crown cover and its own copies of the mid and far
    /// height sets; the blocks the band reaches are packed nearest first into one buffer and drawn as procedural cards.
    /// </summary>
    public sealed class ClumpCanopy : IDisposable
    {
        const int Stride = 32;

        readonly PackReader pack;
        readonly Material mat;
        readonly MaterialPropertyBlock props = new MaterialPropertyBlock();
        readonly HeightSet mid, far;
        readonly Dictionary<(int, int), float[]> blocks = new Dictionary<(int, int), float[]>();
        readonly HashSet<(int, int)> asked = new HashSet<(int, int)>();
        readonly ConcurrentQueue<((int, int), float[])> placed = new ConcurrentQueue<((int, int), float[])>();
        readonly ConcurrentQueue<(int, int)> toPlace = new ConcurrentQueue<(int, int)>();
        Task worker = Task.CompletedTask;
        Texture2D albedo, snow;
        RenderTexture normal;
        AtlasReadback albedoRead, snowRead;
        Task<List<byte[]>[]> mips;
        GraphicsBuffer buffer;
        int count, version, packedVersion = -1;
        Vector3 packedAt = new Vector3(float.NaN, 0, 0);
        Vector4 packedBand;
        bool off = true, failed;
        readonly Stopwatch since = Stopwatch.StartNew();
        double bakeMs;
        volatile bool disposed;

        /// <summary>clumps drawn after the last pack</summary>
        public int Count => count;
        /// <summary>blocks in reach still to place, or the atlas mips still building</summary>
        public int Busy => asked.Count + (albedo == null && !failed ? 1 : 0);
        readonly double[][] mix;
        public int BakedTrees { get; private set; }

        public ClumpCanopy(PackReader pack, TreeKitGpu kit, Shader bake, Shader draw)
        {
            this.pack = pack;
            mix = Clumps.StandMix(pack.Meta, ShippedContract.Value.Species);
            HeightSet Own(GridMeta m, string dir) => m == null ? null : new HeightSet(Path.Combine(pack.Dir, dir), m);
            mid = Own(pack.Meta.Mid, "mid"); far = Own(pack.Meta.Far, "far");
            mat = new Material(draw) { hideFlags = HideFlags.DontSave };
            mat.SetFloatArray("_ClumpEls", Array.ConvertAll(Clumps.Els, e => (float)e));
            var frames = new Vector4[Clumps.Cols];
            for (int i = 0; i < frames.Length; i++) { var f = Clumps.Frame(i); frames[i] = new Vector4((float)f[0], (float)f[1]); }
            mat.SetVectorArray("_ClumpFrames", frames);
            mat.SetFloatArray("_ClumpShares", Array.ConvertAll(Clumps.Shares, s => (float)s));
            mat.SetFloat("_ClumpW", (float)Clumps.W);
            mat.SetFloat("_ClumpDMax", (float)Clumps.DMax);
            Bake(kit, bake);
            bakeMs = since.Elapsed.TotalMilliseconds;
        }

        static RenderTexture Rt(int w, int h, bool srgb, int depth, bool mipmaps, string name)
        {
            var rt = new RenderTexture(w, h, depth, RenderTextureFormat.ARGB32, srgb ? RenderTextureReadWrite.sRGB : RenderTextureReadWrite.Linear)
            { useMipMap = mipmaps, autoGenerateMips = false, filterMode = FilterMode.Trilinear, wrapMode = TextureWrapMode.Clamp, anisoLevel = 16, name = name, hideFlags = HideFlags.DontSave };
            rt.Create();
            return rt;
        }

        /// <summary>TS bakeSteps in one go: every patch, elevation and atlas, then the read-back the CPU mips start from</summary>
        void Bake(TreeKitGpu kit, Shader shader)
        {
            int W = Clumps.Cols * Clumps.Tile, H = Clumps.Rows * Clumps.Tile, T = Clumps.Tile;
            var bm = new Material(shader) { hideFlags = HideFlags.DontSave };
            bm.SetTexture("_TreeAtlas", kit.Atlas);
            bm.SetFloat("_DMax", (float)Clumps.DMax);
            var atlases = new[] { Rt(W, H, true, 0, false, "clump albedo"), Rt(W, H, false, 0, true, "clump normal"), Rt(W, H, false, 0, false, "clump snow") };
            var tiles = new[] { Rt(T, T, true, 24, false, "clump tile"), Rt(T, T, false, 24, false, "clump tile") };
            // the dominant species' mean needle colour under the cutout so the mips do not fringe (linear; TS's
            // Color(hex).convertSRGBToLinear() converts twice, three's colour management having converted the hex already)
            var top = mix[0];
            foreach (var m in mix) if (m[1] > top[1]) top = m;
            var main = TreeSpecies.All[(int)top[0]];
            var c0 = ((Color)ColorOf(main.Needles[0])).linear.linear * 0.8f;
            var deep = TreeSpecies.NeedleDepth(main.Form);
            var fills = new[] { new Vector4(c0.r * (float)deep[0], c0.g * (float)deep[1], c0.b * (float)deep[2], 0),
                new Vector4(0.5f, 0.8f, 0.8f, 0.5f), new Vector4(0.3f, 0.6f, 0.5f, 0.5f) };
            float eye = (float)Clumps.Eye;
            var camPos = new Vector3(0, 200 * Mathf.Sin(eye), -200 * Mathf.Cos(eye));
            var view = Matrix4x4.Scale(new Vector3(1, 1, -1)) * Matrix4x4.TRS(camPos, Quaternion.LookRotation(-camPos, Vector3.up), Vector3.one).inverse;
            bm.SetVector("_BakeDir", new Vector3(0, -Mathf.Sin(eye), Mathf.Cos(eye)));
            using var cmd = new CommandBuffer { name = "clump bake" };
            var props = new MaterialPropertyBlock();
            var species = ShippedContract.Value.Species;
            for (int k = 0; k < Clumps.Shares.Length; k++)
                for (int sd = 0; sd < Clumps.Seeds; sd++)
                {
                    int row = k * Clumps.Seeds + sd;
                    var list = Clumps.Patch(Clumps.Shares[k], 1000 + k * 17 + sd * 101, mix, pack.Meta.Instances?.CrownWidths, species);
                    BakedTrees += list.Count;
                    props.SetFloat("_Share", (float)Clumps.Shares[k]);
                    for (int i = 0; i < Clumps.Cols; i++)
                    {
                        // the ground under the stand rises away from the camera by Tilt(i); the trees stay vertical
                        float rise = Mathf.Tan((float)Clumps.Tilt(i));
                        var f = Clumps.Frame(i);
                        var proj = Matrix4x4.Ortho((float)(-Clumps.W / 2), (float)(Clumps.W / 2), (float)f[0], (float)f[1], 1, 400);
                        for (int pass = 0; pass < 3; pass++)
                        {
                            var tile = tiles[pass == 0 ? 0 : 1];
                            cmd.SetRenderTarget(tile);
                            cmd.ClearRenderTarget(true, false, Color.clear);
                            cmd.SetViewProjectionMatrices(view, proj);
                            props.SetVector("_Fill", fills[pass]);
                            cmd.DrawProcedural(Matrix4x4.identity, bm, 3, MeshTopology.Triangles, 3, 1, props);
                            foreach (var t in list)
                            {
                                var m = Matrix4x4.TRS(new Vector3((float)t.X, (float)(t.Y * rise - 0.3), (float)t.Y), Quaternion.Euler(0, (float)(-t.Yaw * 180 / Math.PI), 0), new Vector3((float)t.Cr, (float)t.H, (float)t.Cr));
                                cmd.DrawMesh(kit.Lod0[t.S * 4 + t.V], m, bm, 0, pass, props);
                            }
                            cmd.CopyTexture(tile, 0, 0, 0, 0, T, T, atlases[pass], 0, 0, i * T, row * T);
                        }
                    }
                }
            cmd.GenerateMips(atlases[1]);
            Graphics.ExecuteCommandBuffer(cmd);
            normal = atlases[1];
            albedoRead = new AtlasReadback(atlases[0]);
            snowRead = new AtlasReadback(atlases[2]);
            foreach (var rt in tiles) { rt.Release(); UnityEngine.Object.DestroyImmediate(rt); }
            UnityEngine.Object.DestroyImmediate(bm);
        }

        /// <summary>polls the read-backs, starts the mip chains on the pool once both are in, and says when those are done</summary>
        bool MipsReady()
        {
            if (mips != null) return mips.IsCompleted;
            albedoRead.Poll();
            snowRead.Poll();
            if (albedoRead.Done && snowRead.Done)
                mips = Task.Run(() => new[] { MipsOf(albedoRead, true), MipsOf(snowRead, false) });
            return false;
        }

        static List<byte[]> MipsOf(AtlasReadback read, bool albedo) =>
            Clumps.Mips(read.Bytes ?? throw new InvalidOperationException("[trees] reading a clump atlas back failed: no clumps"),
                Clumps.Cols * Clumps.Tile, Clumps.Rows * Clumps.Tile, albedo);

        static Color32 ColorOf(uint hex) => new Color32((byte)(hex >> 16), (byte)(hex >> 8), (byte)hex, 255);

        Texture2D Upload(List<byte[]> levels, bool srgb, string name)
        {
            int w = Clumps.Cols * Clumps.Tile, h = Clumps.Rows * Clumps.Tile;
            var t = new Texture2D(w, h, TextureFormat.RGBA32, levels.Count, !srgb)
            { name = name, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.DontSave, filterMode = srgb ? FilterMode.Trilinear : FilterMode.Point, anisoLevel = srgb ? 16 : 0 };
            for (int m = 0; m < levels.Count; m++) t.SetPixelData(levels[m], m);
            t.Apply(false, true);
            return t;
        }

        static float Dist(int bx, int by, double x, double y)
        {
            double b = Clumps.Block, dx = Math.Max(Math.Max(bx * b - x, 0), x - (bx + 1) * b), dy = Math.Max(Math.Max(by * b - y, 0), y - (by + 1) * b);
            return (float)Math.Sqrt(dx * dx + dy * dy);
        }

        double HeightAt(HeightSet hs, double x, double y) =>
            TrySample(hs, x, y, out var h) || TrySample(mid, x, y, out h) || TrySample(far, x, y, out h) ? h : 0;

        /// <summary>a tile that is not in yet comes from the ride's set of that name, which mostly has it: one array for both</summary>
        bool TrySample(HeightSet s, double x, double y, out double h)
        {
            h = double.NaN;
            if (s == null || !s.Contains(x, y)) return false;
            int tx = (int)Math.Floor((x - s.Meta.MinX) / s.Size), ty = (int)Math.Floor((y - s.Meta.MinY) / s.Size);
            if (!s.IsLoaded(tx, ty)) s.SetTile(tx, ty, (s == far ? pack.Far : pack.Mid).ReadTile(tx, ty));
            h = s.Sample(x, y);
            return !double.IsNaN(h);
        }

        /// <summary>the pool worker: blocks one after another (its height sets are its own, filled as it goes)</summary>
        void Place()
        {
            while (!disposed && toPlace.TryDequeue(out var key))
            {
                var hs = Clumps.BlockHeights(mid, far, key.Item1, key.Item2);
                placed.Enqueue((key, Clumps.PlaceBlock(key.Item1, key.Item2, (x, y) => CoverShare.At(pack.Cover, x, y), pack.Cover, (x, y) => HeightAt(hs, x, y))));
            }
        }

        /// <summary>
        /// Per frame (TS ClumpCanopy.update): the band (m from the camera) fading in over near +- fade and out by far, the
        /// camera (Unity). Asks for the blocks the band reaches once the cover is in, and repacks once the camera has moved
        /// two cells, the band changed or blocks came in.
        /// </summary>
        public void Update(Vector3 cam, float near, float fade, float far, bool coverIn)
        {
            if (failed) return;
            off = false;
            if (albedo == null && MipsReady())
            {
                if (mips.IsFaulted) { Debug.LogException(mips.Exception); failed = true; off = true; return; }
                albedo = Upload(mips.Result[0], true, "clump albedo"); snow = Upload(mips.Result[1], false, "clump snow");
                (mips, albedoRead, snowRead) = (null, null, null); // 15 MB the textures hold now
                mat.SetTexture("_ClumpAlbedo", albedo); mat.SetTexture("_ClumpNormal", normal); mat.SetTexture("_ClumpSnow", snow);
                Debug.Log($"[trees] clump atlases: {bakeMs:F0} ms on the main thread to bake, up {since.Elapsed.TotalMilliseconds:F0} ms after the bake began");
            }
            var band = new Vector4(near - fade, near + fade, far - 300, far);
            var (px, py, _) = WorldFrame.ToPack(cam);
            double reach = far + Clumps.RD;
            int bx0 = (int)Math.Floor((px - reach) / Clumps.Block), bx1 = (int)Math.Floor((px + reach) / Clumps.Block);
            int by0 = (int)Math.Floor((py - reach) / Clumps.Block), by1 = (int)Math.Floor((py + reach) / Clumps.Block);
            while (placed.TryDequeue(out var r)) { asked.Remove(r.Item1); blocks[r.Item1] = r.Item2; version++; }
            if (coverIn)
            {
                for (int by = by0; by <= by1; by++)
                    for (int bx = bx0; bx <= bx1; bx++)
                        if (Dist(bx, by, px, py) <= reach && !blocks.ContainsKey((bx, by)) && asked.Add((bx, by))) toPlace.Enqueue((bx, by));
                // one worker at a time (it owns the height sets); restarted whenever blocks wait and it has finished
                if (!toPlace.IsEmpty && worker.IsCompleted) worker = Task.Run(Place);
            }
            var drop = new List<(int, int)>();
            foreach (var k in blocks.Keys) if (Dist(k.Item1, k.Item2, px, py) > reach + 3000) drop.Add(k);
            foreach (var k in drop) { blocks.Remove(k); version++; }
            mat.SetVector("_ClumpBand", band);
            if (albedo != null && (version != packedVersion || (cam - packedAt).magnitude > Clumps.Cell * 2 || band != packedBand))
            {
                Pack(px, py, near - fade - Clumps.RD - Clumps.Cell * 2, reach + Clumps.Cell * 2);
                packedVersion = version; packedAt = cam; packedBand = band;
            }
        }

        /// <summary>the clumps of the blocks the annulus lo..hi reaches into the buffer, nearest blocks first (TS pack_)</summary>
        void Pack(double px, double py, double lo, double hi)
        {
            var use = new List<((int, int) key, float d)>();
            int total = 0;
            double b = Clumps.Block;
            foreach (var kv in blocks)
            {
                if (kv.Value.Length == 0) continue;
                var (bx, by) = kv.Key;
                double dMax = Math.Sqrt(Math.Pow(Math.Max(Math.Abs(px - bx * b), Math.Abs(px - (bx + 1) * b)), 2) + Math.Pow(Math.Max(Math.Abs(py - by * b), Math.Abs(py - (by + 1) * b)), 2));
                if (Dist(bx, by, px, py) > hi || dMax < lo) continue;
                double cx = (bx + 0.5) * b - px, cy = (by + 0.5) * b - py;
                use.Add((kv.Key, (float)(cx * cx + cy * cy)));
                total += kv.Value.Length / Clumps.Floats;
            }
            use.Sort((p, q) => p.d.CompareTo(q.d));
            if (buffer == null || buffer.count < total)
            {
                buffer?.Release();
                buffer = new GraphicsBuffer(GraphicsBuffer.Target.Structured, Math.Max(256, (int)(total * 1.3f) + 256), Stride) { name = "clumps" };
                props.SetBuffer("_Clumps", buffer);
            }
            var data = new float[total * 8];
            var o = WorldFrame.Origin;
            int q = 0;
            foreach (var (key, _) in use)
            {
                var d = blocks[key];
                for (int i = 0; i < d.Length; i += Clumps.Floats, q += 8)
                {
                    // three.js x, y, z -> Unity (pack x, z up, y north, less the origin)
                    data[q] = (float)(d[i] - o.x); data[q + 1] = (float)(d[i + 1] - o.z); data[q + 2] = (float)(-d[i + 2] - o.y); data[q + 3] = d[i + 3];
                    data[q + 4] = d[i + 4]; data[q + 5] = d[i + 5]; data[q + 6] = d[i + 6]; data[q + 7] = d[i + 7];
                }
            }
            buffer.SetData(data);
            count = total;
        }

        /// <summary>BUG-130: the setting draws no clumps; Update brings them back</summary>
        public void Off() { off = true; packedVersion = -1; }

        public void Draw(Camera cam)
        {
            if (off || count == 0 || albedo == null) return;
            var rp = new RenderParams(mat)
            {
                worldBounds = new Bounds(cam.transform.position, Vector3.one * 40000), matProps = props, camera = cam,
                shadowCastingMode = ShadowCastingMode.Off, receiveShadows = false,
            };
            Graphics.RenderPrimitives(rp, MeshTopology.Triangles, 6, count);
        }

        /// <summary>the clump albedo, normal and snow atlases, once baked (null before)</summary>
        public Texture Albedo => albedo;
        public Texture Normal => albedo != null ? normal : null;
        public Texture Snow => snow;

        public void Dispose()
        {
            // the worker reads the pack's cover and the height sets: let it finish the block it is on
            disposed = true;
            try { worker.Wait(); } catch (AggregateException e) { Debug.LogException(e); }
            albedoRead?.Dispose();
            snowRead?.Dispose();
            buffer?.Release(); buffer = null;
            if (normal != null) { normal.Release(); UnityEngine.Object.DestroyImmediate(normal); }
            if (albedo != null) UnityEngine.Object.DestroyImmediate(albedo);
            if (snow != null) UnityEngine.Object.DestroyImmediate(snow);
            UnityEngine.Object.DestroyImmediate(mat);
        }
    }
}
