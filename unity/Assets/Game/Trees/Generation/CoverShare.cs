using System;
using SnowboardAnywhere.Pack;

namespace SnowboardAnywhere.Game.Trees
{
    /// <summary>
    /// U-46: the crown cover the far forest reads (TS world/trees/coverShare.ts and ClumpCanopy.shareAt): a cover level's
    /// forest share R through <see cref="ShareOf"/>, or inside the pack level with crowns its stands image's G (FEAT-168: where
    /// the drawn trees stand) through <see cref="ShareOfB"/>. The GPU side is Shaders/CoverShare.hlsl over TreeCover's textures.
    /// </summary>
    public static class CoverShare
    {
        public const double Lo = 0.02, Hi = 0.75, Max = 0.5, B = 0.6;

        /// <summary>crown cover 0..Max from a level's forest share R (0..1)</summary>
        public static double ShareOf(double r)
        {
            double t = Math.Max(0, Math.Min(1, (r - Lo) / (Hi - Lo)));
            return t * t * (3 - 2 * t) * Max;
        }

        /// <summary>crown cover from the pack level's drawn-tree share (0..1)</summary>
        public static double ShareOfB(double b) => Math.Min(Max, b * B);

        /// <summary>whether a level's GPU texture carries the drawn trees in B (TS CoverLevel.hasTrees)</summary>
        public static bool HasTrees(CoverLevel l) => l.Meta.Crowns && l.StandsPixels != null;

        /// <summary>crown cover at pack (x, y) from the finest loaded level there, read as the texel the shader reads (TS shareAt)</summary>
        public static double At(CoverSet cover, double x, double y)
        {
            if (cover == null) return 0;
            for (int i = cover.Levels.Length - 1; i >= 0; i--)
            {
                var l = cover.Levels[i];
                if (l.Pixels == null) continue;
                var r = l.Rect;
                double m = Math.Min(cover.Meta.Blend * 0.5, (r[2] - r[0]) * 0.05);
                if (x < r[0] + m || x > r[2] - m || y < r[1] + m || y > r[3] - m) continue;
                int w = l.Meta.W, h = l.Meta.H;
                double res = l.Meta.Res;
                int col = (int)Math.Min(w - 1, Math.Max(0, Math.Floor((x - r[0]) / res))), row = (int)Math.Min(h - 1, Math.Max(0, Math.Floor((r[3] - y) / res)));
                int o = (row * w + col) * 4;
                return HasTrees(l) ? ShareOfB(l.StandsPixels[o + 1] / 255.0) : ShareOf(l.Pixels[o] / 255.0);
            }
            return 0;
        }
    }
}
