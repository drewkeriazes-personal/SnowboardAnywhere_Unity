using System;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Game.World.Built;
using UnityEngine;
using Tile = SnowboardAnywhere.Game.Props.GearRoomPaint.Tile;

namespace SnowboardAnywhere.Game.Props
{
    /// <summary>What hangs round the gear room's rack: old skis, trail markers, a map, the waxing shelf and a string of bulbs.</summary>
    public sealed partial class GearRoomShell
    {
        /// <summary>the middle of the shelf over the logs, and the map above it (m)</summary>
        const float ShelfZ = -0.3f, ShelfY = 1.06f, MapY = 1.98f, MapWide = 0.74f, MapTall = 0.5f;

        void BuildShelf()
        {
            float wall = HalfWidth - 0.05f;
            Slab(Own(Pine), V(wall - 0.12f, ShelfY, ShelfZ), V(0.24f, 0, 0), V(0, 0.035f, 0), V(0, 0, 0.8f), 0.006f);
            foreach (float z in new[] { ShelfZ - 0.3f, ShelfZ + 0.3f })
            {
                Bar(Iron, V(wall, ShelfY - 0.02f, z), V(wall - 0.2f, ShelfY - 0.02f, z), 0.008f);
                Bar(Iron, V(wall, ShelfY - 0.18f, z), V(wall - 0.18f, ShelfY - 0.02f, z), 0.008f);
            }
            float top = ShelfY + 0.018f, near = wall - 0.13f;
            WaxIron(V(near, top, ShelfZ - 0.24f));
            // blocks of wax by temperature, then the brush
            var waxes = new[] { "#3f7fd0", "#d8433a", "#e9b93a" };
            for (int i = 0; i < waxes.Length; i++)
                Slab(Coat.Of(Surface.Rubber, waxes[i], true), V(near + 0.02f * (i % 2), top + 0.016f, ShelfZ - 0.04f + 0.085f * i),
                    V(0.1f, 0, 0),
                    V(0, 0.032f, 0), V(0, 0, 0.06f), 0.006f);
            Slab(Coat.Of(Surface.Timber, "#b0763f", true), V(near, top + 0.05f, ShelfZ + 0.29f), V(0.1f, 0, 0), V(0, 0.022f, 0), V(0, 0,
                0.14f), 0.006f);
            Slab(Coat.Of(Surface.Rubber, "#c9a86a", true), V(near, top + 0.02f, ShelfZ + 0.29f), V(0.085f, 0, 0), V(0, 0.04f, 0), V(0, 0,
                0.125f));
            Markers(wall);
            Skis(wall);
            // the map's frame
            var frame = Hewn.Times(0.8);
            foreach (int s in new[] { -1, 1 })
            {
                Slab(frame, V(wall - 0.018f, MapY + s * (MapTall / 2 + 0.018f), ShelfZ), V(0.045f, 0, 0), V(0, 0.045f, 0), V(0, 0,
                    MapWide + 0.08f), 0.006f);
                Slab(frame, V(wall - 0.018f, MapY, ShelfZ + s * (MapWide / 2 + 0.018f)), V(0.045f, 0, 0), V(0, MapTall, 0), V(0, 0,
                    0.045f), 0.006f);
            }
        }

        /// <summary>a waxing iron: a steel sole, a red body and a handle over it</summary>
        void WaxIron(Vector3 at)
        {
            Slab(Steel, at + V(0, 0.01f, 0), V(0.1f, 0, 0), V(0, 0.018f, 0), V(0, 0, 0.17f));
            var red = Coat.Of(Surface.Enamel, "#a8281f", true);
            Slab(red, at + V(0, 0.038f, 0), V(0.085f, 0, 0), V(0, 0.04f, 0), V(0, 0, 0.14f), 0.01f);
            foreach (float z in new[] { -0.05f, 0.05f }) Bar(Iron, at + V(0, 0.055f, z), at + V(0, 0.1f, z), 0.008f);
            Bar(Dark, at + V(0, 0.105f, -0.07f), at + V(0, 0.105f, 0.07f), 0.016f, 12);
        }

        /// <summary>the three marks every trail sign has, in enamel on white</summary>
        void Markers(float wall)
        {
            const float y = 1.44f, r = 0.085f;
            Coat white = Coat.Of(Surface.Enamel, "#ece8df", true), green = Coat.Of(Surface.Enamel, "#1f7a45", true),
                blue = Coat.Of(Surface.Enamel, "#1f55a8", true), black = Coat.Of(Surface.Enamel, "#131316", true);
            Vector3 At(int i) => V(wall - 0.01f, y, ShelfZ + 0.25f * (1 - i));
            void Round(Coat coat, float radius, float deep) => _built.Turned(At(0).ToFloat3(), Vector3.left.ToFloat3(),
                new (double, double)[] { (radius, 0), (radius, deep - 0.002), (radius - 0.002, deep), (0, deep) }, 32, coat);
            void Square(int i, Coat coat, float half, float deep, float turn)
            {
                var spin = Quaternion.Euler(turn, 0, 0);
                Slab(coat, At(i) - V(deep / 2, 0, 0), V(deep, 0, 0), spin * V(0, half * 2, 0), spin * V(0, 0, half * 2), 0.002f);
            }
            Round(white, r + 0.014f, 0.01f);
            Round(green, r, 0.014f);
            Square(1, white, 0.088f, 0.01f, 0);
            Square(1, blue, 0.075f, 0.014f, 0);
            Square(2, white, 0.084f, 0.01f, 45);
            Square(2, black, 0.07f, 0.014f, 45);
        }

        /// <summary>a pair of old wooden skis crossed over the rack, their tips turned up off the wall</summary>
        void Skis(float wall)
        {
            const float y = 2.2f, z = -1.65f, half = 0.84f, lean = 11;
            foreach (int s in new[] { -1, 1 })
            {
                var along = Quaternion.Euler(s * lean, 0, 0) * Vector3.forward;
                var up = Vector3.Cross(Vector3.left, along);
                Vector3 mid = V(wall - (s > 0 ? 0.018f : 0.036f), y, z), out1 = Vector3.left;
                var coat = Coat.Of(Surface.Timber, s > 0 ? "#a5622f" : "#8f4f27", true);
                Slab(coat, mid, along * half * 2, up * 0.078f, out1 * 0.014f);
                // the tip, in short lengths each further off the wall and narrower
                Vector3 at = mid + along * half;
                const int steps = 7;
                for (int i = 1; i <= steps; i++)
                {
                    var step = (along + out1 * (0.09f * i)).normalized * 0.03f;
                    float wide = 0.078f * Mathf.Sqrt(1 - Mathf.Pow((i - 0.5f) / steps, 3));
                    Slab(coat, at + step / 2, step * 1.25f, up * wide, Vector3.Cross(step.normalized, up) * 0.013f, 0.002f);
                    at += step;
                }
                Slab(Iron, mid + out1 * 0.016f, along * 0.12f, up * 0.086f, out1 * 0.018f);
            }
        }

        /// <summary>small bulbs on a slack wire along the eaves of both walls</summary>
        void BuildBulbs()
        {
            const float step = 0.42f, high = Eaves - 0.11f;
            foreach (int side in new[] { -1, 1 })
            {
                float x = side * (HalfWidth - 0.24f);
                Vector3 On(float z)
                {
                    float share = Mathf.Repeat((z - Front) / (2 * step), 1);
                    return V(x, high - 0.05f * 4 * share * (1 - share), z);
                }
                for (float z = Front + step; z < Back - 0.2f; z += step)
                {
                    for (int i = 0; i < 4; i++) Bar(Dark, On(z + step * i / 4), On(z + step * (i + 1) / 4), 0.003f, 5);
                    var at = On(z) - V(0, 0.045f, 0);
                    Bar(Dark, at + V(0, 0.014f, 0), at + V(0, 0.046f, 0), 0.009f, 8);
                    _lit.Patch(10, 6, (u, v) =>
                    {
                        float a = u * 2 * Mathf.PI, t = v * Mathf.PI, r = 0.016f * Mathf.Sin(t);
                        return at + V(r * Mathf.Cos(a), -0.02f * Mathf.Cos(t), r * Mathf.Sin(a));
                    }, GearRoomPaint.Point(Tile.Glow));
                }
            }
        }

        /// <summary>a trail map painted as the old ones are: a peak under a blue sky, its bowls shaded, runs down it in three
        /// colours</summary>
        static Texture2D TrailMap()
        {
            const int w = 592, h = 400;
            var c = new Canvas2D(w, h);
            for (int y = 0; y < h; y++) c.FillRect(0, y, w, 1, Color32.Lerp(Canvas2D.Hex("#4f93cf"), Canvas2D.Hex("#dcebf3"),
                y / (h * 0.6f)));
            Vector2 P(float x, float y) => new Vector2(x * w, y * h);
            void Peak(float x, float top, float half, string lit, string shade)
            {
                c.FillPath(Canvas2D.Hex(lit), P(x, top), P(x + half, 1), P(x - half, 1));
                c.FillPath(Canvas2D.Hex(shade), P(x, top), P(x + half, 1), P(x + half * 0.25f, 1), P(x + half * 0.13f, top + 0.3f),
                    P(x - half * 0.06f, top + 0.16f));
            }
            Peak(0.14f, 0.34f, 0.4f, "#e6eff6", "#a9c3da");
            Peak(0.86f, 0.3f, 0.42f, "#e6eff6", "#a9c3da");
            Peak(0.5f, 0.12f, 0.62f, "#f8fbfd", "#bdd2e5");
            // trees thicken toward the foot, and leave the runs open
            for (int i = 0; i < 900; i++)
            {
                float y = 0.5f + 0.5f * Mathf.Sqrt(GearRoomPaint.Hash(i, 31)), x = GearRoomPaint.Hash(i, 37), s = 0.012f + 0.01f * y;
                if (Mathf.Abs(Mathf.Sin(x * 17 + y * 4)) < 0.34f) continue;
                c.FillPath(Canvas2D.Hex(i % 3 == 0 ? "#2f5a45" : "#3f6f55"), P(x, y - s * 2), P(x + s * 0.55f, y), P(x - s * 0.55f, y));
            }
            var runs = new[] { ("#1f8a4c", 0.44f, -0.34f), ("#1f5fb8", 0.47f, -0.14f), ("#17171a", 0.5f, 0.02f), ("#1f5fb8", 0.53f,
                0.18f), ("#1f8a4c", 0.56f, 0.36f) };
            foreach (var (colour, from, to) in runs)
            {
                Vector2 Run(float t) => P(from + to * t + 0.022f * Mathf.Sin(t * 13 + from * 40) * (0.3f + t), 0.24f + 0.68f * t);
                for (int i = 0; i < 40; i++)
                {
                    Vector2 a = Run(i / 40f), b = Run((i + 1) / 40f), n = new Vector2(a.y - b.y, b.x - a.x).normalized * 2.6f;
                    c.FillPath(Canvas2D.Hex(colour), a - n, b - n, b + n, a + n);
                }
            }
            c.FillRect(0, h * 0.925f, w, h * 0.075f, Canvas2D.Hex("#f3ecdb"));
            c.StrokeRect(5, 5, w - 10, h - 10, 4, Canvas2D.Hex("#f3ecdb"));
            return c.ToTexture("gear room map", 4);
        }
    }
}
