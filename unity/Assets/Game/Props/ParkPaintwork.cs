using System;
using System.Collections.Generic;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;
using UnityEngine;

namespace SnowboardAnywhere.Game.Props
{
    /// <summary>
    /// Everything painted in the parks on one texture: the plain colours of posts, rope and flags; the size signs, each with
    /// the speed that clears its jump; the rail and box discs; and each park's name board. The signs follow the terrain park
    /// size sign (winsport.ca, "S-M-L-XL sign"): a black panel, "Freestyle Terrain" in white and an orange oval.
    /// </summary>
    sealed class ParkPaintwork
    {
        const int Width = 1024, Swatch = 32, SignW = 128, SignH = 192, HeadH = 128;
        /// <summary>the freestyle board is read close up at the entrance, so it is painted at twice a size sign's scale; the discs sit beside it</summary>
        const int BoardW = 2 * SignW, BoardH = 2 * SignH, DiscPx = 128;
        const string Orange = "#f58220", Black = "#141414", White = "#f4f4f2";

        /// <summary>the pole red is R8's and R9's; the pennant pink is P1391's; the rope a boundary rope's orange</summary>
        static readonly string[] Plain = { "#c5251f", "#ff5a14", "#f23a78", "#8a6a48", "#8a8d90", Orange, Black };
        public Rect Red => Flat(0);
        public Rect Rope => Flat(1);
        public Rect Pink => Flat(2);
        public Rect Timber => Flat(3);
        public Rect Grey => Flat(4);
        public Rect Pad => Flat(5);
        public Rect Dark => Flat(6);
        public readonly Rect Freestyle, RailDisc, BoxDisc;
        public readonly Material Material;

        readonly Canvas2D _c;
        readonly Font _font = Canvas2D.Family("Arial Black", "Helvetica Neue", "Arial"), _small = Canvas2D.Family("Arial", "Helvetica Neue");
        readonly Dictionary<string, Rect> _signs = new Dictionary<string, Rect>(), _names = new Dictionary<string, Rect>();

        public ParkPaintwork(IReadOnlyList<JumpShape> jumps, IReadOnlyList<ParkEdge> parks)
        {
            foreach (var j in jumps) _signs[SignKey(j)] = default;
            foreach (var p in parks) _names[NameKey(p)] = default;
            int perRow = Width / SignW, rows = (_signs.Count + perRow - 1) / perRow, top = Swatch + BoardH;
            _c = new Canvas2D(Width, Mathf.NextPowerOfTwo(top + rows * SignH + _names.Count * HeadH));
            for (int i = 0; i < Plain.Length; i++) _c.FillRect(i * Swatch, 0, Swatch, Swatch, Canvas2D.Hex(Plain[i]));
            int cell = 0;
            Rect Next() { int k = cell++; return new Rect(k % perRow * SignW, top + k / perRow * SignH, SignW, SignH); }
            Freestyle = PaintFreestyle(new Rect(0, Swatch, BoardW, BoardH));
            RailDisc = PaintDisc(new Rect(BoardW, Swatch, DiscPx, DiscPx), false);
            BoxDisc = PaintDisc(new Rect(BoardW, Swatch + DiscPx, DiscPx, DiscPx), true);
            foreach (var j in jumps)
                if (_signs[SignKey(j)] == default) _signs[SignKey(j)] = PaintSize(Next(), j);
            int y = top + rows * SignH;
            foreach (var p in parks)
                if (_names[NameKey(p)] == default) { _names[NameKey(p)] = PaintName(new Rect(0, y, Width, HeadH), p); y += HeadH; }
            var map = _c.ToTexture("park paintwork", 8);
            // a little of its own light, as SLOW signs have, so a face turned from the sun still reads
            Material = PropMaterial.Lit("park paintwork", "#ffffff", 0.65f, 0, map, "#2c2c2c", map);
        }

        public Rect Sign(JumpShape j) => _signs[SignKey(j)];
        public Rect Name(ParkEdge p) => _names[NameKey(p)];

        static string SignKey(JumpShape j) => j.Size + " " + Kmh(j) + " " + Mph(j);
        static string NameKey(ParkEdge p) => p.Name + " " + p.Size;
        static int Kmh(JumpShape j) => (int)Math.Round(j.ClearSpeed * 3.6);
        static int Mph(JumpShape j) => (int)Math.Round(j.ClearSpeed * 2.23694);

        /// <summary>a plain colour's place: a point inside its swatch, clear of its neighbours in the smaller mips</summary>
        Rect Flat(int i) => Uv(new Rect(i * Swatch + Swatch / 2f, Swatch / 2f, 0, 0));

        /// <summary>canvas pixels (from the top left) as the texture's own coordinates</summary>
        Rect Uv(Rect r) => new Rect(r.x / _c.W, 1 - (r.y + r.height) / _c.H, r.width / _c.W, r.height / _c.H);

        void Oval(float cx, float cy, float w, float h, string color)
        {
            const int Arc = 12;
            var p = new Vector2[2 * Arc + 2];
            float r = h / 2, half = Mathf.Max(0, w / 2 - r);
            for (int i = 0; i <= Arc; i++)
            {
                float a = Mathf.PI * (i / (float)Arc - 0.5f);
                p[i] = new Vector2(cx + half + r * Mathf.Cos(a), cy + r * Mathf.Sin(a));
                p[Arc + 1 + i] = new Vector2(cx - half - r * Mathf.Cos(a), cy - r * Mathf.Sin(a));
            }
            _c.FillPath(Canvas2D.Hex(color), p);
        }

        void Line(Font f, string s, float x, float y, float cap, float width, string color)
        {
            int size = Canvas2D.CapSize(f, cap, FontStyle.Bold);
            float w = Canvas2D.Measure(f, size, FontStyle.Bold, s);
            _c.Text(f, size, FontStyle.Bold, s, x, y, Canvas2D.Hex(color), "center", "middle", Mathf.Min(1, width / Mathf.Max(1, w)));
        }

        void Panel(Rect r)
        {
            _c.FillRect(r.x, r.y, r.width, r.height, Canvas2D.Hex(Black));
            _c.StrokeRect(r.x + 5, r.y + 5, r.width - 10, r.height - 10, 2, Canvas2D.Hex(White));
        }

        Rect PaintSize(Rect r, JumpShape j)
        {
            float x = r.center.x;
            Panel(r);
            Line(_font, "FREESTYLE", x, r.y + 20, 11, r.width - 24, White);
            Oval(x, r.y + 72, 104, 68, Orange);
            Line(_font, j.Size.ToString().Substring(0, 1), x, r.y + 73, 46, 60, Black);
            Line(_font, Kmh(j) + " km/h", x, r.y + 132, 20, r.width - 22, White);
            Line(_font, Mph(j) + " mph", x, r.y + 165, 20, r.width - 22, White);
            return Uv(r);
        }

        Rect PaintFreestyle(Rect r)
        {
            float x = r.center.x, w = r.width - 40;
            Panel(r);
            Line(_font, "FREESTYLE", x, r.y + 50, 28, w, White);
            Line(_font, "TERRAIN", x, r.y + 96, 28, w, White);
            Oval(x, r.y + 172, 196, 88, Orange);
            Line(_small, "TERRAIN PARK", x, r.y + 172, 20, 164, Black);
            _c.FillRect(r.x + 20, r.y + 234, r.width - 40, 58, Canvas2D.Hex("#c8202a"));
            Line(_font, "LOOK FIRST", x, r.y + 263, 24, w - 20, White);
            _c.FillRect(r.x + 20, r.y + 302, r.width - 40, 58, Canvas2D.Hex("#f4c21a"));
            Line(_font, "GIVE ROOM", x, r.y + 331, 24, w - 20, Black);
            return Uv(r);
        }

        /// <summary>a jib's disc: a thin bar for a rail, a broad one for a box, as they look from above on the run-up</summary>
        Rect PaintDisc(Rect r, bool box)
        {
            _c.FillRect(r.x, r.y, r.width, r.height, Canvas2D.Hex(Orange));
            Oval(r.center.x, r.center.y, 108, 108, White);
            float w = box ? 44 : 14;
            _c.FillRect(r.center.x - w / 2, r.y + 26, w, 76, Canvas2D.Hex(Black));
            return Uv(r);
        }

        Rect PaintName(Rect r, ParkEdge p)
        {
            Panel(r);
            bool sized = p.Size != ParkSize.Unknown;
            if (sized)
            {
                Oval(r.x + 100, r.center.y, 140, 84, Orange);
                Line(_font, p.Size.ToString().Substring(0, 1), r.x + 100, r.center.y + 1, 56, 80, Black);
            }
            float left = sized ? 190 : 30;
            Line(_font, p.Name.ToUpperInvariant(), r.x + (left + r.width - 30) / 2, r.center.y + 2, 54, r.width - 30 - left, White);
            return Uv(r);
        }
    }
}
