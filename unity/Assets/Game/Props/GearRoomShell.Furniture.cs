using System;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Game.World.Built;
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
            void Plate(float along, float y, float outward, float w, float h, float d) =>
                Slab(Iron, foot + right * along + up * y + f * outward, right * w, up * h, f * d, Math.Min(0.01f, 0.2f * Math.Min(w,
                    Math.Min(h, d))));
            BuildStones();
            // a box on four legs, a lipped top, a barred door with the fire behind it
            Plate(0, 0.5f, 0, 0.62f, 0.6f, 0.5f);
            Plate(0, 0.825f, 0, 0.7f, 0.05f, 0.58f);
            Plate(0, 0.19f, 0, 0.66f, 0.04f, 0.54f);
            foreach (int sx in new[] { -1, 1 })
            {
                foreach (int sz in new[] { -1, 1 })
                    Bar(Iron, foot + right * 0.26f * sx + f * 0.2f * sz, foot + right * 0.24f * sx + f * 0.18f * sz + up * 0.2f,
                        0.022f, 8);
                Plate(0.2f * sx, 0.5f, 0.262f, 0.05f, 0.4f, 0.035f);
            }
            Plate(0, 0.7f, 0.262f, 0.45f, 0.05f, 0.035f);
            Plate(0, 0.3f, 0.262f, 0.45f, 0.05f, 0.035f);
            for (int i = -1; i <= 1; i++) Plate(0.095f * i, 0.5f, 0.268f, 0.012f, 0.36f, 0.012f);
            var handle = foot - right * 0.25f + f * 0.3f;
            Bar(Steel, handle + up * 0.44f, handle + up * 0.58f, 0.012f);
            _fire.Sheet(foot - right * 0.18f + f * 0.2525f + up * 0.32f, right * 0.36f, up * 0.36f, new Rect(0, 0, 1, 1));
            // the flue up through the roof, with its collars
            var pipe = foot - f * 0.12f;
            Bar(Iron, pipe + up * 0.85f, pipe + up * 3.6f, 0.075f, 18);
            void Collar(float from, float to) => Bar(Iron, pipe + up * from, pipe + up * to, 0.088f, 18);
            Collar(0.87f, 0.92f);
            Collar(1.5f, 1.55f);
            Collar(2.65f, 2.6f); // closed on the side you see: from above below your eye, from below above it
            // a kettle keeping warm
            var pot = foot - right * 0.17f + f * 0.12f + up * 0.85f;
            Bar(Iron, pot, pot + up * 0.14f, 0.095f, 18);
            Bar(Iron, pot + up * 0.14f, pot + up * 0.17f, 0.05f, 14);
            Bar(Iron, pot - right * 0.08f + up * 0.06f, pot - right * 0.17f + up * 0.14f, 0.013f, 8);
            Vector3 Bail(int k) =>
                pot + right * (float)Math.Cos(Math.PI * k / 6) * 0.08f + up * (0.13f + 0.12f * (float)Math.Sin(Math.PI * k / 6));
            for (int i = 0; i < 6; i++) Bar(Iron, Bail(i), Bail(i + 1), 0.007f, 6);
        }

        /// <summary>a slate hearth under the stove and a stone wall behind it, each stone its own size and set</summary>
        void BuildStones()
        {
            for (int i = 0; i < 5; i++)
                for (int j = 0; j < 4; j++)
                {
                    float high = Next(0.05f, 0.062f);
                    Slab(Stone(0.7f), V(1.75f + 0.39f * i, 0.02f, 0.8f + 0.588f * j), V(0.38f, 0, 0), V(0, high, 0), V(0, 0, 0.575f),
                        0.008f);
                }
            // mortar between them
            Slab(Coat.Of(Surface.Concrete, "#6d665c", true), V(HalfWidth - 0.055f, 1.07f, 1.75f), V(0.05f, 0, 0), V(0, 2.1f, 0), V(0, 0,
                2.3f), 0);
            for (float y = 0.05f; y < 2.1f; y += 0.17f)
                for (float z = 0.7f - Next(0, 0.15f); z < 2.85f;)
                {
                    float len = Next(0.2f, 0.44f), d = Next(0.06f, 0.115f);
                    Slab(Stone(1), V(HalfWidth - 0.05f - d / 2, y + 0.085f, z + len / 2), V(d, 0, 0), V(0, 0.155f, 0), V(0, 0,
                        len - 0.015f),
                        Next(0.012f, 0.022f));
                    z += len;
                }
        }

        /// <summary>a field stone's own grey or brown</summary>
        Coat Stone(float light) => Coat.Of(Surface.Concrete, "#958d82", true).Mixed(Coat.Of(Surface.Concrete, "#7a6350", true), Next(0,
            0.8f))
            .Times(light * Next(0.5f, 1.15f));

        /// <summary>a round of wood from `a`, `along` to its other end: bark round it, its rings at both ends</summary>
        void Log(Vector3 a, Vector3 along, float radius, int sides)
        {
            float len = along.magnitude, rim = radius * 0.97f, cut = radius * 0.05f;
            _built.Turned(a.ToFloat3(), along.ToFloat3(), new (double, double)[] { (rim, 0), (radius, cut), (radius, len - cut), (rim,
                len) },
                sides, Bark.Times(Next(0.75f, 1.25f)));
            var end = Sawn.Times(Next(0.7f, 1.1f));
            _built.Turned(a.ToFloat3(), along.ToFloat3(), new (double, double)[] { (0, 0), (rim, 0) }, sides, end);
            _built.Turned(a.ToFloat3(), along.ToFloat3(), new (double, double)[] { (rim, len), (0, len) }, sides, end);
        }

        /// <summary>logs in an iron rack under the shelf, each row in the hollows of the last, their cut ends in one plane</summary>
        void BuildLogs()
        {
            const float radius = 0.074f, pitch = 0.151f, rise = 0.131f, foot = 0.07f, face = HalfWidth - 0.48f, wall = HalfWidth - 0.07f;
            const int across = 5, rows = 5;
            for (int row = 0; row < rows; row++)
            {
                int n = across - row % 2;
                for (int i = 0; i < n; i++)
                {
                    float inset = Next(0, 0.012f);
                    Log(V(face + inset, foot + radius + rise * row, ShelfZ + pitch * (i - (n - 1) / 2f)), V(wall - face - inset, 0, 0),
                        radius * Next(0.95f, 1), 16);
                }
            }
            const float half = pitch * across / 2 + 0.014f, high = foot + 2 * radius + rise * (rows - 1) + 0.04f;
            foreach (float x in new[] { face + 0.07f, wall - 0.07f })
            {
                Bar(Iron, V(x, foot - 0.014f, ShelfZ - half), V(x, foot - 0.014f, ShelfZ + half), 0.012f);
                foreach (int s in new[] { -1, 1 }) Bar(Iron, V(x, 0, ShelfZ + s * half), V(x, high, ShelfZ + s * half), 0.012f);
            }
            foreach (int s in new[] { -1, 1 })
                Bar(Iron, V(face + 0.07f, high, ShelfZ + s * half), V(wall - 0.07f, high, ShelfZ + s * half), 0.012f);
        }

        /// <summary>a big sawn stump by the fire, the yeti's seat</summary>
        void BuildSeat()
        {
            Log(Seat, V(0, SeatHeight, 0), 0.3f, 26);
            Log(Local.LocalSpot.Of(Local.LocalScene.Cheers).P(0, 0, -0.02f), V(0, 0.44f, 0), 0.2f, 22); // the local's, at his own height
        }

        /// <summary>the bench for boots along the left wall by the door, blankets folded at its end</summary>
        void BuildBench()
        {
            const float top = 0.44f, x = -HalfWidth + 0.28f, z = -1.85f;
            for (int i = 0; i < 2; i++) Slab(Own(Pine), V(x - 0.1f + 0.2f * i, top, z), V(0, 0, 1.14f), V(0, 0.05f, 0), V(0.19f, 0, 0),
                0.008f);
            foreach (float along in new[] { -0.47f, 0.47f }) Slab(Hewn, V(x, top / 2, z + along), V(0, 0, 0.07f), V(0, top - 0.04f, 0),
                V(0.36f, 0, 0));
            for (int i = 0; i < 3; i++)
            {
                Rect wool = GearRoomPaint.Of(i == 1 ? Tile.Cream : Tile.Red);
                Box(_cloth, V(x, top + 0.045f + 0.036f * i, z + 0.37f), V(0.33f - 0.01f * i, 0, 0), V(0, 0.034f, 0),
                    V(0, 0, 0.30f - 0.012f * i), wool);
            }
        }

        /// <summary>the drying rail: gloves and a pair of goggles hung near the stove</summary>
        void BuildRail()
        {
            const float y = 1.92f, z = Back - 0.13f;
            Rect dark = GearRoomPaint.Of(Tile.Rubber), red = GearRoomPaint.Of(Tile.Red), cream = GearRoomPaint.Of(Tile.Cream);
            void Block(float x, float up, float w, float h, float d, Rect uv) =>
                Box(_cloth, V(x, y + up, z), V(w, 0, 0), V(0, h, 0), V(0, 0, d), uv);
            Slab(Hewn, V(1.88f, y, Back - 0.07f), V(1.05f, 0, 0), V(0, 0.1f, 0), V(0, 0, 0.03f));
            for (int i = 0; i < 5; i++)
                Bar(Iron, V(1.46f + 0.21f * i, y, Back - 0.08f), V(1.46f + 0.21f * i, y + 0.025f, z - 0.02f), 0.01f);
            for (int i = 0; i < 2; i++)
            {
                float x = 1.46f + 0.21f * i;
                Block(x, -0.075f, 0.11f, 0.09f, 0.05f, red);
                Block(x, -0.175f, 0.1f, 0.12f, 0.045f, dark);
                for (int k = 0; k < 4; k++) Block(x - 0.037f + 0.0247f * k, -0.27f + 0.008f * Math.Abs(k - 1.5f), 0.021f, 0.085f,
                    0.03f, dark);
                Block(x + (i == 0 ? 0.062f : -0.062f), -0.2f, 0.028f, 0.08f, 0.03f, dark);
            }
            Goggles(V(2.09f, y - 0.21f, z - 0.01f));
        }

        /// <summary>an old rope-tow sheave hung over the window, a turn of rope still on it</summary>
        void BuildSheave()
        {
            Vector3 c = V(Window.x, 2.86f, Back - 0.14f);
            const float rim = 0.3f;
            const int n = 30;
            Vector2 rope = GearRoomPaint.Point(Tile.Cream);
            Vector3 On(int i, float r, float z) => c + V(r * (float)Math.Cos(2 * Math.PI * i / n),
                r * (float)Math.Sin(2 * Math.PI * i / n), z);
            for (int i = 0; i < n; i++)
            {
                foreach (float z in new[] { -0.028f, 0.028f }) Bar(Iron, On(i, rim, z), On(i + 1, rim, z), 0.017f, 8);
                _cloth.Rod(On(i, rim - 0.012f, 0), On(i + 1, rim - 0.012f, 0), 0.016f, 8, rope);
            }
            for (int i = 0; i < 6; i++) Bar(Iron, c, On(i * n / 6, rim, 0), 0.014f, 8);
            Bar(Iron, c + V(0, 0, 0.1f), c - V(0, 0, 0.06f), 0.05f, 16);
        }

        /// <summary>an enamelled shade on a chain from the tie beam, its bulb low in it</summary>
        void BuildLantern()
        {
            var at = Lantern.ToFloat3();
            var up = Vector3.up.ToFloat3();
            // the shade outside, over its rolled rim and back up inside, where it is white
            _built.Turned(at, up, new (double, double)[]
            {
                (0.172, -0.035), (0.176, -0.028), (0.17, -0.02), (0.15, 0.02), (0.11, 0.06), (0.055, 0.088), (0.042, 0.1), (0.042, 0.15),
                    (0.02, 0.165), (0, 0.165),
            }, 36, Coat.Of(Surface.Enamel, "#1f4038", true));
            _built.Turned(at, up, new (double, double)[] { (0, 0.08), (0.05, 0.078), (0.105, 0.052), (0.145, 0.014), (0.166, -0.025),
                (0.172, -0.035) }, 36,
                Coat.Of(Surface.Enamel, "#efe6d2", true));
            _lit.Patch(18, 10, (u, v) =>
            {
                float a = u * 2 * Mathf.PI, high = v * Mathf.PI, r = 0.036f * Mathf.Sin(high);
                return Lantern + V(r * Mathf.Cos(a), 0.012f - 0.036f * Mathf.Cos(high), r * Mathf.Sin(a));
            }, GearRoomPaint.Point(Tile.Glow));
            Vector3 from = Lantern + V(0, 0.16f, 0), to = V(Lantern.x, Eaves + 0.02f, Lantern.z);
            const float link = 0.026f;
            int links = (int)((to.y - from.y) / link);
            for (int i = 0; i <= links; i++)
            {
                Vector3 mid = from + V(0, link * i, 0), side = (i % 2 == 0 ? Vector3.right : Vector3.forward) * 0.007f;
                foreach (int s in new[] { -1, 1 }) Bar(Iron, mid + side * s - V(0, link * 0.6f, 0), mid + side * s + V(0, link * 0.6f,
                    0), 0.0025f, 6);
            }
        }

        /// <summary>
        /// where the boards are kept (App's GearWall puts them there): two pegs over the sign, a rack along the right wall
        /// for the tails to stand in, and past it two pegs with laces hanging from them
        /// </summary>
        void BuildRack()
        {
            Vector2 lace = GearRoomPaint.Point(Tile.Cream);
            foreach (float x in new[] { 0.99f, 1.85f }) Bar(Iron, V(x, 2.77f, Back - 0.05f), V(x, 2.785f, Back - 0.18f), 0.011f);
            const float near = -2.7f, far = -0.66f;
            Beam(V(HalfWidth - 0.13f, 0.36f, near), V(HalfWidth - 0.13f, 0.36f, far), 0.17f, 0.05f);
            Beam(V(HalfWidth - 0.205f, 0.4f, near), V(HalfWidth - 0.205f, 0.4f, far), 0.02f, 0.05f); // the lip
            Beam(V(HalfWidth - 0.075f, 1.5f, near), V(HalfWidth - 0.075f, 1.5f, far), 0.06f, 0.09f);
            const float mini = -2.84f;
            Bar(Iron, V(HalfWidth - 0.05f, 1.34f, mini), V(HalfWidth - 0.13f, 1.35f, mini), 0.01f);
            foreach (float side in new[] { -1f, 1f })
            {
                Vector3 peg = V(HalfWidth - 0.12f, 1.02f, mini + 0.05f * side);
                Bar(Iron, V(HalfWidth - 0.05f, 1.02f, peg.z), peg, 0.008f);
                _cloth.Rod(peg, V(HalfWidth - 0.16f, 0.86f, mini + 0.065f * side), 0.0025f, 5, lace);
            }
        }
    }
}
