using System;
using NUnit.Framework;
using SnowboardAnywhere.Game.Lifts;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Lifts.Tests
{
    /// <summary>
    /// A maze's centre line with no pack: a lift at the origin running north, the stop line 3 m south of its loading point,
    /// straight lanes south, or a quarter turn counter-clockwise (east) after the straight part.
    /// </summary>
    public sealed class MazePathTests
    {
        const double Tol = 1e-9, HalfW = 2.2;

        static void Near(double[] want, double[] got, string what)
        {
            Assert.That(got[0], Is.EqualTo(want[0]).Within(Tol), what + " x");
            Assert.That(got[1], Is.EqualTo(want[1]).Within(Tol), what + " y");
        }

        [Test]
        public void AStraightMazeRunsBackDownTheLine()
        {
            var p = new MazePath(0, 0, 0, 1, HalfW, 22, 0);
            Assert.That(p.total, Is.EqualTo(22), "a straight maze is its own length");
            Near(new[] { 0.0, -3 }, p.At(0, 0), "the stop line");
            Near(new[] { 0.0, -1 }, p.Dir(5), "heading away from the chair");
            // offsets are to the right of the heading: west, facing south
            Near(new[] { -1.0, -13 }, p.At(10, 1), "1 m to the side, 10 m back");
            var line = p.Line(0, 22, 0, 2.5);
            Assert.That(line.Count, Is.EqualTo(10), "posts every 2.5 m or less, both ends");
            Near(p.At(22, 0), line[line.Count - 1], "the last post at the mouth");
        }

        [Test]
        public void ABentMazeTurnsAfterTheStraightPart()
        {
            double r = HalfW + LiftLines.BEND_PAD, arc = Math.PI / 2 * r;
            var p = new MazePath(0, 0, 0, 1, HalfW, 10, Math.PI / 2);
            Assert.That(p.total, Is.EqualTo(LiftLines.STRAIGHT + arc + LiftLines.MOUTH_MIN).Within(Tol),
                "the bend, its straight lead and the mouth outgrow a short maze");
            Near(new[] { 0.0, -1 }, p.Dir(LiftLines.STRAIGHT), "straight up to the bend");
            Near(new[] { 1.0, 0 }, p.Dir(p.total), "a quarter turn counter-clockwise: east");
            Near(new[] { 0.0, -3 - LiftLines.STRAIGHT }, p.At(LiftLines.STRAIGHT, 0), "the bend starts where the straight ends");
            Near(new[] { r + LiftLines.MOUTH_MIN, -3 - LiftLines.STRAIGHT - r }, p.At(p.total, 0), "the mouth");
        }

        [Test]
        public void TheGateRunsFromAheadOfTheLoadingPointToPastTheMouth()
        {
            var p = new MazePath(0, 0, 0, 1, HalfW, 22, 0);
            var gate = p.GateLine();
            Near(new[] { 0.0, LiftLine.LOAD_OFFSET * 0.5 }, gate[0], "half the load offset up the line");
            Near(new[] { 0.0, -3 - 22 - 1.0 }, gate[gate.Count - 1], "1 m past the mouth");
            Assert.That(gate.Count, Is.EqualTo(1 + 23 + 1), "a point a metre along the centre line");
        }
    }
}
