using System;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Game.World.Built;
using UnityEngine;
using Tile = SnowboardAnywhere.Game.Props.GearRoomPaint.Tile;

namespace SnowboardAnywhere.Game.Props
{
    /// <summary>What hangs round the gear room's rack: trail markers, a picture of the mountain, the waxing shelf and a string of
    /// bulbs.</summary>
    public sealed partial class GearRoomShell
    {
        /// <summary>
        /// the middle of the logs, the shelf and the picture over them, between the boards and the post, and the picture's own
        /// height and size (m)
        /// </summary>
        const float ShelfZ = -0.25f, ShelfY = 1.06f, PictureY = 1.92f, PictureWide = 0.69f, PictureTall = 0.46f;

        void BuildShelf()
        {
            float wall = HalfWidth - 0.05f;
            Slab(Own(Pine), V(wall - 0.12f, ShelfY, ShelfZ), V(0.24f, 0, 0), V(0, 0.035f, 0), V(0, 0, 0.77f), 0.006f);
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
            // the picture's frame
            var frame = Hewn.Times(0.8);
            foreach (int s in new[] { -1, 1 })
            {
                Slab(frame, V(wall - 0.018f, PictureY + s * (PictureTall / 2 + 0.018f), ShelfZ), V(0.045f, 0, 0), V(0, 0.045f, 0), V(0, 0,
                    PictureWide + 0.08f), 0.006f);
                Slab(frame, V(wall - 0.018f, PictureY, ShelfZ + s * (PictureWide / 2 + 0.018f)), V(0.045f, 0, 0),
                    V(0, PictureTall, 0), V(0, 0, 0.045f), 0.006f);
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
    }
}
