using System;
using System.Collections.Generic;
using System.Linq;

namespace SnowboardAnywhere.Game.Audio.Dsp
{
    /// <summary>
    /// The board's sounds, each a folder of recordings (<see cref="SoundTakes.FolderOf(BoardSlot)"/>). The steady ones, up to
    /// Wind, play as long as the ride asks for them; the rest are hits.
    /// </summary>
    public enum BoardSlot { Powder, PowderPush, Groomed, Carve, Ice, Brake, Wind, LandPowder, LandGroomed, LandIce }

    /// <summary>What the rider says, each a folder of recordings; an empty one is silent</summary>
    public enum VoiceSlot { Breath, GruntSmall, GruntBig, HardBreathing, Whoa, Oof, Laugh }

    /// <summary>One recording, mono, levelled, at <see cref="Rate"/> Hz</summary>
    public sealed class Take
    {
        /// <summary>s of a steady take's tail crossfaded into its head, so a read may run past its end</summary>
        const double Seam = 0.15;
        /// <summary>a hit starts where it first reaches this share of its peak: silence before it would play late</summary>
        const float Onset = 0.05f;
        /// <summary>the peak a hit or a voice is levelled to</summary>
        public const float HitPeak = 0.9f;
        /// <summary>s: how closely the evening out follows a recording's level</summary>
        const double Follows = 0.03;
        /// <summary>the RMS a steady take is levelled to, through its sound's own band</summary>
        public const double SteadyRms = 0.2;

        public Take(float[] samples, double rate)
        {
            Samples = samples;
            Rate = rate;
        }

        public float[] Samples { get; }
        public double Rate { get; }
        public double Seconds => Samples.Length / Rate;

        /// <summary>null for a missing, empty or silent recording, or one with a sample that is not a number</summary>
        public static Take Hit(in WindClip clip)
        {
            var mono = clip.Mono();
            if (mono == null) return null;
            float peak = 0;
            foreach (float x in mono) peak = Math.Max(peak, Math.Abs(x)); // Math.Max keeps a NaN
            if (!(peak > 1e-4f) || float.IsInfinity(peak)) return null;
            int from = Array.FindIndex(mono, x => Math.Abs(x) >= Onset * peak);
            return new Take(mono.Skip(from).Select(x => x * HitPeak / peak).ToArray(), clip.Rate);
        }

        /// <summary>null as <see cref="Hit"/>; evened out and levelled by what is left of it in <paramref name="band"/></summary>
        public static Take Steady(in WindClip clip, SnowBand band)
        {
            var mono = clip.Mono();
            if (mono == null || mono.Length < 64) return null;
            var looped = WindBed.Seamless(mono, (int)Math.Min(Seam * clip.Rate, mono.Length / 4));
            var heard = band.Keep(looped, clip.Rate);
            double level = Rms(heard);
            if (!(level > 1e-6) || double.IsInfinity(level)) return null;
            Even(looped, heard, level, band.Even, clip.Rate);
            float gain = (float)(SteadyRms / Rms(heard));
            for (int i = 0; i < looped.Length; i++) looped[i] *= gain;
            return new Take(looped, clip.Rate);
        }

        /// <summary>
        /// one to be played from its start to its end: only levelled, as <see cref="Steady"/> levels, its loud and quiet left as
        /// they are; null as <see cref="Hit"/>, and for one under a second
        /// </summary>
        public static Take Whole(in WindClip clip, SnowBand band)
        {
            var mono = clip.Mono();
            if (mono == null || mono.Length < clip.Rate) return null;
            double level = Rms(band.Keep(mono, clip.Rate));
            if (!(level > 1e-6) || double.IsInfinity(level)) return null;
            return new Take(Array.ConvertAll(mono, x => (float)(x * SteadyRms / level)), clip.Rate);
        }

        static double Rms(float[] x)
        {
            double sum = 0;
            foreach (float s in x) sum += (double)s * s;
            return Math.Sqrt(sum / x.Length);
        }

        /// <summary>
        /// turns <paramref name="loop"/>, and <paramref name="heard"/> (it, in its band), down where it is heard over
        /// <paramref name="level"/> and up where under, by <paramref name="amount"/> of the difference, no more than 12 dB up
        /// </summary>
        static void Even(float[] loop, float[] heard, double level, double amount, double rate)
        {
            int block = Math.Max(1, (int)(rate * Follows / 8)), n = (loop.Length + block - 1) / block;
            double keep = Math.Exp(-1 / 8.0), wanted = level * level;
            var power = new double[n];
            for (int b = 0; b < n; b++)
            {
                int from = b * block, to = Math.Min(from + block, loop.Length);
                for (int i = from; i < to; i++) power[b] += (double)heard[i] * heard[i] / (to - from);
            }
            // two laps each way: the follower is ahead of a knock as well as behind it, and the loop's ends agree
            var follow = (double[])power.Clone();
            double held = 0;
            for (int i = 0; i < 2 * n; i++) follow[i % n] = held = Math.Max(power[i % n], held * keep);
            held = 0;
            for (int i = 2 * n - 1; i >= 0; i--) follow[i % n] = held = Math.Max(follow[i % n], held * keep);
            var gain = Array.ConvertAll(follow, p => Math.Pow(wanted / Math.Max(wanted / 16, p), amount / 2));
            for (int i = 0; i < loop.Length; i++)
            {
                double at = Math.Max(0, (double)i / block - 0.5);
                int b = Math.Min((int)at, n - 1);
                float g = (float)(gain[b] + (gain[Math.Min(b + 1, n - 1)] - gain[b]) * (at - (int)at));
                loop[i] *= g;
                heard[i] *= g;
            }
        }

        /// <summary>the sample at <paramref name="at"/> (0 up to the length), linear between samples and round the end</summary>
        public float Read(double at)
        {
            int i = (int)at, j = i + 1 == Samples.Length ? 0 : i + 1;
            return Samples[i] + (Samples[j] - Samples[i]) * (float)(at - i);
        }
    }

    /// <summary>
    /// Every recording the ride plays, by slot. A slot takes any number of files under any names, so swapping a stand-in for
    /// a recording of a real board is a file dropped in its folder, never a code change.
    /// </summary>
    public sealed class SoundTakes
    {
        /// <summary>under a Resources folder</summary>
        public const string Root = "RideSounds";
        /// <summary>the slots before this one are steady</summary>
        public const int Steady = (int)BoardSlot.LandPowder;

        static readonly string[] BoardFolders =
            { "powder", "powder-push", "groomed", "carve", "ice", "brake", "wind", "land-powder", "land-groomed", "land-ice" };
        static readonly string[] VoiceFolders = { "breath", "grunt-small", "grunt-big", "hard-breathing", "whoa", "oof", "laugh" };

        readonly Take[][] _board, _voice;

        /// <param name="load">a folder's recordings; none for a folder that is missing or empty</param>
        public SoundTakes(Func<string, IEnumerable<WindClip>> load)
        {
            _board = Fill(BoardFolders.Length, i => load(FolderOf((BoardSlot)i))
                .Select(c => i < Steady ? Take.Steady(c, SnowBand.Of((BoardSlot)i)) : Take.Hit(c)));
            _voice = Fill(VoiceFolders.Length, i => load(FolderOf((VoiceSlot)i)).Select(c => Take.Hit(c)));
            LiftRumble = Fill(1, _ => load(WorldTakes.FolderOf(WorldSlot.LiftMotor))
                .Select(c => Take.Steady(c, SnowBand.LiftRumble.Before(Dsp.LiftRumble.Speed))))[0];
            LiftClunk = Fill(1, _ => load(WorldTakes.FolderOf(WorldSlot.LiftClunk)).Select(c => Take.Hit(c)))[0];
        }

        /// <summary>each slot's takes, without the ones that will not play (null)</summary>
        internal static Take[][] Fill(int slots, Func<int, IEnumerable<Take>> takes) =>
            Enumerable.Range(0, slots).Select(i => takes(i).Where(t => t != null).ToArray()).ToArray();

        public static string FolderOf(BoardSlot slot) => $"{Root}/{BoardFolders[(int)slot]}";
        public static string FolderOf(VoiceSlot slot) => $"{Root}/voice/{VoiceFolders[(int)slot]}";

        /// <summary>the rider's own chair over a tower: the recordings every other chair plays</summary>
        public Take[] LiftClunk { get; }
        /// <summary>the lifts' motor, levelled for the roll under the rider's own chair (<see cref="Dsp.LiftRumble"/>)</summary>
        public Take[] LiftRumble { get; }

        public Take[] Of(BoardSlot slot) => _board[(int)slot];
        public Take[] Of(VoiceSlot slot) => _voice[(int)slot];
    }

    /// <summary>
    /// Which of a slot's takes comes next: any but the last one, so nothing is heard twice running. A slot with one take
    /// either sits out every other time (the voice) or repeats it (a hit, which its pitch and level still change).
    /// </summary>
    public sealed class TakePicker
    {
        readonly bool _sitsOut;
        int _last = -1;

        public TakePicker(bool sitsOut) { _sitsOut = sitsOut; }

        /// <summary>an index under <paramref name="count"/>, or -1 to stay quiet; <paramref name="random"/> is 0 up to 1</summary>
        public int Next(int count, double random)
        {
            if (count <= 0) return -1;
            if (count == 1) return _last = _sitsOut && _last == 0 ? -1 : 0;
            bool any = _last < 0 || _last >= count;
            int i = Math.Min((int)(random * (any ? count : count - 1)), count - 1);
            if (!any && i >= _last) i++;
            return _last = i;
        }
    }
}
