using System;
using System.Collections.Generic;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.Audio.Dsp
{
    /// <summary>
    /// Two fingers in the mouth: the whistle a rider gives from behind to say he is coming by. Made here, with no recording: a tone
    /// that slides from note to note, a little unsteady, in the breath it is blown with.
    /// </summary>
    public static class Whistle
    {
        const int Rate = 48000;
        /// <summary>the breath against the tone, and how wide it is round it</summary>
        const double Breath = 0.16, Wobble = 0.006, WobbleHz = 7;
        /// <summary>s: the swell and the end of each note</summary>
        const double Rise = 0.018, Fall = 0.05;

        /// <summary>a note: its length (s), and the pitch it slides from and to (Hz)</summary>
        readonly struct Note
        {
            public readonly double Seconds, From, To;
            public Note(double seconds, double from, double to) { Seconds = seconds; From = from; To = to; }
        }

        /// <summary>the gap between two notes (s)</summary>
        const double Gap = 0.045;

        static readonly Note[][] Calls =
        {
            new[] { new Note(0.13, 1500, 2350), new Note(0.3, 2400, 1750) },
            new[] { new Note(0.1, 1900, 2200), new Note(0.1, 1900, 2250), new Note(0.24, 2050, 2600) },
            new[] { new Note(0.34, 1450, 2500) },
        };

        public static IEnumerable<WindClip> Takes()
        {
            var noise = new Rng(11);
            foreach (var call in Calls) yield return new WindClip(Blow(call, noise), 1, Rate);
        }

        static float[] Blow(Note[] call, Rng noise)
        {
            double length = Gap * call.Length;
            foreach (var n in call) length += n.Seconds;
            var samples = new float[(int)(length * Rate)];
            int at = 0;
            double phase = 0, air = 0;
            foreach (var n in call)
            {
                int count = (int)(n.Seconds * Rate);
                for (int i = 0; i < count; i++)
                {
                    double t = (double)i / Rate, u = Geom2D.SmoothStep(t, 0, n.Seconds);
                    double hz = (n.From + (n.To - n.From) * u) * (1 + Wobble * Math.Sin(2 * Math.PI * WobbleHz * t));
                    phase += 2 * Math.PI * hz / Rate;
                    air += (2 * noise.next() - 1 - air) * 0.35;
                    double loud = Math.Min(1, t / Rise) * Math.Min(1, (n.Seconds - t) / Fall);
                    samples[at + i] = (float)(loud * (Math.Sin(phase) + 0.12 * Math.Sin(2 * phase) + Breath * air));
                }
                at += count + (int)(Gap * Rate);
            }
            return samples;
        }
    }
}
