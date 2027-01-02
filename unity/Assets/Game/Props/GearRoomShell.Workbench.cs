using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Game.World.Built;
using UnityEngine;

namespace SnowboardAnywhere.Game.Props
{
    /// <summary>
    /// The bench the local works at under the window, looking out of it: a board in its two vises (App's GearWall lays it there), what he waxes or
    /// screws with, and a lamp over it. In his own space (<see cref="LocalSpot"/>): x to his right, z ahead.
    /// </summary>
    public sealed partial class GearRoomShell
    {
        /// <summary>the bench's top, and the upper face of the board on it, which build_local.py's hands are made for
        /// (body_pose.tune)</summary>
        const float BenchTop = 0.905f, BoardTop = 0.985f;
        /// <summary>the bench's middle and the line of the board along it, from him, and where he works on the board</summary>
        const float BenchX = -0.13f, BenchZ = 0.47f, UnderZ = 0.58f, BoardZ = 0.455f, WorkX = 0.15f;
        /// <summary>the bar of his tool over its foot</summary>
        public const float ToolGrip = 0.105f;
        /// <summary>from one binding's middle to the other's</summary>
        const float Stance = 0.56f;

        /// <summary>the middle of the board's upper face as it lies in the vises</summary>
        public static Vector3 BenchBoard => Local.LocalSpot.Of(Local.LocalScene.Wax).P(WorkX - Stance / 2, BoardTop, BoardZ);
        /// <summary>on the board, where his tool is at the middle of its work</summary>
        public static Vector3 BenchWork => Local.LocalSpot.Of(Local.LocalScene.Wax).P(WorkX, BoardTop, BoardZ);
        /// <summary>where the bench's lamp shines from</summary>
        public static Vector3 BenchLamp => Local.LocalSpot.Of(Local.LocalScene.Wax).P(-0.42f, 1.60f, 0.62f);

        void BuildWorkbench()
        {
            _spot = Local.LocalSpot.Of(Local.LocalScene.Wax);
            const float half = 0.56f, deep = 0.50f, thick = 0.055f;
            for (int i = 0; i < 3; i++)
                Own(Own(Sawn).Times(0.72f), BenchX, BenchTop - thick / 2, BenchZ + deep * ((i + 0.5f) / 3 - 0.5f), 2 * half, thick,
                    deep / 3 - 0.003f, 0.006f);
            foreach (int sx in new[] { -1, 1 })
                foreach (int sz in new[] { -1, 1 })
                    Own(Hewn, BenchX + sx * (half - 0.09f), (BenchTop - thick) / 2, BenchZ + sz * (deep / 2 - 0.06f), 0.085f, BenchTop
                        - thick, 0.085f, 0.007f);
            foreach (int sz in new[] { -1, 1 }) Own(Hewn.Times(1.1f), BenchX, BenchTop - thick - 0.05f, BenchZ + sz * (deep / 2 - 0.06f),
                2 * half - 0.2f, 0.09f, 0.04f);
            // the shelf under it keeps to the back: he stands with his toes and shins under the front
            for (int i = 0; i < 2; i++) Own(Own(Pine), BenchX, 0.22f, UnderZ + 0.13f * (i - 0.5f), 2 * half - 0.12f, 0.024f, 0.125f);
            // the vises: a cast foot, a post and a rubber pad the board lies on
            foreach (int s in new[] { -1, 1 })
            {
                float x = WorkX - Stance / 2 + s * 0.37f;
                Own(Iron, x, BenchTop + 0.006f, BoardZ, 0.10f, 0.012f, 0.15f);
                Own(Iron, x, BenchTop + 0.032f, BoardZ, 0.045f, 0.05f, 0.09f, 0.006f);
                Own(Dark, x, BoardTop - 0.019f, BoardZ, 0.07f, 0.018f, 0.16f);
            }
            // each tool is in his hand at its own job, and else lies where he left it
            bool waxes = _scene == Local.LocalScene.Wax, screws = _scene == Local.LocalScene.Bolts;
            _built = waxes ? _tool : _room;
            WaxIron(waxes ? Vector3.zero : _spot.P(-0.52f, BenchTop, 0.35f));
            _built = screws ? _tool : _room;
            if (screws) Driver(Vector3.zero, Vector3.up, Vector3.forward);
            else Driver(_spot.P(0.20f, BenchTop + 0.0135f, 0.285f), _spot.D(-1, 0, 0), _spot.D(0, 0, 1));
            _built = _room;
            Shavings();
            Discs();
            Lamp();
        }

        /// <summary>a T-handled screwdriver from its tip, along its shaft and across its handle</summary>
        void Driver(Vector3 tip, Vector3 along, Vector3 across)
        {
            var top = tip + along * ToolGrip;
            Bar(Steel, tip, top, 0.0045f, 10);
            Bar(Iron, top - along * 0.022f, top, 0.011f, 14);
            Bar(Coat.Of(Surface.Rubber, "#c8501e", true), top - across * 0.056f, top + across * 0.056f, 0.0135f, 16);
        }

        /// <summary>wax by temperature, a plexi scraper and a roll of rag on the bench, and boxes under it</summary>
        void Shavings()
        {
            string[] waxes = { "#d8433a", "#3f7fd0", "#e9b93a" };
            for (int i = 0; i < waxes.Length; i++)
                Own(Coat.Of(Surface.Rubber, waxes[i], true), 0.34f + 0.012f * (i % 2), BenchTop + 0.016f, 0.33f + 0.085f * i, 0.1f,
                    0.032f, 0.06f, 0.006f);
            Own(Coat.Of(Surface.Enamel, "#9fc3cf", true), 0.16f, BenchTop + 0.003f, 0.665f, 0.15f, 0.005f, 0.065f, 0.001f);
            _cloth.Rod(_spot.P(-0.50f, BenchTop + 0.045f, 0.64f), _spot.P(-0.30f, BenchTop + 0.045f, 0.67f), 0.045f, 24,
                GearRoomPaint.Point(GearRoomPaint.Tile.Cream), true);
            Own(Coat.Of(Surface.Enamel, "#7d2a20", true), -0.40f, 0.22f + 0.115f, UnderZ, 0.38f, 0.2f, 0.20f, 0.008f);
            Bar(Steel, _spot.P(-0.48f, 0.46f, UnderZ), _spot.P(-0.32f, 0.46f, UnderZ), 0.009f);
            Own(Own(Pine).Times(0.7f), 0.13f, 0.22f + 0.1f, UnderZ, 0.46f, 0.17f, 0.22f, 0.006f);
        }

        /// <summary>both bindings' discs, each with its four screws, when he is at those: the plates are off to be seen to</summary>
        void Discs()
        {
            if (_scene != Local.LocalScene.Bolts) return;
            foreach (float x in new[] { WorkX, WorkX - Stance })
            {
                var at = _spot.P(x, BoardTop, BoardZ);
                _built.Turned(at.ToFloat3(), Vector3.up.ToFloat3(), new (double, double)[] { (0.052, 0), (0.052, 0.005), (0.049, 0.008),
                    (0, 0.008) }, 40, Dark);
                foreach (int a in new[] { -1, 1 })
                    foreach (int b in new[] { -1, 1 })
                        Bar(Steel, at + _spot.D(0.02f * a, 0.006f, 0.02f * b), at + _spot.D(0.02f * a, 0.0105f, 0.02f * b), 0.0062f, 12);
            }
        }

        /// <summary>a clamp lamp on the bench's far corner, bent over the board</summary>
        void Lamp()
        {
            Vector3 foot = _spot.P(-0.63f, BenchTop, 0.66f), knee = _spot.P(-0.80f, 1.38f, 0.70f), head = BenchLamp + V(0, 0.06f, 0),
                down = (_spot.P(-0.1f, BoardTop, BoardZ) - head).normalized;
            Slab(Iron, foot + V(0, 0.01f, 0), V(0.07f, 0, 0), V(0, 0.05f, 0), V(0, 0, 0.07f));
            Bar(Iron, foot, knee, 0.008f);
            Bar(Iron, knee, head, 0.008f);
            _built.Turned(head.ToFloat3(), down.ToFloat3(), new (double, double)[] { (0, -0.03), (0.028, -0.028), (0.034, 0.02),
                (0.07, 0.10), (0.073, 0.104) }, 32, Coat.Of(Surface.Enamel, "#1f4038", true));
            _built.Turned(head.ToFloat3(), down.ToFloat3(), new (double, double)[] { (0.071, 0.104), (0.066, 0.10), (0.03, 0.022),
                (0, 0.02) }, 32, Coat.Of(Surface.Enamel, "#efe6d2", true));
            Vector3 side = Vector3.Cross(down, Vector3.up).normalized, over = Vector3.Cross(side, down), bulb = head + down * 0.06f;
            _lit.Patch(18, 10, (u, v) =>
            {
                float a = u * 2 * Mathf.PI, t = v * Mathf.PI, r = 0.026f * Mathf.Sin(t);
                return bulb + side * (r * Mathf.Cos(a)) + over * (r * Mathf.Sin(a)) + down * (0.026f * Mathf.Cos(t));
            }, GearRoomPaint.Point(GearRoomPaint.Tile.Glow));
        }
    }
}
