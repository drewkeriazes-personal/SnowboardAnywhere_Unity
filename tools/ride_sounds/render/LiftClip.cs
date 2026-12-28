using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using SnowboardAnywhere.Game.Audio.Dsp;
using SnowboardAnywhere.Game.Lifts;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.RideSounds
{
    /// <summary>
    /// A lift heard from the snow, through the shipped LiftSounds and WorldSound: a high-speed chair due north, 600 m long, 200 m
    /// up. Raw float32 stereo at 48 kHz, at the default Effects volume.
    /// </summary>
    static class LiftClip
    {
        const int Rate = 48000, Fps = 60, Per = Rate / Fps;
        const double Volume = 0.8, Head = 2.5;

        static double Ground(double y) => 2900 + y / 3;

        static LiftRuntime Chair() => LiftRuntime.Build(new LiftFeature
        {
            Name = "Clip Express", Type = "chair_lift", Stations = new[] { new[] { 0, 0, Ground(0) }, new[] { 0, 600, Ground(600) } },
            Towers = Enumerable.Range(1, 9).Select(i => new[] { 0, i * 60.0, Ground(i * 60), 12 }).ToArray(),
        }, (x, y) => double.NaN, JsonConvert.DeserializeObject<LiftTowerRule>(
            "{\"spacing\":60,\"gondolaHeight\":14,\"chairHeight\":12,\"gondolaTypes\":[\"gondola\"]}"));

        /// <summary>writes every clip into <paramref name="output"/> and prints what the world's sounds cost to render</summary>
        public static void All(WorldTakes world, SoundTakes board, string output)
        {
            // riding south past the bottom station at 12 m/s, 10 m to its west, so it goes by on the left; then with the board under it
            V3 Past(double t) => new V3(-10, 90 - 12 * t, Ground(90 - 12 * t) + Head);
            Render("lift-station-pass", 15, Past, world, null, output);
            Render("lift-station-pass-riding", 15, Past, world, board, output);
            Render("lift-station-stand", 10, t => new V3(-6, -4, Ground(-4) + Head), world, null, output);
            Render("lift-tower-stand", 30, t => new V3(-4, 300, Ground(300) + Head), world, null, output);
            // across under the line beside a tower
            V3 Under(double t) => new V3(-60 + 8 * t, 295, Ground(295) + Head);
            Render("lift-tower-under-riding", 15, Under, world, board, output, new V3(1, 0, 0));
        }

        static void Render(string name, double seconds, Func<double, V3> ear, WorldTakes takes, SoundTakes board, string output,
            V3? facing = null)
        {
            var world = new WorldSound(Rate, takes, 7);
            var sounds = new LiftSounds(new Rng(11).next);
            var lift = new[] { Chair() };
            var ride = board == null ? null : new RideAudio(Rate, new Rng(1).next, board, 7);
            var rider = new ScriptedRide { speed = 12 };
            rider.snow.groomed = 1;
            float[] left = new float[Per], right = new float[Per], under = new float[Per], over = new float[Per];
            var busy = new Stopwatch();
            using var file = new BinaryWriter(File.Create(Path.Combine(output, name + ".f32")));
            for (int f = -Fps; f < seconds * Fps; f++) // a second first, so the levels are up
            {
                var forward = facing ?? new V3(0, -1, 0);
                world.Listen(new Ear(ear(Math.Max(0, f / (double)Fps)), forward, new V3(0, 0, 1)));
                sounds.Step(lift, _ => true, 40 + f / (double)Fps, null, world);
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
