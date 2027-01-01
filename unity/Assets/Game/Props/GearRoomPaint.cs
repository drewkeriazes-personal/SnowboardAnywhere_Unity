using System;
using UnityEngine;

namespace SnowboardAnywhere.Game.Props
{
    /// <summary>
    /// The gear room's one painted texture: a row of plain tiles (cloth, snow, fire) for what the built surfaces do not
    /// have. Painted from noise on the CPU, off the main thread; no picture ships.
    /// </summary>
    static class GearRoomPaint
    {
        public const int Width = 1024, Height = 128;
        const int TileW = Height;
        /// <summary>kept clear at a tile's edges, so the mips do not bleed in the one beside it (px)</summary>
        const float Inset = 3;

        public enum Tile { Fire, Glow, Cream, Red, Rubber, Snow }

        /// <summary>a tile, or the share of it from (u, v) `w` by `h` (each 0..1)</summary>
        public static Rect Of(Tile t, float u = 0, float v = 0, float w = 1, float h = 1)
        {
            float room = TileW - 2 * Inset;
            return new Rect(((int)t * TileW + Inset + u * room) / Width, (Inset + v * room) / Height, w * room / Width, h * room / Height);
        }

        /// <summary>the middle of a tile, for a rod's one colour</summary>
        public static Vector2 Point(Tile t) => Of(t).center;

        /// <summary>the pixels, row 0 at the bottom as a Texture2D takes them</summary>
        public static Color32[] Pixels()
        {
            var px = new Color32[Width * Height];
            foreach (Tile t in Enum.GetValues(typeof(Tile)))
                for (int y = 0; y < TileW; y++)
                    for (int x = 0; x < TileW; x++) px[y * Width + (int)t * TileW + x] = TilePixel(t, x, y);
            return px;
        }

        static Color32 TilePixel(Tile t, int x, int y)
        {
            float n = 0.6f * Noise(x / 16f, y / 16f, (int)t + 200, 8) + 0.4f * Noise(x / 4f, y / 4f, (int)t + 220, 32);
            float weave = 0.86f + 0.14f * ((x / 3 + y / 3) % 2);
            switch (t)
            {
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
