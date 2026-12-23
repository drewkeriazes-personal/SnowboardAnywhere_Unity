using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Game.Props;
using SnowboardAnywhere.Game.World.Built;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.EngineFree.Tests
{
    /// <summary>the park's rails and boxes as drawn: their top is the line and width the board rides, whatever the pack asks for</summary>
    public sealed class JibKitTests
    {
        /// <summary>a box's coping stands this far over its top, and this far out past it (m)</summary>
        const double Coping = 0.005, Lip = 0.036;

        /// <summary>every make and profile at the given lengths and widths (0: the usual one)</summary>
        internal static IEnumerable<JibShape> Jibs(double[] lengths, double[] widths) =>
            from make in Enum.GetValues(typeof(RailTop)).Cast<RailTop?>().Append(null)
            from profile in Enum.GetValues(typeof(JibProfile)).Cast<JibProfile>()
            from length in lengths
            from width in widths
            select JibShape.Build(make == null ? JibType.Box : JibType.Rail, profile, length, 40, -25, 0.7, 14, 100, width,
                make ?? RailTop.Round);

        static string Name(JibShape j) => $"a {j.PlanLength:F1} m {j.Profile} {j.Type} {j.Top}, {2 * j.HalfTop} m wide";

        /// <summary>every vertex as (along the line, right of it, over the top there)</summary>
        static IEnumerable<(double s, double t, double over)> Points(JibShape j, BuiltMesh m)
        {
            var (x, y, z) = JibKit.Origin(j);
            double sin = Math.Sin(j.Heading), cos = Math.Cos(j.Heading);
            foreach (var p in m.Pos)
            {
                double px = p.X + x - j.X, py = p.Z + y - j.Y, s = px * sin + py * cos;
                yield return (s, px * cos - py * sin, p.Y + z - j.TopAt(Math.Max(0, Math.Min(j.PlanLength, s)), out _));
            }
        }

        [Test]
        public void TheTopIsTheLineTheBoardRides()
        {
            foreach (var j in Jibs(new[] { 1.0, 2.5, 11, 40 }, new[] { 0.0 }))
            {
                var m = JibKit.Build(j);
                BuiltTests.Sound(m, Name(j));
                bool box = j.Type == JibType.Box;
                var top = new SortedSet<double>();
                foreach (var (s, t, over) in Points(j, m))
                {
                    if (s < -1e-4 || s > j.PlanLength + 0.001) continue; // the nose in its ramp, and the end's own thickness
                    // between two samples a curve's chord runs under its arc, so nothing but the coping is ever over it
                    if (over > (box ? Coping : 0) + 0.001) Assert.Fail($"{Name(j)}: {over:F4} m over the top at {s:F2}, {t:F2}");
                    if (Math.Abs(over) < 0.001) top.Add(Math.Round(s, 2));
                }
                Assert.That(top.Min, Is.EqualTo(0).Within(0.011), Name(j));
                Assert.That(top.Max, Is.EqualTo(j.PlanLength).Within(0.011), Name(j));
                Assert.That(top.Zip(top.Skip(1), (a, b) => b - a).Max(), Is.LessThan(0.27), $"{Name(j)}: a gap in the top");
            }
        }

        [Test]
        public void AJibIsAsWideAsItRides()
        {
            foreach (var j in Jibs(new[] { 11.0 }, new[] { 0, JibShape.MinWidth, JibShape.MaxWidth }))
            {
                // a pipe is widest a radius down, and legs start under it
                double down = j.Type == JibType.Rail && (j.Top == RailTop.Round || j.Top == RailTop.Tube) ? j.HalfTop : 0.005;
                double widest = Points(j, JibKit.Build(j)).Where(p => p.over > -down - 0.002 && p.s > 0).Max(p => Math.Abs(p.t));
                double want = j.Type == JibType.Box ? j.HalfTop + Lip : j.HalfTop;
                Assert.That(widest, Is.LessThanOrEqualTo(want + 0.004), Name(j));
                Assert.That(widest, Is.GreaterThan(j.HalfTop * 0.8), Name(j));
            }
        }

        [Test]
        public void EveryLengthAndWidthAPackCanAskForIsSound()
        {
            foreach (var j in Jibs(new[] { 0.3, 1, 2.5, 40 }, new[] { JibShape.MinWidth, 0.6, JibShape.MaxWidth }))
                for (int i = 0; i < BuiltDetail.Levels; i++)
                    BuiltTests.Sound(JibKit.Build(j, BuiltDetail.Finest(i)), $"{Name(j)}, level {i}");
        }

        /// <summary>a tube lies in the snow; every other rail that stands clear of it has legs down into it</summary>
        [Test]
        public void ARailStandsOnTheSnow()
        {
            int stand = 0;
            foreach (var j in Jibs(new[] { 1.0, 2.5, 11 }, new[] { 0.0 }).Where(j => j.Type == JibType.Rail && j.Top != RailTop.Tube))
            {
                if (j.StandAt(j.PlanLength / 2) < 0.42 || j.StandAt(j.PlanLength - 0.6) < 0.42) continue; // still in its ramp
                stand++;
                double low = Points(j, JibKit.Build(j)).Where(p => p.s > 0).Max(p => -p.over - j.StandAt(Math.Min(j.PlanLength, p.s)));
                Assert.That(low, Is.GreaterThan(0.2), $"{Name(j)} has no foot in the snow");
            }
            Assert.That(stand, Is.GreaterThan(20));
        }

        /// <summary>paint has to stand out from snow as well as the yellow of the approved flat bar does</summary>
        [Test]
        public void EveryPaintStandsOutFromTheSnow()
        {
            double Light(string hex)
            {
                var c = Coat.Of(Surface.WornPaint, hex, true);
                return 0.2126 * c.R + 0.7152 * c.G + 0.0722 * c.B;
            }
            double approved = Light("#d2a12a");
            foreach (string hex in JibKit.RailPaint.Concat(JibKit.PanelPaint).Concat(JibKit.TubePaint))
                Assert.That(Light(hex), Is.LessThanOrEqualTo(approved), hex);
        }
    }
}
