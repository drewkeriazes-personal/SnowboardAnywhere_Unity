using System;
using UnityEngine;
using Tile = SnowboardAnywhere.Game.Props.GearRoomPaint.Tile;

namespace SnowboardAnywhere.Game.Props
{
    /// <summary>the goggles on the gear room's rail</summary>
    sealed partial class GearRoomShell
    {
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
            Vector3 Loop(float u) => at + V(-Mathf.Cos(u * Mathf.PI) * half * 1.02f, 0.225f
                * Mathf.Pow(Mathf.Max(0, Mathf.Sin(u * Mathf.PI)), 0.8f), 0.035f);
            _cloth.Patch(32, 1, (u, v) =>
            {
                u = Mathf.Clamp01(u);
                var along = (Loop(Mathf.Min(1, u + 0.01f)) - Loop(Mathf.Max(0, u - 0.01f))).normalized;
                return Loop(u) + Vector3.Cross(along, Vector3.back) * ((v - 0.5f) * 0.03f);
            }, webbing);
        }
    }
}
