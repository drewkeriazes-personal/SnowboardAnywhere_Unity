using System;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Game.World.Built;
using UnityEngine;
using Tile = SnowboardAnywhere.Game.Props.GearRoomPaint.Tile;

namespace SnowboardAnywhere.Game.Props
{
    /// <summary>
    /// The local's desk by the window, where the game is made: two screens, one on its main menu and one on the whole mountain,
    /// keys, a mouse, a coffee and his chair. In his own space (<see cref="LocalSpot"/>): x to his right, z ahead.
    /// </summary>
    public sealed partial class GearRoomShell
    {
        /// <summary>the desk's top and its near and far edges; build_local.py's hands lie on it (body_pose.desk)</summary>
        const float DeskTop = 0.735f, DeskNear = 0.27f, DeskFar = 0.97f, DeskHalf = 0.74f;
        const float ScreenWide = 0.6f, ScreenTall = ScreenWide * 9 / 16, ScreenY = 1.1f;

        /// <summary>the middle of a screen's glass, and the way out of it</summary>
        static (Vector3 at, Vector3 front) ScreenAt(bool menu)
        {
            var spot = Local.LocalSpot.Of(Local.LocalScene.Desk);
            // the far one stands between him and you, so that the mountain on it is seen from the room too
            return menu ? (spot.P(0.03f, ScreenY, 0.80f), spot.D(0, 0, -1)) : (spot.P(-0.58f, ScreenY, 0.74f),
                V(-0.36f, 0, -0.93f).normalized);
        }

        /// <summary>where the screens' light falls from</summary>
        public static Vector3 ScreenGlow => ScreenAt(true).at + ScreenAt(true).front * 0.12f;
        /// <summary>the middle of the screen with the mountain on it, and of the other</summary>
        public static Vector3 MountainScreen => ScreenAt(false).at;
        public static Vector3 MenuScreen => ScreenAt(true).at;

        void Own(Coat coat, float x, float y, float z, float wide, float tall, float deep, float bevel = 0.004f) =>
            Slab(coat, _spot.P(x, y, z), _spot.D(wide, 0, 0), V(0, tall, 0), _spot.D(0, 0, deep), bevel);

        void BuildDesk()
        {
            _spot = Local.LocalSpot.Of(Local.LocalScene.Desk);
            const float thick = 0.036f, mid = (DeskNear + DeskFar) / 2, deep = DeskFar - DeskNear;
            for (int i = 0; i < 4; i++)
                Own(Own(Pine).Times(0.8f), 0, DeskTop - thick / 2, DeskNear + deep * (i + 0.5f) / 4, 2 * DeskHalf, thick, deep / 4
                    - 0.002f, 0.005f);
            foreach (int sx in new[] { -1, 1 })
            {
                float x = sx * (DeskHalf - 0.08f);
                foreach (float z in new[] { DeskNear + 0.07f, DeskFar - 0.07f }) Own(Iron, x, (DeskTop - thick) / 2, z, 0.04f, DeskTop
                    - thick, 0.04f);
                Own(Iron, x, 0.02f, mid, 0.04f, 0.03f, deep - 0.1f);
                Own(Iron, x, DeskTop - thick - 0.018f, mid, 0.04f, 0.03f, deep - 0.1f);
            }
            Own(Iron, 0, DeskTop - thick - 0.018f, DeskFar - 0.07f, 2 * DeskHalf - 0.16f, 0.03f, 0.03f);
            foreach (bool menu in new[] { true, false }) Monitor(ScreenAt(menu).at, ScreenAt(menu).front);
            Keys();
            // the mouse on its mat, under his palm
            Own(Dark, 0.27f, DeskTop + 0.002f, 0.47f, 0.24f, 0.004f, 0.28f, 0);
            Dome(_spot.P(0.265f, DeskTop + 0.004f, 0.475f), 0.031f, 0.030f, 0.056f, GearRoomPaint.Point(Tile.Rubber));
            // a coffee gone cold, and a block of wax for a paperweight
            var cup = _spot.P(0.52f, DeskTop, 0.60f);
            _cloth.Rod(cup, cup + V(0, 0.092f, 0), 0.041f, 24, GearRoomPaint.Point(Tile.Cream));
            _cloth.Rod(cup + V(0, 0.07f, 0), cup + V(0, 0.078f, 0), 0.0395f, 24, GearRoomPaint.Point(Tile.Rubber), true);
            for (int i = 0; i < 8; i++)
            {
                Vector3 Ear(int k) => cup + V(0, 0.047f, 0) + _spot.D(0.038f + 0.026f * Mathf.Sin(Mathf.PI * k / 8), 0.028f
                    * Mathf.Cos(Mathf.PI * k / 8), 0);
                _cloth.Rod(Ear(i), Ear(i + 1), 0.005f, 8, GearRoomPaint.Point(Tile.Cream));
            }
            Own(Coat.Of(Surface.Rubber, "#3f7fd0", true), 0.60f, DeskTop + 0.016f, 0.42f, 0.1f, 0.032f, 0.06f, 0.006f);
            Chair();
        }

        void Monitor(Vector3 at, Vector3 front)
        {
            Vector3 right = Vector3.Cross(Vector3.up, front), up = Vector3.up;
            Coat shell = Coat.Of(Surface.Rubber, "#14161c", true), stand = Coat.Of(Surface.Rubber, "#3e434e", true);
            Slab(shell, at - front * 0.014f, right * (ScreenWide + 0.014f), up * (ScreenTall + 0.014f), front * 0.022f, 0.003f);
            Slab(shell, at - front * 0.035f - up * 0.02f, right * 0.26f, up * 0.2f, front * 0.026f, 0.008f);
            var foot = at - front * 0.075f;
            foot.y = DeskTop;
            Slab(stand, foot + up * 0.20f, right * 0.05f, up * 0.40f, front * 0.014f);
            Slab(stand, foot + up * 0.36f + front * 0.03f, right * 0.05f, up * 0.05f, front * 0.05f);
            Slab(stand, foot + up * 0.006f + front * 0.05f, right * 0.24f, up * 0.01f, front * 0.19f);
        }

        void Keys()
        {
            const float x = -0.06f, z = 0.535f, key = 0.019f;
            Own(Steel.Times(0.5f), x, DeskTop + 0.008f, z, 0.315f, 0.016f, 0.118f);
            var caps = Coat.Of(Surface.Rubber, "#3a3d42", true);
            var accent = Coat.Of(Surface.Rubber, "#d8a23a", true);
            for (int row = 0; row < 5; row++)
                for (int i = 0; i < 15; i++)
                {
                    if (row == 0 && i > 3 && i < 11) continue; // the space bar's
                    Own(row == 4 && i == 0 ? accent : caps, x + (i - 7) * (key + 0.0014f), DeskTop + 0.021f, z - 0.044f + 0.0215f * row,
                        key - 0.002f,
                        0.009f, key - 0.001f, 0.0015f);
                }
            Own(caps, x, DeskTop + 0.021f, z - 0.044f, 7 * key + 0.006f, 0.009f, key - 0.001f, 0.0015f);
        }

        /// <summary>half an ellipsoid on a flat foot</summary>
        void Dome(Vector3 foot, float wide, float tall, float deep, Vector2 uv) => _cloth.Patch(24, 8, (u, v) =>
        {
            float a = u * 2 * Mathf.PI, r = Mathf.Cos(v * Mathf.PI / 2);
            return foot + _spot.D(wide * r * Mathf.Cos(a), tall * Mathf.Sin(v * Mathf.PI / 2), deep * r * Mathf.Sin(a));
        }, uv);

        /// <summary>a turning chair: five feet, a post, a padded seat and a low curved back</summary>
        void Chair()
        {
            const float seat = 0.462f, back = -0.02f;
            Vector3 up = Vector3.up, hub = _spot.P(0, 0.09f, back);
            for (int i = 0; i < 5; i++)
            {
                var out_ = Quaternion.Euler(0, 72 * i + 20, 0) * _spot.D(0, 0, 1);
                Bar(Iron, hub, hub + out_ * 0.27f - up * 0.035f, 0.016f, 10);
                Bar(Dark, hub + out_ * 0.27f - up * 0.06f - Vector3.Cross(up, out_) * 0.014f, hub + out_ * 0.27f - up * 0.06f
                    + Vector3.Cross(up, out_) * 0.014f, 0.029f, 16);
            }
            Bar(Iron, hub - up * 0.02f, _spot.P(0, seat - 0.07f, back), 0.024f, 16);
            _built.Turned(_spot.P(0, seat - 0.075f, back).ToFloat3(), up.ToFloat3(), new (double, double)[]
                { (0, 0), (0.19, 0), (0.215, 0.015), (0.222, 0.04), (0.212, 0.064), (0.18, 0.075), (0, 0.072) }, 40,
                    Coat.Of(Surface.Rubber, "#4a2f20", true));
            Bar(Iron, _spot.P(0, seat - 0.05f, back - 0.18f), _spot.P(0, seat + 0.24f, back - 0.285f), 0.013f);
            var hide = Coat.Of(Surface.Rubber, "#4a2f20", true);
            for (int i = -3; i <= 3; i++)
            {
                float a = i * 9 * Mathf.Deg2Rad;
                Slab(hide, _spot.P(0.5f * Mathf.Sin(a), seat + 0.27f, back - 0.77f + 0.5f * Mathf.Cos(a) + 0.02f),
                    _spot.D(0.081f * Mathf.Cos(a), 0, -0.081f * Mathf.Sin(a)),
                    V(0, 0.15f, 0), _spot.D(0.036f * Mathf.Sin(a), 0, 0.036f * Mathf.Cos(a)), 0.006f);
            }
        }

        void PlaceScreens(Transform parent, Texture view, Texture mountain, string name)
        {
            void Glass(string what, bool menu, float out_, Material mat, float tall)
            {
                var (at, front) = ScreenAt(menu);
                var right = Vector3.Cross(Vector3.up, front);
                var sheet = new SolidMesh();
                sheet.Sheet(at + front * out_ + right * (ScreenWide / 2) - Vector3.up * (ScreenTall / 2), -right * ScreenWide, V(0,
                    ScreenTall, 0),
                    new Rect(0, (1 - tall) / 2, 1, tall));
                Part(parent, what, sheet, false, mat);
            }
            const float bright = 0.85f;
            Glass("menu screen", true, 0.0005f, PropMaterial.Lit("gear room menu screen", "#000000", 0.35f, 0, null, "#ffffff", view,
                bright), Crop(view));
            var words = PropMaterial.Banner("gear room menu words", Made(MenuWords(name)));
            words.SetColor("_EmissionColor", Color.white * bright);
            words.SetColor("_BaseColor", Color.black);
            Glass("menu words", true, 0.002f, words, 1);
            Glass("mountain screen", false, 0.0005f, PropMaterial.Lit("gear room mountain screen", "#000000", 0.35f, 0, null, "#ffffff",
                mountain, bright), Crop(mountain));
        }

        /// <summary>the share of a picture's height a 16 to 9 screen shows</summary>
        static float Crop(Texture t) => Math.Min(1, t.width * 9f / 16 / t.height);

        /// <summary>the main menu's words and cards, clear where its picture shows through</summary>
        static Texture2D MenuWords(string resort)
        {
            const int w = 1280, h = 720;
            var c = new Canvas2D(w, h);
            Font big = Canvas2D.Family("Barlow Condensed", "Bahnschrift", "Arial Narrow", "Arial"), small = Canvas2D.Family("Barlow",
                "Segoe UI", "Arial");
            Color32 accent = Canvas2D.Hex("#ffd166"), ink = Canvas2D.Hex("#161a24"), panel = Canvas2D.Hex("#141b2b"),
                dim = Canvas2D.Hex("#aab4c6");
            c.Text(big, 92, FontStyle.Bold, (resort ?? "").ToUpperInvariant(), 56, 138, Color.white);
            c.Text(small, 24, FontStyle.Bold, "SNOWBOARD ANYWHERE", 58, 54, accent);
            c.Text(small, 22, FontStyle.Bold, "GEAR     SETTINGS     CONTROLS", w - 56, 54, Color.white, "right");
            c.FillRect(56, 356, 300, 92, accent);
            c.Text(big, 50, FontStyle.Bold, "RIDE", 206, 402, ink, "center", "middle");
            var cards = new[] { ("FREE RIDE", "Ride anywhere on the mountain."), ("TIME TRIAL", "Race a real run against your best."),
                ("OUTRUN", "A snow monster chases you down.") };
            for (int i = 0; i < cards.Length; i++)
            {
                float x = 56 + 296 * i;
                c.FillRect(x, 540, 280, 124, panel);
                if (i == 0) c.StrokeRect(x + 2, 542, 276, 120, 4, accent);
                c.Text(big, 36, FontStyle.Bold, cards[i].Item1, x + 20, 590, Color.white);
                c.Text(small, 16, FontStyle.Normal, cards[i].Item2, x + 20, 626, dim);
            }
            return c.ToTexture("gear room menu words", 4);
        }
    }
}
