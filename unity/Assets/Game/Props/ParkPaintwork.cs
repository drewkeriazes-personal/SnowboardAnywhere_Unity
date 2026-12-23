using System.Collections.Generic;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;
using UnityEngine;

namespace SnowboardAnywhere.Game.Props
{
    /// <summary>
    /// Everything painted in the parks on one texture: the plain colours of posts, rope and flags; the jumps' signs, each with
    /// the speeds that land on it under its line's jumps in order, its own lit; the rail and box discs; and each park's name
    /// board. The signs follow the terrain park size sign (winsport.ca, "S-M-L-XL sign"): a black panel and an orange oval.
    /// </summary>
    sealed class ParkPaintwork
    {
        const int Width = 1024, Swatch = 32, SignW = 256, SignH = 192, HeadH = 128;
        /// <summary>the freestyle board, read close up at the entrance, with the discs beside it</summary>
        const int BoardW = 256, BoardH = 384, DiscPx = 128;
        const string Orange = "#f58220", Black = "#141414", White = "#f4f4f2";

        /// <summary>pole red, rope orange (a boundary rope's), pennant pink, timber, grey, padding, black</summary>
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
        readonly Font _font = Canvas2D.Family("Arial Black", "Helvetica Neue", "Arial");
        readonly Font _small = Canvas2D.Family("Arial", "Helvetica Neue");
        readonly Dictionary<string, Rect> _names = new Dictionary<string, Rect>();
        readonly Dictionary<ParkSign, Rect> _signs = new Dictionary<ParkSign, Rect>();

        /// <summary>the signs' speeds in km/h when `metric`, else mph; the places on the texture are the same in both</summary>
        public ParkPaintwork(IReadOnlyList<ParkSign> signs, IReadOnlyList<ParkEdge> parks, bool metric)
        {
            foreach (var p in parks) _names[NameKey(p)] = default;
            int perRow = Width / SignW, rows = (signs.Count + perRow - 1) / perRow, top = Swatch + BoardH;
            _c = new Canvas2D(Width, Mathf.NextPowerOfTwo(top + rows * SignH + _names.Count * HeadH));
            for (int i = 0; i < Plain.Length; i++) _c.FillRect(i * Swatch, 0, Swatch, Swatch, Canvas2D.Hex(Plain[i]));
            int cell = 0;
            Rect Next() { int k = cell++; return new Rect(k % perRow * SignW, top + k / perRow * SignH, SignW, SignH); }
            Freestyle = PaintFreestyle(new Rect(0, Swatch, BoardW, BoardH));
            RailDisc = PaintDisc(new Rect(BoardW, Swatch, DiscPx, DiscPx), false);
            BoxDisc = PaintDisc(new Rect(BoardW, Swatch + DiscPx, DiscPx, DiscPx), true);
            foreach (var s in signs) _signs[s] = PaintSign(Next(), s, metric);
            int y = top + rows * SignH;
            foreach (var p in parks)
                if (_names[NameKey(p)] == default) { _names[NameKey(p)] = PaintName(new Rect(0, y, Width, HeadH), p); y += HeadH; }
            var map = _c.ToTexture("park paintwork", 8);
            // a little of its own light, as SLOW signs have, so a face turned from the sun still reads
            Material = PropMaterial.Lit("park paintwork", "#ffffff", 0.65f, 0, map, "#2c2c2c", map);
        }

        /// <summary>show another paintwork's picture of the same signs and parks, as after a change of units</summary>
        public void Take(ParkPaintwork other)
        {
            PropMaterial.Destroy(Material.GetTexture("_BaseMap"));
            Material.CopyPropertiesFromMaterial(other.Material);
            PropMaterial.Destroy(other.Material);
        }

        public Rect Sign(ParkSign s) => _signs[s];
        public Rect Name(ParkEdge p) => _names[NameKey(p)];

        static string NameKey(ParkEdge p) => p.Name + " " + p.Size;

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

        /// <summary>the line's jumps across the top, this one lit, over the speeds that land: digits a third of the board high</summary>
        Rect PaintSign(Rect r, ParkSign s, bool metric)
        {
            Panel(r);
            int n = s.Line.Count;
            float step = Mathf.Min(58, (r.width - 40) / n), x = r.center.x - (n - 1) * step / 2, y = r.y + 40;
            for (int i = 0; i < n; i++)
            {
                bool own = i == s.At;
                Oval(x + i * step, y, own ? 60 : 42, own ? 44 : 30, own ? Orange : White);
                if (!own) Oval(x + i * step, y, 36, 24, Black);
                Line(_font, s.Line[i].Size.ToString().Substring(0, 1), x + i * step, y + 1, own ? 30 : 15, 40, own ? Black : White);
            }
            var (from, to) = s.Jump.Lands(metric);
            Line(_font, from == to ? from.ToString() : from + "-" + to, r.center.x, r.y + 106, 61, r.width - 24, White);
            Line(_font, metric ? "km/h" : "mph", r.center.x, r.y + 162, 18, r.width - 24, White);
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
