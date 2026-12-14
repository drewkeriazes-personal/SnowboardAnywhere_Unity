using System;
using NUnit.Framework;
using SnowboardAnywhere.Game.Monster;
using SnowboardAnywhere.Game.Snow;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.EngineFree.Tests
{
    /// <summary>The bootprints' press, overlap, fade and ring (PrintField), and the monster's print ring (FootprintRing).</summary>
    public class PrintFieldTests
    {
        /// <summary>flat snow at height 2, none west of x = -10</summary>
        sealed class Holed : IGround
        {
            readonly PlaneGround _flat = new PlaneGround(0);
            public double groundHeight(double x, double y, double z = double.NaN) => x < -10 ? double.NaN : 2;
            public double[] groundNormal(double x, double y, double[] o = null, double z = double.NaN) => _flat.groundNormal(x, y, o, z);
            public double mogulAmp(double x, double y, bool render, double[] line) => 0;
            public double wornAt(double x, double y) => 0;
            public double[] maskSample(double x, double y, double[] o) => null;
            public double[] exposureAt(double x, double y, double[] o) => o;
            public int coarseFallbacks => 0;
            public bool physicsSampling { get; set; }
        }

        PrintField _field;

        [SetUp]
        public void SetUp() => _field = new PrintField(new Holed());

        int Plant(int side, double x, double y, out bool fresh, double depth = 0.1) =>
            _field.Add(new Plant { side = side, x = x, y = y }, depth, out fresh);

        [Test]
        public void APlantMakesAPrintOnTheSnow()
        {
            Assert.That(Plant(0, 1, 2, out bool fresh), Is.Zero);
            Assert.That(fresh);
            Assert.That(_field[0], Is.EqualTo((1.0, 2.0, 2.0, 0.1f, 1f)), "pack centre on the snow, depth, fill");
            Assert.That(_field.Count, Is.EqualTo(1));
        }

        [Test]
        public void AFootThatHardlyMovedPressesItsPrintDeeperUpToACap()
        {
            Plant(0, 0, 0, out _);
            Assert.That(Plant(0, 0.2, 0, out bool fresh), Is.Zero);
            Assert.That(fresh, Is.False);
            Assert.That(_field[0].Depth, Is.EqualTo(0.1f * 1.15f));
            for (int i = 0; i < 5; i++) Plant(0, 0.2, 0, out _);
            Assert.That(_field[0].Depth, Is.EqualTo(0.1f * 1.6f), "capped at 1.6 times its first depth");
            Assert.That(_field.Reused, Is.EqualTo(6));
            Assert.That(_field.Count, Is.EqualTo(1));
        }

        [Test]
        public void APlantOnAnotherPrintPressesThatOne()
        {
            Plant(0, 0, 0, out _);
            Assert.That(Plant(1, 0.1, 0, out bool fresh), Is.Zero, "the other foot landed in it");
            Assert.That(fresh, Is.False);
            Assert.That(Plant(1, 0.2, 0, out _), Is.Zero, "and that foot's last print is now it");
            Assert.That(Plant(1, 0.5, 0, out fresh), Is.EqualTo(1));
            Assert.That(fresh);
        }

        [Test]
        public void PrintsFillInTwiceASecondOverFadeTimesTheRate()
        {
            Plant(0, 0, 0, out _);
            _field.FillRate = 500;
            Assert.That(_field.Update(0.4f), Is.False, "under half a second: no tick");
            Assert.That(_field[0].Fill, Is.EqualTo(1));
            Assert.That(_field.Update(0.2f), Is.True);
            Assert.That(_field[0].Fill, Is.EqualTo(1 - 0.6f * 500 / TrackRing.Fade).Within(1e-6));
        }

        [Test]
        public void AFilledInPrintIsNotPressed()
        {
            Plant(0, 0, 0, out _);
            _field.FillRate = 1000;
            _field.Update(0.5f);
            Assert.That(_field[0].Fill, Is.LessThan(0.3f));
            Assert.That(Plant(1, 0, 0, out bool fresh), Is.EqualTo(1));
            Assert.That(fresh);
        }

        [Test]
        public void NoGroundNoPrintAndNoSlotUsed()
        {
            Assert.That(Plant(0, -20, 0, out bool fresh), Is.EqualTo(-1));
            Assert.That(fresh, Is.False);
            Assert.That(_field.Count, Is.Zero);
            Assert.That(Plant(0, 0, 0, out _), Is.Zero);
        }

        [Test]
        public void TheRingOverwritesItsOldestAndForgetsWhereItWas()
        {
            for (int i = 0; i < PrintField.Max; i++) Plant(i % 2, i, 0, out _);
            Assert.That(Plant(0, 0, 50, out _), Is.Zero, "slot 0 reused far away");
            Assert.That(_field.Count, Is.EqualTo(PrintField.Max));
            Assert.That(Plant(1, 0, 0, out bool fresh), Is.EqualTo(1), "where slot 0 was: a new print, not a press");
            Assert.That(fresh);
        }

        [Test]
        public void ClearForgetsEveryPrintAndFoot()
        {
            Plant(0, 0, 0, out _);
            _field.Clear();
            Assert.That(_field.Count, Is.Zero);
            Assert.That(_field.Filed(0), Is.False);
            Assert.That(Plant(0, 0, 0, out bool fresh), Is.Zero);
            Assert.That(fresh, "not a press of the cleared print");
        }

        [Test]
        public void MonsterPrintsAreARingOf160JustAboveTheSnow()
        {
            var ring = new FootprintRing();
            var ground = new Holed();
            Assert.That(ring.Add(0, 0, ground), Is.EqualTo((0, 2 + FootprintRing.Lift)));
            for (int i = 1; i < FootprintRing.Max; i++) ring.Add(i, 0, ground);
            Assert.That(ring.Count, Is.EqualTo(FootprintRing.Max));
            Assert.That(ring.Add(0, 0, ground).Slot, Is.Zero, "the oldest is reused");
            Assert.That(ring.Count, Is.EqualTo(FootprintRing.Max));
            ring.Clear();
            Assert.That(ring.Count, Is.Zero);
            Assert.That(ring.Add(5, 5, ground).Slot, Is.Zero);
            Assert.That(ring.Count, Is.EqualTo(1));
        }
    }
}
