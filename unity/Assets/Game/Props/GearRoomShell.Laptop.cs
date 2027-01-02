using System;
using SnowboardAnywhere.Game.Local;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Game.World.Built;
using UnityEngine;
using Tile = SnowboardAnywhere.Game.Props.GearRoomPaint.Tile;

namespace SnowboardAnywhere.Game.Props
{
    /// <summary>
    /// The laptop the room's music is picked on, open on the bar beside the record player and wired to it: its screen to the man
    /// behind the bar, the back of its lid to the room. In its own space: x to his right, y up from the bar's top, z away from him.
    /// </summary>
    public sealed partial class GearRoomShell
    {
        /// <summary>its middle on the bar, and how far its screen is turned to where he stands (deg)</summary>
        const float LaptopX = -0.19f, LaptopZ = 0.424f, LaptopTurn = 10;
        /// <summary>its plan, the top of its keyboard's half, and its lid's height, thickness and lean back from upright (deg)</summary>
        const float LaptopWide = 0.31f, LaptopDeep = 0.218f, DeckTop = 0.012f, LidTall = 0.212f, LidThick = 0.006f, LidLean = 20;
        /// <summary>its lit picture</summary>
        const float PictureAcross = 0.284f, PictureUp = 0.176f;
        // painted, not metal: bare metal has nothing to mirror in here and goes black
        static readonly Coat Alloy = Coat.Of(Surface.Enamel, "#b3b7bd", true), Keycap = Coat.Of(Surface.Rubber, "#2c2e33", true),
            Well = Coat.Of(Surface.Rubber, "#0c0d0f", true), Bezel = Coat.Of(Surface.Enamel, "#08090b", true);

        static Vector3 LaptopWay(float x, float y, float z) => LocalSpot.Bar.Turn * Quaternion.Euler(0, -LaptopTurn, 0) * V(x, y, z);
        static Vector3 OnLaptop(float x, float y, float z) => LocalSpot.Bar.P(LaptopX, BarTop, LaptopZ) + LaptopWay(x, y, z);

        void OfLaptop(Coat coat, float x, float y, float z, float wide, float tall, float deep) =>
            Slab(coat, OnLaptop(x, y, z), LaptopWay(wide, 0, 0), V(0, tall, 0), LaptopWay(0, 0, deep), 0);

        void BuildLaptop()
        {
            const float foot = 0.002f, hingeY = DeckTop + 0.0005f, hingeZ = LaptopDeep / 2 - 0.002f;
            Vector3 right = LaptopWay(1, 0, 0), away = LaptopWay(0, 0, 1);
            foreach (int s in new[] { -1, 1 }) OfLaptop(Dark, 0, foot / 2, 0.085f * s, 0.25f, foot, 0.01f);
            RoundedPlate(Alloy, OnLaptop(0, foot, 0), right, away, Vector3.up, LaptopWide, LaptopDeep, DeckTop - foot);
            LaptopKeys();
            Bar(Dark, OnLaptop(-0.12f, hingeY, hingeZ), OnLaptop(0.12f, hingeY, hingeZ), 0.0045f);

            float lean = LidLean * Mathf.Deg2Rad;
            Vector3 rise = Vector3.up * Mathf.Cos(lean) + away * Mathf.Sin(lean), front = Vector3.up * Mathf.Sin(lean) - away
                * Mathf.Cos(lean), middle = OnLaptop(0, hingeY, hingeZ) + rise * (0.004f + LidTall / 2);
            RoundedPlate(Alloy, middle - front * LidThick, right, rise, front, LaptopWide, LidTall, LidThick);
            Slab(Bezel, middle + front * 0.0003f, right * (LaptopWide - 0.008f), rise * (LidTall - 0.008f), front * 0.0006f, 0);
            LaptopPicture(middle + rise * 0.004f, right, rise, front);
            LaptopCable();
        }

        /// <summary>
        /// a thin plate with round corners and its edges cut back, `wide` along `right` and `deep` along `far`: `foot` is the middle
        /// of its lower face and `up` the way out of its upper one (all unit)
        /// </summary>
        void RoundedPlate(Coat coat, Vector3 foot, Vector3 right, Vector3 far, Vector3 up, float wide, float deep, float thick)
        {
            const int steps = 3, n = 4 * (steps + 1);
            const float round = 0.011f, cut = 0.001f;
            var edge = new[] { (inset: cut, high: 0f), (inset: 0f, high: cut), (inset: 0f, high: thick - cut), (inset: cut, high: thick) };
            int Ring(int level, Func<int, Vector3> normal)
            {
                var (inset, high) = edge[level];
                var outline = BuiltMesh.Rounded(0, 0, wide - 2 * inset, deep - 2 * inset, round - inset, steps);
                int first = _built.Pos.Count;
                for (int i = 0; i < n; i++)
                {
                    var (x, y) = outline[i];
                    _built.Vert((foot + right * (float)x + far * (float)y + up * high).ToFloat3(), normal(i).ToFloat3(), x, y, coat);
                }
                return first;
            }
            Vector3 Out(int i)
            {
                float a = Mathf.PI / 2 * (i / (steps + 1) + i % (steps + 1) / (float)steps);
                return right * Mathf.Cos(a) + far * Mathf.Sin(a);
            }
            for (int level = 0; level < 3; level++)
            {
                var slope = up * (level - 1);
                int low = Ring(level, i => (Out(i) + slope).normalized), high = Ring(level + 1, i => (Out(i) + slope).normalized);
                for (int i = 0; i < n; i++)
                {
                    int next = (i + 1) % n;
                    _built.Face(low + i, low + next, high + next);
                    _built.Face(low + i, high + next, high + i);
                }
            }
            foreach (int level in new[] { 0, 3 })
            {
                var face = level == 0 ? -up : up;
                int rim = Ring(level, _ => face);
                for (int i = 1; i + 1 < n; i++) _built.Face(rim, rim + i, rim + i + 1);
            }
        }

        /// <summary>five rows of keys and a half row behind them in a dark well, and the pad before them</summary>
        void LaptopKeys()
        {
            const int across = 14;
            const float pitch = 0.0195f, row = 0.0186f, gap = 0.0026f, nearest = -0.0055f, tall = 0.0014f, y = DeckTop + 0.0011f;
            OfLaptop(Well, 0, DeckTop, 0.036f, across * pitch + 0.004f, 0.001f, 0.108f);
            for (int r = 0; r < 6; r++)
                for (int i = 0; i < across; i++)
                {
                    if (r == 0 && i > 3 && i < 9) continue; // the space bar's
                    bool half = r == 5;
                    OfLaptop(Keycap, (i - (across - 1) / 2f) * pitch, y, half ? 0.0828f : nearest + row * r, pitch - gap, tall,
                        half ? 0.008f : row - gap);
                }
            OfLaptop(Keycap, -0.5f * pitch, y, nearest, 5 * pitch - gap, tall, row - gap);
            OfLaptop(Alloy.Times(0.72f), 0, DeckTop, -0.063f, 0.116f, 0.0008f, 0.07f);
        }

        /// <summary>a made-up music player in blocks of light: the record's sleeve, its wave half played, and what is on next</summary>
        void LaptopPicture(Vector3 middle, Vector3 right, Vector3 rise, Vector3 front)
        {
            // each layer stands off the last, so that they do not fight; one texel a block, so no tile bleeds into another
            void Block(Tile tile, int layer, float x, float y, float wide, float tall) =>
                _lit.Sheet(middle + right * ((x - 0.5f) * PictureAcross) + rise * ((y - 0.5f) * PictureUp) + front * (0.0011f + 0.0005f
                    * layer), right * (wide * PictureAcross), rise * (tall * PictureUp), new Rect(GearRoomPaint.Point(tile), Vector2.zero));
            Block(Tile.Rubber, 0, 0, 0, 1, 1);
            Block(Tile.Red, 1, 0.05f, 0.56f, 0.22f, 0.36f);
            Block(Tile.Glow, 2, 0.11f, 0.655f, 0.10f, 0.165f);
            Block(Tile.Snow, 1, 0.32f, 0.84f, 0.34f, 0.05f);
            Block(Tile.Cream, 1, 0.32f, 0.765f, 0.21f, 0.03f);
            const int bars = 36;
            const float from = 0.32f, span = 0.63f, step = span / bars, line = 0.635f, played = 0.45f;
            for (int i = 0; i < bars; i++)
            {
                float swell = 0.55f + 0.45f * Mathf.Sin(i * 0.42f),
                    tall = 0.02f + 0.13f * swell * (0.4f + 0.6f * GearRoomPaint.Hash(i, 77));
                Block(i < played * bars ? Tile.Red : Tile.Cream, 1, from + step * i, line - tall / 2, step * 0.6f, tall);
            }
            Block(Tile.Snow, 2, from + span * played, line - 0.085f, 0.006f, 0.17f);
            for (int i = 0; i < 5; i++)
            {
                float y = 0.42f - 0.09f * i;
                bool on = i == 1;
                if (on) Block(Tile.Red, 1, 0.04f, y - 0.022f, 0.92f, 0.08f);
                Block(on ? Tile.Glow : Tile.Cream, 2, 0.06f, y, 0.022f, 0.036f);
                Block(on ? Tile.Snow : Tile.Cream, 2, 0.11f, y + 0.005f, 0.22f + 0.24f * GearRoomPaint.Hash(i, 78), 0.026f);
                Block(Tile.Cream, 2, 0.88f, y + 0.005f, 0.06f, 0.026f);
            }
        }

        /// <summary>a lead from its right side, along the bar and into the near side of the record player</summary>
        void LaptopCable()
        {
            const float radius = 0.0018f, lies = BarTop + radius, y = 0.007f, z = 0.055f, side = LaptopWide / 2;
            var bar = LocalSpot.Bar;
            Vector3 port = OnLaptop(side, y, z), jack = bar.P(0.06f, BarTop + 0.022f, 0.555f);
            Bar(Dark, port, OnLaptop(side + 0.011f, y, z), 0.0034f, 8);
            Bar(Dark, jack, jack - bar.D(0.012f, 0, 0), 0.0034f, 8);
            _built.Tube(BuiltMesh.Bent(new[]
            {
                OnLaptop(side + 0.010f, y, z).ToFloat3(), OnLaptop(side + 0.022f, y, z).ToFloat3(), bar.P(-0.008f, lies, 0.525f).ToFloat3(),
                bar.P(0.008f, lies, 0.585f).ToFloat3(), bar.P(0.036f, lies, 0.580f).ToFloat3(), (jack - bar.D(0.016f, 0, 0)).ToFloat3(),
                (jack - bar.D(0.011f, 0, 0)).ToFloat3(),
            }, 0.012, 3), radius, 6, Dark);
        }
    }
}
