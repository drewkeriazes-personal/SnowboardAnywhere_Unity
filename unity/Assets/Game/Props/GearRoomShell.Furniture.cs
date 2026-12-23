using System;
using UnityEngine;
using Tile = SnowboardAnywhere.Game.Props.GearRoomPaint.Tile;

namespace SnowboardAnywhere.Game.Props
{
    /// <summary>The gear room's furniture and what hangs on its walls.</summary>
    public sealed partial class GearRoomShell
    {
        void BuildStove()
        {
            // `right` is the stove's own, seen from in front of it
            Vector3 f = FireFacing, right = V(-f.z, 0, f.x), up = Vector3.up, foot = Fire - f * 0.27f - V(0, Fire.y, 0);
            Rect iron = GearRoomPaint.Of(Tile.Iron);
            Vector2 black = GearRoomPaint.Point(Tile.Iron), white = GearRoomPaint.Point(Tile.Cream);
            void Slab(float along, float y, float outward, float w, float h, float d) =>
                Box(_iron, foot + right * along + up * y + f * outward, right * w, up * h, -f * d, iron);
            BuildStones();
            // a box on four legs, a lipped top, a barred door with the fire behind it
            Slab(0, 0.5f, 0, 0.62f, 0.6f, 0.5f);
            Slab(0, 0.825f, 0, 0.7f, 0.05f, 0.58f);
            Slab(0, 0.19f, 0, 0.66f, 0.04f, 0.54f);
            foreach (int sx in new[] { -1, 1 })
            {
                foreach (int sz in new[] { -1, 1 })
                    _iron.Rod(foot + right * 0.26f * sx + f * 0.2f * sz, foot + right * 0.24f * sx + f * 0.18f * sz + up * 0.2f,
                        0.022f, 8, black);
                Slab(0.2f * sx, 0.5f, 0.262f, 0.05f, 0.4f, 0.035f);
            }
            Slab(0, 0.7f, 0.262f, 0.45f, 0.05f, 0.035f);
            Slab(0, 0.3f, 0.262f, 0.45f, 0.05f, 0.035f);
            for (int i = -1; i <= 1; i++) Slab(0.095f * i, 0.5f, 0.268f, 0.012f, 0.36f, 0.012f);
            var handle = foot - right * 0.25f + f * 0.3f;
            _iron.Rod(handle + up * 0.44f, handle + up * 0.58f, 0.012f, 8, white, true);
            _lit.Sheet(foot - right * 0.18f + f * 0.2525f + up * 0.32f, right * 0.36f, up * 0.36f, GearRoomPaint.Of(Tile.Fire));
            // the flue up through the roof, with its collars
            var pipe = foot - f * 0.12f;
            _iron.Rod(pipe + up * 0.85f, pipe + up * 3.6f, 0.075f, 18, black);
            void Collar(float from, float to) => _iron.Rod(pipe + up * from, pipe + up * to, 0.088f, 18, black, true);
            Collar(0.87f, 0.92f);
            Collar(1.5f, 1.55f);
            Collar(2.65f, 2.6f); // closed on the side you see: from above below your eye, from below above it
            // a kettle keeping warm
            var pot = foot - right * 0.17f + f * 0.12f + up * 0.85f;
            _iron.Rod(pot, pot + up * 0.14f, 0.095f, 18, black, true);
            _iron.Rod(pot + up * 0.14f, pot + up * 0.17f, 0.05f, 14, black, true);
            _iron.Rod(pot - right * 0.08f + up * 0.06f, pot - right * 0.17f + up * 0.14f, 0.013f, 8, black, true);
            Vector3 Bail(int k) =>
                pot + right * (float)Math.Cos(Math.PI * k / 6) * 0.08f + up * (0.13f + 0.12f * (float)Math.Sin(Math.PI * k / 6));
            for (int i = 0; i < 6; i++) _iron.Rod(Bail(i), Bail(i + 1), 0.007f, 6, black);
        }

        /// <summary>a slate hearth under the stove and a stone wall behind it, each stone its own size and set</summary>
        void BuildStones()
        {
            for (int i = 0; i < 5; i++)
                for (int j = 0; j < 4; j++)
                {
                    Rect cut = GearRoomPaint.Of(Tile.Stone, Next(0, 0.6f), Next(0, 0.6f), 0.4f, 0.4f);
                    Box(_wood, V(1.75f + 0.39f * i, 0.02f, 0.8f + 0.588f * j), V(0.38f, 0, 0), V(0, 0, 0.575f),
                        V(0, -Next(0.05f, 0.062f), 0), cut);
                }
            for (float y = 0.05f; y < 2.1f; y += 0.17f)
                for (float z = 0.7f - Next(0, 0.15f); z < 2.85f;)
                {
                    float len = Next(0.2f, 0.44f), d = Next(0.05f, 0.09f);
                    Rect cut = GearRoomPaint.Of(Tile.Stone, Next(0, 0.5f), Next(0, 0.7f), 0.5f, 0.28f);
                    Box(_wood, V(HalfWidth - 0.05f - d / 2, y + 0.085f, z + len / 2), V(0, 0, -(len - 0.012f)), V(0, 0.158f, 0),
                        V(d, 0, 0), cut);
                    z += len;
                }
        }

        /// <summary>split logs stacked along the right wall, their cut ends toward the room</summary>
        void BuildLogs()
        {
            for (int row = 0; row < 5; row++)
                for (int i = 0; i < 7 - row % 2; i++)
                {
                    float z = -0.95f + 0.17f * i + 0.085f * (row % 2) + Next(-0.01f, 0.01f), y = 0.085f + 0.148f * row, len =
                        Next(0.36f, 0.44f);
                    Rect end = GearRoomPaint.Wall((int)Next(0, 8), Next(0, 2), 0.12f);
                    _wood.Disc(V(HalfWidth - 0.06f - len / 2, y, z), V(0, 0, -1), Vector3.up, V(len, 0, 0), Next(0.07f, 0.082f), 12, end,
                        GearRoomPaint.Timber(0, 0.5f, 0.1f).center);
                }
        }

        /// <summary>a big sawn stump by the fire, somebody's seat: a wooden mug of beer waits on it, foam and all</summary>
        void BuildSeat()
        {
            Vector3 foot = V(1.28f, 0, 2.3f), top = foot + V(0, 0.42f, 0), mug = top + V(-0.06f, 0, -0.08f);
            Vector2 bark = GearRoomPaint.Timber(0, 0.5f, 0.1f).center, stave = GearRoomPaint.Floor(1, 0.4f, 0.1f).center;
            _wood.Disc(foot + V(0, 0.21f, 0), Vector3.right, Vector3.forward, V(0, -0.42f, 0), 0.27f, 22,
                GearRoomPaint.Wall(3, 0.8f, 0.3f), bark);
            _wood.Rod(mug, mug + V(0, 0.15f, 0), 0.055f, 18, stave, true);
            foreach (float y in new[] { 0.025f, 0.115f }) _iron.Rod(mug + V(0, y, 0), mug + V(0, y + 0.012f, 0), 0.058f, 18,
                GearRoomPaint.Point(Tile.Iron));
            _wood.Rod(mug + V(0, 0.15f, 0), mug + V(0, 0.172f, 0), 0.05f, 16, GearRoomPaint.Point(Tile.Snow), true);
            Vector3 grip = mug + V(-0.095f, 0, 0);
            _wood.Rod(grip + V(0, 0.03f, 0), grip + V(0, 0.12f, 0), 0.011f, 8, stave, true);
            foreach (float y in new[] { 0.03f, 0.12f }) _wood.Rod(grip + V(0, y, 0), mug + V(-0.05f, y, 0), 0.011f, 8, stave);
        }

        /// <summary>the boot bench under the window, a blanket folded on it and a pair of boots before it</summary>
        void BuildBench()
        {
            const float top = 0.44f, z = Back - 0.36f;
            Rect seat = GearRoomPaint.Floor(2, 0.3f, 2.3f), leg = GearRoomPaint.Timber(0, 0.2f, 0.42f);
            for (int i = 0; i < 2; i++) Box(_wood, V(-0.8f, top, z - 0.1f + 0.2f * i), V(2.3f, 0, 0), V(0, 0.05f, 0), V(0, 0, 0.19f),
                seat);
            foreach (float x in new[] { -1.75f, 0.15f }) Box(_wood, V(x, top / 2, z), V(0.07f, 0, 0), V(0, top - 0.04f, 0),
                V(0, 0, 0.36f), leg);
            Boot(V(-1.42f, 0, z - 0.32f), 0.25f);
            Boot(V(-1.16f, 0, z - 0.3f), -0.12f);
            for (int i = 0; i < 3; i++)
            {
                Rect wool = GearRoomPaint.Of(i == 1 ? Tile.Cream : Tile.Red);
                Box(_wood, V(-1.55f, top + 0.045f + 0.036f * i, z), V(0.5f - 0.015f * i, 0, 0), V(0, 0.034f, 0),
                    V(0, 0, 0.33f - 0.01f * i), wool);
            }
        }

        /// <summary>a snowboard boot, its toe toward you, turned `yaw` (rad)</summary>
        void Boot(Vector3 at, float yaw)
        {
            Vector3 toe = V((float)Math.Sin(yaw), 0, -(float)Math.Cos(yaw)), right = V(-toe.z, 0, toe.x);
            void Block(float y, float along, float w, float h, float d, Tile t)
            {
                Rect uv = GearRoomPaint.Of(t);
                Box(_wood, at + V(0, y, 0) + toe * along, right * w, V(0, h, 0), -toe * d, uv);
            }
            Block(0.018f, 0, 0.115f, 0.036f, 0.31f, Tile.Iron);
            Block(0.075f, 0.03f, 0.105f, 0.08f, 0.24f, Tile.Rubber);
            Block(0.19f, -0.07f, 0.115f, 0.24f, 0.16f, Tile.Rubber);
            Block(0.315f, -0.075f, 0.125f, 0.03f, 0.175f, Tile.Cream);
            Block(0.13f, 0.04f, 0.108f, 0.03f, 0.13f, Tile.Cream);
        }

        /// <summary>the drying rail: gloves and a pair of goggles hung near the stove</summary>
        void BuildRail()
        {
            const float y = 1.92f, z = Back - 0.13f;
            Rect dark = GearRoomPaint.Of(Tile.Rubber), red = GearRoomPaint.Of(Tile.Red), cream = GearRoomPaint.Of(Tile.Cream);
            Rect rail = GearRoomPaint.Timber(1, 0.1f, 1.05f);
            void Block(float x, float up, float w, float h, float d, Rect uv) =>
                Box(_wood, V(x, y + up, z), V(w, 0, 0), V(0, h, 0), V(0, 0, d), uv);
            Box(_wood, V(1.88f, y, Back - 0.07f), V(1.05f, 0, 0), V(0, 0.1f, 0), V(0, 0, 0.03f), rail);
            for (int i = 0; i < 5; i++)
                _iron.Rod(V(1.46f + 0.21f * i, y, Back - 0.08f), V(1.46f + 0.21f * i, y + 0.025f, z - 0.02f), 0.01f, 8,
                    GearRoomPaint.Point(Tile.Iron), true);
            for (int i = 0; i < 2; i++)
            {
                float x = 1.46f + 0.21f * i;
                Block(x, -0.075f, 0.11f, 0.09f, 0.05f, red);
                Block(x, -0.175f, 0.1f, 0.12f, 0.045f, dark);
                for (int k = 0; k < 4; k++) Block(x - 0.037f + 0.0247f * k, -0.27f + 0.008f * Math.Abs(k - 1.5f), 0.021f, 0.085f,
                    0.03f, dark);
                Block(x + (i == 0 ? 0.062f : -0.062f), -0.2f, 0.028f, 0.08f, 0.03f, dark);
            }
            // the goggles on their strap
            foreach (int side in new[] { -1, 1 })
                Box(_wood, V(1.98f + side * 0.045f, y - 0.075f, z), V(0.02f, 0, 0), V(side * 0.075f, -0.16f, 0) * -1, V(0, 0, 0.012f),
                    cream);
            Block(1.98f, -0.2f, 0.2f, 0.095f, 0.05f, dark);
            _lit.Sheet(V(1.892f, y - 0.236f, z - 0.0265f), V(0.176f, 0, 0), V(0, 0.072f, 0),
                GearRoomPaint.Of(Tile.Fire, 0.3f, 0.35f, 0.4f, 0.2f));
        }

        /// <summary>an old rope-tow sheave hung over the window, a turn of rope still on it</summary>
        void BuildSheave()
        {
            Vector3 c = V(Window.x, 2.86f, Back - 0.14f);
            const float rim = 0.3f;
            const int n = 30;
            Vector2 iron = GearRoomPaint.Point(Tile.Iron), rope = GearRoomPaint.Point(Tile.Cream);
            Vector3 On(int i, float r, float z) => c + V(r * (float)Math.Cos(2 * Math.PI * i / n),
                r * (float)Math.Sin(2 * Math.PI * i / n), z);
            for (int i = 0; i < n; i++)
            {
                foreach (float z in new[] { -0.028f, 0.028f }) _iron.Rod(On(i, rim, z), On(i + 1, rim, z), 0.017f, 8, iron);
                _wood.Rod(On(i, rim - 0.012f, 0), On(i + 1, rim - 0.012f, 0), 0.016f, 8, rope);
            }
            for (int i = 0; i < 6; i++) _iron.Rod(c, On(i * n / 6, rim, 0), 0.014f, 8, iron);
            _iron.Rod(c + V(0, 0, 0.1f), c - V(0, 0, 0.06f), 0.05f, 16, iron, true);
        }

        void BuildLantern()
        {
            Vector2 iron = GearRoomPaint.Point(Tile.Iron);
            Vector3 c = Lantern;
            void Can(float from, float to, float radius) => _iron.Rod(c + V(0, from, 0), c + V(0, to, 0), radius, 16, iron, true);
            _lit.Rod(c - V(0, 0.07f, 0), c + V(0, 0.07f, 0), 0.045f, 14, GearRoomPaint.Point(Tile.Glow), true);
            Can(-0.075f, -0.13f, 0.075f); // closed below, where you see it from
            Can(0.075f, 0.11f, 0.07f);
            Can(0.11f, 0.15f, 0.035f);
            _iron.Rod(c + V(0, 0.15f, 0), V(c.x, Eaves + 0.02f, c.z), 0.006f, 6, iron);
            for (int i = 0; i < 4; i++)
            {
                double a = Math.PI * (0.25 + 0.5 * i);
                var wire = c + V(0.064f * (float)Math.Cos(a), 0, 0.064f * (float)Math.Sin(a));
                _iron.Rod(wire - V(0, 0.08f, 0), wire + V(0, 0.08f, 0), 0.005f, 6, iron);
            }
        }

        /// <summary>one board on the back wall, tip up on its pegs, in the rider's board colour</summary>
        void BuildBoard()
        {
            const float x = 1.02f, foot = 0.62f, len = 1.56f, z = Back - 0.13f;
            const int n = 40;
            var uv = new Rect(0, 0, 1, 1);
            // half the width at s (0..1 along): round tips, a waist between the feet
            float Half(float s)
            {
                float d = 1 - Math.Min(1, Math.Min(s, 1 - s) * len / 0.17f), waist = (s - 0.5f) * 2;
                return 0.147f * (float)Math.Sqrt(1 - d * d) * (0.87f + 0.13f * Math.Min(1, waist * waist * 1.6f));
            }
            // the tips turn up off the wall
            float Lift(float s)
            {
                float d = 1 - Math.Min(1, Math.Min(s, 1 - s) * len / 0.2f);
                return 0.05f * d * d;
            }
            // steps bunch at the tips, where the outline turns
            float Step(int k) => 0.5f - 0.5f * (float)Math.Cos(Math.PI * k / n);
            var t = V(0, 0, 0.012f);
            for (int i = 0; i < n; i++)
            {
                float a = Step(i), b = Step(i + 1), wa = Half(a), wb = Half(b), ya = foot + a * len, yb = foot + b * len, za =
                    z - Lift(a), zb = z - Lift(b);
                Vector3 al = V(x - wa, ya, za), ar = V(x + wa, ya, za), bl = V(x - wb, yb, zb), br = V(x + wb, yb, zb);
                _board.Quad(al, bl, br, ar, uv);
                _board.Quad(ar + t, br + t, bl + t, al + t, uv);
                _board.Quad(al + t, bl + t, bl, al, uv);
                _board.Quad(ar, br, br + t, ar + t, uv);
            }
            Vector2 iron = GearRoomPaint.Point(Tile.Iron);
            foreach (float y in new[] { foot + 0.34f, foot + 1.2f })
                foreach (int side in new[] { -1, 1 })
                    _iron.Rod(V(x + side * 0.15f, y, Back - 0.05f), V(x + side * 0.15f, y + 0.012f, z - 0.05f), 0.011f, 8, iron, true);
            // its bindings: a base, a highback and two straps each
            Rect dark = GearRoomPaint.Of(Tile.Rubber);
            void Block(float dx, float y, float out_, float w, float h, float d) =>
                Box(_wood, V(x + dx, y, z - out_), V(w, 0, 0), V(0, h, 0), V(0, 0, d), dark);
            foreach (float y in new[] { foot + 0.52f, foot + 1.04f })
            {
                Block(0, y, 0.02f, 0.23f, 0.11f, 0.03f);
                Block(0.1f, y, 0.09f, 0.02f, 0.13f, 0.17f);
                foreach (float dy in new[] { -0.05f, 0.05f }) Block(-0.01f, y + dy, 0.055f, 0.21f, 0.012f, 0.05f);
            }
        }
    }
}
