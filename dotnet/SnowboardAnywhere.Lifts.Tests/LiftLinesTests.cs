using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.EngineFree.Tests;
using SnowboardAnywhere.Game.Lifts;
using SnowboardAnywhere.Game.Ride;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Lifts.Tests
{
    /// <summary>
    /// The chairlift mazes' rules: built once the 1 m ground under them is in and the rider is within 900 m, each rope span a
    /// wall in the rider's collider (ColliderFeed), the corral a boarding gate, and the setting turning the walls and gate
    /// off. Needs the packs (SBA_PACKS, else packs/ beside the checkout); a missing pack is skipped.
    /// </summary>
    public sealed class LiftLinesTests
    {
        readonly ConcurrentQueue<string> _errors = new ConcurrentQueue<string>();

        [TearDown]
        public void NoTileFailed() => Assert.That(_errors, Is.Empty, "tiles that failed to load");

        /// <summary>a pack's stream, its lifts at level 0, and the shipped wall store with every span it was given</summary>
        sealed class World
        {
            public PackStream Stream;
            public LiftNetwork Lifts;
            public ColliderFeed Feed = new ColliderFeed();
            public List<double[]> Spans = new List<double[]>();
            public LiftLineColliders Colliders;
        }

        World Open(string slug)
        {
            var w = new World { Stream = new PackStream(PackReader.Load(Repo.PackDir(slug)), _errors.Enqueue) };
            w.Lifts = new LiftNetwork(w.Stream, Repo.Contract.LiftTowers, LiftRide.BOARD_RANGE, null);
            w.Colliders = new LiftLineColliders
            {
                Wall = (x1, y1, x2, y2, z0, z1) =>
                {
                    w.Spans.Add(new[] { x1, y1, x2, y2, z0, z1 });
                    return w.Feed.Wall(x1, y1, x2, y2, z0, z1);
                },
                SetWall = w.Feed.SetWall,
                Blocked = w.Feed.Collider.blocked,
            };
            return w;
        }

        static void Build(World w, LiftLines lines, LiftRuntime near) =>
            Repo.Until(() => !lines.Maintain(near.bottom[0], near.bottom[1]), () => w.Stream.Apply(), "the ground under the maze");

        static bool AtARope(World w, double[] span) =>
            w.Feed.Collider.blocked((span[0] + span[2]) / 2, (span[1] + span[3]) / 2, span[4] + 0.5, 0.2);

        [Test]
        public void MazeRopesAreColliderFeedWalls()
        {
            var w = Open("vail");
            var lines = new LiftLines(w.Stream, w.Lifts.All, w.Colliders);
            var pete = w.Lifts.All.First(l => l.feature.Name == "Pete's Express Lift");
            Build(w, lines, pete);
            Assert.That(w.Spans.Count, Is.GreaterThan(20), "rope spans near Pete's Express");
            Assert.IsTrue(AtARope(w, w.Spans[0]), "a rider at a rope is blocked");
            Assert.IsTrue(lines.InGate(pete, pete.bottom[0], pete.bottom[1]), "the loading point is in the gate");
            lines.SetEnabled(false);
            Assert.IsFalse(AtARope(w, w.Spans[0]), "the setting off drops the ropes");
            TestContext.Progress.WriteLine($"LiftLinesTests: {w.Spans.Count} rope walls within 900 m of Pete's Express");
        }

        static LiftRuntime Express(World w) => w.Lifts.All.Single(l => l.feature.Name == "Synth Express");

        [Test]
        public void AMazeBuildsOnlyWithin900m()
        {
            var w = Open("synth");
            var lines = new LiftLines(w.Stream, w.Lifts.All, w.Colliders);
            var express = Express(w);
            double[] b = express.bottom;
            Assert.IsFalse(lines.Maintain(b[0] + 901, b[1]), "901 m away: nothing asked for");
            Assert.That(w.Spans, Is.Empty, "no ropes");
            Assert.IsFalse(lines.InGate(express, b[0], b[1]), "no maze, no gate");
            Build(w, lines, express);
            Assert.That(w.Spans, Is.Not.Empty, "built within 900 m");
            Assert.IsTrue(lines.InGate(express, b[0], b[1]), "the loading point is in the gate");
            int spans = w.Spans.Count;
            Assert.IsFalse(lines.Maintain(b[0], b[1]), "built once");
            Assert.That(w.Spans.Count, Is.EqualTo(spans), "no second set of walls");
        }

        [Test]
        public void TheGateIsTheCorralNotTheWholeSlope()
        {
            var w = Open("synth");
            var lines = new LiftLines(w.Stream, w.Lifts.All, w.Colliders);
            var express = Express(w);
            Build(w, lines, express);
            double[] b = express.bottom, t = express.top;
            Assert.IsFalse(lines.InGate(express, (b[0] + t[0]) / 2, (b[1] + t[1]) / 2), "half way up the line");
            Assert.IsFalse(lines.InGate(express, b[0] + 200, b[1] + 200), "200 m off to the side");
        }

        [Test]
        public void TheSettingOffDropsTheRopesAndTheGate()
        {
            var w = Open("synth");
            var lines = new LiftLines(w.Stream, w.Lifts.All, w.Colliders);
            var express = Express(w);
            Build(w, lines, express);
            double[] b = express.bottom;
            lines.SetEnabled(false);
            Assert.IsFalse(lines.Enabled);
            Assert.IsFalse(lines.InGate(express, b[0], b[1]), "no gate");
            Assert.IsFalse(lines.Maintain(b[0], b[1]), "nothing to build or wait for");
            Assert.That(w.Spans.Where(s => AtARope(w, s)), Is.Empty, "every rope wall off");
            lines.SetEnabled(true);
            Assert.That(w.Spans.All(s => AtARope(w, s)), "every rope wall back");
            Assert.IsTrue(lines.InGate(express, b[0], b[1]), "the gate back");
        }

        [Test]
        public void NoCollidersStillBuildsTheMazes()
        {
            var w = Open("synth");
            var lines = new LiftLines(w.Stream, w.Lifts.All, null);
            var express = Express(w);
            Build(w, lines, express);
            Assert.IsTrue(lines.InGate(express, express.bottom[0], express.bottom[1]), "built, with no walls anywhere");
            lines.SetEnabled(false);
            lines.SetEnabled(true);
        }
    }
}
