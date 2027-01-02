using UnityEngine;

namespace SnowboardAnywhere.Game.Props
{
    /// <summary>
    /// What is on the gear room's television, in the few flat faces and coarse pixels of 1998: a snowboard race for two, and an
    /// adventure for one. All our own drawing: the hero in green is nobody's in particular.
    /// </summary>
    static class GamePictures
    {
        /// <summary>the picture, and each of what moves over it (px)</summary>
        public const int Wide = 320, Tall = 240, SpriteSize = 64;

        static Vector2 At(float x, float y) => new Vector2(x, y);

        static void Face(Canvas2D c, string colour, params Vector2[] p) => c.FillPath(Canvas2D.Hex(colour), p);

        static void Sky(Canvas2D c, params string[] bands)
        {
            for (int i = 0; i < bands.Length; i++) c.FillRect(0, 17 * i, Wide, 18, Canvas2D.Hex(bands[i]));
        }

        static void Words(Canvas2D c, string s, int size, float x, float y, string align, string colour = "#ffd23c")
        {
            var font = Canvas2D.Family("Bahnschrift", "Arial Narrow", "Arial");
            c.Text(font, size, FontStyle.Bold, s, x + 2, y + 2, Canvas2D.Hex("#12203a"), align);
            c.Text(font, size, FontStyle.Bold, s, x, y, Canvas2D.Hex(colour), align);
        }

        /// <summary>the way down the middle, in facets, wider toward you</summary>
        static void Way(Canvas2D c, float far, float near, params string[] facets)
        {
            for (int i = 0; i < 6; i++)
            {
                float a = i / 6f, b = (i + 1) / 6f, ya = 106 + 134 * a * a, yb = 106 + 134 * b * b;
                float wa = far + near * a * a, wb = far + near * b * b;
                Face(c, facets[i % facets.Length], At(160 - wa, ya), At(160 + wa, ya), At(160 + wb, yb), At(160 - wb, yb));
                Face(c, facets[(i + 1) % facets.Length], At(160 - wa, ya), At(160, ya), At(160 - wb, yb));
            }
        }

        // ---------------------------------------------------------------- the race

        public static Canvas2D Slope()
        {
            var c = new Canvas2D(Wide, Tall);
            Sky(c, "#2a5fb0", "#3d78c4", "#5a93d4", "#82b2e2", "#b4d3ee", "#dfe9f2");
            foreach (var (x, y, half) in new[] { (52f, 34f, 74f), (150f, 52f, 60f), (252f, 22f, 88f) })
            {
                Face(c, "#8fa8c8", At(x, y), At(x - half, 104), At(x + half, 104));
                Face(c, "#eef4fa", At(x, y), At(x - half, 104), At(x - half * 0.12f, 104));
                Face(c, "#5d7ba4", At(x + half * 0.3f, 62), At(x + half * 0.1f, 104), At(x + half * 0.62f, 104));
            }
            c.FillRect(0, 100, Wide, 8, Canvas2D.Hex("#2f4a4a"));
            for (int i = 0; i < 27; i++)
                Face(c, i % 2 == 0 ? "#274040" : "#355454", At(12 * i + 4, 90 + 3 * (i % 3)), At(12 * i - 4, 108), At(12 * i + 12, 108));
            c.FillRect(0, 106, Wide, Tall - 106, Canvas2D.Hex("#c9dcee"));
            Way(c, 12, 150, "#f4f8fc", "#e6eff8", "#fbfdff", "#dce8f4");
            Words(c, "0:42.18", 24, 12, 28, "left");
            Words(c, "1P 1ST", 22, Wide - 12, 26, "right", "#ff7a62");
            Words(c, "2P 2ND", 22, Wide - 12, 50, "right", "#7fc4ff");
            Words(c, "71 KM/H", 20, Wide - 12, Tall - 12, "right");
            return c;
        }

        /// <summary>a boarder from behind, the first player's in red and the second's in blue</summary>
        public static Canvas2D Boarder(bool first)
        {
            var c = new Canvas2D(SpriteSize, SpriteSize);
            string dark = first ? "#a82820" : "#1d4f94", mid = first ? "#c8342a" : "#2768b8", light = first ? "#e2503c" : "#3f86d8";
            Face(c, first ? "#1b2c58" : "#5a2468", At(6, 53), At(58, 57), At(60, 61), At(4, 58));
            Face(c, "#2b2f3c", At(22, 36), At(32, 36), At(28, 55), At(17, 54));
            Face(c, "#3a4050", At(32, 36), At(43, 36), At(49, 56), At(38, 56));
            Face(c, mid, At(21, 17), At(32, 15), At(33, 38), At(20, 38));
            Face(c, light, At(32, 15), At(44, 18), At(45, 38), At(33, 38));
            Face(c, dark, At(21, 18), At(25, 24), At(12, 34), At(8, 30));
            Face(c, light, At(44, 18), At(56, 28), At(53, 33), At(41, 25));
            Face(c, first ? "#f0c23a" : "#e8ecf2", At(26, 5), At(38, 5), At(40, 15), At(25, 15));
            return c;
        }

        public static Canvas2D Tree()
        {
            var c = new Canvas2D(SpriteSize, SpriteSize);
            c.FillRect(29, 52, 7, 12, Canvas2D.Hex("#4a3324"));
            for (int i = 0; i < 3; i++)
            {
                float top = 2 + 15 * i, low = top + 24, half = 12 + 6 * i;
                Face(c, "#1f5a48", At(32, top), At(32 - half, low), At(32 + half, low));
                Face(c, "#e8f1f8", At(32, top), At(32 - half * 0.75f, low - 6), At(32 - half * 0.1f, low - 9));
            }
            return c;
        }

        // ---------------------------------------------------------------- the adventure

        /// <summary>green hills at evening, a broken tower on one, a path to it, and his leaves of life and his coins over it</summary>
        public static Canvas2D Field()
        {
            var c = new Canvas2D(Wide, Tall);
            Sky(c, "#3b4f9a", "#5f67ae", "#9a7fb4", "#d79aa0", "#f2b98a", "#fbdca0");
            foreach (var (x, y, half) in new[] { (40f, 62f, 90f), (170f, 70f, 90f), (290f, 54f, 96f) })
            {
                Face(c, "#4f6f78", At(x, y), At(x - half, 106), At(x + half, 106));
                Face(c, "#688a88", At(x, y), At(x - half, 106), At(x - half * 0.2f, 106));
            }
            Face(c, "#5a5668", At(206, 40), At(216, 46), At(226, 38), At(229, 98), At(203, 98));
            Face(c, "#7c7688", At(206, 40), At(214, 45), At(213, 98), At(203, 98));
            c.FillRect(214, 60, 5, 10, Canvas2D.Hex("#ffd98a"));
            c.FillRect(0, 96, Wide, 12, Canvas2D.Hex("#3f7a3c"));
            c.FillRect(0, 106, Wide, Tall - 106, Canvas2D.Hex("#57993f"));
            for (int i = 0; i < 14; i++)
            {
                float y = 112 + 9 * i, x = (i * 97) % Wide;
                Face(c, i % 2 == 0 ? "#4c8a38" : "#66a94a", At(x, y), At(x + 60 + 5 * i, y + 5), At(x + 18, y + 13));
            }
            Way(c, 7, 74, "#d8b878", "#c9a768", "#e0c48a");
            for (int i = 0; i < 5; i++)
            {
                float x = 20 + 20 * i;
                string leaf = i < 4 ? "#ff6a4a" : "#5a3a3a";
                Face(c, "#2a1420", At(x, 8), At(x + 10, 20), At(x, 32), At(x - 10, 20));
                Face(c, leaf, At(x, 11), At(x + 7, 20), At(x, 29), At(x - 7, 20));
            }
            Words(c, "x 37", 22, Wide - 12, 28, "right");
            Face(c, "#ffd23c", At(254, 12), At(261, 20), At(254, 29), At(247, 20));
            return c;
        }

        /// <summary>him from behind: a green hood and tunic, a sword in his left hand and a round wooden shield on his right arm</summary>
        public static Canvas2D Hero()
        {
            var c = new Canvas2D(SpriteSize, SpriteSize);
            Face(c, "#6a4326", At(23, 50), At(31, 50), At(30, 63), At(21, 63));
            Face(c, "#7d5230", At(33, 50), At(41, 50), At(43, 62), At(35, 62));
            Face(c, "#2f7d3c", At(22, 24), At(32, 22), At(32, 53), At(17, 52));
            Face(c, "#419a4a", At(32, 22), At(42, 24), At(47, 52), At(32, 53));
            c.FillRect(19, 40, 26, 4, Canvas2D.Hex("#6a4326"));
            Face(c, "#e8b98e", At(14, 36), At(20, 34), At(19, 41), At(13, 42));
            Face(c, "#2f7d3c", At(23, 24), At(27, 30), At(19, 38), At(13, 35));
            Face(c, "#d8dde6", At(9, 8), At(13, 10), At(18, 36), At(14, 37));
            Face(c, "#f6f9fc", At(9, 8), At(11, 9), At(16, 36), At(14, 37));
            Face(c, "#c89a34", At(10, 36), At(21, 33), At(22, 36), At(11, 39));
            Face(c, "#8a5a30", At(44, 26), At(53, 28), At(57, 36), At(53, 45), At(44, 47), At(38, 42), At(36, 34));
            Face(c, "#a87440", At(44, 29), At(51, 31), At(54, 36), At(51, 42), At(44, 44), At(40, 40), At(39, 34));
            Face(c, "#d8dde6", At(44, 34), At(48, 36), At(45, 40), At(42, 37));
            Face(c, "#c98a3c", At(25, 12), At(39, 12), At(40, 23), At(24, 23));
            Face(c, "#2f7d3c", At(24, 14), At(32, 3), At(33, 22), At(24, 22));
            Face(c, "#419a4a", At(32, 3), At(40, 14), At(40, 22), At(33, 22));
            return c;
        }

        public static Canvas2D Bush()
        {
            var c = new Canvas2D(SpriteSize, SpriteSize);
            Face(c, "#2c6a34", At(6, 62), At(12, 38), At(28, 28), At(46, 32), At(58, 46), At(60, 62));
            Face(c, "#418a42", At(12, 54), At(16, 40), At(29, 31), At(38, 40), At(30, 56));
            foreach (var (x, y) in new[] { (22, 42), (40, 46), (48, 54), (30, 52) }) c.FillRect(x, y, 4, 4, Canvas2D.Hex("#e8503c"));
            return c;
        }
    }
}
