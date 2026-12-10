using System;
using System.Collections.Generic;

namespace SnowboardAnywhere.Game.Trees.Kit
{
    /// <summary>
    /// U-45: the few Canvas 2D calls TS world/trees/textures.ts draws its atlas with, on a grey canvas (every colour it uses
    /// is a grey): round-capped strokes batched per grey and width (one path each, so overlaps within a batch cover once),
    /// filled polygons (nonzero), ellipses and rects, source-over, antialiased, inside an optional clip rect. Pixels are y
    /// down with centres at +0.5, as a canvas. Plain C#, so the atlas draws on a worker thread.
    /// </summary>
    public sealed class GreyCanvas
    {
        public readonly int Size;
        /// <summary>premultiplied grey (0..255) and alpha (0..1) per pixel, row 0 at the top</summary>
        readonly float[] g, a;
        /// <summary>the batch's coverage (strokes take the max over a path's segments) and the pixels it touched</summary>
        readonly float[] cov;
        readonly List<int> touched = new List<int>();
        int cx0, cy0, cx1, cy1;

        public GreyCanvas(int size)
        {
            Size = size;
            g = new float[size * size]; a = new float[size * size]; cov = new float[size * size];
            Unclip();
        }

        /// <summary>clip to the pixel rect x0..x0+w, y0..y0+h (integers, as every clip in textures.ts)</summary>
        public void Clip(int x0, int y0, int w, int h)
        {
            cx0 = Math.Max(0, x0); cy0 = Math.Max(0, y0); cx1 = Math.Min(Size, x0 + w); cy1 = Math.Min(Size, y0 + h);
        }

        public void Unclip() { cx0 = cy0 = 0; cx1 = cy1 = Size; }

        void Mark(int i, float c)
        {
            if (c <= 0) return;
            if (cov[i] == 0) touched.Add(i);
            if (c > cov[i]) cov[i] = Math.Min(1, c);
        }

        void AddCov(int i, float c)
        {
            if (c <= 0) return;
            if (cov[i] == 0) touched.Add(i);
            cov[i] = Math.Min(1, cov[i] + c);
        }

        /// <summary>composite the batch's coverage in one grey, then clear it</summary>
        void Paint(double grey)
        {
            float gv = (float)grey;
            foreach (int i in touched)
            {
                float c = cov[i];
                g[i] = gv * c + g[i] * (1 - c); a[i] = c + a[i] * (1 - c);
                cov[i] = 0;
            }
            touched.Clear();
        }

        /// <summary>one stroke() of a path of separate segments (x0, y0, x1, y1 each) with round caps</summary>
        public void Stroke(List<double> segs, double grey, double width)
        {
            double hw = width / 2;
            for (int s = 0; s < segs.Count; s += 4)
            {
                double x0 = segs[s], y0 = segs[s + 1], x1 = segs[s + 2], y1 = segs[s + 3];
                int ix0 = Math.Max(cx0, (int)Math.Floor(Math.Min(x0, x1) - hw - 1)), ix1 = Math.Min(cx1 - 1, (int)Math.Ceiling(Math.Max(x0, x1) + hw + 1));
                int iy0 = Math.Max(cy0, (int)Math.Floor(Math.Min(y0, y1) - hw - 1)), iy1 = Math.Min(cy1 - 1, (int)Math.Ceiling(Math.Max(y0, y1) + hw + 1));
                double dx = x1 - x0, dy = y1 - y0, l2 = dx * dx + dy * dy;
                for (int y = iy0; y <= iy1; y++)
                    for (int x = ix0; x <= ix1; x++)
                    {
                        double px = x + 0.5 - x0, py = y + 0.5 - y0;
                        double t = l2 > 0 ? Math.Max(0, Math.Min(1, (px * dx + py * dy) / l2)) : 0;
                        double ex = px - dx * t, ey = py - dy * t;
                        Mark(y * Size + x, (float)(hw - Math.Sqrt(ex * ex + ey * ey) + 0.5));
                    }
            }
            Paint(grey);
        }

        /// <summary>fill a closed polygon (x, y pairs), nonzero winding: 4 sub-rows a pixel, exact coverage across</summary>
        public void Fill(List<double> pts, double grey)
        {
            int n = pts.Count / 2;
            if (n < 3) return;
            double minY = double.MaxValue, maxY = double.MinValue;
            for (int i = 0; i < n; i++) { minY = Math.Min(minY, pts[i * 2 + 1]); maxY = Math.Max(maxY, pts[i * 2 + 1]); }
            int y0 = Math.Max(cy0, (int)Math.Floor(minY)), y1 = Math.Min(cy1 - 1, (int)Math.Ceiling(maxY));
            var xs = new List<(double x, int w)>();
            for (int y = y0; y <= y1; y++)
                for (int sub = 0; sub < 4; sub++)
                {
                    double sy = y + (sub + 0.5) / 4;
                    xs.Clear();
                    for (int i = 0; i < n; i++)
                    {
                        int j = (i + 1) % n;
                        double ax = pts[i * 2], ay = pts[i * 2 + 1], bx = pts[j * 2], by = pts[j * 2 + 1];
                        if ((ay <= sy && by > sy) || (by <= sy && ay > sy)) xs.Add((ax + (sy - ay) / (by - ay) * (bx - ax), by > ay ? 1 : -1));
                    }
                    xs.Sort((p, q) => p.x.CompareTo(q.x));
                    int wind = 0;
                    for (int k = 0; k + 1 < xs.Count; k++)
                    {
                        wind += xs[k].w;
                        if (wind != 0) Span(y, xs[k].x, xs[k + 1].x);
                    }
                }
            Paint(grey);
        }

        void Span(int y, double xa, double xb)
        {
            xa = Math.Max(xa, cx0); xb = Math.Min(xb, cx1);
            if (xb <= xa) return;
            int i0 = (int)Math.Floor(xa), i1 = Math.Min(cx1 - 1, (int)Math.Floor(xb));
            for (int x = i0; x <= i1; x++)
                AddCov(y * Size + x, (float)((Math.Min(x + 1, xb) - Math.Max(x, xa)) / 4));
        }

        public void Ellipse(double x, double y, double rx, double ry, double grey)
        {
            const int N = 32;
            var p = new List<double>(N * 2);
            for (int i = 0; i < N; i++) { double t = i * Math.PI * 2 / N; p.Add(x + Math.Cos(t) * rx); p.Add(y + Math.Sin(t) * ry); }
            Fill(p, grey);
        }

        public void Rect(double x, double y, double w, double h, double grey) => Fill(new List<double> { x, y, x + w, y, x + w, y + h, x, y + h }, grey);

        /// <summary>the pixels as getImageData gives them: RGBA bytes, row 0 at the top, grey un-premultiplied</summary>
        public byte[] Read()
        {
            var o = new byte[Size * Size * 4];
            for (int i = 0; i < g.Length; i++)
            {
                byte v = a[i] > 0 ? (byte)Math.Min(255, Math.Round(g[i] / a[i])) : (byte)0;
                o[i * 4] = o[i * 4 + 1] = o[i * 4 + 2] = v;
                o[i * 4 + 3] = (byte)Math.Round(a[i] * 255);
            }
            return o;
        }
    }

    /// <summary>TS Strokes: lines batched by grey level and width (grey to steps of 8, width to quarters), flushed in the order the batches began</summary>
    public sealed class Strokes
    {
        readonly List<(int g, double w)> order = new List<(int, double)>();
        readonly Dictionary<(int, double), List<double>> paths = new Dictionary<(int, double), List<double>>();

        public void Line(double x0, double y0, double x1, double y1, double grey, double width)
        {
            var key = ((int)Math.Max(0, Math.Min(255, Sim.DetMath.round(grey / 8) * 8)), Math.Max(0.5, Sim.DetMath.round(width * 4) / 4));
            if (!paths.TryGetValue(key, out var p)) { paths[key] = p = new List<double>(); order.Add(key); }
            p.Add(x0); p.Add(y0); p.Add(x1); p.Add(y1);
        }

        public void Flush(GreyCanvas c)
        {
            foreach (var k in order) c.Stroke(paths[k], k.g, k.w);
            order.Clear(); paths.Clear();
        }
    }
}
