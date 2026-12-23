using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Game.Props;
using SnowboardAnywhere.Game.Ride;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.EngineFree.Tests
{
    /// <summary>
    /// The jumps' signs on the real park layouts: one for each, up where a rider sets his speed, readable from the chase camera in
    /// time, and in nobody's way. Prints how far and how long each reads. Skipped for a pack with no parks block.
    /// </summary>
    public sealed class ParkSignPlanTests
    {
        /// <summary>the chase camera behind him (m), the px a letter needs on screen, 1080p's px a radian at 68 degrees</summary>
        const double Camera = 6, Readable = 16, Px = 800;
        /// <summary>the speeds' digits on a sign (m)</summary>
        const double Digits = 0.62;

        static List<ParkSign> Signs(string slug, out PackParks parks, out List<ParkEdge> edges)
        {
            var pack = PackReader.Load(Repo.PackDir(slug));
            if (pack.Features.Parks == null) Assert.Ignore($"the {slug} pack has no parks in it");
            var session = new RideSession(new PackStream(pack, new ConcurrentQueue<string>().Enqueue));
            PackParks.LoadGround(pack.Fine, pack.Features.Parks, pack.Moguls);
            var laid = parks = PackParks.Lay(pack.Features, session.Ground);
            edges = pack.Features.Parks.Parks.Select(p => ParkEdge.Plan(p, pack.Features, laid.Jumps, laid.Jibs, laid.PipeSnows))
                .Where(e => e != null).ToList();
            var signs = ParkSignPlan.Plan(parks.JumpLines, parks.Jibs, parks.PipeSnows, edges, out int left);
            Assert.That(left, Is.Zero, "jumps with no sign");
            return signs;
        }

        [TestCase("vail")]
        [TestCase("breckenridge")]
        public void EveryJumpHasASignHeReadsInTime(string slug)
        {
            var signs = Signs(slug, out var parks, out _);
            Assert.That(signs.Select(s => s.Jump), Is.EquivalentTo(parks.Jumps));
            Assert.Multiple(() =>
            {
                foreach (var sign in signs)
                {
                    var j = sign.Jump;
                    j.Local(sign.X, sign.Y, out double s, out double t);
                    // he comes at it at about the speed he has at this lip; a line's first he reads standing at its start
                    double read = Digits * Px / Readable - Camera, speed = j.FlowSpeed, before = read / speed, after = (j.LipS - s) / speed;
                    double toStart = s + JumpLine.DropIn(j.Size);
                    var (from, to) = j.Lands(false);
                    TestContext.Out.WriteLine($"{j.Size} {sign.At + 1} of {sign.Line.Count} at ({sign.X:F1}, {sign.Y:F1}) " +
                        $"facing {j.Heading * 180 / Math.PI:F0}: " +
                        $"\"{from}-{to}\", {-s:F0} m above the run-in, {t:F1} m aside; " +
                        (sign.At == 0 ? $"{Digits * Px / (toStart + Camera):F0} px standing at the start, {toStart:F0} m off; " : "") +
                        $"moving at {speed * 2.237:F0} mph readable {read:F0} m off for {before:F1} s, " +
                        $"then {j.LipS - s:F0} m and {after:F1} s to the lip");
                    Assert.That(s, Is.LessThan(0), "above the takeoff");
                    if (sign.At == 0) Assert.That(toStart, Is.InRange(5, 25), "just down from where he starts");
                    Assert.That(before + after, Is.GreaterThan(2.3), "time to read it and act");
                    Assert.That(from, Is.LessThanOrEqualTo(to));
                }
            });
        }

        [TestCase("vail")]
        [TestCase("breckenridge")]
        public void EveryJumpsLaneReachesItsSpeedCheckMark(string slug)
        {
            Signs(slug, out var parks, out var edges);
            var row = new double[JumpShape.PackedLength];
            Assert.That(parks.Jumps.Any(j => !double.IsNaN(j.DropMark)), "no jump with a mark to check");
            Assert.Multiple(() =>
            {
                foreach (var j in parks.Jumps)
                {
                    j.Pack(row, 0);
                    string what = $"{j.Size} at ({j.X:F0}, {j.Y:F0}): lane from {j.LaneLead:F1} m (in-run {j.Lead:F1}), " +
                        $"mark {j.DropMark:F1}";
                    TestContext.Out.WriteLine(what);
                    Assert.That(row[JumpShape.LaneRow + 2], Is.EqualTo(-j.LaneLead), what + ": the shader's lane");
                    if (!double.IsNaN(j.DropMark)) Assert.That(j.LaneLead, Is.GreaterThanOrEqualTo(j.DropMark), what);
                    foreach (var f in edges.SelectMany(e => e.Spans))
                        foreach (double u in new[] { 0, 0.5, 1 })
                        {
                            j.Local(f.X0 + (f.X1 - f.X0) * u, f.Y0 + (f.Y1 - f.Y0) * u, out double s, out double t);
                            bool across = s > -j.LaneLead && s < 0 && Math.Abs(t) < j.Spec.LandingWidth / 2;
                            Assert.That(across, Is.False, what + ": a fence across it");
                        }
                }
            });
        }

        [TestCase("vail")]
        [TestCase("breckenridge")]
        public void NoSignStandsInAnybodysWay(string slug)
        {
            var signs = Signs(slug, out var parks, out var edges);
            Assert.Multiple(() =>
            {
                foreach (var sign in signs)
                {
                    var jump = sign.Jump;
                    string what = $"{jump.Size} {sign.At + 1} at ({sign.X:F0}, {sign.Y:F0})";
                    foreach (double u in new[] { -0.5, 0, 0.5 })
                    {
                        jump.Local(sign.X, sign.Y, out double at, out double aside);
                        jump.Point(at, aside + u * ParkSignPlan.Width, out double x, out double y);
                        foreach (var j in parks.Jumps)
                        {
                            Assert.That(j.Offset(x, y, out _, out _), Is.Zero, $"{what}: on a jump's snow");
                            j.Local(x, y, out double s, out double t);
                            t = Math.Abs(t);
                            Assert.That(s > -j.LaneLead && s < j.EndS && t < ParkSignPlan.Beside - 0.1, Is.False, $"{what}: in a line");
                            Assert.That(s > j.LandingS && s < j.EndS + 7 && t < j.Spec.LandingWidth / 2, Is.False, $"{what}: on a run-out");
                        }
                        foreach (var j in parks.Jibs) Assert.That(j.Offset(x, y, out _, out _), Is.Zero, $"{what}: on a rail's snow");
                        foreach (var e in edges)
                            Assert.That(Geom2D.Length(x - e.GateX, y - e.GateY), Is.GreaterThan(ParkEdge.GateHalf - 1),
                                $"{what}: in the entrance");
                    }
                    // the view from the line, 20 m above the sign, to the lip's corners
                    jump.Local(sign.X, sign.Y, out double down, out double off);
                    double near = Math.Abs(off) - ParkSignPlan.Width / 2;
                    double lipAside = jump.Spec.Width / 2 * 20 / (20 + jump.LipS - down);
                    Assert.That(near, Is.GreaterThan(lipAside), $"{what}: before the lip as he sees it");
                }
            });
        }

        [Test]
        public void ASignStandsAtTheStartOrByTheLandingAboveWhicheverIsNearer()
        {
            var above = JumpShape.Build(JumpSize.Medium, 0, 0, 0, 15);
            JumpShape After(double gap) => JumpShape.Build(JumpSize.Medium, 0, above.EndS + gap, 0, 15);
            double start = ParkSignPlan.DownFromStart - JumpLine.DropIn(JumpSize.Medium);
            Assert.That(ParkSignPlan.From(above, null), Is.EqualTo(start));
            Assert.That(ParkSignPlan.From(After(20), above), Is.EqualTo(-20).Within(1e-9), "by the end of the landing above");
            Assert.That(ParkSignPlan.From(After(60), above), Is.EqualTo(start), "rails in between, or none");
            Assert.That(ParkSignPlan.From(After(0), above), Is.EqualTo(-1), "never on the takeoff");
        }
    }
}
