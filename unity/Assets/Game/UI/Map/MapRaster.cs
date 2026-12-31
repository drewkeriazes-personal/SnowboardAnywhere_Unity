using System;
using System.Collections.Generic;
using System.Linq;
using SnowboardAnywhere.Game.Props;
using SnowboardAnywhere.Pack;
using UnityEngine;

namespace SnowboardAnywhere.Game.UI.Map
{
    /// <summary>
    /// The 2D map's base image as a texture: <see cref="BaseMap"/> draws it on the CPU (row 0 north), and this uploads it
    /// south-up, once at start and again when the hillshade is in.
    /// </summary>
    public sealed class MapRaster
    {
        public readonly int width, height;
        /// <summary>metres per base pixel; the pack x of column 0 and the pack y of row 0</summary>
        public readonly double scale, minX, maxY;
        public readonly Texture2D texture;
        public readonly MapGrid grid;
        /// <summary>the pack's gateway landmarks: a diamond in the image, a name over it</summary>
        public readonly IReadOnlyList<Landmark> landmarks;
        public bool shaded => map == null;

        readonly PackReader pack;
        /// <summary>the image on the CPU, until its hillshade is drawn: nothing is drawn on it after that</summary>
        BaseMap map;

        /// <param name="mogulStrokes">the mogul runs under-stroked (<see cref="BaseMap"/>; -debug)</param>
        public MapRaster(PackReader pack, bool mogulStrokes = false)
        {
            this.pack = pack;
            landmarks = Landmarks.Parse(pack.Meta);
            map = new BaseMap(pack.Meta.Bounds, pack.Features, landmarks.Select(l => (l.x, l.y)).ToList(), mogulStrokes);
            grid = map.Grid;
            width = grid.Width; height = grid.Height; scale = grid.Scale; minX = grid.MinX; maxY = grid.MaxY;
            texture = new Texture2D(width, height, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, name = "resort map" };
            Upload();
        }

        public static Color32 Hex(int rgb, float a = 1) { var c = Rgba.Hex(rgb, a); return new Color32(c.R, c.G, c.B, c.A); }

        public (double x, double y) ToPixel(double x, double y) => grid.ToPixel(x, y);

        /// <summary>the hillshade from the mid set (or fine), when <paramref name="ready"/> says its tiles over the resort are in; true once drawn</summary>
        public bool TryShade(Func<HeightSet, bool> ready)
        {
            if (shaded) return true;
            if (!map.TryShade(pack.Mid ?? pack.Fine, pack.Meta.ZMin, pack.Meta.ZMax, ready)) return false;
            Upload();
            map = null;
            return true;
        }

        void Upload()
        {
            // the texture's row 0 is its bottom (south)
            var px = map.Canvas.Pixels;
            var flipped = new Color32[width * height];
            for (int j = 0; j < height; j++)
                for (int i = 0, src = j * width * 4, dst = (height - 1 - j) * width; i < width; i++, src += 4)
                    flipped[dst + i] = new Color32(px[src], px[src + 1], px[src + 2], px[src + 3]);
            texture.SetPixels32(flipped);
            texture.Apply();
        }
    }
}
