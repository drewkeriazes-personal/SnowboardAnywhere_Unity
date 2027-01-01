using System.Collections.Generic;
using NUnit.Framework;
using static SnowboardAnywhere.Sim.Tests.BoardBench;
using static SnowboardAnywhere.Sim.Tests.Plane;

namespace SnowboardAnywhere.Sim.Tests
{
    /// <summary>Every board in each set of numbers it has had beside the plain one, each thing it is for in one table; run by
    /// name.</summary>
    [Explicit("prints tables")]
    public class BoardMeasure
    {
        static readonly double[] Speeds = { 8, 15, 22 };

        static IEnumerable<(string, Feel)> Boards()
        {
            yield return ("plain", null);
            foreach (var type in new[] { BoardType.Park, BoardType.AllMountain, BoardType.AllMountainFreestyle, BoardType.Freestyle,
                BoardType.PowderSurfer })
                for (int version = 1; version <= BoardTune.Latest; version++) yield return ($"{type} v{version}", BoardTune.For(type,
                    version));
        }

        static string Cell(Carved c) => $"{f(c.Pull)}g {f(c.Radius, 1),5}m {f(c.Slip, 0),2}'{(c.Fell ? " FELL" : "")}";

        [Test]
        public void Carves()
        {
            foreach (var on in new[] { On.Groomer, On.Ice })
                foreach (var how in new[] { Turning.Stick, Turning.Squat, Turning.Trigger })
                {
                    TestContext.WriteLine($"{on}, {how}: pull, radius, most slip at {string.Join(", ", Speeds)} m/s");
                    foreach (var (name, board) in Boards())
                    {
                        string row = $"  {name,-18}";
                        foreach (double v in Speeds) row += " | " + Cell(Carve(board, v, on, how));
                        TestContext.WriteLine(row);
                    }
                }
        }

        [Test]
        public void TheRest()
        {
            TestContext.WriteLine("                   | edge to edge 8/15/22 (ms) | powder: 12 m/s after 10 s, run out | lets go at stick, slides, back in "
                + "| pop | backward | trigger across | squat on ice stays up");
            foreach (var (name, board) in Boards())
            {
                string row = $"{name,-18} |";
                foreach (double v in Speeds) row += $" {f(Across(board, v) * 1000, 0),4}";
                var slide = SlidesFor(board, 15);
                double ahead = Carve(board, 15).Pull, backward = Carve(board, 15, backward: true).Pull;
                TestContext.WriteLine(row + $" | {f(Coasts(board, 12, 10, 3))} m/s {f(RunsOut(board), 1)} m"
                    + $" | {f(LetsGoAt(board, 15))} {f(slide.Slip, 0)}' {f(slide.Metres, 1)} m {f(slide.Seconds)} s{(slide.Fell ? " FELL" : "")}"
                    + $" | {f(Pops(board))} m | {f(backward)}g of {f(ahead)}g | {f(Swings(board, 15))} s | {f(StaysUp(board, 15))} s");
            }
        }
    }
}
