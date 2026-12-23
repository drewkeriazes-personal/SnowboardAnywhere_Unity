using System;
using UnityEngine;

namespace SnowboardAnywhere.Game.Props
{
    /// <summary>
    /// The gear room's one texture: strips of wood grain, one board each (walls, floor, timber), over a row of plain
    /// tiles (stone, iron, cloth, snow, fire). Painted from noise on the CPU, off the main thread; no picture ships.
    /// </summary>
    static class GearRoomPaint
    {
        public const int Size = 1024;
        const int StripH = 64, TileW = 128, TileRow = 14 * StripH;
        /// <summary>m of board one strip runs</summary>
        public const float StripLength = 3.2f;
        const int WallStrips = 8, FloorStrips = 4, TimberStrips = 2;
        /// <summary>kept clear at a strip's edges, so the mips do not bleed in the board beside it (px)</summary>
        const float Inset = 3;

        public enum Tile { Stone, Iron, Fire, Glow, Cream, Red, Rubber, Snow }

        /// <summary>a wall board's place in the texture, `length` m of it from `from` m along</summary>
        public static Rect Wall(int strip, float from, float length) => Strip(strip % WallStrips, from, length);
        public static Rect Floor(int strip, float from, float length) => Strip(WallStrips + strip % FloorStrips, from, length);
        public static Rect Timber(int strip, float from, float length) =>
            Strip(WallStrips + FloorStrips + strip % TimberStrips, from, length);

        // past the texture's end the board repeats: the texture wraps along its length
        static Rect Strip(int row, float from, float length) =>
            new Rect(from / StripLength, (row * StripH + Inset) / Size, length / StripLength, (StripH - 2 * Inset) / Size);

        /// <summary>a tile, or the share of it from (u, v) `w` by `h` (each 0..1), for a stone cut out of the slab</summary>
        public static Rect Of(Tile t, float u = 0, float v = 0, float w = 1, float h = 1)
        {
            float room = TileW - 2 * Inset;
            return new Rect(((int)t * TileW + Inset + u * room) / Size, (TileRow + Inset + v * room) / Size, w * room / Size,
                h * room / Size);
        }

        /// <summary>the middle of a tile, for a rod's one colour</summary>
        public static Vector2 Point(Tile t) => Of(t).center;

        /// <summary>the pixels, row 0 at the bottom as a Texture2D takes them</summary>
        public static Color32[] Pixels()
        {
            var px = new Color32[Size * Size];
            for (int row = 0; row < WallStrips + FloorStrips + TimberStrips; row++) Wood(px, row);
            foreach (Tile t in Enum.GetValues(typeof(Tile)))
                for (int y = 0; y < TileW; y++)
                    for (int x = 0; x < TileW; x++) px[(TileRow + y) * Size + (int)t * TileW + x] = TilePixel(t, x, y);
            return px;
        }

        /// <summary>one board: long streaks, growth rings bent round a knot or two, a tone of its own</summary>
        static void Wood(Color32[] px, int row)
        {
            bool wall = row < WallStrips, floor = !wall && row < WallStrips + FloorStrips;
            var (light, dark) = wall ? (new Vector3(178, 122, 70), new Vector3(104, 62, 32))
                : floor ? (new Vector3(134, 94, 60), new Vector3(74, 48, 30)) : (new Vector3(112, 76, 48), new Vector3(52, 33, 20));
            float tone = 0.86f + 0.24f * Hash(row, 7);
            // knots sit away from the ends, where the strip wraps
            var knots = new (float x, float y, float r)[wall ? 2 : 1];
            for (int k = 0; k < knots.Length; k++)
                knots[k] = (Size * (0.15f + 0.7f * Hash(row * 3 + k, 11)), StripH * (0.25f + 0.5f * Hash(row * 3 + k, 13)),
                    5 + 6 * Hash(row * 3 + k, 17));
            for (int y = 0; y < StripH; y++)
                for (int x = 0; x < Size; x++)
                {
                    float bend = 0, knot = 0;
                    foreach (var (kx, ky, r) in knots)
                    {
                        float dx = (x - kx) / 3.2f, dy = y - ky, d = (float)Math.Sqrt(dx * dx + dy * dy);
                        bend += Math.Sign(dy) * r * r / (r + d) * 0.5f;
                        knot = Math.Max(knot, 1 - d / r);
                    }
                    float v = y + bend + 5 * Noise(x / 128f, y / 40f, row, 8);
                    float ring = 0.5f + 0.5f * (float)Math.Sin(v * 0.55f + row * 2.1f);
                    float streak = Noise(x / 32f, y * 0.9f, row + 40, 32), fine = Noise(x / 8f, y * 1.7f, row + 80, 128);
                    var c = Vector3.Lerp(dark, light, 0.18f + 0.26f * ring + 0.36f * streak + 0.2f * fine) * tone;
                    if (knot > 0) c = Vector3.Lerp(c, dark * 0.8f, knot * 1.1f);
                    float edge = Math.Min(y, StripH - 1 - y) / 5f; // years of dirt along the joint
                    if (edge < 1) c *= 0.72f + 0.28f * edge;
                    px[(row * StripH + y) * Size + x] = Rgb(c);
                }
        }

        static Color32 TilePixel(Tile t, int x, int y)
        {
            float n = 0.6f * Noise(x / 16f, y / 16f, (int)t + 200, 8) + 0.4f * Noise(x / 4f, y / 4f, (int)t + 220, 32);
            float weave = 0.86f + 0.14f * ((x / 3 + y / 3) % 2);
            switch (t)
            {
                case Tile.Stone: return Rgb(Vector3.Lerp(new Vector3(70, 67, 64), new Vector3(140, 132, 122), n));
                case Tile.Iron: return Rgb(new Vector3(34, 34, 37) * (0.8f + 0.4f * n));
                case Tile.Fire:
                {
                    // hottest low in the middle, licking up in tongues
                    float u = x / (TileW - 1f), v = y / (TileW - 1f), tongue = Noise(x / 14f, y / 34f, 300, 9);
                    float heat = Mathf.Clamp01((1.25f - v * 1.35f) * (0.55f + 0.9f * tongue) - Math.Abs(u - 0.5f) * 0.9f);
                    return Rgb(new Vector3(255 * heat * 2.6f, 215 * (heat * 1.7f - 0.25f), 120 * (heat * 1.6f - 0.75f)));
                }
                case Tile.Glow: return new Color32(255, 214, 150, 255);
                case Tile.Cream: return Rgb(new Vector3(214, 200, 172) * weave * (0.9f + 0.14f * n));
                case Tile.Red: return Rgb(new Vector3(142, 40, 34) * weave * (0.88f + 0.2f * n));
                case Tile.Rubber: return Rgb(new Vector3(40, 42, 48) * (0.85f + 0.3f * n));
                default: return Rgb(new Vector3(236, 241, 248) * (0.93f + 0.07f * n));
            }
        }

        static Color32 Rgb(Vector3 c) =>
            new Color32((byte)Mathf.Clamp(c.x, 0, 255), (byte)Mathf.Clamp(c.y, 0, 255), (byte)Mathf.Clamp(c.z, 0, 255), 255);

        /// <summary>smooth value noise 0..1; it repeats every `wrap` cells along x, so a strip's ends meet</summary>
        static float Noise(float x, float y, int seed, int wrap)
        {
            int xi = (int)Math.Floor(x), yi = (int)Math.Floor(y);
            float fx = x - xi, fy = y - yi;
            fx = fx * fx * (3 - 2 * fx); fy = fy * fy * (3 - 2 * fy);
            int a = xi % wrap + seed * 131, b = (xi + 1) % wrap + seed * 131;
            return Mathf.Lerp(Mathf.Lerp(Hash(a, yi), Hash(b, yi), fx), Mathf.Lerp(Hash(a, yi + 1), Hash(b, yi + 1), fx), fy);
        }

        /// <summary>a fixed 0..1 for a pair of integers, so the room is the same every time</summary>
        public static float Hash(int a, int b)
        {
            unchecked
            {
                uint h = (uint)a * 374761393u + (uint)b * 668265263u;
                h = (h ^ (h >> 13)) * 1274126177u;
                return ((h ^ (h >> 16)) & 0xffffff) / (float)0x1000000;
            }
        }
    }
}
