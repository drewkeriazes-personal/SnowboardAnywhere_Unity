using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Game.Audio.Dsp;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Audio.Tests
{
    /// <summary>
    /// A sound with a place on the mountain, through what <see cref="WorldSound"/> renders: its side, its distance, which
    /// sounds get a voice, and that nothing asked for is nothing heard.
    /// </summary>
    public class WorldSoundTests
    {
        const int SR = 48000, Frame = SR / 60;
        static readonly V3 North = new V3(0, 1, 0), Up = new V3(0, 0, 1);

        static WorldTakes Noise() => new WorldTakes(_ => new[] { SoundTakesTests.Noise(2), SoundTakesTests.Noise(2, seed: 4) });

        static WorldTakes Tone(double hz) => new WorldTakes(_ => new[]
            { new WindClip(Enumerable.Range(0, 2 * SR).Select(i => (float)(0.3 * Math.Sin(2 * Math.PI * hz * i / SR))).ToArray(), 1, SR) });

        static WorldSound At(V3 ear, WorldTakes takes = null)
        {
            var world = new WorldSound(SR, takes ?? Noise(), 7);
            world.Listen(new Ear(ear, North, Up));
            return world;
        }

        /// <summary>what is heard over these frames, each asked for by <paramref name="frame"/></summary>
        static (float[] left, float[] right) Hear(WorldSound world, int frames, Action<int> frame = null)
        {
            var left = new float[frames * Frame];
            var right = new float[left.Length];
            float[] l = new float[Frame], r = new float[Frame];
            for (int f = 0; f < frames; f++)
            {
                frame?.Invoke(f);
                world.Step();
                Array.Clear(l, 0, Frame);
                Array.Clear(r, 0, Frame);
                world.Render(l, r, Frame);
                l.CopyTo(left, f * Frame);
                r.CopyTo(right, f * Frame);
            }
            return (left, right);
        }

        static double Rms(float[] x) => Math.Sqrt(x.Sum(s => (double)s * s) / x.Length);

        static (double left, double right) Level((float[] left, float[] right) heard) =>
            (Rms(heard.left[Frame..]), Rms(heard.right[Frame..]));

        /// <summary>how high the sound sits: its zero crossings a second</summary>
        static double Crossings(float[] x) => x.Zip(x.Skip(1), (a, b) => a * b < 0 ? 1 : 0).Sum() * (double)SR / x.Length;

        static (double left, double right) Motor(V3 at)
        {
            var world = At(default);
            Hear(world, 30, _ => world.Keep(1, WorldSlot.LiftMotor, at, 0.2));
            return Level(Hear(world, 90, _ => world.Keep(1, WorldSlot.LiftMotor, at, 0.2)));
        }

        [Test]
        public void ASoundIsOnTheSideItIsOn()
        {
            var (left, right) = Motor(new V3(20, 5, 0));
            Assert.That(right, Is.GreaterThan(3 * left), "to the east, facing north");
            (left, right) = Motor(new V3(-20, 5, 0));
            Assert.That(left, Is.GreaterThan(3 * right), "to the west");
            (left, right) = Motor(new V3(0, 20, 0));
            Assert.That(left, Is.EqualTo(right).Within(1e-3 * right), "ahead");
        }

        [Test]
        public void ASoundFadesAndDullsWithDistance()
        {
            double was = double.PositiveInfinity, sharp = double.PositiveInfinity;
            foreach (double metres in new[] { 12.0, 30, 60, 120 })
            {
                var world = At(default);
                var heard = Hear(world, 90, _ => world.Keep(1, WorldSlot.LiftMotor, new V3(0, metres, 0), 0.2)).left[(30 * Frame)..];
                double level = Rms(heard), high = Crossings(heard);
                Assert.That(level, Is.InRange(1e-5, was * 0.6), $"quieter at {metres} m");
                Assert.That(high, Is.LessThan(sharp), $"duller at {metres} m");
                (was, sharp) = (level, high);
            }
            double reach = WorldTakes.CarryOf(WorldSlot.LiftMotor).Reach;
            var far = At(default);
            var gone = Hear(far, 60, _ => far.Keep(1, WorldSlot.LiftMotor, new V3(0, reach, 0), 1));
            Assert.That(Rms(gone.left), Is.Zero, "and then nothing");
        }

        /// <summary>straight above and at the ear itself there is no side; riding under a tower, the sound crosses over evenly</summary>
        [Test]
        public void PassingUnderASoundNeverFlipsItAcross()
        {
            foreach (var place in new[] { new V3(0, 0, 12), default })
            {
                var (left, right) = Motor(place);
                Assert.That(left, Is.EqualTo(right).Within(1e-3 * right));
                Assert.That(left, Is.GreaterThan(1e-3));
            }
            var (l, r) = Motor(new V3(0.5, 0, 12));
            Assert.That(r / l, Is.InRange(1.0, 1.2), "half a metre to the side");
        }

        [Test]
        public void AHitArrivesAsLateAsSoundTravels()
        {
            var world = At(default);
            world.Hit(WorldSlot.LiftClunk, new V3(0, 66, 0), 1, delay: 0.1);
            var (left, _) = Hear(world, 40);
            int first = Array.FindIndex(left, x => x != 0);
            Assert.That(first / (double)SR, Is.EqualTo(0.1 + 66 / WorldSound.SpeedOfSound).Within(0.005));
        }

        [Test]
        public void OnlyTheLoudestSteadySoundsPlay()
        {
            double Six(int asked) // six alike in a row, further and further away; the nearest four alone sound the same
            {
                var world = At(default, Tone(500));
                void Ask(int _) { for (int i = 0; i < asked; i++) world.Keep(i, WorldSlot.LiftMotor, new V3(0, 20 + i * 20, 0), 0.2); }
                return Rms(Hear(world, 60, Ask).left);
            }
            Assert.That(Six(6), Is.EqualTo(Six(4)).Within(1e-9));
        }

        /// <summary>two in turn the louder by a little, for the last voice: the one playing keeps it, so it never fades</summary>
        [Test]
        public void SoundsAsLoudAsEachOtherDoNotTradeAVoice()
        {
            double Leaning(bool rival) // how much stronger the west is than the east
            {
                var world = At(default);
                void Ask(int f)
                {
                    for (int i = 1; i < WorldSound.Voices; i++) world.Keep(i, WorldSlot.LiftMotor, new V3(0, 12, 0), 0.5);
                    world.Keep(10, WorldSlot.LiftMotor, new V3(-20, 0, 0), f % 2 == 0 ? 0.2 : 0.19);
                    if (rival && f > 0) world.Keep(11, WorldSlot.LiftMotor, new V3(20, 0, 0), f % 2 == 0 ? 0.19 : 0.2);
                }
                var (left, right) = Hear(world, 120, Ask);
                return Rms(left) * Rms(left) - Rms(right) * Rms(right);
            }
            Assert.That(Leaning(rival: true), Is.GreaterThan(0.5 * Leaning(rival: false)).And.GreaterThan(0));
        }

        /// <summary>a voice that goes from one sound to another, and back, fades each way: no click</summary>
        [Test]
        public void ChangingSoundsNeverSteps()
        {
            const double Hz = 400;
            var world = At(default, Tone(Hz));
            void Ask(int f)
            {
                var (first, east) = f / 40 % 2 == 0 ? (0, 12) : (100, -12);
                for (int i = 0; i < WorldSound.Voices; i++) world.Keep(first + i, WorldSlot.LiftMotor, new V3(east, i, 0), 0.2);
            }
            var (left, _) = Hear(world, 240, Ask);
            double peak = left.Max(x => Math.Abs(x)), steepest = left.Zip(left.Skip(1), (a, b) => Math.Abs(b - a)).Max();
            Assert.That(peak, Is.GreaterThan(0.01));
            Assert.That(steepest, Is.LessThan(1.5 * peak * 2 * Math.PI * Hz / SR), "no faster than the tone itself moves");
            double[] loud = Enumerable.Range(39, 20).Select(f => Rms(left[(f * Frame)..((f + 1) * Frame)])).ToArray();
            Assert.That(loud[2], Is.GreaterThan(0.3 * loud[0]), "still going, a moment after the change");
            Assert.That(loud.Min(), Is.LessThan(0.2 * loud[0]), "gone before the other comes in");
        }

        /// <summary>a screen came up: what was playing fades, and then there is nothing at all</summary>
        [Test]
        public void AFrameThatAsksForNothingGoesSilent()
        {
            var world = At(default);
            Hear(world, 30, _ => world.Keep(1, WorldSlot.LiftMotor, new V3(0, 5, 0), 0.2));
            var (left, right) = Hear(world, 60);
            Assert.That(left.Take(Frame).Any(x => x != 0), "it fades, and is not cut");
            Assert.That(left.Concat(right).Where((_, i) => i % left.Length > 15 * Frame), Is.All.Zero);
            Assert.That(world.Loudest, Is.Zero);
        }

        [Test]
        public void ABadNumberIsIgnoredAndTheRestPlaysOn()
        {
            var world = At(default);
            void Good() => world.Keep(1, WorldSlot.LiftMotor, new V3(0, 12, 0), 0.2);
            Hear(world, 30, _ => Good());
            var heard = Hear(world, 60, f =>
            {
                foreach (double bad in new[] { double.NaN, double.PositiveInfinity, double.NegativeInfinity })
                {
                    world.Listen(new Ear(new V3(bad, 0, 0), North, Up));
                    world.Listen(new Ear(default, new V3(0, bad, 0), Up));
                    world.Keep(2, WorldSlot.LiftMotor, new V3(0, bad, 0), 0.2);
                    world.Keep(3, WorldSlot.LiftMotor, new V3(0, 12, 0), bad);
                    world.Keep(4, WorldSlot.LiftMotor, new V3(0, 12, 0), 0.2, bad);
                    world.Hit(WorldSlot.LiftClunk, new V3(bad, 0, 0), 1);
                    world.Hit(WorldSlot.LiftClunk, new V3(0, 12, 0), bad);
                    world.Hit(WorldSlot.LiftClunk, new V3(0, 12, 0), 1, bad);
                }
                Good();
            });
            Assert.That(heard.left.Concat(heard.right).All(x => !float.IsNaN(x) && !float.IsInfinity(x)));
            Assert.That(Level(heard).left, Is.GreaterThan(1e-3), "the good one plays on");
            Assert.That(world.Faults, Is.Zero);
        }

        [Test]
        public void ASlotWithNoRecordingsIsSilent()
        {
            var world = At(default, new WorldTakes(_ => new WindClip[] { default }));
            var (left, right) = Hear(world, 30, _ =>
            {
                world.Keep(1, WorldSlot.LiftMotor, new V3(0, 5, 0), 0.2);
                world.Hit(WorldSlot.LiftClunk, new V3(0, 5, 0), 1);
            });
            Assert.That(left.Concat(right), Is.All.Zero);
        }

        [Test]
        public void TheAmbienceVolumeTurnsItDownAndOff()
        {
            double At(double level)
            {
                var world = WorldSoundTests.At(default);
                world.Level = level;
                void Ask(int _) => world.Keep(1, WorldSlot.LiftMotor, new V3(0, 5, 0), 0.2);
                Hear(world, 60, Ask);
                if (level == 0) world.Hit(WorldSlot.LiftClunk, new V3(0, 5, 0), 1);
                return Rms(Hear(world, 60, Ask).left);
            }
            Assert.That(At(0.5), Is.EqualTo(0.5 * At(1)).Within(1).Percent);
            Assert.That(At(0), Is.Zero);
            Assert.That(At(double.NaN), Is.Zero);
        }

        /// <summary>a skip to the top of a lift: a clunk still on its way from the bottom is not heard up there</summary>
        [Test]
        public void AHitOnItsWayIsLeftBehind()
        {
            var world = At(default);
            Hear(world, 30);
            world.Hit(WorldSlot.LiftClunk, new V3(0, 12, 0), 1, delay: 0.7);
            world.Listen(new Ear(new V3(0, 1000, 0), North, Up));
            var (left, right) = Hear(world, 120);
            Assert.That(left.Concat(right), Is.All.Zero);
        }

        [Test]
        public void EveryWorldSlotHasItsOwnFolderAndReach()
        {
            var slots = Enum.GetValues(typeof(WorldSlot)).Cast<WorldSlot>().ToArray();
            Assert.That(slots.Select(WorldTakes.FolderOf), Is.Unique.And.All.StartsWith("WorldSounds/"));
            foreach (var slot in slots) Assert.That(WorldTakes.CarryOf(slot).Reach, Is.GreaterThan(WorldTakes.CarryOf(slot).Near));
            foreach (var slot in slots.Take(WorldTakes.Steady)) Assert.That(SnowBand.Of(slot).High, Is.GreaterThan(SnowBand.Of(slot).Low));
        }
    }
}
