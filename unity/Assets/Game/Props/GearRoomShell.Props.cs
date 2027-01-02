using System;
using UnityEngine;
using Tile = SnowboardAnywhere.Game.Props.GearRoomPaint.Tile;

namespace SnowboardAnywhere.Game.Props
{
    /// <summary>the gear room's two small things you look at: the yeti's beer and the goggles on the rail</summary>
    sealed partial class GearRoomShell
    {
        /// <summary>
        /// The yeti's glass stein, sized to him: a pale thick foot, facets of beer, a head of foam standing over the rim with a
        /// run down the side. Its middle is at the origin and its handle, which goes in his fist, on -x.
        /// </summary>
        void BuildMug()
        {
            const float foot = -0.19f, beer = -0.145f, rim = 0.15f, wide = 0.15f, grip = -0.245f;
            const int facets = 12;
            Vector2 glass = GearRoomPaint.Point(Tile.Cream), foam = GearRoomPaint.Point(Tile.Snow);
            Vector3 Ring(float turn, float y, float r) => V(Mathf.Cos(turn * 2 * Mathf.PI) * r, y, Mathf.Sin(turn * 2 * Mathf.PI) * r);
            _mug.Rod(V(0, beer, 0), V(0, foot, 0), wide + 0.008f, 24, glass, true);
            for (int i = 0; i < facets; i++)
            {
                float a = i / (float)facets, b = (i + 1) / (float)facets;
                _beer.Quad(Ring(a, beer, wide), Ring(a, rim, wide), Ring(b, rim, wide), Ring(b, beer, wide), new Rect(0, 0, 1, 1));
            }
            // up from under the rim, out over it and closed in lumps on top
            _mug.Patch(48, 14, (u, v) =>
            {
                float turn = u * 2 * Mathf.PI, lump = Mathf.Sin(turn * 5) * 0.5f + Mathf.Sin(turn * 3 + 1) * 0.5f;
                float run = 0.03f + 0.022f * lump + 0.10f * Mathf.Exp(-28 * (1 - Mathf.Cos(turn - 4.2f)));
                float round = Mathf.Max(0, v - 0.35f) / 0.65f * Mathf.PI / 2;
                float r = (wide + (0.016f + 0.005f * lump) * Mathf.Min(1, v * 8)) * Mathf.Cos(round);
                float y = v < 0.35f ? Mathf.Lerp(rim - run, rim + 0.035f, v / 0.35f) : rim + 0.035f + 0.06f * Mathf.Sin(round);
                return Ring(u, y + 0.006f * lump * Mathf.Sin(round * 2), r);
            }, foam);
            // the handle, a D of thick glass
            _mug.Rod(V(grip, -0.125f, 0), V(grip, 0.115f, 0), 0.022f, 12, glass, true);
            foreach (float y in new[] { -0.115f, 0.105f }) _mug.Rod(V(-wide + 0.01f, y, 0), V(grip, y, 0), 0.022f, 12, glass, true);
        }

        /// <summary>a pair of goggles hung by the strap over a hook above `at`, the middle of the lens</summary>
        void Goggles(Vector3 at)
        {
            const float half = 0.112f, tall = 0.056f;
            Vector2 frame = GearRoomPaint.Point(Tile.Rubber), webbing = GearRoomPaint.Point(Tile.Cream);
            // the lens's edge at `size` of it: a wide rounded shape, higher at the brow, cut up over the nose; wrapped round a face
            Vector3 Edge(float turn, float size, float back)
            {
                float a = turn * 2 * Mathf.PI, c = Mathf.Cos(a), s = Mathf.Sin(a);
                float round = Mathf.Pow(Mathf.Pow(Mathf.Abs(c), 3) + Mathf.Pow(Mathf.Abs(s), 3), -1 / 3f);
                float x = c * round * half, y = s * round * tall;
                if (s < 0) y += (0.036f * Mathf.Exp(-x * x / 0.0009f) + 0.012f * Mathf.Abs(x) / half) * -s;
                (x, y) = (x * size, y * size + 0.012f * (1 - size));
                return at + V(x, y, back + 3.6f * x * x + 1.5f * y * y - 0.03f);
            }
            _lens.Patch(56, 8, (u, v) => Edge(u, 1 - v, 0), Vector2.zero);
            // the frame: from the face forward, over a rounded lip and in to the lens
            _cloth.Patch(56, 8, (u, v) => Edge(u, 1.2f - 0.22f * v * v, 0.045f * (1 - v) * (1 - v) - 0.012f * Mathf.Sin(v * Mathf.PI)),
                frame);
            // the strap, up from each temple and over the hook
            Vector3 Loop(float u) => at + V(-Mathf.Cos(u * Mathf.PI) * half * 1.02f, 0.225f * Mathf.Pow(Mathf.Max(0, Mathf.Sin(u * Mathf.PI)), 0.8f), 0.035f);
            _cloth.Patch(32, 1, (u, v) =>
            {
                u = Mathf.Clamp01(u);
                var along = (Loop(Mathf.Min(1, u + 0.01f)) - Loop(Mathf.Max(0, u - 0.01f))).normalized;
                return Loop(u) + Vector3.Cross(along, Vector3.back) * ((v - 0.5f) * 0.03f);
            }, webbing);
        }
    }
}
