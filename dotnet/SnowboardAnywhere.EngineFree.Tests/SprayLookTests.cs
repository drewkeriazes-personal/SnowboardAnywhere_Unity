using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Game.Vfx;
using SnowboardAnywhere.Game.World;

namespace SnowboardAnywhere.EngineFree.Tests
{
    /// <summary>what the spray throws for the snow, the speed and the edge, and the order it is drawn in</summary>
    public sealed class SprayLookTests
    {
        static BoardSnow Carve(double speed = 14, double edge = 0.9) => new BoardSnow
        {
            Emitting = true, OnGround = true, Forward = new Float3(0, 0, 1), Right = new Float3(1, 0, 0), Flip = 1,
            Velocity = new Float3(0, 0, (float)speed), Speed = speed, Edge = edge, Depth = 0.025,
        };

        static BoardSnow On(BoardSnow b, double powder = 0, double ice = 0, double depth = 0.025)
        {
            (b.Powder, b.Ice, b.Depth) = (powder, ice, depth);
            return b;
        }

        /// <summary>everything two seconds of it throws</summary>
        static List<SprayEmitter.Record> Thrown(BoardSnow b)
        {
            var spray = new SprayEmitter(7);
            for (int i = 0; i < 120; i++) spray.Update(b, 1 / 60f);
            return spray.Ring.Where(r => r.Life > 0).ToList();
        }

        static double Share(List<SprayEmitter.Record> all, float kind) => all.Count(r => r.Kind == kind) / (double)all.Count;
        static double Out(SprayEmitter.Record r) => Math.Sqrt(r.V0.X * r.V0.X + r.V0.Y * r.V0.Y);

        [Test]
        public void EachSnowThrowsItsOwnKind()
        {
            var powder = Thrown(On(Carve(), powder: 1, depth: 0.35));
            var groomer = Thrown(Carve());
            var ice = Thrown(On(Carve(), ice: 1, depth: 0.004));
            Assert.Greater(Share(powder, SprayKind.Cloud), 0.4);
            Assert.Greater(Share(groomer, SprayKind.Grains), 0.7);
            Assert.Greater(Share(ice, SprayKind.Chip), 0.45);
            Assert.AreEqual(0, Share(powder, SprayKind.Chip) + Share(groomer, SprayKind.Chip) + Share(ice, SprayKind.Cloud));
        }

        [Test]
        public void FasterAndHarderThrowsMoreSnowFartherAndBigger([Values(0, 1)] double powder)
        {
            void More(BoardSnow less, BoardSnow more)
            {
                List<SprayEmitter.Record> a = Thrown(On(less, powder)), b = Thrown(On(more, powder));
                Assert.Greater(b.Count, a.Count * 1.2);
                Assert.Greater(b.Average(Out), a.Average(Out) * 1.2);
                Assert.Greater(b.Average(r => r.Size), a.Average(r => r.Size) * 1.05);
            }
            More(Carve(6), Carve(14));
            More(Carve(14, 0.3), Carve(14, 1.0));
        }

        [Test]
        public void ItLeavesOnTheOutsideOfTheTurn([Values(-1, 1)] double flip, [Values(-0.9, 0.9)] double edge)
        {
            var b = Carve(edge: edge);
            b.Flip = (float)flip;
            var all = Thrown(b);
            Assert.AreEqual(Math.Sign(flip * edge), Math.Sign(all.Average(r => (double)r.V0.X)));
            Assert.IsTrue(all.All(r => r.P0.X * flip * edge > 0), "off the engaged edge");
        }

        [Test]
        public void NoSnowOffRockOrInTheAirOrOffTheBoard()
        {
            BoardSnow rock = Carve(), air = Carve(), off = Carve();
            rock.Rock = 1;
            air.OnGround = false;
            off.Emitting = false;
            foreach (var b in new[] { rock, air, off }) Assert.IsEmpty(Thrown(b));
        }

        [Test]
        public void ARiderThatIsNotFiniteThrowsNothingAndLeavesNothingBehind()
        {
            var spray = new SprayEmitter(7);
            spray.Update(Carve(double.NaN), 1 / 60f);
            Assert.AreEqual(0, spray.Spawned);
            for (int i = 0; i < 60; i++) spray.Update(Carve(), 1 / 60f);
            Assert.Greater(spray.Head, 0, "he sprays again");
            Assert.IsTrue(spray.Ring.All(r => float.IsFinite(r.P0.X + r.P0.Y + r.P0.Z + r.V0.X + r.V0.Y + r.V0.Z + r.Size)));
        }

        [Test]
        public void AStandstillThrowsNothingThatIsNotFinite()
        {
            var b = Carve(0);
            b.Velocity = default;
            (b.Scrape, b.Skid, b.Powder, b.Depth) = (1, 1, 1, 0.35);
            Assert.IsTrue(Thrown(b).All(r => float.IsFinite(r.V0.X + r.V0.Y + r.V0.Z + r.Size + r.SlopeX)));
        }

        [Test]
        public void ItKnowsTheSnowItLeftAndSnowFromATreeDoesNot()
        {
            // 0.5 m down for each metre ahead, level across
            var b = Carve();
            float k = (float)(1 / Math.Sqrt(1.25));
            b.Forward = new Float3(0, -0.5f * k, k);
            var spray = new SprayEmitter(7);
            while (spray.Head == 0) spray.Update(b, 1 / 60f);
            var r = spray.Ring[0];
            Assert.AreEqual((0f, -0.5f, 1f), (r.SlopeX, (float)Math.Round(r.SlopeZ, 5), r.OffSnow));
            int at = spray.Head;
            spray.Emit(new Float3(0, 5, 0), default, 1, 0.3f, SprayKind.Clump);
            Assert.AreEqual((0f, 0f, 0f), (spray.Ring[at].SlopeX, spray.Ring[at].SlopeZ, spray.Ring[at].OffSnow));
        }

        [Test]
        public void EverySlotIsDrawnOnceByAgeAcrossTheWrap([Values(0, 5, 8191)] int head, [Values] bool newestFirst)
        {
            var slots = Enumerable.Range(0, SprayEmitter.Max).Select(i => SprayEmitter.Slot(head, i, newestFirst)).ToList();
            Assert.AreEqual(SprayEmitter.Max, slots.Distinct().Count());
            int newest = (head + SprayEmitter.Max - 1) % SprayEmitter.Max;
            Assert.AreEqual(newestFirst ? (newest, head) : (head, newest), (slots.First(), slots.Last()));
        }
    }
}
