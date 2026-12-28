using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using SnowboardAnywhere.Game.Audio.Dsp;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.RideSounds
{
    /// <summary>
    /// One clip per sound, through the shipped RideAudio: render &lt;takes folder of .f32 files&gt; &lt;output folder&gt;. Each clip is
    /// raw float32 mono at 48 kHz, at the default Effects volume; listen.py decodes the takes, runs this and makes the MP3s.
    /// </summary>
    static class Program
    {
        const int Rate = 48000, Fps = 60;
        const double Volume = 0.8;

        static int Main(string[] args)
        {
            string world = args.Length == 3 ? args[2] : null;
            if (args.Length != 2 && world != "lifts" && world != "mountain")
            {
                Console.Error.WriteLine("render <takes folder> <output folder> [lifts|mountain]");
                return 1;
            }
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var takes = new SoundTakes(folder => Clips(Path.Combine(args[0], folder)));
            Console.WriteLine($"takes ready in {clock.ElapsedMilliseconds} ms");
            Directory.CreateDirectory(args[1]);
            if (world != null)
            {
                var worlds = new WorldTakes(folder => Clips(Path.Combine(args[0], folder)));
                if (world == "lifts") LiftClip.All(worlds, takes, args[1]);
                else MountainClip.All(worlds, takes, args[1]);
                return 0;
            }
            foreach (var clip in Clip.All)
            {
                Write(Path.Combine(args[1], clip.Name + ".f32"), Render(clip, new RideAudio(Rate, new Rng(1).next, takes, 7)));
                Write(Path.Combine(args[1], "old-" + clip.Name + ".f32"), Render(clip, new RideAudio(Rate, new Rng(1).next)));
            }
            return 0;
        }

        static IEnumerable<WindClip> Clips(string folder) => !Directory.Exists(folder)
            ? Enumerable.Empty<WindClip>()
            : Directory.GetFiles(folder, "*.f32").OrderBy(f => f).Select(f => new WindClip(Read(f), 1, Rate));

        static float[] Read(string path)
        {
            var bytes = File.ReadAllBytes(path);
            var samples = new float[bytes.Length / 4];
            Buffer.BlockCopy(bytes, 0, samples, 0, samples.Length * 4);
            return samples;
        }

        static void Write(string path, float[] samples)
        {
            var bytes = new byte[samples.Length * 4];
            Buffer.BlockCopy(samples, 0, bytes, 0, bytes.Length);
            File.WriteAllBytes(path, bytes);
        }

        static float[] Render(Clip clip, RideAudio audio)
        {
            if (audio.Board != null) audio.Board.Groomed = clip.Groomed;
            int per = Rate / Fps, lead = Fps; // a second first, so the levels are up
            var left = new float[per];
            var right = new float[per];
            var output = new float[(int)(clip.Seconds * Fps) * per];
            var ride = new ScriptedRide();
            for (int f = -lead; f < output.Length / per; f++)
            {
                clip.Ride(ride, Math.Max(0, f / (double)Fps));
                audio.Update(ride, 1.0 / Fps);
                audio.synth.Render(left, right, 0, per);
                if (f < 0) continue;
                for (int i = 0; i < per; i++) output[f * per + i] = (float)(0.5 * (left[i] + right[i]) * Volume);
            }
            if (audio.synth.Faults > 0) throw new InvalidOperationException($"{clip.Name}: {audio.synth.Faults} faults");
            return output;
        }
    }
}
