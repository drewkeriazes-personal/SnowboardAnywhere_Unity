using System;
using NUnit.Framework;

namespace SnowboardAnywhere.Game.UI.Map.Tests
{
    /// <summary>
    /// -x -y -h over the saved drop-in and the resort start (TS Session.ts:92-95, `at.x ?? saved?.x ?? start.x`, h in
    /// degrees), and when that is a custom start at all (TS spawn.ts hasCustomStart: -x, -y or a drop-in, not -h alone).
    /// </summary>
    public sealed class SpawnOverTests
    {
        const double SX = 10, SY = 20, SH = 0.5;
        static readonly double[] Saved = { 100, 200, 1.5 };

        static double[] Over(double[] saved, double? x, double? y, double? h) => Spawn.Over(saved, x, y, h, SX, SY, SH);

        [Test]
        public void EachCoordinateOnItsOwn()
        {
            Assert.That(Over(null, null, null, null), Is.Null, "nothing: the resort start");
            Assert.That(Over(Saved, null, null, null), Is.EqualTo(Saved), "the drop-in");
            Assert.That(Over(null, 5, null, null), Is.EqualTo(new[] { 5, SY, SH }), "-x alone: y and h from the start");
            Assert.That(Over(Saved, null, 7, null), Is.EqualTo(new[] { 100, 7, 1.5 }), "-y over the drop-in");
            Assert.That(Over(Saved, 5, 7, 90), Is.EqualTo(new[] { 5, 7, Math.PI / 2 }), "all three, h in degrees");
            Assert.That(Over(Saved, null, null, 180), Is.EqualTo(new[] { 100, 200, Math.PI }), "-h turns the drop-in");
        }

        [Test]
        public void HAloneTurnsTheResortStartWithoutACustomStart()
        {
            Assert.That(Over(null, null, null, 90), Is.Null, "-h alone is no custom start (no Reset in the menu)");
            Assert.That(Spawn.StartHeading(90, SH), Is.EqualTo(Math.PI / 2), "the start turned");
            Assert.That(Spawn.StartHeading(null, SH), Is.EqualTo(SH), "else the start's own heading");
        }
    }
}
