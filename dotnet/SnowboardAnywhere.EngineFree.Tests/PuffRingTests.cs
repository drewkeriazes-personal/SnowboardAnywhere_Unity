using System;
using NUnit.Framework;
using SnowboardAnywhere.Game.Vfx;
using SnowboardAnywhere.Game.World;

namespace SnowboardAnywhere.EngineFree.Tests
{
    /// <summary><see cref="PuffRing"/>: TS Puffs.emit's draws, the closed form against TS's per-frame step, the ring, its upload</summary>
    public sealed class PuffRingTests
    {
        static readonly Float3 At = new Float3(10, 20, 30);

        [Test]
        public void ABurstDrawsAsTsEmitDoes()
        {
            var ring = new PuffRing(7);
            var b = PuffBurst.Confetti;
            ring.Emit(At, b);
            Assert.AreEqual(b.Count, ring.Emitted, "its count");
            for (int i = 0; i < b.Count; i++)
            {
                var r = ring.Ring[i];
                foreach (var (p, c) in new[] { (r.P0.X, At.X), (r.P0.Y, At.Y), (r.P0.Z, At.Z) })
                    Assert.That(Math.Abs(p - c), Is.LessThanOrEqualTo(b.Spread / 2 + 1e-4), "within the spread's box");
                float out2 = (float)Math.Sqrt(r.V0.X * r.V0.X + r.V0.Z * r.V0.Z);
                Assert.That(out2, Is.LessThanOrEqualTo(b.Speed * 1.2f + 1e-4f), "outward at most 1.2 of the speed");
                float vMax = b.Speed * 1.2f + 1e-4f;
                Assert.That(r.V0.Y, Is.InRange(-vMax + b.Up * 0.5f, vMax + b.Up * 1.5f), "up 0.5 to 1.5 of Up");
                Assert.That(r.Life, Is.InRange(b.Life * 0.6f - 1e-5f, b.Life * 1.4f + 1e-5f), "life 0.6 to 1.4 of it");
                Assert.That(Array.IndexOf(b.Colors, r.Color), Is.GreaterThanOrEqualTo(0), "one of its colours");
                Assert.AreEqual(b.Drag, r.Drag, "its drag");
            }
            var gallop = new PuffRing(1);
            gallop.Emit(At, PuffBurst.Gallop, PuffBurst.Gallop.Count + 4);
            Assert.AreEqual(14, gallop.Emitted, "a gallop at 4 m/s: 10 + floor(speed)");
        }

        [Test]
        public void ColoursAreThreeJsLinear()
        {
            var c = PuffBurst.Linear(0x9ec1a0);
            Assert.AreEqual(0.341914f, c.X, 1e-5, "0x9e (three.js SRGBToLinear)");
            Assert.AreEqual(0.533276f, c.Y, 1e-5, "0xc1");
            Assert.AreEqual(0.351533f, c.Z, 1e-5, "0xa0");
            Assert.AreEqual(new Float3(1, 1, 1), PuffBurst.Linear(0xffffff), "white stays white");
            Assert.AreEqual(0.00030353f, PuffBurst.Linear(0x010000).X, 1e-7, "the linear toe under 0.04045");
        }

        [Test]
        public void TheClosedFormFollowsTsFrameStepToTheEndOfEachLife()
        {
            var ring = new PuffRing(3);
            foreach (var b in new[] { PuffBurst.Gallop, PuffBurst.Tree, PuffBurst.YetiGone, PuffBurst.Confetti, PuffBurst.Burp })
                ring.Emit(At, b);
            const float dt = 1 / 60f;
            // the error in frames of the particle's own travel: TS's semi-implicit step runs about a frame off the true curve
            double worst = 0;
            for (int i = 0; i < ring.Emitted; i++)
            {
                var r = ring.Ring[i];
                // TS Puffs.update: drag on every axis, then the fall on y, then the move; hidden once life runs out
                Float3 p = r.P0, v = r.V0;
                float life = r.Life, t = 0;
                while (true)
                {
                    life -= dt;
                    t += dt;
                    if (life <= 0) break;
                    float f = (float)Math.Exp(-dt * r.Drag);
                    v = new Float3(v.X * f, v.Y * f - 3 * dt, v.Z * f);
                    p = p + v * dt;
                    Assert.True(PuffRing.IsAlive(r, t), $"particle {i} alive at {t:F3} of {r.Life:F3}");
                    worst = Math.Max(worst, (PuffRing.At(r, t) - p).Magnitude / ((r.V0.Magnitude + 3) * dt));
                }
                Assert.False(PuffRing.IsAlive(r, r.Life), $"particle {i} gone at its own life");
                Assert.False(PuffRing.IsAlive(r, -0.01f), $"particle {i} not yet born");
            }
            Assert.That(worst, Is.LessThan(1.25), "within 1.25 frames' travel of TS's 60 Hz step (10 cm for fast confetti), to the end");
        }

        [Test]
        public void TheRingWrapsAndUploadsEachSlotOnce()
        {
            var ring = new PuffRing(1);
            Assert.AreEqual((0, 0), ring.Unsent, "nothing yet");
            ring.Emit(At, PuffBurst.Burp);
            Assert.AreEqual((0, 70), ring.Unsent, "the burst's slots");
            ring.Sent();
            Assert.AreEqual((70, 0), ring.Unsent, "sent");
            for (int k = 0; k < 42; k++) ring.Emit(At, PuffBurst.Burp); // 2940 more: 3010 in all, past the end
            Assert.AreEqual(10, ring.Head, "wrapped");
            Assert.AreEqual((70, 2940), ring.Unsent, "one range from the last send, wrapping");
            ring.Sent();
            for (int k = 0; k < 50; k++) ring.Emit(At, PuffBurst.Burp); // more than a lap
            Assert.AreEqual((ring.Head, PuffRing.Max), ring.Unsent, "past a lap: all of it once");
        }

        [Test]
        public void ClearDropsEveryParticleAndSendsTheRing()
        {
            var ring = new PuffRing(1);
            ring.Emit(At, PuffBurst.YetiGone);
            ring.Sent();
            ring.Advance(0.1f);
            Assert.That(ring.Time, Is.LessThan(ring.LiveUntil), "alive");
            ring.Clear();
            Assert.That(ring.Time, Is.GreaterThanOrEqualTo(ring.LiveUntil), "nothing alive to draw");
            for (int i = 0; i < 60; i++) Assert.False(PuffRing.IsAlive(ring.Ring[i], 0.1f), $"particle {i} gone");
            Assert.AreEqual(PuffRing.Max, ring.Unsent.count, "the cleared ring goes up whole");
        }

        [Test]
        public void ABurstWithNoColoursOrNoCountEmitsNothing()
        {
            var ring = new PuffRing(1);
            ring.Emit(At, new PuffBurst(10, new Float3[0], 1, 1, 1, 1, 1));
            ring.Emit(At, new PuffBurst(10, null, 1, 1, 1, 1, 1));
            ring.Emit(At, PuffBurst.Tree, 0);
            Assert.AreEqual(0, ring.Emitted);
        }

        [Test]
        public void TheTreePuffAndTheExitCloudStandWhereTsPutsThem()
        {
            var ring = new PuffRing(5);
            ring.Tree(100, 200, 50, 70);
            for (int i = 0; i < 25; i++)
            {
                var (x, y, z) = WorldFrame.ToPack(ring.Ring[i].P0);
                Assert.That(Math.Abs(x - 100), Is.LessThanOrEqualTo(0.61), "at the trunk");
                Assert.That(Math.Abs(y - 200), Is.LessThanOrEqualTo(0.61), "at the trunk");
                Assert.That(z, Is.InRange(50 + 2 - 0.61, 50 + 5 + 0.61), "2 to 5 m up it from the ground");
            }
            ring.Tree(100, 200, double.NaN, 70);
            Assert.That(WorldFrame.ToPack(ring.Ring[25].P0).z, Is.InRange(70 + 2 - 0.61, 70 + 5 + 0.61), "no ground: the monster's height");
            ring.YetiGone(0, 0, 10);
            Assert.That(WorldFrame.ToPack(ring.Ring[50].P0).z, Is.InRange(11.6 - 0.71, 11.6 + 0.71), "1.6 m over the yeti");
            Assert.AreEqual(110, ring.Emitted, "25 + 25 + 60");
        }
    }
}
