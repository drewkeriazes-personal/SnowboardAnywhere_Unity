using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Game.World.Built;
using UnityEngine;

namespace SnowboardAnywhere.Game.Props
{
    /// <summary>
    /// A tube television on a crate by the boards with an old cartridge console and two pads before it. Alone, the local's
    /// friend has an adventure on; with the local beside him they race snowboards. Our own shapes, colours and pictures
    /// (<see cref="GamePictures"/>): a nod to the games of 1998, none of their names, marks or art.
    /// </summary>
    public sealed partial class GearRoomShell
    {
        /// <summary>the crate's top, the glass's middle over the floor and how far ahead of him it is, and its size (m)</summary>
        const float CrateTop = 0.20f, TubeY = 0.415f, TubeZ = 0.72f, TubeWide = 0.35f, TubeTall = 0.2625f;
        /// <summary>s for a tree or a bush to go by him</summary>
        const float PassTime = 1.5f;
        /// <summary>a moving picture's width on the glass (m)</summary>
        const float Sprite = TubeWide * GamePictures.SpriteSize / GamePictures.Wide;

        static Local.LocalSpot Before => Local.LocalSpot.Television;
        /// <summary>the middle of the game's screen, and where its light falls from</summary>
        public static Vector3 GameScreen => Before.P(0, TubeY, TubeZ);
        public static Vector3 GameGlow => Before.P(0, TubeY + 0.05f, TubeZ - 0.16f);
        /// <summary>the pad's turn in his hands: its front up to him</summary>
        public static Quaternion PadTilt => Quaternion.Euler(-24, 0, 0);
        /// <summary>his beer on the floor: the foot of a small mug is this far under its middle</summary>
        static Vector3 GamersBeer => Before.P(-0.02f, -BeerMug.Foot * PintSize, -0.22f);

        /// <summary>where the second pad lies while nobody has it</summary>
        static Vector3 SpareAt => Before.P(0.33f, 0.022f, 0.22f);
        bool Two => _scene == Local.LocalScene.Game;

        readonly Transform[] _players = new Transform[2], _passing = new Transform[2];

        void BuildGame()
        {
            _spot = Before;
            Coat shell = Coat.Of(Surface.Rubber, "#26272b", true), trim = Coat.Of(Surface.Rubber, "#3b3d43", true);
            // the crate: slats on two ends
            foreach (int s in new[] { -1, 1 })
                Own(Own(Pine).Times(0.7f), 0.22f * s, CrateTop / 2, TubeZ + 0.19f, 0.022f, CrateTop, 0.32f);
            for (int i = 0; i < 3; i++)
                Own(Own(Pine).Times(0.8f), 0, 0.035f + 0.065f * i, TubeZ + 0.03f, 0.46f, 0.055f, 0.014f);
            Own(Own(Pine).Times(0.75f), 0, CrateTop - 0.008f, TubeZ + 0.19f, 0.46f, 0.016f, 0.33f);
            // the set: a bezel round the glass, a strip of controls under it, its back narrower
            const float low = CrateTop + 0.002f, tall = 0.385f, side = (0.45f - TubeWide) / 2, strip = TubeY - TubeTall / 2 - low;
            float top = low + tall - TubeY - TubeTall / 2;
            foreach (int s in new[] { -1, 1 })
                Own(shell, s * (TubeWide + side) / 2, low + tall / 2, TubeZ + 0.022f, side, tall, 0.06f, 0.008f);
            Own(shell, 0, low + tall - top / 2, TubeZ + 0.022f, TubeWide + 0.02f, top, 0.06f, 0.005f);
            Own(shell, 0, low + strip / 2, TubeZ + 0.022f, TubeWide + 0.02f, strip, 0.06f, 0.005f);
            Own(shell, 0, low + tall / 2, TubeZ + 0.11f, 0.44f, tall - 0.01f, 0.12f, 0.012f);
            Own(shell, 0, low + tall / 2 - 0.02f, TubeZ + 0.24f, 0.33f, tall - 0.09f, 0.15f, 0.02f);
            for (int i = 0; i < 4; i++) Own(trim, 0.06f + 0.032f * i, low + strip / 2, TubeZ - 0.010f, 0.020f, 0.010f, 0.008f, 0.002f);
            Own(Coat.Of(Surface.Enamel, "#e0402a", true), -0.15f, low + strip / 2, TubeZ - 0.009f, 0.007f, 0.007f, 0.004f, 0.001f);
            foreach (int s in new[] { -1, 1 })
                Bar(Steel, _spot.P(0.02f * s, low + tall, TubeZ + 0.15f), _spot.P(0.21f * s, low + tall + 0.25f, TubeZ + 0.19f),
                    0.0025f, 6);
            Console(0, 0.56f);
            Lead(-0.024f, HeldAt(Local.LocalSpot.Gamer));
            Lead(0.024f, Two ? HeldAt(Local.LocalSpot.Of(_scene)) : SpareAt);

            _built = _pad;
            Controller();
            _built = _room;
        }

        /// <summary>a low dark wedge with four sockets, a grey cartridge stood in it, and the pad's lead along the floor</summary>
        void Console(float x, float z)
        {
            Coat dark = Coat.Of(Surface.Rubber, "#2c2e35", true), grey = Coat.Of(Surface.Rubber, "#83858b", true);
            Own(dark, x, 0.022f, z, 0.26f, 0.040f, 0.19f, 0.010f);
            Own(dark, x, 0.050f, z + 0.035f, 0.20f, 0.030f, 0.11f, 0.010f);
            foreach (int s in new[] { -1, 1 }) Own(dark, x + 0.108f * s, 0.040f, z - 0.01f, 0.036f, 0.028f, 0.15f, 0.010f);
            for (int i = 0; i < 4; i++) Own(grey, x + 0.048f * (i - 1.5f), 0.024f, z - 0.096f, 0.026f, 0.018f, 0.006f, 0.003f);
            Own(grey, x, 0.090f, z + 0.040f, 0.115f, 0.075f, 0.018f, 0.005f);
            Own(Coat.Of(Surface.Enamel, "#2f6fb4", true), x, 0.097f, z + 0.0302f, 0.088f, 0.046f, 0.0015f, 0.0005f);
            Own(Coat.Of(Surface.Enamel, "#eef2f6", true), x, 0.084f, z + 0.0292f, 0.088f, 0.014f, 0.0012f, 0.0004f);
            foreach (int s in new[] { -1, 1 }) Own(grey, x + 0.06f * s, 0.068f, z - 0.005f, 0.018f, 0.008f, 0.024f, 0.003f);
        }

        /// <summary>the front of the pad in the hands of one sat there, where its lead goes in</summary>
        static Vector3 HeldAt(Local.LocalSpot player) => player.P(0, 0.335f, 0.40f);

        /// <summary>a pad's lead from its socket in the console, slack along the floor and up to the pad (room)</summary>
        void Lead(float socket, Vector3 pad)
        {
            Vector3 from = _spot.P(socket, 0.022f, 0.462f), down = V(pad.x, 0.005f, pad.z) + (from - pad).normalized * 0.06f;
            down.y = 0.005f;
            var loose = Vector3.Lerp(V(from.x, 0.005f, from.z), down, 0.5f) + _spot.D(2.5f * socket, 0, 0);
            Vector3[] lead = { from, _spot.P(socket * 1.2f, 0.005f, 0.42f), loose, down, Vector3.Lerp(down, pad, 0.55f), pad };
            Vector3 Along(float t)
            {
                int i = Mathf.Min((int)t, lead.Length - 2);
                Vector3 a = lead[Mathf.Max(i - 1, 0)], b = lead[i], c = lead[i + 1], d = lead[Mathf.Min(i + 2, lead.Length - 1)];
                float k = t - i;
                var p = 0.5f * (2 * b + (c - a) * k + (2 * a - 5 * b + 4 * c - d) * k * k + (3 * b - a - 3 * c + d) * k * k * k);
                return V(p.x, Mathf.Max(p.y, 0.004f), p.z);
            }
            const int steps = 30;
            float last = lead.Length - 1;
            for (int i = 0; i < steps; i++) Bar(Dark, Along(last * i / steps), Along(last * (i + 1) / steps), 0.0032f, 6);
        }

        /// <summary>the pad about the middle of his two fists: x to his right, y up off its face, z away from him</summary>
        void Controller()
        {
            Coat grey = Coat.Of(Surface.Rubber, "#9a9ca2", true), dark = Coat.Of(Surface.Rubber, "#4a4c52", true);
            Slab(grey, V(0, 0.006f, 0.030f), V(0.150f, 0, 0), V(0, 0.026f, 0), V(0, 0, 0.056f), 0.010f);
            foreach (float x in new[] { -0.056f, 0, 0.056f }) Bar(grey, V(x, 0.004f, 0.03f), V(x * 1.06f, -0.006f, -0.052f), 0.0150f, 14);
            Bar(dark, V(0, 0.018f, 0.018f), V(0, 0.032f, 0.018f), 0.006f, 12);
            Bar(dark, V(0, 0.032f, 0.018f), V(0, 0.036f, 0.018f), 0.0095f, 16);
            Slab(dark, V(-0.050f, 0.021f, 0.034f), V(0.026f, 0, 0), V(0, 0.006f, 0), V(0, 0, 0.008f), 0.001f);
            Slab(dark, V(-0.050f, 0.021f, 0.034f), V(0.008f, 0, 0), V(0, 0.006f, 0), V(0, 0, 0.026f), 0.001f);
            void Button(float x, float z, string colour, float r) =>
                Bar(Coat.Of(Surface.Enamel, colour, true), V(x, 0.018f, z), V(x, 0.0235f, z), r, 14);
            Button(0.040f, 0.022f, "#2c62c8", 0.0062f);
            Button(0.030f, 0.034f, "#2f9a4c", 0.0062f);
            foreach (var (x, z) in new[] { (0.058f, 0.030f), (0.058f, 0.048f), (0.049f, 0.039f), (0.067f, 0.039f) })
                Button(x, z, "#e6b52c", 0.0042f);
            Button(0, 0.044f, "#c8342a", 0.0048f);
        }

        // ---------------------------------------------------------------- the game

        void PlaceGame(Transform parent)
        {
            const float bright = 0.95f;
            Transform Sheet(string name, float wide, float tall, Material mat)
            {
                var sheet = new SolidMesh();
                // its own front to him
                sheet.Sheet(V(-wide / 2, -tall / 2, 0), V(wide, 0, 0), V(0, tall, 0), new Rect(0, 0, 1, 1));
                var t = Part(parent, name, sheet, false, mat).transform;
                t.localPosition = GameScreen;
                t.localRotation = Before.Turn;
                return t;
            }
            Material Cut(string name, Canvas2D picture)
            {
                var m = PropMaterial.Banner("gear room " + name, Coarse(picture));
                m.SetColor("_EmissionColor", Color.white * bright);
                m.SetColor("_BaseColor", Color.black);
                return m;
            }
            var behind = Coarse(Two ? GamePictures.Slope() : GamePictures.Field());
            Sheet("game screen", TubeWide, TubeTall,
                PropMaterial.Lit("gear room game", "#000000", 0.9f, 0, null, "#ffffff", behind, bright));
            const float one = Sprite * 1.15f;
            _players[0] = Sheet("game player", one, one, Cut("game player", Two ? GamePictures.Boarder(true) : GamePictures.Hero()));
            if (Two) _players[1] = Sheet("game player", one, one, Cut("game player", GamePictures.Boarder(false)));
            for (int i = 0; i < _passing.Length; i++)
                _passing[i] = Sheet("game passing", Sprite, Sprite, Cut("game passing", Two ? GamePictures.Tree() : GamePictures.Bush()));
            Play(0, 0, 0);
        }

        Texture2D Coarse(Canvas2D picture)
        {
            var t = Made(picture.ToTexture("gear room game", 1));
            t.filterMode = FilterMode.Point;
            return t;
        }

        /// <param name="time">s of play</param>
        /// <param name="turn">the turn the friend's thumb asks for, -1 left to 1 right</param>
        /// <param name="other">and the local's, when he plays</param>
        public void Play(float time, float turn, float other)
        {
            if (Two)
            {
                Put(0, 0.040f + 0.040f * turn, -0.045f, -24 * turn);
                Put(1, -0.045f + 0.040f * other, -0.038f, -24 * other);
            }
            else Put(0, 0.035f * turn, -0.040f + 0.004f * Mathf.Abs(Mathf.Sin(time * 7)), -5 * turn); // a hop for each step
            for (int i = 0; i < _passing.Length; i++)
            {
                float k = Mathf.Repeat(time / PassTime + i / (float)_passing.Length, 1), near = k * k;
                int side = i % 2 == 0 ? -1 : 1;
                float size = Mathf.Lerp(0.16f, 1.25f, near), half = Sprite * size / 2;
                float x = Mathf.Lerp(0.012f, 0.118f, near) * side - 0.02f * turn * near, y = Mathf.Lerp(0.018f, -0.060f, near);
                // gone at the glass's edge: nothing is drawn past it
                _passing[i].gameObject.SetActive(Mathf.Abs(x) + half < TubeWide / 2 && Mathf.Abs(y) + half < TubeTall / 2);
                _passing[i].localPosition = Before.P(x, TubeY + y, TubeZ - 0.0006f);
                _passing[i].localScale = new Vector3(size, size, 1);
            }
        }

        void Put(int player, float x, float y, float roll)
        {
            _players[player].localPosition = Before.P(x, TubeY + y, TubeZ - 0.0012f - 0.0004f * player);
            _players[player].localRotation = Before.Turn * Quaternion.Euler(0, 0, roll);
        }
    }
}
