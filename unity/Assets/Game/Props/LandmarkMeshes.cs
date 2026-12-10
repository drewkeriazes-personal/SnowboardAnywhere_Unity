using System;
using System.Collections.Generic;
using System.Linq;
using SnowboardAnywhere.Sim;
using UnityEngine;

namespace SnowboardAnywhere.Game.Props
{
    /// <summary>U-55: the gateway's textures and snow meshes, ported from TS world/Landmarks.ts (three's frame, see <see cref="Geo"/>)</summary>
    public static class LandmarkMeshes
    {
        static readonly string[] SERIF = { "Rockwell", "Roboto Slab", "Georgia", "Times New Roman" };
        /// <summary>faces with lining figures for the height (Georgia's old-style 250 drops below the line)</summary>
        static readonly string[] FIGURES = { "Rockwell", "Roboto Slab", "Times New Roman" };

        /// <summary>
        /// Board lettering: white on black, no border. Our own mark at the left (a white diamond with a mountain cut out, not
        /// a resort logo), the name in small caps (each word's first letter taller), the small right-aligned block at the right.
        /// </summary>
        public static Texture2D BoardTexture(string text, string[] sub, float aspect)
        {
            const int H = 192;
            int W = (int)DetMath.round(H * aspect);
            var g = new Canvas2D(W, H);
            Color32 ink = Canvas2D.Hex("#f2f0ea"), black = Canvas2D.Hex("#121418");
            g.FillRect(0, 0, W, H, black);
            float m = H * 0.5f, r = H * 0.42f, mx = H * 0.08f + r;
            g.FillPath(ink, new Vector2(mx, m - r), new Vector2(mx + r, m), new Vector2(mx, m + r), new Vector2(mx - r, m));
            g.FillPath(black, new Vector2(mx - 0.78f * r, m + 0.3f * r), new Vector2(mx - 0.18f * r, m - 0.42f * r), new Vector2(mx + 0.12f * r, m - 0.06f * r),
                new Vector2(mx + 0.36f * r, m - 0.3f * r), new Vector2(mx + 0.84f * r, m + 0.3f * r));
            float right = W - H * 0.1f;
            if (sub != null && sub.Length >= 2)
            {
                var ff = Canvas2D.Family(FIGURES);
                int size = Canvas2D.CapSize(ff, H * 0.2f, FontStyle.Bold);
                g.Text(ff, size, FontStyle.Bold, sub[0], right, H * 0.43f, ink, "right");
                g.Text(ff, size, FontStyle.Bold, sub[1], right, H * 0.75f, ink, "right");
                right -= Math.Max(Canvas2D.Measure(ff, size, FontStyle.Bold, sub[0]), Canvas2D.Measure(ff, size, FontStyle.Bold, sub[1])) + H * 0.22f;
            }
            // the name in small caps, squeezed horizontally to fill the room between the mark and the block
            var f = Canvas2D.Family(SERIF);
            float big = H * 0.6f, small = big * 0.78f, baseY = H * 0.5f + big / 2;
            int bigSize = Canvas2D.CapSize(f, big, FontStyle.Bold), smallSize = Canvas2D.CapSize(f, small, FontStyle.Bold);
            var runs = new List<(string s, int size, float w)>();
            var words = text.Split(' ');
            for (int i = 0; i < words.Length; i++)
            {
                if (i > 0) runs.Add((" ", bigSize, Canvas2D.Measure(f, bigSize, FontStyle.Bold, " ")));
                if (words[i].Length == 0) continue;
                runs.Add((words[i].Substring(0, 1), bigSize, Canvas2D.Measure(f, bigSize, FontStyle.Bold, words[i].Substring(0, 1))));
                if (words[i].Length > 1) runs.Add((words[i].Substring(1), smallSize, Canvas2D.Measure(f, smallSize, FontStyle.Bold, words[i].Substring(1))));
            }
            float left = mx + r + H * 0.2f, room = right - left, tw = runs.Sum(q => q.w), sx = Math.Min(1.15f, room / tw), x = 0;
            foreach (var q in runs) { g.Text(f, q.size, FontStyle.Bold, q.s, left + x * sx, baseY, ink, "left", "alphabetic", sx); x += q.w; }
            return g.ToTexture("board lettering", 8);
        }

        /// <summary>weathered timber grain, streaks running along u (the length of a box built long in x)</summary>
        public static Texture2D GrainTexture()
        {
            const int W = 512, H = 64;
            long s = 7;
            double Rnd() { s = s * 16807 % 2147483647; return s / 2147483647.0; }
            var row = new double[H];
            for (int i = 0; i < H; i++) row[i] = Rnd();
            var px = new Color32[W * H];
            for (int y = 0; y < H; y++)
            {
                double ph = Rnd() * 6.28;
                for (int x = 0; x < W; x++)
                {
                    double yy = y + 2.5 * Math.Sin(x * 0.013 + ph * 0.3);
                    double streak = 0.5 + 0.5 * Math.Sin(yy * 1.7 + row[(int)Math.Floor(Math.Abs(yy)) % H] * 4);
                    double v = 0.8 + 0.16 * streak + 0.06 * (Rnd() - 0.5);
                    byte b = (byte)DetMath.round(255 * Math.Min(1, v));
                    px[(H - 1 - y) * W + x] = new Color32(b, b, b, 255); // canvas rows run down, texture rows up
                }
            }
            var t = new Texture2D(W, H, TextureFormat.RGBA32, true, false) { name = "timber grain", anisoLevel = 4, wrapMode = TextureWrapMode.Clamp };
            t.SetPixels32(px);
            t.Apply(true, true);
            return t;
        }

        /// <summary>a lumpy snow pile along the top of a box, x along the length, its base at y = 0; `profile` the thickness (0..1 of h) from t = 0 (left) to 1</summary>
        public static Geo SnowPile(float len, float depth, float h, float seed, Func<double, double> profile = null)
        {
            var g = Geo.Box(len, 1, depth, Math.Max(4, (int)DetMath.round(len * 6)), 1, 3);
            for (int i = 0; i < g.Count; i++)
            {
                var p = g.pos[i];
                double x = p.x, z = p.z, t = x / len + 0.5;
                double lump = 0.6 + 0.4 * Math.Sin(x * 4.1 + seed) * Math.Sin(x * 1.7 + seed * 2.3) + 0.15 * Math.Sin(x * 11 + seed * 5);
                double end = Math.Min(1, (len / 2.0 - Math.Abs(x)) / Math.Min(0.2, len / 4.0)); // rounds off the ends
                double top = h * Math.Max(0.15, profile == null ? 1 : profile(t)) * Math.Max(0.1, lump) * Math.Max(0.25, end);
                g.pos[i] = p.y > 0
                    ? new Vector3(p.x, (float)top, (float)(z * (Math.Abs(z) > depth * 0.3 ? 0.82 : 1))) // round the shoulders
                    : new Vector3(p.x, -0.02f, p.z);
            }
            return g.ComputeVertexNormals();
        }

        /// <summary>snow hanging over a vertical face, x along the length: the top edge at y = 0.04, the lumpy lower edge `drop` m down times `profile`</summary>
        public static Geo SnowDrape(float len, float drop, float thick, float seed, Func<double, double> profile)
        {
            var g = Geo.Box(len, 1, thick, Math.Max(4, (int)DetMath.round(len * 8)), 1, 1);
            for (int i = 0; i < g.Count; i++)
            {
                var p = g.pos[i];
                double x = p.x, t = x / len + 0.5;
                if (p.y > 0) { g.pos[i] = new Vector3(p.x, 0.04f, p.z); continue; }
                double lump = 0.75 + 0.25 * Math.Sin(x * 7.3 + seed) + 0.12 * Math.Sin(x * 19 + seed * 3);
                double end = Math.Min(1, (len / 2.0 - Math.Abs(x)) / 0.15);
                g.pos[i] = new Vector3(p.x, (float)(0.04 - drop * Math.Max(0.05, profile(t) * lump * end)), p.z);
            }
            return g.ComputeVertexNormals();
        }

        /// <summary>a lumpy snow bank round a post's base, centred on the ground: a drift, flattened toward its rim, longer uphill (+z)</summary>
        public static Geo SnowBank(float rx, float h, float seed)
        {
            var g = Geo.Sphere(1, 20, 10);
            for (int i = 0; i < g.Count; i++)
            {
                var p = g.pos[i];
                double x = p.x, y = p.y, z = p.z, a = Math.Atan2(z, x);
                double k = 1 + 0.18 * Math.Sin(a * 3 + seed) + 0.1 * Math.Sin(a * 7 + seed * 2);
                double up = y > 0 ? Math.Pow(y, 1.6) : y;
                g.pos[i] = new Vector3((float)(x * rx * k), (float)(up * h * (0.8 + 0.25 * k)), (float)(z * rx * (z > 0 ? 1.25 : 0.85) * k));
            }
            return g.ComputeVertexNormals();
        }
    }
}
