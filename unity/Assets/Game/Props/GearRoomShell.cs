using System;
using System.Collections.Generic;
using UnityEngine;
using Tile = SnowboardAnywhere.Game.Props.GearRoomPaint.Tile;

namespace SnowboardAnywhere.Game.Props
{
    /// <summary>
    /// The gear room's walls and furniture, built from boards, rods and sheets: a small timber hut, 7 by 6.2 m, its ridge
    /// running away from you, one window onto the mountain, a black iron stove, a boot bench, a drying rail, a rope-tow
    /// sheave and one board on the wall. Our own plan and props, a nod to the lodge in 1080 Snowboarding and not a copy.
    /// In the room's own metres: x right, y up from the floor, z toward the window. <see cref="Make"/> is plain C# (any
    /// thread); <see cref="Place"/> uploads it. The furniture is in GearRoomShell.Furniture.cs.
    /// </summary>
    public sealed partial class GearRoomShell
    {
        /// <summary>half the room's width, its back wall (the window's), its front, the side walls' height and the ridge's</summary>
        const float HalfWidth = 3.5f, Back = 3, Front = -3.2f, Eaves = 2.47f, Ridge = 3.9f;
        /// <summary>the window's opening in the back wall</summary>
        const float WindowLeft = -1.95f, WindowRight = 0.45f, Sill = 0.95f, WindowTop = 2.28f;
        /// <summary>the middle of the window's glass</summary>
        public static readonly Vector3 Window = new Vector3((WindowLeft + WindowRight) / 2, (Sill + WindowTop) / 2, Back);
        /// <summary>the fire's mouth, the way it faces, and the lantern's flame</summary>
        public static readonly Vector3 Fire = new Vector3(2.02f, 0.5f, 1.5f), FireFacing = new Vector3(-0.8f, 0, -0.6f),
            Lantern = new Vector3(0.95f, 2.08f, -1.25f);
        /// <summary>the foot of the yeti's stump, and its height (m)</summary>
        public static readonly Vector3 Seat = new Vector3(1.42f, 0, 2.3f);
        public const float SeatHeight = 0.42f;
        /// <summary>a wall board's width and the gap between two</summary>
        const float Course = 0.19f, Gap = 0.006f;

        readonly SolidMesh _wood = new SolidMesh(), _iron = new SolidMesh(), _lit = new SolidMesh(), _board = new SolidMesh(),
            _outside = new SolidMesh(), _mug = new SolidMesh(),
            _beer = new SolidMesh(), _lens = new SolidMesh();
        readonly List<UnityEngine.Object> _made = new List<UnityEngine.Object>();
        Color32[] _pixels;
        int _seed;

        GearRoomShell() { }

        /// <summary>the wall board's material, for the rider's board colour (null until placed)</summary>
        public Material Board { get; private set; }

        /// <summary>the yeti's mug, at the room's middle until he takes it (null until placed)</summary>
        public Transform Mug { get; private set; }

        /// <summary>the geometry and the picture, safe on a worker</summary>
        public static GearRoomShell Make()
        {
            var s = new GearRoomShell();
            s.BuildWalls();
            s.BuildRoof();
            s.BuildFloor();
            s.BuildWindow();
            s.BuildStove();
            s.BuildLogs();
            s.BuildSeat();
            s.BuildMug();
            s.BuildBench();
            s.BuildRail();
            s.BuildSheave();
            s.BuildLantern();
            s.BuildBoard();
            s._pixels = GearRoomPaint.Pixels();
            return s;
        }

        // ---------------------------------------------------------------- on the main thread

        /// <summary>
        /// The upload in named steps, one a frame, so opening the room never holds a frame for all of it. `view` is the
        /// picture outside (its owner frees it), `name` the resort's for the sign.
        /// </summary>
        public IEnumerable<string> Place(Transform parent, Texture view, string name)
        {
            var texture = Made(new Texture2D(GearRoomPaint.Size, GearRoomPaint.Size, TextureFormat.RGBA32, true)
            {
                name = "gear room", anisoLevel = 8, wrapModeU = TextureWrapMode.Repeat, wrapModeV = TextureWrapMode.Clamp,
            });
            texture.SetPixels32(_pixels);
            texture.Apply(true, true);
            _pixels = null;
            yield return "texture";
            var wood = PropMaterial.Lit("gear room wood", "#ffffff", 0.72f, 0, texture);
            Part(parent, "wood", _wood, true, wood);
            Mug = Part(parent, "mug", _mug, true, wood).transform;
            // the fire and the lamp shine through it, which URP Lit's opaque glass can only show as a little light of its own
            Part(Mug, "beer", _beer, true, PropMaterial.Lit("gear room beer", "#e8930c", 0.12f, 0, null, "#c26a00", null, 0.3f));
            Part(parent, "lens", _lens, false, PropMaterial.Lit("gear room lens", "#2468c8", 0.1f, 0.3f));
            Part(parent, "iron", _iron, true, PropMaterial.Lit("gear room iron", "#ffffff", 0.5f, 0.35f, texture));
            Part(parent, "lit", _lit, false, PropMaterial.Lit("gear room fire", "#000000", 1, 0, null, "#ffffff", texture, 2.2f));
            Board = PropMaterial.Lit("gear room board", "#1d4ed8", 0.3f, 0.1f);
            Part(parent, "board", _board, true, Board);
            // brighter than the picture is on the screen: from a dim room the snow outside is the brightest thing there
            Part(parent, "view", _outside, false, PropMaterial.Lit("gear room view", "#000000", 1, 0, null, "#ffffff", view, 1.25f));
            yield return "meshes";
            var sign = new SolidMesh();
            sign.Sheet(new Vector3(0.78f, 2.4f, Back - 0.105f), new Vector3(1.3f, 0, 0), new Vector3(0, 0.26f, 0), new Rect(0, 0, 1, 1));
            Part(parent, "sign", sign, false, PropMaterial.Lit("gear room sign", "#ffffff", 0.8f, 0, Made(Sign(name))));
            yield return "sign";
        }

        /// <summary>free the meshes, textures and materials</summary>
        public void Destroy()
        {
            foreach (var o in _made) if (o != null) PropMaterial.Destroy(o);
            _made.Clear();
        }

        T Made<T>(T o) where T : UnityEngine.Object
        {
            _made.Add(o);
            return o;
        }

        GameObject Part(Transform parent, string name, SolidMesh mesh, bool shadows, Material mat) =>
            PropMaterial.Part(parent, name, Made(mesh.ToMesh("gear room " + name)), shadows, Made(mat));

        /// <summary>the resort's name burnt into a board, squeezed to fit when it is long</summary>
        static Texture2D Sign(string name)
        {
            const int w = 640, h = 128, size = 62;
            var c = new Canvas2D(w, h);
            c.FillRect(0, 0, w, h, Canvas2D.Hex("#7d5533"));
            for (int y = 0; y < h; y += 3) // the grain
                c.FillRect(0, y, w, 1 + GearRoomPaint.Hash(y, 3) * 2,
                    Color32.Lerp(Canvas2D.Hex("#5b3b22"), Canvas2D.Hex("#8f6540"), GearRoomPaint.Hash(y, 5)));
            c.StrokeRect(12, 12, w - 24, h - 24, 4, Canvas2D.Hex("#2b1a0e"));
            var font = Canvas2D.Family("Rockwell", "Georgia", "Times New Roman");
            string s = (name ?? "").ToUpperInvariant();
            float wide = Canvas2D.Measure(font, size, FontStyle.Bold, s);
            c.Text(font, size, FontStyle.Bold, s, w / 2f, h / 2f, Canvas2D.Hex("#1f1209"), "center", "middle",
                Math.Min(1, (w - 70) / Math.Max(1, wide)));
            return c.ToTexture("gear room sign", 4);
        }

        // ---------------------------------------------------------------- the room

        float Next(float lo = 0, float hi = 1) => lo + (hi - lo) * GearRoomPaint.Hash(++_seed, 101);
        static Vector3 V(float x, float y, float z) => new Vector3(x, y, z);

        /// <summary>a box whose faces look outward whichever way its edges were given</summary>
        static void Box(SolidMesh mesh, Vector3 centre, Vector3 right, Vector3 up, Vector3 deep, Rect uv) =>
            mesh.Box(centre, right, up, Vector3.Dot(Vector3.Cross(right, up), deep) < 0 ? -deep : deep, uv, uv);

        /// <summary>
        /// A course of boards from `from` to `to` (its middle line on the wall's face), its ends butted at random joints.
        /// `up` is the board's width, `inward` its thickness away from the wall.
        /// </summary>
        void Boards(Vector3 from, Vector3 to, Vector3 up, Vector3 inward, float shortest, float longest, bool floor = false)
        {
            float run = (to - from).magnitude, at = 0;
            var along = (to - from) / run;
            while (at < run - 0.01f)
            {
                float len = Next(shortest, longest);
                if (run - at - len < shortest * 0.5f) len = run - at;
                int strip = (int)Next(0, 64);
                float start = Next(0, GearRoomPaint.StripLength);
                Rect uv = floor ? GearRoomPaint.Floor(strip, start, len) : GearRoomPaint.Wall(strip, start, len);
                // each stands a little proud of the next, so the courses catch the light
                var deep = inward * Next(0.75f, 1.1f);
                Box(_wood, from + along * (at + len / 2) + deep / 2, along * (len - Gap), up * (1 - Gap / up.magnitude), -deep, uv);
                at += len;
            }
        }

        /// <summary>a squared timber from a to b</summary>
        void Beam(Vector3 a, Vector3 b, float wide, float tall)
        {
            var along = b - a;
            var side = Vector3.Cross(Math.Abs(along.normalized.y) > 0.9f ? Vector3.forward : Vector3.up, along).normalized;
            var up = Vector3.Cross(along, side).normalized;
            Rect uv = GearRoomPaint.Timber((int)Next(0, 8), Next(0, 2), along.magnitude);
            Box(_wood, (a + b) / 2, along, up * tall, side * wide, uv);
        }

        /// <summary>a dark slab behind the boards, which the light must not come through</summary>
        void Backing(Vector3 centre, float x, float y, float z)
        {
            Rect dark = GearRoomPaint.Of(Tile.Rubber);
            Box(_wood, centre, V(x, 0, 0), V(0, y, 0), V(0, 0, z), dark);
        }

        void BuildWalls()
        {
            // the back wall, a gable: courses to the roof line, split round the window
            for (float y = 0; y < Ridge - 0.1f; y += Course)
            {
                // cut to the roof at each course's foot, so its ends run on behind the roof boards and leave no notch
                float mid = y + Course / 2, half = y < Eaves ? HalfWidth : HalfWidth * (Ridge - y) / (Ridge - Eaves);
                Vector3 up = V(0, Course, 0), inward = V(0, 0, -0.045f);
                if (mid < Sill || mid > WindowTop) { Boards(V(-half, mid, Back), V(half, mid, Back), up, inward, 1.6f, 3); continue; }
                Boards(V(-half, mid, Back), V(WindowLeft, mid, Back), up, inward, 1, 2);
                Boards(V(WindowRight, mid, Back), V(half, mid, Back), up, inward, 1.2f, 3);
            }
            void Slab(float x0, float x1, float y0, float y1) =>
                Backing(V((x0 + x1) / 2, (y0 + y1) / 2, Back + 0.06f), x1 - x0, y1 - y0, 0.1f);
            Slab(-HalfWidth, WindowLeft, 0, Ridge);
            Slab(WindowRight, HalfWidth, 0, Ridge);
            Slab(WindowLeft, WindowRight, 0, Sill);
            Slab(WindowLeft, WindowRight, WindowTop, Ridge);
            foreach (int side in new[] { -1, 1 })
            {
                float wall = side * HalfWidth, post = side * (HalfWidth - 0.12f);
                for (float y = Course / 2; y < Eaves; y += Course)
                    Boards(V(wall, y, Front), V(wall, y, Back), V(0, Course, 0), V(-side * 0.045f, 0, 0), 1.4f, 3);
                Backing(V(side * (HalfWidth + 0.06f), Eaves / 2, 0), 0.1f, Eaves + 0.1f, 6.6f);
                foreach (float z in new[] { Back - 0.13f, 0.1f, Front + 0.13f }) Beam(V(post, 0, z), V(post, Eaves, z), 0.18f, 0.18f);
                Beam(V(post, Eaves + 0.05f, Front), V(post, Eaves + 0.05f, Back), 0.2f, 0.2f);
            }
            // the wall behind you, never in view: it only keeps the light in
            Backing(V(0, 1.9f, Front - 0.05f), 7.2f, 4, 0.1f);
        }

        void BuildRoof()
        {
            Rect dark = GearRoomPaint.Of(Tile.Rubber);
            foreach (int side in new[] { -1, 1 })
            {
                Vector3 eave = V(side * (HalfWidth + 0.1f), Eaves + 0.08f, 0), ridge = V(0, Ridge + 0.05f, 0), slope = ridge - eave,
                    rise = slope.normalized;
                var inward = Vector3.Cross(slope, Vector3.forward).normalized;
                if (inward.y > 0) inward = -inward;
                const float wide = 0.22f;
                for (float d = wide / 2; d < slope.magnitude; d += wide)
                    Boards(eave + rise * d + V(0, 0, Front), eave + rise * d + V(0, 0, Back), rise * wide, inward * 0.03f, 1.8f, 3.2f);
                Box(_wood, (eave + ridge) / 2 - inward * 0.05f, V(0, 0, 6.6f), slope * 1.04f, inward * 0.08f, dark);
                foreach (float z in new[] { -2.3f, -0.75f, 0.85f, 2.35f }) Beam(eave + inward * 0.1f + V(0, 0, z),
                    ridge + inward * 0.1f + V(0, 0, z), 0.1f, 0.14f);
            }
            Beam(V(0, Ridge - 0.12f, Front), V(0, Ridge - 0.12f, Back), 0.14f, 0.22f);
            // one tie beam with a king post; the lantern hangs from it
            Beam(V(-HalfWidth, Eaves + 0.1f, Lantern.z), V(HalfWidth, Eaves + 0.1f, Lantern.z), 0.16f, 0.2f);
            Beam(V(0, Eaves + 0.2f, Lantern.z), V(0, Ridge - 0.1f, Lantern.z), 0.14f, 0.14f);
        }

        void BuildFloor()
        {
            for (float x = -HalfWidth + 0.125f; x < HalfWidth; x += 0.25f)
                Boards(V(x, -0.03f, Front), V(x, -0.03f, Back), V(0.25f, 0, 0), V(0, 0.03f, 0), 1.4f, 3.1f, floor: true);
            Backing(V(0, -0.09f, 0), 7.2f, 0.08f, 6.6f);
            // a wool runner under the rider: cream, with red bands near its ends
            const float left = -0.95f, wide = 2.3f, near = -0.55f, stripe = 0.09f;
            for (int i = 0; i < 18; i++)
            {
                bool red = i == 2 || i == 3 || i == 5 || i == 12 || i == 14 || i == 15;
                Rect uv = GearRoomPaint.Of(red ? Tile.Red : Tile.Cream, 0, Next(0, 0.6f), 1, 0.3f);
                Box(_wood, V(left + wide / 2, 0.003f, near + stripe * (i + 0.5f)), V(wide, 0, 0), V(0, 0, stripe), V(0, -0.008f, 0), uv);
            }
        }

        void BuildWindow()
        {
            float mid = Window.x, wide = WindowRight - WindowLeft, tall = WindowTop - Sill;
            const float z = Back - 0.02f, bars = Back + 0.03f;
            foreach (float x in new[] { WindowLeft, WindowRight }) Beam(V(x, Sill - 0.1f, z), V(x, WindowTop - 0.01f, z), 0.12f, 0.15f);
            Beam(V(WindowLeft - 0.12f, WindowTop + 0.05f, z), V(WindowRight + 0.12f, WindowTop + 0.05f, z), 0.16f, 0.13f);
            for (int i = 1; i < 3; i++) Beam(V(WindowLeft + wide * i / 3, Sill, bars), V(WindowLeft + wide * i / 3, WindowTop, bars),
                0.045f, 0.045f);
            Beam(V(WindowLeft, Sill + tall * 0.66f, bars), V(WindowRight, Sill + tall * 0.66f, bars), 0.045f, 0.04f);
            // the sill, deep enough for a flask and a mug
            Rect board = GearRoomPaint.Timber(1, 0.4f, wide);
            Box(_wood, V(mid, Sill - 0.02f, Back - 0.13f), V(wide + 0.3f, 0, 0), V(0, 0.045f, 0), V(0, 0, 0.26f), board);
            Vector3 flask = V(-1.62f, Sill, Back - 0.15f), mug = V(-1.44f, Sill, Back - 0.17f);
            _wood.Rod(flask, flask + V(0, 0.24f, 0), 0.042f, 16, GearRoomPaint.Point(Tile.Red), true);
            _iron.Rod(flask + V(0, 0.24f, 0), flask + V(0, 0.31f, 0), 0.032f, 16, GearRoomPaint.Point(Tile.Iron), true);
            _wood.Rod(mug, mug + V(0, 0.09f, 0), 0.04f, 16, GearRoomPaint.Point(Tile.Cream), true);
            // outside: snow drifted on the ledge, then the mountain a few metres off, so it shifts as you move
            Rect snow = GearRoomPaint.Of(Tile.Snow);
            const int humps = 20;
            Vector3 Drift(int i, float z) => V(WindowLeft + wide * i / humps,
                Sill + 0.07f + 0.035f * (float)(Math.Sin(i * 0.55) + Math.Sin(i * 0.23 + 1)), z);
            for (int i = 0; i < humps; i++)
            {
                Vector3 a = Drift(i, Back + 0.14f), b = Drift(i + 1, Back + 0.14f), low = V(0, -0.05f, -0.05f), away =
                    V(0, 0.02f, 0.25f), down = V(0, -0.2f, 0);
                _wood.Quad(a + low + down, a + low, b + low, b + low + down, snow);
                _wood.Quad(a + low, a, b, b + low, snow);
                _wood.Quad(a, a + away, b + away, b, snow);
            }
            _outside.Sheet(V(mid - 4.8f, Window.y - 2.9f, Back + 3.2f), V(9.6f, 0, 0), V(0, 5.4f, 0), new Rect(0, 0, 1, 1));
        }
    }
}
