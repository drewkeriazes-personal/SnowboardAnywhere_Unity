using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json;

namespace SnowboardAnywhere.Pack
{
    /// <summary>FEAT-153: one cover level's entry in meta.cover.levels</summary>
    public sealed class CoverLevelMeta
    {
        [JsonProperty("name")] public string Name;
        [JsonProperty("file")] public string File;
        /// <summary>BUG-069: the greyscale stands image on the same grid (the near view's forest), or null</summary>
        [JsonProperty("stands")] public string Stands;
        /// <summary>FEAT-168: G of the stands image is the share under the drawn trees' crowns</summary>
        [JsonProperty("crowns")] public bool Crowns;
        [JsonProperty("res")] public double Res;
        [JsonProperty("minX")] public double MinX;
        [JsonProperty("minY")] public double MinY;
        [JsonProperty("w")] public int W;
        [JsonProperty("h")] public int H;
    }

    /// <summary>FEAT-153: meta.cover</summary>
    public sealed class CoverMeta
    {
        /// <summary>canopy height at G = 255 (m)</summary>
        [JsonProperty("heightMax")] public double HeightMax;
        /// <summary>a finer level fades in over this many metres inside its edges</summary>
        [JsonProperty("blend")] public double Blend;
        [JsonProperty("levels")] public CoverLevelMeta[] Levels = new CoverLevelMeta[0];
    }

    /// <summary>
    /// One forest cover level (TS game/src/pack/CoverSet.ts CoverLevel): an RGBA image over a rectangle (R forest share,
    /// G canopy height, B rock, A 255 - built-up; row 0 north). The CPU copy is the 2 x 2 box at half resolution that the
    /// chunk builder samples per vertex, beside one byte a cell of the trees (<see cref="Shares"/>). The full-resolution bytes are
    /// only for the renderer's textures: <see cref="CoverSet.ReleasePixels"/> lets them go once those are up.
    /// </summary>
    public sealed class CoverLevel
    {
        public readonly CoverLevelMeta Meta;
        /// <summary>minX, minY, maxX, maxY in pack metres</summary>
        public readonly double[] Rect;
        /// <summary>the level's RGBA bytes, and its stands image's (null without one); null until loaded and once let go</summary>
        public byte[] Pixels { get; private set; }
        public byte[] StandsPixels { get; private set; }
        /// <summary>whether the level knows the drawn trees: it says so, and its stands image is there to hold them</summary>
        public bool HasTrees { get; private set; }
        /// <summary>
        /// a byte per cell, row 0 north: the share under the drawn trees where <see cref="HasTrees"/>, else the forest's; null
        /// until loaded
        /// </summary>
        public byte[] Shares { get; private set; }
        byte[] cpu;
        int cw, ch;
        double cres;

        public CoverLevel(CoverLevelMeta meta)
        {
            Meta = meta;
            Rect = new[] { meta.MinX, meta.MinY, meta.MinX + meta.W * meta.Res, meta.MinY + meta.H * meta.Res };
        }

        public bool Loaded => System.Threading.Volatile.Read(ref cpu) != null; // acquire: pairs with the Volatile.Write in SetPixels

        /// <summary>read and decode the level (and its stands image) from the pack folder</summary>
        public void Load(string packDir)
        {
            byte[] D(string f)
            {
                byte[] px = Png.DecodeRgba(File.ReadAllBytes(Path.Combine(packDir, f)), out int w, out int h);
                if (w != Meta.W || h != Meta.H) throw new InvalidDataException($"cover {f} is {w} x {h}, meta says {Meta.W} x {Meta.H}");
                return px;
            }
            SetPixels(D(Meta.File), Meta.Stands == null ? null : D(Meta.Stands));
        }

        /// <summary>decoded RGBA bytes in (Png.DecodeRgba, any thread); builds the half-resolution copy</summary>
        public void SetPixels(byte[] rgba, byte[] standsRgba)
        {
            int w = Meta.W, cw = w >> 1, ch = Meta.H >> 1;
            var c = new byte[cw * ch * 4];
            for (int y = 0; y < ch; y++)
            {
                for (int x = 0; x < cw; x++)
                {
                    int a = ((2 * y) * w + 2 * x) * 4, b = a + w * 4, o = (y * cw + x) * 4;
                    for (int k = 0; k < 4; k++) c[o + k] = (byte)((rgba[a + k] + rgba[a + 4 + k] + rgba[b + k] + rgba[b + 4 + k] + 2) >> 2);
                }
            }
            HasTrees = Meta.Crowns && standsRgba != null;
            byte[] from = HasTrees ? standsRgba : rgba, shares = new byte[w * Meta.H];
            for (int i = 0, o = HasTrees ? 1 : 0; i < shares.Length; i++, o += 4) shares[i] = from[o];
            Shares = shares;
            Pixels = rgba; StandsPixels = standsRgba;
            this.cw = cw; this.ch = ch; cres = Meta.Res * 2;
            System.Threading.Volatile.Write(ref cpu, c); // last, release: Loaded, Weight and Sample Volatile.Read it from other threads (chunk builds)
        }

        internal void DropPixels() => Pixels = StandsPixels = null;

        /// <summary>0 outside (or not loaded), ramping to 1 over <paramref name="blend"/> m inside the edges</summary>
        public double Weight(double x, double y, double blend)
        {
            var r = Rect;
            double d = Math.Min(Math.Min(x - r[0], r[2] - x), Math.Min(y - r[1], r[3] - y));
            if (d <= 0 || System.Threading.Volatile.Read(ref cpu) == null) return 0;
            if (d >= blend) return 1;
            double t = d / blend;
            return t * t * (3 - 2 * t);
        }

        /// <summary>bilinear RGBA 0..1 at (x, y) into o, o[3] as built-up (1 - A)</summary>
        public void Sample(double x, double y, double[] o)
        {
            var c = System.Threading.Volatile.Read(ref cpu); // acquire: cw, ch and cres below are the ones SetPixels wrote before cpu
            double fx = Math.Min(cw - 1, Math.Max(0, (x - Rect[0]) / cres - 0.5));
            double fy = Math.Min(ch - 1, Math.Max(0, (Rect[3] - y) / cres - 0.5));
            double x0d = Math.Floor(fx), y0d = Math.Floor(fy);
            int x0 = (int)x0d, y0 = (int)y0d;
            int x1 = Math.Min(cw - 1, x0 + 1), y1 = Math.Min(ch - 1, y0 + 1);
            double tx = fx - x0d, ty = fy - y0d;
            int i00 = (y0 * cw + x0) * 4, i10 = (y0 * cw + x1) * 4, i01 = (y1 * cw + x0) * 4, i11 = (y1 * cw + x1) * 4;
            for (int k = 0; k < 4; k++)
            {
                double top = c[i00 + k] + (c[i10 + k] - c[i00 + k]) * tx;
                double bot = c[i01 + k] + (c[i11 + k] - c[i01 + k]) * tx;
                o[k] = (top + (bot - top) * ty) / 255;
            }
            o[3] = 1 - o[3];
        }
    }

    /// <summary>
    /// FEAT-153: the pack's forest cover levels, coarsest first so finer ones blend over them (TS CoverSet). The GPU
    /// texture the TS builds from each level is the renderer's (U-42, U-46); this is the data and the CPU sample.
    /// </summary>
    public sealed class CoverSet
    {
        public readonly CoverMeta Meta;
        public readonly CoverLevel[] Levels;
        readonly string packDir;
        [System.ThreadStatic] static double[] tmp; // per-thread scratch: Sample is safe off the main thread, with no allocation per call

        public CoverSet(string packDir, CoverMeta meta)
        {
            this.packDir = packDir;
            Meta = meta;
            Levels = meta.Levels.Select(m => new CoverLevel(m)).OrderByDescending(l => l.Meta.Res).ToArray(); // stable, as JS sort
        }

        readonly object _loading = new object();
        volatile int _holds;

        /// <summary>
        /// Every level in, on any thread: one that is in is not read again, unless its pixels are held and were let go. The
        /// terrain, the trees and the tree lines all ask at load, and wait here for one decode.
        /// </summary>
        public void LoadAll()
        {
            lock (_loading)
                foreach (var l in Levels)
                    if (!l.Loaded || _holds > 0 && l.Pixels == null) l.Load(packDir);
        }

        /// <summary>main thread, before <see cref="LoadAll"/>: a texture is to be made from the levels' pixels</summary>
        public void HoldPixels() => _holds++;

        /// <summary>main thread: a holder has its texture (or is gone); with the last one the pixels go</summary>
        public void ReleasePixels()
        {
            if (--_holds > 0) return;
            foreach (var l in Levels) l.DropPixels();
        }

        /// <summary>
        /// Blended cover at (x, y): o = [forest 0..1, canopy height m, rock 0..1, built-up 0..1]. Returns how much of it is
        /// data (0: no level here, or none loaded; the caller mixes in its fallback by 1 - that).
        /// </summary>
        public double Sample(double x, double y, double[] o)
        {
            o[0] = o[1] = o[2] = o[3] = 0;
            double cov = 0;
            var s = tmp ??= new double[4];
            foreach (var l in Levels)
            {
                double w = l.Weight(x, y, Meta.Blend);
                if (w <= 0) continue;
                l.Sample(x, y, s);
                for (int k = 0; k < 4; k++) o[k] += (s[k] - o[k]) * w;
                cov += (1 - cov) * w;
            }
            if (cov > 0) for (int k = 0; k < 4; k++) o[k] /= cov;
            o[1] *= Meta.HeightMax;
            return cov;
        }
    }
}
