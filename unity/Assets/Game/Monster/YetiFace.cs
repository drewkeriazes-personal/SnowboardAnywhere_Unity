using System;
using UnityEngine;
using static SnowboardAnywhere.Game.RiderBody.RigMath;

namespace SnowboardAnywhere.Game.Monster
{
    enum YetiLook { Rest, Snarl, Content }

    /// <summary>
    /// The yeti's face: his brows, lids and lips on small bones, and which of his two heads is drawn. The shut head never
    /// opens; past <see cref="OpensAt"/> the open one, modelled gaping, is drawn in its place, never both. The change falls
    /// on a frame where his head is thrown into the roar, so the eye takes the jump for the snarl.
    /// </summary>
    sealed class YetiFace
    {
        /// <summary>the head is grown by this about the jaw in the model (yeti_rig.py HEAD_SCALE), and the face's moves with it</summary>
        const float Scale = 1.15f;
        /// <summary>the jaw's turns (rad): asked for this much the open head is drawn, turned at least and at most so far</summary>
        const float OpensAt = 0.22f, Least = 0.34f, Most = 0.65f;
        /// <summary>rad his head is thrown back as he opens, and for how long (s)</summary>
        const float Toss = 0.14f, TossTime = 0.22f;
        /// <summary>the rate (1/s) one look eases into another; the s a blink takes</summary>
        const float Ease = 9, Blink = 0.16f;

        /// <summary>
        /// a look: the brow's move (in, up, forward, m) and tilt (inner end down, rad), how far the lids shut (rad), the
        /// lip's corners (out, up, m) and the shut jaw's turn (rad)
        /// </summary>
        struct Look
        {
            public Vector3 Brow;
            public float Tilt, LidUp, LidLow, Jaw;
            public Vector2 Corner;

            public static Look Lerp(Look a, Look b, float t) => new Look
            {
                Brow = Vector3.Lerp(a.Brow, b.Brow, t), Tilt = Mathf.Lerp(a.Tilt, b.Tilt, t), LidUp = Mathf.Lerp(a.LidUp, b.LidUp, t),
                LidLow = Mathf.Lerp(a.LidLow, b.LidLow, t), Jaw = Mathf.Lerp(a.Jaw, b.Jaw, t), Corner = Vector2.Lerp(a.Corner, b.Corner, t),
            };
        }

        // the same numbers as tools/yeti_model/yeti_poses.py FACES, where they were drawn
        static readonly Look[] Looks =
        {
            new Look { Tilt = 0.05f, LidUp = 0.20f, LidLow = 0.02f, Jaw = -0.07f },
            new Look { Brow = new Vector3(0.018f, -0.031f, 0.014f), Tilt = 0.52f, LidUp = 0.12f, LidLow = 0.30f },
            new Look { Brow = new Vector3(-0.004f, 0.014f, 0), Tilt = -0.20f, LidUp = 0.27f, LidLow = 0.20f, Jaw = -0.075f,
                Corner = new Vector2(0.012f, 0.026f) },
        };

        struct Side
        {
            public Transform Brow, LidUp, LidLow, Corner;
            public Vector3 BrowAt, CornerAt;
            /// <summary>-1 his left, 1 his right (x)</summary>
            public float X;
        }

        readonly Transform jaw;
        readonly Side[] sides;
        Look now = Looks[0];
        bool placed;
        float tossed = TossTime, blinkIn = 2;

        /// <summary>the open head is the one to draw</summary>
        public bool Open { get; private set; }

        public YetiFace(YetiBody body)
        {
            jaw = body["Jaw"];
            sides = Array.ConvertAll(new[] { "L", "R" }, s => new Side
            {
                Brow = body[s + "Brow"], LidUp = body[s + "LidUp"], LidLow = body[s + "LidLow"], Corner = body[s + "Corner"],
                BrowAt = body[s + "Brow"].localPosition, CornerAt = body[s + "Corner"].localPosition, X = s == "L" ? -1 : 1,
            });
        }

        /// <summary>how far his head is thrown back this frame (rad), to add to its pitch</summary>
        public float Thrown => tossed < TossTime ? Toss * Mathf.Sin(tossed / TossTime * Mathf.PI) : 0;

        /// <param name="turn">the turn of the jaw the pose asks for (rad, down positive)</param>
        /// <param name="stretch">the eat's stretch of the open jaw</param>
        public void Set(YetiLook look, float turn, Vector3 stretch, float dt)
        {
            now = placed ? Look.Lerp(now, Looks[(int)look], 1 - Mathf.Exp(-Ease * dt)) : Looks[(int)look];
            bool gapes = turn > OpensAt;
            tossed = gapes && !Open && placed ? 0 : tossed + dt;
            (Open, placed) = (gapes, true);
            jaw.localRotation = Euler(-(gapes ? Mathf.Clamp(turn, Least, Most) : now.Jaw), 0, 0);
            jaw.localScale = gapes ? stretch : Vector3.one;
            blinkIn -= dt;
            if (blinkIn < -Blink) blinkIn = UnityEngine.Random.Range(2f, 5f);
            float shut = blinkIn < 0 && look != YetiLook.Snarl ? Mathf.Sin(-blinkIn / Blink * Mathf.PI) * 0.5f : 0;
            foreach (var s in sides)
            {
                s.Brow.localPosition = s.BrowAt + V(-s.X * now.Brow.x, now.Brow.y, -now.Brow.z) * Scale;
                s.Brow.localRotation = Euler(0, 0, s.X * now.Tilt);
                s.LidUp.localRotation = Euler(-now.LidUp - shut, 0, 0);
                s.LidLow.localRotation = Euler(now.LidLow + 0.3f * shut, 0, 0);
                s.Corner.localPosition = s.CornerAt + V(s.X * now.Corner.x, now.Corner.y, 0) * Scale;
            }
        }
    }
}
