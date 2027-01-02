using System;
using System.Collections.Generic;
using SnowboardAnywhere.Pack;

namespace SnowboardAnywhere.Game.Trees
{
    /// <summary>
    /// The rules of the tree shade map (port of game/src/world/TreeShade.ts): which of its three nested squares round the
    /// camera to redraw, which tree cells each one draws, each tree's shadow inputs, and where the terrain hands over to it
    /// from the real shadow map. <see cref="TreeShade"/> draws what this decides. Pack metres (x east, y north, z up).
    /// </summary>
    public sealed class TreeShadeLayers
    {
        /// <summary>the layers' half-widths (m), finest first</summary>
        public static readonly double[] Halves = { 512, 1024, 2048 };
        /// <summary>a layer redraws once the camera is this share of its half-width from its centre</summary>
        public const double Recentre = 0.2;
        /// <summary>every layer redraws once the sun has turned this far (rad)</summary>
        public const double SunTurn = 0.25 * Math.PI / 180;
        /// <summary>no shadows to draw below this sine of the sun's elevation; the terrain skips the read too</summary>
        public const double SunMin = 0.02;
        /// <summary>m: a cell's trees can cast this far past its square (the longest shadow, 8 tree heights)</summary>
        public const double Reach = 400;
        /// <summary>m: the ground's slope under each tree comes from heights on this grid</summary>
        public const double SlopeStep = 20;
        /// <summary>floats per tree in <see cref="Instances"/>: (x, y, height, crown radius), (species, dz/dx, dz/dy, lone)</summary>
        public const int Floats = 8;
        /// <summary>m past the shadow distance the trees still cast into the shadow map, so a crown's shadow reaching in lands</summary>
        public const float CasterMargin = 20;
        /// <summary>m: with no real tree shadows the shade map starts here, full by <see cref="NoShadowsFull"/> (TS RideFrame)</summary>
        public const float NoShadowsFrom = 200, NoShadowsFull = 320;

        /// <summary>one nested square: its centre, half-width and texel (m)</summary>
        public sealed class Layer
        {
            public double Half { get; }
            public double Texel { get; }
            public double Cx { get; internal set; } = double.NaN;
            public double Cy { get; internal set; } = double.NaN;
            /// <summary>drawn at least once since the map was made or cleared: until then the terrain ignores it</summary>
            public bool Drawn { get; internal set; }
            public bool Dirty { get; internal set; } = true;

            internal Layer(double half, int size) { Half = half; Texel = 2 * half / size; }
        }

        readonly Dictionary<(int, int), (double minX, double minY, double maxX, double maxY)> _cells =
            new Dictionary<(int, int), (double, double, double, double)>();
        double _sunX = double.NaN, _sunY, _sunZ;

        public IReadOnlyList<Layer> Layers { get; }
        public int Size { get; }
        public int CellCount => _cells.Count;
        /// <summary>the last <see cref="Update"/> had nothing to redraw, and no cell has come or gone since: the map is settled
        /// (with the sun down, the finest layer)</summary>
        public bool Idle { get; private set; }

        /// <param name="size">px per side of each layer</param>
        public TreeShadeLayers(int size)
        {
            Size = size;
            var layers = new Layer[Halves.Length];
            for (int i = 0; i < layers.Length; i++) layers[i] = new Layer(Halves[i], size);
            Layers = layers;
        }

        /// <summary>
        /// A cell's trees under <paramref name="key"/>, in the square from (minX, minY) of side <paramref name="size"/>: a new
        /// cell, or a regenerated one replacing the old. A cell with no trees is not kept. The drawn layers its shadows reach go
        /// stale. False when nothing is kept.
        /// </summary>
        public bool Add((int, int) key, double minX, double minY, double size, int trees)
        {
            Remove(key);
            if (trees == 0) return false;
            var rect = (minX, minY, minX + size, minY + size);
            _cells[key] = rect;
            Touch(rect);
            return true;
        }

        /// <summary>the cell left: the drawn layers its shadows reached go stale. False when it was not kept.</summary>
        public bool Remove((int, int) key)
        {
            if (!_cells.TryGetValue(key, out var rect)) return false;
            _cells.Remove(key);
            Touch(rect);
            return true;
        }

        /// <summary>every cell gone and every layer off, as a new map (a pack switch)</summary>
        public void Clear()
        {
            _cells.Clear();
            _sunX = double.NaN;
            Idle = false;
            foreach (var l in Layers) { l.Cx = l.Cy = double.NaN; l.Drawn = false; l.Dirty = true; }
        }

        /// <summary>the target's contents are gone (a lost render texture): every layer redraws</summary>
        public void Invalidate()
        {
            Idle = false;
            foreach (var l in Layers) l.Dirty = true;
        }

        /// <summary>
        /// Per tick, with the camera (x, y) and the unit vector toward the sun: the layer to redraw now, finest first and at most
        /// one, centred on the texel grid round the camera and counted as drawn; -1 for none. With the sun down there are no
        /// shadows to draw and only the finest is kept up, for the sky the crowns hide.
        /// </summary>
        public int Update(double x, double y, double sunX, double sunY, double sunZ)
        {
            Idle = true;
            bool sun = sunZ >= SunMin;
            if (sun && (double.IsNaN(_sunX) || _sunX * sunX + _sunY * sunY + _sunZ * sunZ < Math.Cos(SunTurn)))
            {
                (_sunX, _sunY, _sunZ) = (sunX, sunY, sunZ);
                foreach (var l in Layers) l.Dirty = true;
            }
            int pick = -1;
            for (int i = 0; i < (sun ? Layers.Count : 1); i++)
            {
                var l = Layers[i];
                if (double.IsNaN(l.Cx) || Math.Max(Math.Abs(x - l.Cx), Math.Abs(y - l.Cy)) > l.Half * Recentre) l.Dirty = true;
                if (l.Dirty && pick < 0) pick = i;
            }
            if (pick < 0) return -1;
            Idle = false;
            var p = Layers[pick];
            // on the texel grid, so a redraw lands on the same texels and nothing swims; a tie rounds up, as JS Math.round
            p.Cx = Math.Floor(x / p.Texel + 0.5) * p.Texel;
            p.Cy = Math.Floor(y / p.Texel + 0.5) * p.Texel;
            p.Drawn = true;
            p.Dirty = false;
            return pick;
        }

        /// <summary>the sun the last redraw used (unit, toward the sun); NaN before it was first up</summary>
        public (double x, double y, double z) Sun => (_sunX, _sunY, _sunZ);

        /// <summary>the kept cells whose shadows can fall into layer <paramref name="layer"/> as it is centred now</summary>
        public IEnumerable<(int, int)> CellsIn(int layer)
        {
            var l = Layers[layer];
            foreach (var kv in _cells) if (Reaches(l, kv.Value)) yield return kv.Key;
        }

        void Touch((double minX, double minY, double maxX, double maxY) c)
        {
            Idle = false;
            foreach (var l in Layers) if (l.Drawn && !l.Dirty && Reaches(l, c)) l.Dirty = true;
        }

        static bool Reaches(Layer l, (double minX, double minY, double maxX, double maxY) c) =>
            c.maxX + Reach > l.Cx - l.Half && c.minX - Reach < l.Cx + l.Half
            && c.maxY + Reach > l.Cy - l.Half && c.minY - Reach < l.Cy + l.Half;

        /// <summary>
        /// m from the camera where the terrain's shade map fades in and is full. The trees cast into the real shadow map up to
        /// <paramref name="casterReach"/> (the renderer's cull; at most 0: no real tree shadows) and up to LOD1's edge
        /// <paramref name="b1"/> (fade half-width <paramref name="f1"/>); the map takes over where the first of those ends,
        /// over URP's own shadow fade share <paramref name="border"/>.
        /// </summary>
        public static (float from, float full) Gate(float casterReach, float b1, float f1, float border)
        {
            if (casterReach <= 0) return (NoShadowsFrom, NoShadowsFull);
            float shadowDistance = casterReach - CasterMargin;
            float full = Math.Min(b1 + f1, shadowDistance);
            float from = Math.Min(b1 - f1, shadowDistance * (1 - border));
            return (Math.Min(from, full - 1), full); // never an empty fade: smoothstep over equal edges divides by zero
        }

        /// <summary>
        /// Each tree's shadow inputs, <see cref="Floats"/> per tree: its records' x, y and height, its drawn crown radius and kit
        /// species, and the ground's slope under it from <paramref name="height"/> on a <see cref="SlopeStep"/> m grid over the
        /// cell and one row and column past it. Thread-safe as <paramref name="height"/> is.
        /// </summary>
        public static float[] Instances(TreeCell c, Func<double, double, double> height)
        {
            int n = c.Count, rf = PackReader.RecordFloats;
            var o = new float[n * Floats];
            if (n == 0) return o;
            int m = (int)Math.Ceiling(c.Size / SlopeStep) + 3;
            double x0 = c.MinX - SlopeStep, y0 = c.MinY - SlopeStep;
            // heights as float, as the TS grid holds them, so the slopes match
            var hs = new float[m * m];
            for (int j = 0; j < m; j++)
                for (int i = 0; i < m; i++) hs[j * m + i] = (float)height(x0 + i * SlopeStep, y0 + j * SlopeStep);
            for (int t = 0; t < n; t++)
            {
                double x = c.Records[t * rf], y = c.Records[t * rf + 1];
                double fx = Math.Min(m - 2.001, Math.Max(0, (x - x0) / SlopeStep));
                double fy = Math.Min(m - 2.001, Math.Max(0, (y - y0) / SlopeStep));
                int ix = (int)Math.Floor(fx), iy = (int)Math.Floor(fy), k = iy * m + ix;
                double tx = fx - ix, ty = fy - iy;
                double h00 = hs[k], h10 = hs[k + 1], h01 = hs[k + m], h11 = hs[k + m + 1];
                int b = t * Floats;
                o[b] = (float)x; o[b + 1] = (float)y; o[b + 2] = c.Records[t * rf + 3]; o[b + 3] = c.Crown[t];
                o[b + 4] = c.Species[t];
                o[b + 5] = (float)(((h10 - h00) * (1 - ty) + (h11 - h01) * ty) / SlopeStep);
                o[b + 6] = (float)(((h01 - h00) * (1 - tx) + (h11 - h10) * tx) / SlopeStep);
                o[b + 7] = c.Lone[t] ? 1 : 0;
            }
            return o;
        }

        /// <summary>how much of the direct sun a species' shadow takes: bare aspen, bare hardwood and snags let most through</summary>
        public static float Darkness(TreeForm form) => form switch
        {
            TreeForm.Aspen => 0.35f,
            TreeForm.Hardwood => 0.4f,
            TreeForm.Snag => 0.3f,
            TreeForm.Lodgepole => 0.85f,
            TreeForm.Limber => 0.8f,
            _ => 1f,
        };
    }
}
