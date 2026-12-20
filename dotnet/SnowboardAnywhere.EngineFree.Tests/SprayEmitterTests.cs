using System.IO;
using NUnit.Framework;
using SnowboardAnywhere.Game.Vfx;
using SnowboardAnywhere.Game.Vfx.EditorTools;
using SnowboardAnywhere.Game.World;

namespace SnowboardAnywhere.EngineFree.Tests
{
    /// <summary><see cref="SprayEmitter"/> against the spray golden Unity recorded, and its ring's bookkeeping</summary>
    public sealed class SprayEmitterTests
    {
        [Test]
        public void TheCoreReproducesTheRecordedParticles()
        {
            string path = Path.Combine(Repo.Root, SprayGoldenRide.Fixture);
            if (!File.Exists(path))
                Assert.Fail($"no {SprayGoldenRide.Fixture}: record it in Unity with SprayGolden.Record (its summary has the command)");
            var frames = SprayGoldenRide.Read(File.ReadAllText(path));
            Assert.AreEqual(SprayGoldenRide.Frames, frames.Count, "frames");
            var spray = new SprayEmitter(SprayGoldenRide.Seed);
            foreach (var want in frames)
            {
                int i = want.Frame;
                var s = SprayGoldenRide.At(i);
                if (s.Clear) spray.Clear();
                int from = spray.Head;
                spray.Update(SprayGoldenRide.Board(s), SprayGoldenRide.Dt);
                for (int k = 0; k < s.Emits; k++)
                {
                    var (p, v, life, size, kind) = SprayGoldenRide.Emit(i, k);
                    spray.Emit(p, v, life, size, kind);
                }
                spray.Flushed();
                Assert.AreEqual(want.Spawned, spray.Spawned, $"frame {i} spawned");
                Assert.AreEqual(want.Head, spray.Head, $"frame {i} head");
                Assert.AreEqual(GoldenHex.Of(want.Time), GoldenHex.Of(spray.Time), $"frame {i} clock");
                var got = SprayGoldenRide.NewRecords(spray.Ring, from, spray.Spawned);
                for (int k = 0; k < got.Length; k++)
                for (int c = 0; c < got[k].Length; c++)
                    Assert.AreEqual(GoldenHex.Of(want.Records[k][c]), GoldenHex.Of(got[k][c]), $"frame {i} particle {k} float {c}");
            }
        }

        static BoardSnow Carving(double speed = 12) => new BoardSnow
        {
            Emitting = true, OnGround = true, Surface = new Float3(0, 0, 0), Forward = new Float3(0, 0, 1),
            Right = new Float3(1, 0, 0), Velocity = new Float3(0, 0, (float)speed), Flip = 1, Speed = speed, Edge = 0.8,
            Skid = 1, Scrape = 1, Depth = 0.02,
        };

        [Test]
        public void TheDirtyRangeRunsPastTheEndWhenTheRingWraps()
        {
            var spray = new SprayEmitter(7);
            for (int i = 0; i < 2000; i++)
            {
                int from = spray.Head;
                spray.Update(Carving(), 1 / 60f);
                if (spray.Head >= from)
                {
                    spray.Flushed();
                    continue;
                }
                Assert.AreEqual((from, spray.Spawned), spray.Dirty, "one range from the old head, running past the end");
                Assert.Greater(from + spray.Spawned, SprayEmitter.Max);
                spray.Flushed();
                Assert.IsNull(spray.Dirty);
                return;
            }
            Assert.Fail("the ring never wrapped");
        }

        [Test]
        public void ClearEmptiesTheRingAndStartsTheClockAndTheLandingOver()
        {
            var spray = new SprayEmitter(7);
            for (int i = 0; i < 30; i++) spray.Update(Carving(), 1 / 60f);
            var air = Carving();
            air.OnGround = false;
            spray.Update(air, 1 / 60f);
            spray.Clear();
            Assert.AreEqual(0, spray.Head);
            Assert.AreEqual(0f, spray.Time);
            Assert.IsNull(spray.Dirty);
            Assert.AreEqual(0f, spray.Ring[0].Life, "the ring is empty");
            var landing = Carving();
            landing.LandingShock = 1;
            spray.Update(landing, 1 / 60f);
            int afterClear = spray.Spawned;
            var fresh = new SprayEmitter(7);
            fresh.Update(landing, 1 / 60f);
            Assert.AreEqual(fresh.Spawned, afterClear, "in the air before the clear is no landing after it, as for a new spray");
        }

        [Test]
        public void ALandingOnAnExactHalfRoundsTheBurstUp()
        {
            // 0.0625 * 100 * 0.4 on hard-pack with no ice or rock: the burst formula's product is exactly 2.5
            const double shock = 0.0625;
            Assert.AreEqual(2.5, shock * 100 * (0.4 + 1.2 * 0) * (1 - 0.6 * 0) * 1, "the product sits on the half");
            var spray = new SprayEmitter(7);
            var air = Carving(speed: 0);
            air.OnGround = false;
            spray.Update(air, 1 / 60f);
            var landing = Carving(speed: 0);
            (landing.Edge, landing.Skid, landing.Scrape, landing.Depth, landing.LandingShock) = (0, 0, 0, 0, shock);
            spray.Update(landing, 1 / 60f);
            Assert.AreEqual(3, spray.Spawned, "the burst alone (no edge or powder snow at a standstill), 2.5 rounded up as TS does");
        }

        [Test]
        public void EmitsAfterTheUpdateJoinTheFramesDirtyRange()
        {
            var spray = new SprayEmitter(7);
            var off = Carving();
            off.Emitting = false;
            spray.Update(off, 1 / 60f);
            Assert.IsNull(spray.Dirty, "nothing from the board");
            spray.Emit(new Float3(1, 2, 3), new Float3(0, 1, 0), 1.5f, 0.2f, 1);
            Assert.AreEqual((0, 1), spray.Dirty);
            Assert.AreEqual(spray.Time, spray.Ring[0].Born, "born on this frame's clock");
        }
    }
}
