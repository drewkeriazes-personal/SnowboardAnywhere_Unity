using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Game.Audio.Dsp;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Audio.Tests
{
    /// <summary>Where and when a bird calls (<see cref="Birds"/>): its trees, its height, its country, the hour and the weather.</summary>
    public sealed class BirdsTests
    {
        const double Treeline = 3500, Noon = 40, Hour = 3600;
        static readonly double[] Vail = { -106.4, 39.6 };

        /// <summary>the calls over this many hours, heard from (0, 0) at a height</summary>
        static List<(WorldSlot slot, V3 at, double delay, double when)> Calls(double hours, double sun = Noon, double storm = 0,
            double height = 3000, Func<double, double, double> canopy = null, double? treeline = Treeline, double[] place = null, double dt = 1)
        {
            var clips = new[] { SoundTakesTests.Noise(0.2), SoundTakesTests.Noise(0.2, seed: 4) };
            var world = new WorldSound(48000, new WorldTakes(_ => clips), 1);
            var log = world.Log = new List<(WorldSlot slot, V3 at, double delay)>();
            world.Listen(new Ear(new V3(0, 0, height), new V3(0, 1, 0), new V3(0, 0, 1)));
            var birds = new Birds(canopy ?? ((x, y) => 1), treeline, place ?? Vail, new Rng(9).next);
            var calls = new List<(WorldSlot, V3, double, double)>();
            for (double t = 0; t < hours * Hour; t += dt)
            {
                int was = log.Count;
                birds.Step(dt, sun, storm, world);
                calls.AddRange(log.Skip(was).Select(h => (h.slot, h.at, h.delay, t)));
            }
            return calls;
        }

        static int Count(IEnumerable<(WorldSlot slot, V3 at, double delay, double when)> calls, WorldSlot slot) =>
            calls.Count(c => c.slot == slot);

        [Test]
        public void InTheTreesACallIsRareAndNeverOnTheBeat()
        {
            var calls = Calls(5);
            Assert.That(calls.Count / 5.0, Is.InRange(50, 140), "an hour");
            foreach (var slot in new[] { WorldSlot.Chickadee, WorldSlot.Jay, WorldSlot.Raven })
                Assert.That(Count(calls, slot), Is.GreaterThan(10), $"{slot}");
            var gaps = calls.Zip(calls.Skip(1), (a, b) => b.when - a.when).ToArray();
            Assert.That(gaps.Min(), Is.GreaterThanOrEqualTo(8));
            Assert.That(gaps.GroupBy(g => Math.Round(g / 2)).Max(g => g.Count()), Is.LessThan(gaps.Length / 4), "no fixed gap");
            Assert.That(calls.Select(c => (c.at.x > 0, c.at.y > 0)).Distinct().Count(), Is.EqualTo(4), "all round");
        }

        [Test]
        public void WithNoTreesThereIsOnlyARaven()
        {
            var calls = Calls(5, canopy: (x, y) => 0);
            Assert.That(calls.All(c => c.slot == WorldSlot.Raven));
            Assert.That(calls.Count / 5.0, Is.InRange(3, 30), "an hour, so mostly wind");
        }

        /// <summary>trees to the east only: every tree bird is over there</summary>
        [Test]
        public void ATreeBirdCallsFromATree()
        {
            var perched = Calls(5, canopy: (x, y) => x > 0 ? 0.8 : 0.1).Where(c => c.slot != WorldSlot.Raven).ToArray();
            Assert.That(perched, Is.Not.Empty);
            Assert.That(perched.All(c => c.at.x > 0));
        }

        [Test]
        public void EachKindKeepsToItsHeight()
        {
            var high = Calls(5, height: Treeline - 100);
            Assert.That(Count(high, WorldSlot.Chickadee), Is.GreaterThan(0));
            Assert.That(Count(high, WorldSlot.Jay), Is.Zero, "the jay lives lower");
            Assert.That(Calls(5, height: Treeline + 50).All(c => c.slot == WorldSlot.Raven), "over the treeline");
            var wooded = Calls(5, height: Treeline + 50, treeline: null);
            Assert.That(Count(wooded, WorldSlot.Jay), Is.GreaterThan(0), "no treeline: wooded to the top");
        }

        [Test]
        public void ElsewhereInTheWorldOnlyTheRavenCalls()
        {
            foreach (var place in new[] { new[] { 7.7, 46.0 }, new[] { 142.0, 43.0 }, new double[0], new[] { double.NaN, double.NaN } })
            {
                var calls = Calls(5, place: place);
                Assert.That(calls, Is.Not.Empty);
                Assert.That(calls.All(c => c.slot == WorldSlot.Raven));
            }
        }

        [Test]
        public void NoneAtNightAndFewInAStorm()
        {
            Assert.That(Calls(5, sun: -5), Is.Empty);
            Assert.That(Calls(5, sun: double.NaN), Is.Empty);
            int clear = Calls(20).Count, dawn = Calls(20, sun: 0).Count, storm = Calls(20, storm: 1).Count;
            Assert.That(dawn, Is.InRange(clear / 4, 3 * clear / 4), "the first of them at sunrise");
            Assert.That(storm, Is.InRange(1, clear / 3));
        }

        /// <summary>a stall is one chance of a call, not all it missed; a frame of no time, or of none that is a number, is none</summary>
        [Test]
        public void ALongFrameIsNotABurst()
        {
            var world = new WorldSound(48000, new WorldTakes(_ => new[] { SoundTakesTests.Noise(0.2) }), 1);
            var log = world.Log = new List<(WorldSlot slot, V3 at, double delay)>();
            var birds = new Birds((x, y) => 1, Treeline, Vail, new Rng(9).next);
            foreach (double dt in new[] { 0, double.NaN, -1e9 }) for (int i = 0; i < 1000; i++) birds.Step(dt, Noon, 0, world);
            Assert.That(log, Is.Empty);
            for (int i = 0; i < Hour; i++) birds.Step(1, Noon, 0, world);
            Assert.That(log, Is.Not.Empty, "and the clock still runs");
            log.Clear();
            birds.Step(1000 * Hour, Noon, 0, world);
            for (int i = 0; i < 7 * 60; i++) birds.Step(1 / 60.0, Noon, 0, world); // seven seconds, under the least gap
            Assert.That(log, Has.Count.LessThanOrEqualTo(1));
        }
    }
}
