using System;
using System.Collections.Generic;

namespace SnowboardAnywhere.Game.Monster
{
    /// <summary>
    /// The eat sequence's clock, steps, pose numbers and cues without UnityEngine (port of the timeline in
    /// game/src/world/Eat.ts): grab -> lift -> rip (the pop, a puff of snow and confetti, and unless gentle the rider torn in
    /// half) -> unhinge the jaw -> bite one (the rider, or its top half, gone) -> bite two (the legs gone) -> spit the board
    /// out -> burp -> fade, then done and the EATEN card.
    /// The first half second of real time runs at 0.3x. <see cref="MonsterEat"/> turns the numbers into the pose.
    /// </summary>
    public sealed class EatTimeline
    {
        public enum Step { Grab, Lift, Rip, Jaw, Bite1, Bite2, Spit, Burp, Fade, Done }

        /// <summary>
        /// what happens once at a point of the sequence: the grab's roar; the rip's pop (with its puffs); a bite's gulp;
        /// the board spat out; the burp (with its cloud); the fade's sting
        /// </summary>
        public enum Cue { Roar, Pop, Gulp, Spit, Burp, Sting }

        /// <summary>each step's length (s), in <see cref="Step"/> order</summary>
        static readonly float[] Lengths = { 0.5f, 1.0f, 0.5f, 0.8f, 0.7f, 0.8f, 0.6f, 1.1f, 0.7f };
        /// <summary>TS's cue points: past this far into the step (the fade's at its start)</summary>
        static readonly (Step step, float u, Cue cue)[] Points =
        {
            (Step.Rip, 0.3f, Cue.Pop), (Step.Bite1, 0.75f, Cue.Gulp), (Step.Bite2, 0.75f, Cue.Gulp),
            (Step.Spit, 0.3f, Cue.Spit), (Step.Burp, 0.15f, Cue.Burp), (Step.Fade, 0, Cue.Sting),
        };
        /// <summary>the first half second (real s) runs at 0.3x</summary>
        const float SlowFor = 0.5f, SlowRate = 0.3f;
        /// <summary>the cue points of the rip's pop and of each bite's gulp, in <see cref="Points"/></summary>
        const int Rip = 0, BiteOne = 1, BiteTwo = 2;

        float real;
        int fired;

        /// <summary>seconds into the sequence, on its clock</summary>
        public float Clock { get; private set; }
        /// <summary>the cues fired and not yet taken, oldest first: the owner plays them and clears the list</summary>
        public readonly List<Cue> Cues = new List<Cue>();
        /// <summary>
        /// the rip has torn the rider in half (unless gentle): 0.15 s into the rip step, at the pop (TS `ripped`, its `>=`
        /// read as the pop's `>`, so the halves and the pop come on the same frame)
        /// </summary>
        public bool Torn => fired > Rip;
        /// <summary>the first bite has swallowed the rider (or, torn, its top half)</summary>
        public bool RiderGone => fired > BiteOne;
        /// <summary>the second bite has swallowed the legs</summary>
        public bool LegsGone => fired > BiteTwo;
        public bool Done => Clock >= Start(Step.Done);

        /// <summary>a new catch: the clock at 0, in slow motion, with the grab's roar (TS Eat.start)</summary>
        public void Begin()
        {
            Clock = real = 0;
            fired = 0;
            Cues.Clear();
            Cues.Add(Cue.Roar);
        }

        /// <summary>a frame: the clock on (0.3x for the first half second), then each cue point it passed; the scaled dt</summary>
        public float Advance(float dt)
        {
            real += dt;
            float sdt = real < SlowFor ? dt * SlowRate : dt;
            Clock += sdt;
            // every point passed fires, even one a long frame jumped (TS's per-step check would miss it)
            for (; fired < Points.Length; fired++)
            {
                var (step, u, cue) = Points[fired];
                float at = Start(step) + u * Lengths[(int)step];
                if (u > 0 ? Clock <= at : Clock < at) break;
                Cues.Add(cue);
            }
            return sdt;
        }

        static float Start(Step s)
        {
            float t = 0;
            for (int i = 0; i < (int)s; i++) t += Lengths[i];
            return t;
        }

        /// <summary>the step at clock `t` and how far through it (0..1)</summary>
        public static (Step step, float u) At(float t)
        {
            float s = 0;
            for (int i = 0; i < Lengths.Length; i++)
            {
                if (t < s + Lengths[i]) return ((Step)i, (t - s) / Lengths[i]);
                s += Lengths[i];
            }
            return (Step.Done, 1);
        }

        static float Smooth(float a, float b, float x)
        {
            float t = Math.Max(0, Math.Min(1, (x - a) / (b - a)));
            return t * t * (3 - 2 * t);
        }

        /// <summary>
        /// the monster's pose numbers at clock `t` (TS Eat.update): the lean in, the head pitch and the jaw (0..1, past 0.5 it
        /// stretches), each hand's raise (0 chest high .. 1 a metre up) and pull to the mouth (0..1), the hands' spread
        /// (0 together .. 1 apart), and the belly pat in the burp (its push out, m; NaN none)
        /// </summary>
        public static EatPose Pose(float t)
        {
            var (step, u) = At(t);
            var p = new EatPose { Jaw = 0.1f, Spread = step == Step.Grab || step == Step.Lift ? 0 : 1, Pat = float.NaN };
            switch (step)
            {
                case Step.Grab: p.Lean = 1 - u; break;
                case Step.Lift: p.LRaise = p.RRaise = Smooth(0, 1, u); break;
                case Step.Rip: p.LRaise = p.RRaise = 1; break;
                case Step.Jaw:
                    p.LRaise = p.RRaise = 1; p.HeadPitch = 0.9f * Smooth(0, 1, u); p.Jaw = Smooth(0, 1, u);
                    break;
                case Step.Bite1:
                    p.LRaise = p.RRaise = 1; p.HeadPitch = 0.9f;
                    p.Jaw = u < 0.6f ? 1 : 1 - Smooth(0.6f, 0.85f, u) * 0.8f;
                    p.RMouth = Smooth(0, 0.5f, u);
                    break;
                case Step.Bite2:
                    p.LRaise = 1; p.RRaise = 0.3f; p.HeadPitch = 0.9f;
                    p.Jaw = u < 0.1f ? 0.3f : u < 0.6f ? 0.3f + 0.7f * Smooth(0.1f, 0.3f, u) : 1 - Smooth(0.6f, 0.85f, u) * 0.8f;
                    p.LMouth = Smooth(0.1f, 0.55f, u); p.RMouth = 1;
                    break;
                case Step.Spit:
                    p.HeadPitch = -0.3f * (float)Math.Sin(u * Math.PI); p.Jaw = 0.5f * (float)Math.Sin(u * Math.PI);
                    p.LRaise = p.RRaise = 0.3f;
                    break;
                case Step.Burp:
                    p.HeadPitch = 0.5f * Smooth(0, 0.3f, u) * (1 - Smooth(0.7f, 1, u));
                    p.Jaw = 0.4f * Smooth(0, 0.3f, u) * (1 - Smooth(0.6f, 1, u));
                    p.LRaise = p.RRaise = 0.1f;
                    if (u > 0.4f) p.Pat = 0.08f * Math.Abs((float)Math.Sin((u - 0.4f) * 12));
                    break;
                default: p.LRaise = p.RRaise = 0.1f; break;
            }
            return p;
        }
    }

    /// <summary>the eat pose's numbers at a moment (<see cref="EatTimeline.Pose"/>)</summary>
    public struct EatPose
    {
        public float Lean, HeadPitch, Jaw, LRaise, RRaise, LMouth, RMouth, Spread, Pat;
    }
}
