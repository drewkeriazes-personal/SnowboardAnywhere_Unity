using System;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Game.Audio.Dsp;

namespace SnowboardAnywhere.Game.Audio.Tests
{
    /// <summary>
    /// Is a sound one scrape or a row of ticks, over 1 kHz? The same measures as tools/ride_sounds/listen.py. Compiled into the
    /// Unity tests (the shipped recordings) and the dotnet ones (stand-in noise).
    /// </summary>
    public sealed class Roughness
    {
        const int PerSecond = 200, Around = 40;

        /// <summary>dB from the usual level down to the level in its gaps (the lowest twentieth)</summary>
        public double Gaps { get; }
        /// <summary>jumps of 5 dB over the level round them, a second</summary>
        public double Ticks { get; }
        /// <summary>how far the level repeats itself at 2 to 20 Hz: 1 is a metronome, noise is about 0.1</summary>
        public double Beat { get; }

        public Roughness(float[] sound, int rate)
        {
            var high = new Biquad(FilterType.highpass);
            high.Set(1000, -3.01f, rate);
            int block = rate / PerSecond, n = sound.Length / block;
            var level = new double[n];
            for (int b = 0, i = 0; b < n; b++)
            {
                double power = 0;
                for (int end = i + block; i < end; i++) { float y = high.Process(sound[i]); power += y * y; }
                level[b] = 10 * Math.Log10(power / block + 1e-14);
            }
            level = level.Skip(PerSecond / 10).ToArray(); // the filter settling
            n = level.Length;
            Gaps = At(level, 0.5) - At(level, 0.05);

            var swing = level.Select((x, i) =>
            {
                int from = Math.Max(0, i - Around), to = Math.Min(n, i + Around + 1);
                return x - At(level[from..to], 0.5);
            }).ToArray();
            int ticks = 0;
            for (int i = 1; i < n - 1; i++) if (swing[i] >= 5 && swing[i] > swing[i - 1] && swing[i] >= swing[i + 1]) ticks++;
            Ticks = ticks * PerSecond / (double)n;

            double Match(int lag)
            {
                double sum = 0;
                for (int i = lag; i < n; i++) sum += swing[i] * swing[i - lag];
                return sum / (n - lag);
            }
            double all = Match(0);
            var match = Enumerable.Range(0, PerSecond / 2 + 2).Select(lag => Match(lag) / all).ToArray();
            for (int lag = PerSecond / 20; lag <= PerSecond / 2; lag++)
                if (match[lag] > match[lag - 1] && match[lag] >= match[lag + 1]) Beat = Math.Max(Beat, match[lag]);
        }

        static double At(double[] level, double share) => level.OrderBy(x => x).ElementAt((int)(share * (level.Length - 1)));

        /// <summary>the ticking ice that was turned down measured 5.5 dB, 22 a second and 0.15; the scrape 2.2, 0 and 0.13</summary>
        public void AssertOneScrape(string what)
        {
            TestContext.WriteLine($"{what}: gaps {Gaps:F1} dB, {Ticks:F1} ticks a second, beat {Beat:F2}");
            Assert.That(Gaps, Is.LessThan(4), $"{what}: the scrape has no gaps");
            Assert.That(Ticks, Is.LessThan(1), $"{what}: no ticks");
            Assert.That(Beat, Is.LessThan(0.35), $"{what}: no beat");
        }
    }
}
