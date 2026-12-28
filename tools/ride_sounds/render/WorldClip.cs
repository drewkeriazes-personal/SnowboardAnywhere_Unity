using System;
using System.Diagnostics;
using System.IO;
using SnowboardAnywhere.Game.Audio.Dsp;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.RideSounds
{
    /// <summary>
    /// Sounds with a place, heard from an ear that moves, through the shipped WorldSound. Raw float32 stereo at 48 kHz, at the
    /// default Effects volume.
    /// </summary>
    static class WorldClip
    {
        const int Rate = 48000, Fps = 60, Per = Rate / Fps;
        const double Volume = 0.8;

        /// <param name="board">the board's takes for a ride on groomed snow at 12 m/s under it, or null for none</param>
        /// <param name="ask">asks the world for its sounds at a time, from a second before the clip</param>
        public static void Render(string name, double seconds, Func<double, V3> ear, WorldTakes takes, SoundTakes board, string output,
            V3 facing, Action<double, WorldSound> ask)
        {
            var world = new WorldSound(Rate, takes, 7);
            var ride = board == null ? null : new RideAudio(Rate, new Rng(1).next, board, 7);
            var rider = new ScriptedRide { speed = 12 };
            rider.snow.groomed = 1;
            float[] left = new float[Per], right = new float[Per], under = new float[Per], over = new float[Per];
            var busy = new Stopwatch();
            using var file = new BinaryWriter(File.Create(Path.Combine(output, name + ".f32")));
            for (int f = -Fps; f < seconds * Fps; f++) // a second first, so the levels are up
            {
                world.Listen(new Ear(ear(Math.Max(0, f / (double)Fps)), facing, new V3(0, 0, 1)));
                ask(f / (double)Fps, world);
                world.Step();
                Array.Clear(left, 0, Per);
                Array.Clear(right, 0, Per);
                busy.Start();
                world.Render(left, right, Per);
                busy.Stop();
                ride?.Update(rider, 1.0 / Fps);
                ride?.synth.Render(under, over, 0, Per);
                for (int i = 0; f >= 0 && i < Per; i++)
                {
                    file.Write((float)((left[i] + under[i]) * Volume));
                    file.Write((float)((right[i] + over[i]) * Volume));
                }
            }
            if (world.Faults > 0) throw new InvalidOperationException($"{name}: {world.Faults} faults");
            Console.WriteLine($"{name}: {100 * busy.Elapsed.TotalSeconds / (seconds + 1):F2} % of a core");
        }
    }
}
