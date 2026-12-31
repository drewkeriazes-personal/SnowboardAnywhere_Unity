using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.EngineFree.Tests;
using SnowboardAnywhere.Game.Audio.Dsp;
using SnowboardAnywhere.Game.Lifts;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Lifts.Tests
{
    /// <summary>
    /// What a lift says from the snow (<see cref="LiftSounds"/>), on lifts built here: a clunk for every drawn carrier over
    /// every tower and no other, the stations, and when a lift is silent.
    /// </summary>
    public sealed class LiftSoundsTests
    {
        const double Dt = 0.05;
        /// <summary>m on the map from a tower to its ropes, the most in a square corner</summary>
        const double Near = 14;

        /// <summary>a steep straight lift due north: 300 m on the map, 200 m up, so its cable is a fifth longer than the map says</summary>
        static LiftFeature Steep(string type) => new LiftFeature
        {
            Name = "Steep", Type = type, Stations = new[] { new[] { 0.0, 0, 2900 }, new[] { 0.0, 300, 3100 } },
            Towers = type == "magic_carpet" ? new double[0][]
                : new[] { 70.0, 150, 235 }.Select(y => new[] { 0, y, 2900 + y * 2 / 3, 12 }).ToArray(),
        };

        /// <summary>a gondola with a corner at its middle tower</summary>
        static LiftFeature Bent() => new LiftFeature
        {
            Name = "Bent", Type = "gondola", Stations = new[] { new[] { 0.0, 0, 2900 }, new[] { 200.0, 200, 2950 } },
            Towers = new[] { new[] { 0.0, 100, 2915, 14 }, new[] { 0.0, 200, 2930, 14 }, new[] { 100.0, 200, 2940, 14 } },
        };

        static LiftRuntime Built(LiftFeature f, Func<double, double, double> ground = null, LiftRuntime into = null) =>
            LiftRuntime.Build(f, ground ?? ((x, y) => double.NaN), Repo.Contract.LiftTowers, into);

        LiftSounds _sounds;
        WorldSound _world;
        List<(WorldSlot slot, V3 at, double delay)> _hits;
        double _clock;

        [SetUp]
        public void Quiet() => Begin(() => 0.9); // no second knock, and every clunk as late as the last

        void Begin(Func<double> random)
        {
            var noise = new Rng(3);
            var clip = new WindClip(Enumerable.Range(0, 48000).Select(_ => (float)noise.next() - 0.5f).ToArray(), 1, 48000);
            _world = new WorldSound(48000, new WorldTakes(folder => new[] { clip, clip }), 1)
                { Log = _hits = new List<(WorldSlot, V3, double)>() };
            _sounds = new LiftSounds(random);
            _clock = 0;
        }

        void Listen(double x, double y, double z) => _world.Listen(new Ear(new V3(x, y, z), new V3(0, 1, 0), new V3(0, 0, 1)));

        void Listen(double[] tower) => Listen(tower[0], tower[1], tower[2] + 2);

        void Frame(LiftRuntime lift, LiftLine ridden = null, bool shown = true, double dt = Dt)
        {
            _clock += dt;
            _sounds.Step(new[] { lift }, _ => shown, _clock, ridden, _world);
            _world.Step();
        }

        /// <summary>when a drawn carrier is nearest the tower on the map, once a carrier, over the frames to come</summary>
        static List<double> Passings(LiftRuntime lift, double[] tower, int frames)
        {
            var times = new List<double>();
            var o = new double[3];
            for (int i = 0; i < lift.nCarriers; i++)
            {
                double Away(int f)
                {
                    lift.CarrierAt(i, f * Dt, o);
                    return Geom2D.Length(o[0] - tower[0], o[1] - tower[1]);
                }
                double before = Away(0), now = Away(1);
                for (int f = 1; f < frames; f++)
                {
                    double next = Away(f + 1);
                    if (now < before && now <= next && now < Near) times.Add(f * Dt);
                    (before, now) = (now, next);
                }
            }
            times.Sort();
            return times;
        }

        [TestCase("chair_lift")] [TestCase("gondola")] [TestCase("t-bar")] [TestCase("bent")]
        public void EveryDrawnCarrierClunksOverEveryTowerAsItPasses(string type)
        {
            var lift = Built(type == "bent" ? Bent() : Steep(type));
            if (type == "chair_lift")
                Assert.That(lift.nCarriers * lift.spacing, Is.LessThan(2 * lift.length - 10), "a gap in the chairs where the loop closes");
            int frames = (int)(2.5 * 2 * lift.length / lift.speed / Dt);
            foreach (var tower in lift.towers.ToArray())
            {
                Quiet();
                Listen(tower);
                var heard = new List<double>();
                for (int f = 0; f < frames; f++)
                {
                    int was = _hits.Count;
                    Frame(lift);
                    heard.AddRange(_hits.Skip(was).Where(h => Geom2D.Length(h.at.x - tower[0], h.at.y - tower[1]) < Near)
                        .Select(h => _clock + LiftSounds.Scatter / 2));
                }
                var passed = Passings(lift, tower, frames + (int)(1 / Dt)); // with those just off the ends of the time looked at
                var seen = passed.Where(t => t > 1 && t < frames * Dt).ToList();
                heard = heard.Where(t => t > 1 && t < frames * Dt).ToList();
                Assert.That(seen, Is.Not.Empty);
                Assert.That(heard.Count, Is.EqualTo(seen.Count).Within(1), "one each, but for one on the edge of the time looked at");
                foreach (double t in heard)
                    Assert.That(passed.Min(s => Math.Abs(s - t)), Is.LessThan(0.5), $"at {t:F1} s a carrier is there");
            }
        }

        [Test]
        public void BothRopesClunkEachOnItsOwnSide()
        {
            var lift = Built(Steep("chair_lift"));
            Listen(lift.towers[1]);
            for (int f = 0; f < 1200; f++) Frame(lift);
            var sides = _hits.Select(h => Math.Round(h.at.x, 1)).Distinct().OrderBy(x => x).ToArray();
            Assert.That(sides, Is.EqualTo(new[] { -1.6, 1.6 }));
        }

        /// <summary>the chairs hang evenly; the clunks do not come evenly</summary>
        [Test]
        public void ALiftNeverTicksLikeAClock()
        {
            Begin(new Rng(5).next);
            var lift = Built(Steep("chair_lift"));
            Listen(lift.towers[1]);
            var times = new List<double>();
            for (int f = 0; f < 4000; f++)
            {
                int was = _hits.Count;
                Frame(lift);
                times.AddRange(_hits.Skip(was).Where(h => h.at.x > 0 && Math.Abs(h.at.y - 150) < 5).Select(h => _clock + h.delay));
            }
            times.Sort();
            var gaps = times.Zip(times.Skip(1), (a, b) => b - a).ToArray();
            Assert.That(gaps.Length, Is.GreaterThan(15));
            double even = lift.spacing / lift.speed;
            Assert.That(gaps.Count(g => Math.Abs(g - even) < 0.02), Is.LessThan(gaps.Length / 4), "off the beat");
            Assert.That(gaps.Count(g => g < 1), Is.GreaterThan(0), "and some knock twice");
        }

        /// <summary>boarding slides the carriers to the rider's seat, and the slide wraps round the loop: neither is a pass</summary>
        [Test]
        public void AJumpOfTheCarriersIsNotAClunk()
        {
            var lift = Built(Steep("chair_lift"));
            Listen(lift.towers[1]);
            Frame(lift);
            foreach (double jump in new[] { lift.spacing * 0.6, -lift.spacing * 0.4, 2 * lift.length, -2 * lift.length })
                for (int n = 0; n < 40; n++)
                {
                    lift.shift += jump + 0.37; // every phase of the chairs against the towers
                    Frame(lift);
                }
            Assert.That(_hits, Is.Empty);
        }

        [TestCase("chair_lift")] [TestCase("t-bar")] [TestCase("gondola")]
        public void TheLiftYouRideKeepsItsStationsAndLeavesItsTowersToTheRide(string type)
        {
            var lift = Built(Steep(type));
            Listen(lift.curve[0][0], lift.curve[0][1], lift.curve[0][2]);
            for (int f = 0; f < 1200; f++) Frame(lift, ridden: lift);
            Assert.That(_hits, Is.Empty, "the ride plays its own clunk");
            Assert.That(_world.Loudest, Is.GreaterThan(0.05), "the station is still there");
            Frame(lift);
            Assert.That(_hits.Count, Is.LessThanOrEqualTo(1), "no burst on stepping off");
            for (int f = 0; f < 1200; f++) Frame(lift);
            Assert.That(_hits, Is.Not.Empty, "off it, its towers are heard");
        }

        [Test]
        public void ASixSeatLiftsStationHumsLikeAnyExpress()
        {
            double Hum(double capacity)
            {
                Quiet();
                var f = Steep("chair_lift");
                f.Capacity = capacity;
                var lift = Built(f);
                Listen(lift.curve[0][0], lift.curve[0][1], lift.curve[0][2]);
                for (int i = 0; i < 200; i++) Frame(lift, ridden: lift); // no clunks
                return _world.Loudest;
            }
            Assert.That(Hum(3000), Is.EqualTo(Hum(2400)).Within(1e-6));
        }

        [Test]
        public void AStillOrHiddenLiftIsSilent()
        {
            var lift = Built(Steep("chair_lift"));
            Listen(lift.towers[0]);
            for (int f = 0; f < 2; f++) Frame(lift);
            Assert.That(_world.Loudest, Is.GreaterThan(0), "running");
            _hits.Clear();
            for (int f = 0; f < 400; f++) { Frame(lift, dt: 0); Assert.That(_world.Loudest, Is.Zero, "the clock stands"); }
            Frame(lift, dt: -5);
            Assert.That(_world.Loudest, Is.Zero, "the clock went back");
            for (int f = 0; f < 400; f++) { Frame(lift, shown: false); Assert.That(_world.Loudest, Is.Zero, "not drawn"); }
            Assert.That(_hits, Is.Empty);
        }

        /// <summary>a screen was up for a while: the chairs that passed meanwhile do not all clunk now</summary>
        [Test]
        public void ComingBackFromAScreenIsNotABurst()
        {
            var lift = Built(Steep("chair_lift"));
            Listen(lift.towers[1]);
            Frame(lift);
            Frame(lift, dt: 100);
            Assert.That(_hits, Is.Empty);
        }

        [Test]
        public void ACarpetHasOnlyItsMotor()
        {
            var lift = Built(Steep("magic_carpet"));
            Listen(0, 0, 2901);
            for (int f = 0; f < 200; f++) Frame(lift);
            Assert.That(_world.Loudest, Is.InRange(0.01, 0.1));
            Assert.That(_hits, Is.Empty);
        }

        [Test]
        public void FarFromALiftThereIsNothing()
        {
            var lift = Built(Steep("gondola"));
            Listen(400, 150, 3000);
            for (int f = 0; f < 1200; f++) { Frame(lift); Assert.That(_world.Loudest, Is.Zero); }
            Assert.That(_hits, Is.Empty);
        }

        /// <summary>better ground arrives and a rise in it takes a tower the line did not have: that one clunks too</summary>
        [Test]
        public void ARebuiltLiftClunksOverItsNewTowers()
        {
            var feature = Steep("chair_lift");
            var lift = Built(feature);
            Listen(0, 110, 2980);
            for (int f = 0; f < 200; f++) Frame(lift);
            int had = lift.towers.Count;
            Built(feature, (x, y) => 2900 + y * 2 / 3 + (Math.Abs(y - 110) < 10 ? 8 : 0), lift);
            Assert.That(lift.towers.Count, Is.GreaterThan(had));
            double at = lift.towers[had][1];
            _hits.Clear();
            for (int f = 0; f < 1200; f++) Frame(lift);
            Assert.That(_hits.Any(h => Math.Abs(h.at.y - at) < 3), $"over the new tower {at:F0} m up the line");
        }
    }
}
