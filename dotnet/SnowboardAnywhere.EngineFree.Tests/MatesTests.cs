using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Game.Audio.Dsp;
using SnowboardAnywhere.Game.People;
using SnowboardAnywhere.Game.Ride;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;
using SimRider = SnowboardAnywhere.Sim.Rider;

namespace SnowboardAnywhere.EngineFree.Tests
{
    /// <summary>
    /// The three fast locals on Vail's own runs: they come out of sight, ride faster than the crowd, go by a rider who holds his line
    /// without touching him, and leave alone everything that is not theirs.
    /// </summary>
    public sealed class MatesTests
    {
        const double Dt = 1 / 60.0;

        /// <summary>a player drawn down a steep run at a steady pace, his place across it a function of time</summary>
        sealed class Ride
        {
            readonly RideSession _session;
            readonly CrowdLine _line;
            readonly double _speed;
            double _s = 5, _t;

            public Mates Mates { get; }
            public SimRider Player => _session.Rider;
            /// <summary>m right of the line, and how fast it changes</summary>
            public Func<double, (double off, double across)> Across = _ => (0, 0);
            public MateFrame Frame = MateFrame.Live;
            public bool Over => _s > _line.Length - 20;

            public Ride(uint seed, double speed = 12)
            {
                var reader = PackReader.Load(Repo.PackDir("vail"));
                _session = new RideSession(new PackStream(reader, _ => { }));
                _speed = speed;
                var lines = new CrowdLines(reader.Features);
                _line = lines.Lines.Where(l => l.Length > 1200 && Drop(reader, l) > 0.14 && Drop(reader, l) < 0.5)
                    .OrderByDescending(l => l.Length).Skip((int)seed).First();
                Mates = new Mates(lines, _session.Ground, _session.RiderGround, _session.Colliders.Collider, seed)
                {
                    Enabled = true, Soon = true,
                };
                _line.At(0, out double x, out double y, out double tx, out double ty);
                _session.Place(x, y, Math.Atan2(tx, ty), false);
            }

            static double Drop(PackReader reader, CrowdLine l)
            {
                var p = reader.Features.Runs[l.Run].Points;
                return p[0].Length < 3 ? 0 : Math.Abs(p[0][2] - p[^1][2]) / l.Length;
            }

            /// <summary>the player moved on, and the camera's way; <see cref="Mates"/> not stepped yet</summary>
            public (double x, double y) Move()
            {
                _s += _speed * Dt;
                _t += Dt;
                _line.Bend(_s, out double x, out double y, out double tx, out double ty);
                var (off, across) = Across(_t);
                var p = Player;
                p.X = x + ty * off;
                p.Y = y - tx * off;
                p.Z = _session.Ground.groundHeight(p.X, p.Y);
                p.Vx = tx * _speed + ty * across;
                p.Vy = ty * _speed - tx * across;
                p.Speed = Geom2D.Length(p.Vx, p.Vy);
                p.Crashed = 0;
                p.OnGround = true;
                _session.Surround(p.X, p.Y);
                return (tx, ty);
            }

            public void Step()
            {
                var (tx, ty) = Move();
                Mates.Step(Dt, Player, tx, ty, Frame, null);
            }
        }

        static (double, double) Turns(double t) => (3.5 * Math.Sin(t * 1.57), 3.5 * 1.57 * Math.Cos(t * 1.57));

        [TestCase(0u)] [TestCase(3u)] [TestCase(8u)]
        public void ARiderWhoHoldsHisLineIsNeverTouched(uint seed)
        {
            var ride = new Ride(seed) { Across = Turns };
            double fastest = 0;
            int falls = 0;
            while (!ride.Over)
            {
                ride.Step();
                foreach (var m in ride.Mates.Out)
                {
                    fastest = Math.Max(fastest, m.Body.Speed);
                    if (m.Body.Crashed > 0) falls++;
                }
            }
            Assert.Multiple(() =>
            {
                Assert.That(ride.Mates.Meetings, Is.GreaterThan(0));
                Assert.That(ride.Mates.Shoves + ride.Mates.Falls, Is.Zero);
                Assert.That(falls, Is.Zero, "nobody in a tree");
                Assert.That(fastest, Is.GreaterThan(16).And.LessThan(30), "past the crowd's 13.8 m/s");
            });
        }

        [Test]
        public void TheyComeWhereThePlayerDoesNotSee()
        {
            var ride = new Ride(3);
            var known = new HashSet<MateRider>();
            int came = 0;
            while (!ride.Over)
            {
                ride.Step();
                var p = ride.Player;
                var eye = new CrowdEye(p.Pack, p.X, p.Y, p.Z, p.Vx / p.Speed, p.Vy / p.Speed);
                foreach (var m in ride.Mates.Out)
                    if (known.Add(m))
                    {
                        came++;
                        Assert.False(eye.Sees(m.Body.X, m.Body.Y), $"{m.Style.Who} came in sight");
                    }
                known.RemoveWhere(m => !ride.Mates.Out.Contains(m));
            }
            Assert.That(came, Is.GreaterThan(0));
        }

        /// <summary>"on your left" and he comes by on the left, whatever room he found on the way</summary>
        [TestCase(0u)] [TestCase(3u)] [TestCase(8u)]
        public void HeComesByOnTheSideHeCalled(uint seed)
        {
            var ride = new Ride(seed) { Across = Turns };
            var behind = new HashSet<MateRider>();
            while (!ride.Over)
            {
                ride.Step();
                foreach (var m in ride.Mates.Out)
                {
                    if (m.Ahead < 0 && m.Phase == MatePhase.Pass) behind.Add(m);
                    else if (behind.Remove(m) && m.Ahead >= 0 && m.Called != 0)
                        Assert.That(m.Right * m.Called, Is.GreaterThan(0), $"{m.Style.Who} called {m.Called}");
                }
            }
        }

        /// <summary>passes and all, a frame of theirs without a touch leaves the player's own ride as it was, bit for bit</summary>
        [Test]
        public void ThePlayersRideIsNotTheirs()
        {
            var ride = new Ride(3) { Across = Turns };
            while (!ride.Over)
            {
                var (tx, ty) = ride.Move();
                var p = ride.Player;
                var was = State(p);
                ride.Mates.Step(Dt, p, tx, ty, MateFrame.Live, null);
                Assert.AreEqual(was, State(p));
            }
            Assert.That(ride.Mates.Meetings, Is.GreaterThan(0));
        }

        static object State(SimRider p) => (p.X, p.Y, p.Z, p.Vx, p.Vy, p.Vz, p.Speed, p.Heading, p.Edge, p.LandingShock, p.Crashed,
            p.LastHit, p.HitSpeed);

        [Test]
        public void NobodyComesInATrialAndThoseOutRideOff()
        {
            var barred = new Ride(3) { Frame = MateFrame.Barred };
            while (!barred.Over) barred.Step();
            Assert.That(barred.Mates.Meetings, Is.Zero);

            var ride = new Ride(3);
            // near him: one still far back and out of sight is let go at once
            bool Near(MateRider m) => Geom2D.Length(m.Body.X - ride.Player.X, m.Body.Y - ride.Player.Y) < 40;
            while (!ride.Mates.Out.Any(Near) && !ride.Over) ride.Step();
            ride.Frame = MateFrame.Barred;
            ride.Step();
            ride.Step();
            Assert.That(ride.Mates.Out.Select(m => m.Phase), Is.Not.Empty.And.All.EqualTo(MatePhase.Leave));
        }

        [Test]
        public void TheOneYouRideAsIsNotOutThere()
        {
            foreach (var style in MateStyle.All)
            {
                var ride = new Ride(3);
                ride.Mates.RiddenAs = style.Who;
                while (!ride.Over)
                {
                    ride.Step();
                    Assert.False(ride.Mates.Out.Any(m => m.Style.Who == style.Who));
                }
            }
        }

        /// <summary>a swerve into one of them, put beside the player by hand: a shove when it is soft, both down when it is hard</summary>
        [TestCase(4, MateTouch.Shove)] [TestCase(12, MateTouch.Down)]
        public void ASwerveIntoHimCosts(double across, MateTouch expected)
        {
            var (mate, player) = Beside(swerves: true);
            double speed = Geom2D.Length(player.Vx, player.Vy);
            Aim(mate, player, across);
            Assert.AreEqual(expected, new MateHits().Touch(mate, player));
            Assert.Multiple(() =>
            {
                Assert.That(Geom2D.Length(player.Vx, player.Vy), Is.LessThan(speed + across), "it costs speed");
                Assert.That(player.Crashed > 0, Is.EqualTo(expected == MateTouch.Down));
            });
        }

        [Test]
        public void HeThrowsHimselfDownForARiderWhoHeldHisLine()
        {
            var (mate, player) = Beside(swerves: false);
            Aim(mate, player, 12);
            var (vx, vy) = (player.Vx, player.Vy);
            Assert.AreEqual(MateTouch.Bail, new MateHits().Touch(mate, player));
            Assert.That(mate.Body.Crashed, Is.GreaterThan(0));
            Assert.AreEqual((vx, vy, 0.0), (player.Vx, player.Vy, player.Crashed));
        }

        /// <summary>one of them out behind a player who has ridden straight, and then not</summary>
        static (MateRider, SimRider) Beside(bool swerves)
        {
            double from = double.PositiveInfinity;
            var ride = new Ride(3) { Across = t => t < from ? (0, 0) : (5 * (t - from), 5) };
            double t = 0;
            while (ride.Mates.Out.Count == 0 && !ride.Over) { ride.Step(); t += Dt; }
            for (int i = 0; i < 180; i++) { ride.Step(); t += Dt; }
            if (swerves) from = t;
            for (int i = 0; i < 25; i++) ride.Step();
            var mate = ride.Mates.Out[0];
            Assert.AreEqual(swerves, mate.Swerved);
            return (mate, ride.Player);
        }

        /// <summary>half a metre to his right, the player going at him at this speed</summary>
        static void Aim(MateRider mate, SimRider player, double across)
        {
            double v = player.Speed, rx = player.Vy / v, ry = -player.Vx / v;
            mate.Body.X = player.X + rx * 0.5;
            mate.Body.Y = player.Y + ry * 0.5;
            mate.Body.Z = player.Z;
            mate.Body.Vx = player.Vx;
            mate.Body.Vy = player.Vy;
            mate.Body.Crashed = 0;
            player.Vx += rx * across;
            player.Vy += ry * across;
        }

        [Test]
        public void YouHearHimComing()
        {
            var noise = new Rng(3);
            var clip = new WindClip(Enumerable.Range(0, 48000).Select(_ => (float)noise.next() - 0.5f).ToArray(), 1, 48000);
            var world = new WorldSound(48000, new WorldTakes(_ => new[] { clip, clip }), 1) { Log = new List<(WorldSlot, V3, double)>() };
            var sounds = new MateSounds();
            var ride = new Ride(3);
            double warned = 0;
            bool passed = false;
            while (!ride.Over && !passed)
            {
                ride.Step();
                var p = ride.Player;
                world.Listen(new Ear(new V3(p.X, p.Y, p.Z + 2), new V3(p.Vx / p.Speed, p.Vy / p.Speed, 0), new V3(0, 0, 1)));
                sounds.Step(ride.Mates, world);
                world.Step();
                if (world.Loudest > 0.02) warned += Dt;
                passed = ride.Mates.Out.Any(m => m.Ahead > 0 && m.Phase != MatePhase.Wait);
            }
            Assert.True(passed);
            Assert.That(warned, Is.GreaterThan(1), "s of edge noise before he is by");
            Assert.That(world.Log.Select(h => h.slot), Does.Contain(WorldSlot.Whistle));
        }

        [Test]
        public void TheWhistleIsASound()
        {
            var takes = Whistle.Takes().ToList();
            Assert.That(takes, Has.Count.GreaterThanOrEqualTo(2));
            foreach (var t in takes)
            {
                Assert.That(t.Samples.All(float.IsFinite));
                Assert.That(t.Samples.Max(Math.Abs), Is.InRange(0.5f, 2f));
            }
        }
    }
}
