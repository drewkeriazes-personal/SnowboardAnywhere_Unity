using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Game.Snow;

namespace SnowboardAnywhere.EngineFree.Tests
{
    /// <summary>
    /// The other riders' tracks (CrowdTracks) and the shared ring under them: two ski lines or one board trench per rider,
    /// each stroke joining only its own rider's sections in lanes every rider shares, the nearest Writers only, within
    /// Range, and a stop or a jump ending a stroke.
    /// </summary>
    public sealed class CrowdTracksTests
    {
        sealed class Flat : ITrackGround
        {
            public double Height(double x, double y) => 0;
            public double[] Normal(double x, double y, double[] o) { o[0] = 0; o[1] = 0; o[2] = 1; return o; }
            public double Rock(double x, double y, double z) => 0;
            public (double Groomed, double Canopy) Cover(double x, double y) => (0.75, x < 0 ? 0.5 : 0.25);
        }

        /// <summary>a lane that keeps what it was given: each section, the count it joined after, and its own count</summary>
        sealed class Lane : ISharedTrackLane
        {
            public readonly List<(TrackSection s, long after, long me)> Laid = new List<(TrackSection, long, long)>();
            public long Add(in TrackSection section, long after)
            {
                long me = Laid.Count;
                Laid.Add((section, after, me));
                return me;
            }
        }

        static CrowdTrackWriter Rider(object key, double x, double y, bool skis, double lean = 0) =>
            new CrowdTrackWriter { Key = key, X = x, Y = y, Vx = 0, Vy = 8, Lean = lean, Skis = skis, Riding = true };

        [Test]
        public void SkiersLayTwoLinesBoardersOneEachJoiningOnlyItsOwn()
        {
            Lane left = new Lane(), right = new Lane();
            var tracks = new CrowdTracks(new Flat(), left, right);
            object skier = new object(), boarder = new object();
            for (int i = 0; i < 20; i++)
                tracks.Lay(new[] { Rider(skier, 0, i * 0.5, true), Rider(boarder, 10, i * 0.5, false) }, 0, 0);
            var skierLeft = left.Laid.Where(l => l.s.X < 5).ToList();
            var boardLeft = left.Laid.Where(l => l.s.X > 5).ToList();
            Assert.That(skierLeft, Has.Count.EqualTo(10), "a section every metre of 10");
            Assert.That(right.Laid, Has.Count.EqualTo(10), "the right ski in the other lane");
            Assert.That(boardLeft, Has.Count.EqualTo(10), "the board's trench in the left lane, none in the right");
            Assert.That(right.Laid.All(r => r.s.X > 0.1), "right of travel (+y travel: +x)");
            Assert.That(skierLeft.All(l => l.s.X < -0.1), "the left ski left of it");
            Assert.That(boardLeft[0].s.HalfWidth, Is.GreaterThan(skierLeft[0].s.HalfWidth), "a board cuts wider than a ski");
            Assert.That((skierLeft[0].s.Groomed, skierLeft[0].s.Canopy, right.Laid[0].s.Canopy), Is.EqualTo((0.75f, 0.5f, 0.25f)),
                "the ground's cover under each ski");
            // interleaved in one lane, each joins its own last section and never the other rider's
            for (int i = 1; i < 10; i++)
            {
                Assert.That(skierLeft[i].after, Is.EqualTo(skierLeft[i - 1].me));
                Assert.That(boardLeft[i].after, Is.EqualTo(boardLeft[i - 1].me));
            }
            Assert.That((skierLeft[0].after, boardLeft[0].after), Is.EqualTo((-1L, -1L)), "each starts a stroke");
        }

        [Test]
        public void OnlyTheNearestWritersWithinRange()
        {
            Lane left = new Lane(), right = new Lane();
            var tracks = new CrowdTracks(new Flat(), left, right);
            var keys = Enumerable.Range(0, 30).Select(_ => new object()).ToArray();
            // 30 boarders at 5 m, 10 m ... 150 m east of the player
            var riders = keys.Select((k, i) => Rider(k, 5 * (i + 1), 0, false)).ToArray();
            tracks.Lay(riders, 0, 0);
            Assert.That(left.Laid, Has.Count.EqualTo(CrowdTracks.Writers));
            Assert.That(left.Laid.Max(l => l.s.X), Is.LessThan(5 * CrowdTracks.Writers + 1), "the nearest ones");
            var lone = new Lane();
            var far = new CrowdTracks(new Flat(), lone, new Lane());
            far.Lay(new[] { Rider(keys[0], CrowdTracks.Range + 1, 0, false) }, 0, 0);
            Assert.That(lone.Laid, Is.Empty, "none past Range");
        }

        [Test]
        public void AStopOrAJumpEndsTheStroke()
        {
            Lane left = new Lane(), right = new Lane();
            var tracks = new CrowdTracks(new Flat(), left, right);
            var k = new object();
            tracks.Lay(new[] { Rider(k, 0, 0, false) }, 0, 0);
            tracks.Lay(new[] { Rider(k, 0, 2, false) }, 0, 0);
            var stopped = Rider(k, 0, 4, false);
            stopped.Riding = false;
            tracks.Lay(new[] { stopped }, 0, 0);
            Assert.That(tracks.Strokes, Is.Zero, "stopped: its stroke ends");
            tracks.Lay(new[] { Rider(k, 0, 6, false) }, 0, 0);
            tracks.Lay(new[] { Rider(k, 0, 20, false) }, 0, 0); // a 14 m step: a join or a respawn
            Assert.That(left.Laid.Select(l => l.after), Is.EqualTo(new long[] { -1, 0, -1, -1 }));
        }

        [Test]
        public void ALeanTiltsTheGrooveOntoThatEdge()
        {
            Lane left = new Lane(), right = new Lane();
            var tracks = new CrowdTracks(new Flat(), left, right);
            tracks.Lay(new[] { Rider(new object(), 0, 0, false, 30 * Math.PI / 180) }, 0, 0);
            var s = left.Laid[0].s;
            Assert.That(s.Tilt, Is.GreaterThan(0.3f), "leaning right: the right-hand edge");
            Assert.That(s.X, Is.GreaterThan(0), "the cut under that edge");
        }

        /// <summary>the shared ring: writers interleaved join their own sections; an overwritten one starts a stroke</summary>
        [Test]
        public void ARingSharedByWriters()
        {
            var ring = new TrackRing();
            long Lay(long after)
            {
                ring.JoinAfter(after);
                ring.Lay(1);
                ring.Commit();
                return ring.Laid - 1;
            }
            long a = Lay(-1), b = Lay(-1);
            ring.JoinAfter(a);
            ring.Lay(1);
            Assert.That(ring.Commit(), Is.EqualTo(0), "A's second section joins A's first, not B's");
            long a2 = ring.Laid - 1;
            ring.JoinAfter(b);
            ring.Lay(1);
            Assert.That(ring.Commit(), Is.EqualTo(1), "and B's joins B's");
            // fill the ring until A's first section is overwritten: whoever joined it loses that join
            for (int i = ring.Count; i < TrackRing.Max; i++) Lay(-1);
            ring.Lay(1);
            Assert.That(ring.Orphaned, Is.EqualTo((int)(a2 % TrackRing.Max)), "A's second section joined the slot overwritten now");
            ring.Commit();
            ring.JoinAfter(a);
            ring.Lay(1);
            Assert.That(ring.Commit(), Is.EqualTo(-1), "a section since overwritten starts a stroke");
        }
    }
}
