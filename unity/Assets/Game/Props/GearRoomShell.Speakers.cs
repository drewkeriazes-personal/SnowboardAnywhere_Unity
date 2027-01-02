using System;
using SnowboardAnywhere.Game.Local;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Game.World.Built;
using UnityEngine;

namespace SnowboardAnywhere.Game.Props
{
    /// <summary>
    /// The pair of floor speakers the record player plays through, one at each end of the bar: open-fronted walnut cabinets on a
    /// dark plinth, the baffle set in and really cut for its two woofers, mid, tweeter and port, so that the cones are hollow.
    /// </summary>
    public sealed partial class GearRoomShell
    {
        /// <summary>a cabinet over all, its boards' thickness, its plinth, and how far its baffle is set in (m)</summary>
        const float SpeakerWide = 0.27f, SpeakerTall = 1.05f, SpeakerDeep = 0.25f, SpeakerBoard = 0.020f, SpeakerPlinth = 0.06f,
            BaffleIn = 0.012f;
        /// <summary>a speaker's middle in the bar's space, clear of the window's sill and the board on the bench, and its turn
        /// (degrees) toward whoever listens in front of the bar</summary>
        const float SpeakerX = 0.672f, SpeakerZ = 0.50f, ToeIn = 10;
        static readonly Coat Veneer = Coat.Of(Surface.Timber, "#6b3f25", true), Baffle = Coat.Of(Surface.Enamel, "#1b1816", true),
            Paper = Coat.Of(Surface.Rubber, "#77705f", true), Cap = Coat.Of(Surface.Rubber, "#2b2825", true);

        void BuildSpeakers()
        {
            foreach (int side in new[] { -1, 1 })
                new FloorSpeaker(this, LocalSpot.Bar.P(side * SpeakerX, 0, SpeakerZ),
                    LocalSpot.Bar.Turn * Quaternion.Euler(0, -side * ToeIn, 0)).Build();
        }

        /// <summary>one of them, in its own space: x across its front, y up from the floor, z out of its front from its middle</summary>
        readonly struct FloorSpeaker
        {
            const float Front = SpeakerDeep / 2 - BaffleIn, Inside = SpeakerWide - 2 * SpeakerBoard;
            readonly GearRoomShell _shell;
            readonly Vector3 _at;
            readonly Quaternion _turn;

            public FloorSpeaker(GearRoomShell shell, Vector3 at, Quaternion turn) => (_shell, _at, _turn) = (shell, at, turn);

            Vector3 P(float x, float y, float z) => _at + _turn * new Vector3(x, y, z);

            void Block(Coat coat, float x, float y, float z, float wide, float tall, float deep, float bevel = 0.004f) =>
                _shell.Slab(coat, P(x, y, z), _turn * new Vector3(wide, 0, 0), new Vector3(0, tall, 0), _turn * new Vector3(0, 0, deep),
                    bevel);

            public void Build()
            {
                const float tall = SpeakerTall - SpeakerPlinth, mid = SpeakerPlinth + tall / 2, half = SpeakerBoard / 2;
                Block(Dark, 0, SpeakerPlinth / 2, -0.005f, SpeakerWide - 0.03f, SpeakerPlinth, SpeakerDeep - 0.04f);
                foreach (int side in new[] { -1, 1 })
                    Block(Veneer, side * (SpeakerWide / 2 - half), mid, 0, SpeakerBoard, tall, SpeakerDeep);
                foreach (float y in new[] { SpeakerPlinth + half, SpeakerTall - half })
                    Block(Veneer, 0, y, 0, Inside, SpeakerBoard, SpeakerDeep);
                Block(Veneer, 0, mid, half - SpeakerDeep / 2, Inside, tall - 2 * SpeakerBoard, SpeakerBoard, 0);

                // up the baffle: each has a strip of it to itself, and what is left over is above the tweeter
                float foot = SpeakerPlinth + SpeakerBoard;
                Port(Cut(ref foot, 0.13f, 0.034f), 0.034f);
                for (int i = 0; i < 2; i++) Driver(Cut(ref foot, 0.24f, 0.106f), 0.106f, 0.033f, 0.045f, 28);
                Driver(Cut(ref foot, 0.155f, 0.066f), 0.066f, 0.020f, 0.022f, 20);
                Driver(Cut(ref foot, 0.12f, 0.046f), 0.046f, 0.015f, 0.008f, 20);
                Sheet(P(-Inside / 2, foot, Front), P(Inside / 2, foot, Front), P(Inside / 2, SpeakerTall - SpeakerBoard, Front),
                    P(-Inside / 2, SpeakerTall - SpeakerBoard, Front));
                Block(Steel, 0.076f, SpeakerPlinth + 0.05f, Front + 0.0015f, 0.052f, 0.016f, 0.003f, 0.001f);
            }

            void Sheet(Vector3 a, Vector3 b, Vector3 c, Vector3 d) => _shell._built.Quad(a.ToFloat3(), b.ToFloat3(), c.ToFloat3(),
                d.ToFloat3(), (_turn * Vector3.forward).ToFloat3(), Vector3.up.ToFloat3(), Baffle);

            /// <summary>a strip of the baffle from `foot` up with a round hole for a part of this radius, whose rim laps the
            /// hole's edge; the hole's middle, with `foot` moved on to the next strip</summary>
            float Cut(ref float foot, float tall, float radius)
            {
                const int sides = 24; // in eights, so that the strip's corners are on it
                float y = foot + tall / 2, hole = radius - 0.005f;
                for (int i = 0; i < sides; i++)
                {
                    var (a, d) = Spoke(i, y, tall, hole);
                    var (b, c) = Spoke(i + 1, y, tall, hole);
                    Sheet(a, b, c, d);
                }
                foot += tall;
                return y;
            }

            /// <summary>from the hole's edge to the strip's, the same share of the way round both</summary>
            (Vector3 hole, Vector3 edge) Spoke(int i, float y, float tall, float hole)
            {
                float a = i * Mathf.PI / 12, x = Mathf.Cos(a), up = Mathf.Sin(a), most = Math.Max(Math.Abs(x), Math.Abs(up));
                return (P(hole * x, y + hole * up, Front), P(Inside / 2 * x / most, y + tall / 2 * up / most, Front));
            }

            void Turned(float y, Coat coat, int sides, params (double, double)[] edge) =>
                _shell._built.Turned(P(0, y, Front).ToFloat3(), (_turn * Vector3.forward).ToFloat3(), edge, sides, coat);

            /// <summary>a metal rim, the rubber roll in it, the cone and its dust cap; `r` is the rim's outside</summary>
            void Driver(float y, float r, float cap, float depth, int sides)
            {
                float rim = r * 0.90f, roll = r * 0.17f, cone = rim - roll;
                Turned(y, Steel, sides, (r, 0), (r, 0.005), (rim, 0.006), (rim, 0.001));
                Turned(y, Dark, sides, (rim, 0.001), (rim - roll * 0.3f, 0.008), (rim - roll * 0.7f, 0.008), (cone, 0));
                Turned(y, Paper, sides, (cone, 0), (cap, -depth));
                Turned(y, Cap, sides, (cap, -depth), (cap * 0.7f, cap * 0.35f - depth), (0, cap * 0.5f - depth));
            }

            void Port(float y, float r) => Turned(y, Dark, 20, (r, 0), (r, 0.004), (r - 0.006f, 0.004), (r - 0.009f, -0.06), (0, -0.06));
        }
    }
}
