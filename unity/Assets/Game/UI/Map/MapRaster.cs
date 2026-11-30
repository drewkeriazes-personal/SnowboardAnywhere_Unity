using System;
using System.Collections.Generic;
using SnowboardAnywhere.Pack;
using UnityEngine;

namespace SnowboardAnywhere.Game.UI.Map
{
    /// <summary>
    /// FEAT-453 (U-70): the 2D map's base image, drawn once on the CPU as TS ResortMap draws its offscreen canvas: 1024 px
    /// on the long side, row 0 north; the hillshade from the mid set (light from the north-west, a snow tint warmer high
    /// up) once its tiles over the resort are in, else a flat #dfe7f2; then water, roads, buildings, runs by difficulty and
    /// the lifts (red, a dot at each end). Lines are antialiased with round caps; fills are not. FEAT-132 landmarks and the
    /// FEAT-059 debug under-stroke are not ported.
    /// </summary>
    public sealed class MapRaster
    {
        public readonly int width, height;
        /// <summary>metres per base pixel; the pack x of column 0 and the pack y of row 0</summary>
        public readonly double scale, minX, maxY;
        public readonly Texture2D texture;
        public bool shaded { get; private set; }

        readonly PackReader pack;
        readonly Color32[] px;
        readonly float[] cov;
        readonly List<int> touched = new List<int>();

        static readonly Dictionary<string, Color32> RunColors = new Dictionary<string, Color32>
        {
            { "novice", Hex(0x22c55e) }, { "easy", Hex(0x22c55e) }, { "intermediate", Hex(0x3b82f6) },
            { "advanced", Hex(0x111111) }, { "expert", Hex(0x111111) }, { "extreme", Hex(0xf97316) }, { "freeride", Hex(0xf97316) },
        };
        public static readonly Color32 LiftRed = Hex(0xd7263d);

        public MapRaster(PackReader pack)
        {
            this.pack = pack;
            var b = pack.Meta.Bounds;
            double w = b.MaxX - b.MinX, h = b.MaxY - b.MinY;
            scale = Math.Max(w, h) / 1024;
            minX = b.MinX; maxY = b.MaxY;
            width = (int)Math.Ceiling(w / scale); height = (int)Math.Ceiling(h / scale);
            px = new Color32[width * height];
            cov = new float[width * height];
            texture = new Texture2D(width, height, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, name = "resort map" };
            for (int i = 0; i < px.Length; i++) px[i] = Hex(0xdfe7f2);
            DrawFeatures();
        }

        public static Color32 Hex(int rgb, float a = 1) => new Color32((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, (byte)Math.Round(a * 255));

        public (double x, double y) ToPixel(double x, double y) => ((x - minX) / scale, (maxY - y) / scale);

        /// <summary>the hillshade from the mid set (or fine), when <paramref name="ready"/> says its tiles over the resort are in; true once drawn</summary>
        public bool TryShade(Func<HeightSet, bool> ready)
        {
            if (shaded) return true;
            var set = pack.Mid ?? pack.Fine;
            if (set == null || !ready(set)) return false;
            double res = scale, lx = -0.5, ly = 0.6, lz = 0.62, z0 = pack.Meta.ZMin, z1 = pack.Meta.ZMax;
            for (int j = 0; j < height; j++)
            {
                double y = maxY - (j + 0.5) * res;
                for (int i = 0; i < width; i++)
                {
                    double x = minX + (i + 0.5) * res;
                    double hl = set.Sample(x - res, y), hr = set.Sample(x + res, y), hd = set.Sample(x, y - res), hu = set.Sample(x, y + res), h = set.Sample(x, y);
                    double shade = 0.6;
                    if (!double.IsNaN(hl + hr + hd + hu))
                    {
                        double nx = -(hr - hl) / (2 * res), ny = -(hu - hd) / (2 * res);
                        shade = Math.Max(0, (nx * lx + ny * ly + lz) / Math.Sqrt(nx * nx + ny * ny + 1));
                    }
                    double t = double.IsNaN(h) ? 0.5 : Math.Min(1, Math.Max(0, (h - z0) / (z1 - z0)));
                    double v = 0.45 + 0.55 * shade;
                    px[j * width + i] = new Color32(B(255 * v * (0.86 + 0.1 * t)), B(255 * v * (0.9 + 0.06 * t)), B(255 * v), 255);
                }
            }
            DrawFeatures();
            shaded = true;
            return true;
        }

        static byte B(double v) => (byte)Math.Max(0, Math.Min(255, (int)v)); // Uint8ClampedArray rounds; within one step

        void DrawFeatures()
        {
            var f = pack.Features;
            foreach (var w in f.Water) Fill(w.Points, Hex(0x7fb3e6));
            foreach (var r in f.Roads) Stroke(r.Points, 1, new Color32(90, 90, 100, 140));
            foreach (var b in f.Buildings) Fill(b.Points, Hex(0x6b5e4f));
            foreach (var r in f.Runs)
            {
                var c = RunColors.TryGetValue(r.Difficulty ?? "intermediate", out var k) ? k : Hex(0x888888);
                Stroke(r.Points, r.Difficulty == "advanced" || r.Difficulty == "expert" ? 1.6 : 2.2, c);
            }
            foreach (var l in f.Lifts)
            {
                if (l.Stations == null || l.Stations.Length < 2) continue;
                Stroke(l.Stations, 1.8, LiftRed);
                foreach (var s in new[] { l.Stations[0], l.Stations[l.Stations.Length - 1] }) { var (x, y) = ToPixel(s[0], s[1]); Disc(x, y, 2.5, LiftRed); }
            }
            Upload();
        }

        void Upload()
        {
            // the texture's row 0 is its bottom (south)
            var flipped = new Color32[px.Length];
            for (int j = 0; j < height; j++) Array.Copy(px, j * width, flipped, (height - 1 - j) * width, width);
            texture.SetPixels32(flipped);
            texture.Apply();
        }

        // ---------------------------------------------------------------- the rasteriser
        /// <summary>a polyline of `w` px with round joins and caps (canvas stroke), blended once per path</summary>
        void Stroke(double[][] pts, double w, Color32 c)
        {
            if (pts == null || pts.Length < 2) return;
            double r = w / 2;
            for (int k = 1; k < pts.Length; k++)
            {
                var (ax, ay) = ToPixel(pts[k - 1][0], pts[k - 1][1]);
                var (bx, by) = ToPixel(pts[k][0], pts[k][1]);
                int x0 = Math.Max(0, (int)Math.Floor(Math.Min(ax, bx) - r - 1)), x1 = Math.Min(width - 1, (int)Math.Ceiling(Math.Max(ax, bx) + r + 1));
                int y0 = Math.Max(0, (int)Math.Floor(Math.Min(ay, by) - r - 1)), y1 = Math.Min(height - 1, (int)Math.Ceiling(Math.Max(ay, by) + r + 1));
                double dx = bx - ax, dy = by - ay, l2 = dx * dx + dy * dy;
                for (int y = y0; y <= y1; y++)
                    for (int x = x0; x <= x1; x++)
                    {
                        double qx = x + 0.5 - ax, qy = y + 0.5 - ay;
                        double t = l2 > 0 ? Math.Max(0, Math.Min(1, (qx * dx + qy * dy) / l2)) : 0;
                        double ex = qx - t * dx, ey = qy - t * dy;
                        Cover(y * width + x, (float)Math.Min(1, r + 0.5 - Math.Sqrt(ex * ex + ey * ey)));
                    }
            }
            Blend(c);
        }

        void Disc(double cx, double cy, double r, Color32 c)
        {
            for (int y = Math.Max(0, (int)(cy - r - 1)); y <= Math.Min(height - 1, (int)(cy + r + 1)); y++)
                for (int x = Math.Max(0, (int)(cx - r - 1)); x <= Math.Min(width - 1, (int)(cx + r + 1)); x++)
                {
                    double ex = x + 0.5 - cx, ey = y + 0.5 - cy;
                    Cover(y * width + x, (float)Math.Min(1, r + 0.5 - Math.Sqrt(ex * ex + ey * ey)));
                }
            Blend(c);
        }

        /// <summary>a polygon (even-odd, sampled at pixel centres)</summary>
        void Fill(double[][] pts, Color32 c)
        {
            if (pts == null || pts.Length < 3) return;
            var ys = new double[pts.Length]; var xs = new double[pts.Length];
            double top = double.MaxValue, bot = double.MinValue;
            for (int i = 0; i < pts.Length; i++) { (xs[i], ys[i]) = ToPixel(pts[i][0], pts[i][1]); top = Math.Min(top, ys[i]); bot = Math.Max(bot, ys[i]); }
            var cross = new List<double>();
            for (int y = Math.Max(0, (int)Math.Floor(top)); y <= Math.Min(height - 1, (int)Math.Ceiling(bot)); y++)
            {
                double sy = y + 0.5;
                cross.Clear();
                for (int i = 0, j = pts.Length - 1; i < pts.Length; j = i++)
                    if ((ys[i] > sy) != (ys[j] > sy)) cross.Add(xs[i] + (sy - ys[i]) / (ys[j] - ys[i]) * (xs[j] - xs[i]));
                cross.Sort();
                for (int k = 0; k + 1 < cross.Count; k += 2)
                    for (int x = Math.Max(0, (int)Math.Ceiling(cross[k] - 0.5)); x <= Math.Min(width - 1, (int)Math.Floor(cross[k + 1] - 0.5)); x++) Cover(y * width + x, 1);
            }
            Blend(c);
        }

        void Cover(int i, float a)
        {
            if (a <= 0) return;
            if (cov[i] == 0) touched.Add(i);
            if (a > cov[i]) cov[i] = a;
        }

        void Blend(Color32 c)
        {
            foreach (int i in touched)
            {
                float a = cov[i] * c.a / 255f;
                var d = px[i];
                px[i] = new Color32((byte)(d.r + (c.r - d.r) * a), (byte)(d.g + (c.g - d.g) * a), (byte)(d.b + (c.b - d.b) * a), 255);
                cov[i] = 0;
            }
            touched.Clear();
        }
    }
}
