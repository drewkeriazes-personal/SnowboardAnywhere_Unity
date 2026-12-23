using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Game.Ride;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.EngineFree.Tests
{
    /// <summary>
    /// Every rail and box of the real park layouts, hopped onto on the pack's own snow at park speeds and from every pop point on
    /// the way in, in Realistic: where along it he comes down. The table it prints is the one to read after a change to the run-up,
    /// the pop or <see cref="RailAim"/>. Skipped for a pack with no parks block.
    /// </summary>
    public sealed class JibHopTests
    {
        static readonly double[] Speeds = { 6, 8, 10, 12, 14, 16 };

        /// <summary>a hop: where he lands on the jib (m along it), NaN for a miss, and what happened then</summary>
        struct Hop { public double Pop, Down, Speed; public string Miss; }

        IGround _ground;
        PackParks _parks;

        void Open(string slug)
        {
            var pack = PackReader.Load(Repo.PackDir(slug));
            if (pack.Features.Parks == null) Assert.Ignore($"the {slug} pack has no parks in it");
            var session = new RideSession(new PackStream(pack, new ConcurrentQueue<string>().Enqueue));
            PackParks.LoadGround(pack.Fine, pack.Features.Parks, pack.Moguls);
            _parks = PackParks.Lay(pack.Features, session.Ground);
            foreach (var j in _parks.Jibs) session.Surround(j.X, j.Y);
            session.Ground.edits = _parks.Ridden();
            _ground = session.Ground;
        }

        /// <summary>
        /// Down the jib's line at `v`, the jump held `charge` s and let go `pop` m before the uphill end (0: held over it), with
        /// `wound` of a spin in it; started `back` m above it when that is further up
        /// </summary>
        Hop Ride(JibShape j, double v, double pop, double charge, double wound = 0, double back = 0)
        {
            double from = Math.Min(-back, Math.Min(-pop, 0) - v * (charge + 0.05));
            j.Point(from, 0, out double x, out double y);
            var r = new Rider(_ground, null) { PressMode = PressMode.Off, Jibs = _parks.Jibs };
            r.Reset(x, y, j.Heading);
            var n = _ground.groundNormal(x, y);
            r.Z = _ground.groundHeight(x, y);
            r.Vx = Math.Sin(r.Heading) * v; r.Vy = Math.Cos(r.Heading) * v;
            r.Vz = -(r.Vx * n[0] + r.Vy * n[1]) / n[2];
            bool popped = false, left = false;
            r.Surface.Groomed = 1;
            var hop = new Hop { Pop = double.NaN, Down = double.NaN };
            for (double t = 0; t < 20; t += Tuning.Step)
            {
                j.Local(r.X, r.Y, out double s, out _);
                bool go = !popped && s >= -pop;
                if (go) { popped = true; r.SpinCharge = wound; hop.Speed = r.Speed; }
                j.Local(r.X, r.Y, out _, out double off);
                double across = (r.Vx * Math.Cos(j.Heading) - r.Vy * Math.Sin(j.Heading)) / Math.Max(1, r.Speed);
                var input = new Input { JumpHeld = !popped && s > Math.Min(-pop, 0) - v * charge, JumpReleased = go };
                if (r.OnGround && !r.Grinding) input.Steer = Math.Clamp(-0.15 * off - 3 * across, -1, 1);
                r.Update(Tuning.Step, input);
                if (double.IsNaN(hop.Pop) && !r.OnGround) hop.Pop = -s;
                left |= !r.OnGround;
                j.Local(r.X, r.Y, out s, out _);
                if (popped && r.Rail.Jib == j && !r.Rail.Lifted) { hop.Down = r.Rail.S; if (!left) hop.Miss = "rode on"; return hop; }
                if (r.Crashed > 0) { hop.Miss = "crash"; return hop; }
                if (popped && left && r.OnGround && !r.Grinding)
                {
                    hop.Miss = s < 0 ? "short" : s > j.PlanLength ? "over" : "beside";
                    if (s >= 0) return hop;
                }
                if (s > j.PlanLength + 1) { hop.Miss ??= "over"; return hop; }
            }
            hop.Miss ??= "stopped";
            return hop;
        }

        /// <summary>
        /// Let go from 0.4 s before the uphill end to a tenth after it, with and without some spin wound up from steering
        /// his line: he comes down on the jib and has most of it left. The packs' rails and boxes are the ones that must.
        /// </summary>
        [TestCase("vail")]
        [TestCase("breckenridge")]
        public void AHopOffTheRunUpLandsNearTheStart(string slug)
        {
            Open(slug);
            var all = new List<double>();
            Assert.Multiple(() =>
            {
                foreach (var j in _parks.Jibs)
                {
                    string what = $"{j.Type} {j.Profile} {j.Length} m on {j.HillDeg:F1} deg";
                    TestContext.Out.WriteLine(what + ", % along by the time let go (s after the end)");
                    foreach (double wound in new[] { 0, 0.6 })
                        foreach (double v in Speeds)
                        {
                            var line = new List<string>();
                            foreach (double late in new[] { -0.4, -0.3, -0.2, -0.1, -0.05, 0, 0.03, 0.06, 0.1 })
                            {
                                var h = Ride(j, v, -late * v, 0.7, wound);
                                double share = double.IsNaN(h.Down) ? 1 : h.Down / j.PlanLength;
                                all.Add(share);
                                line.Add(double.IsNaN(h.Down) ? h.Miss : $"{100 * share:F0}");
                                // the first half, or a late release and its short hop
                                double most = Math.Max(0.5 * j.PlanLength, (Math.Max(0, late) + 0.32) * v + 0.3);
                                // the 5 cm: a box on a hump stood low in its snow, and on groomed snow stands its full height
                                Assert.That(share * j.PlanLength, Is.LessThan(Math.Min(most, 0.7 * j.PlanLength + 0.05)),
                                    $"{what}, {v} m/s, {late} s, wound {wound}");
                            }
                            TestContext.Out.WriteLine($"  {(wound > 0 ? "wound" : "     ")} {v,2} m/s: "
                                + string.Join(" ", line.Select(l => l.PadLeft(6))));
                        }
                }
                Summary(slug, all);
            });
        }

        /// <summary>let go anywhere on the last 15 m of the run-up</summary>
        [TestCase("vail")]
        [TestCase("breckenridge")]
        public void AnEarlyHopLandsInItsFirstPart(string slug)
        {
            Open(slug);
            Sweep(slug, _parks.Jibs.Select(j => (j, back: 0.0)), new[] { 15.0, 12, 9, 6, 4.5, 3, 1.5 });
        }

        /// <summary>the same, coming off the rail or box above it in its line instead of from the snow</summary>
        [TestCase("vail")]
        [TestCase("breckenridge")]
        public void AHopFromTheFeatureAboveLandsInItsFirstPart(string slug)
        {
            Open(slug);
            var pairs = new List<(JibShape, double)>();
            foreach (var j in _parks.Jibs)
                foreach (var above in _parks.Jibs)
                {
                    j.Local(above.X, above.Y, out double s, out double t);
                    if (s < 0 && s > -50 && Math.Abs(t) < 1) pairs.Add((j, 3 - s));
                }
            Sweep(slug, pairs, new[] { 6.0, 3, 0, -0.5, -1 });
        }

        /// <summary>
        /// prints where each hop lands and holds it to the first 70%. One that comes past beside it, or falls on the way, is the
        /// line these simple hands rode, so it is printed and counted but does not fail.
        /// </summary>
        void Sweep(string slug, IEnumerable<(JibShape jib, double back)> jibs, double[] pops)
        {
            var all = new List<double>();
            var far = new List<string>();
            foreach (var (j, back) in jibs)
            {
                TestContext.Out.WriteLine($"{j.Type} {j.Profile} {j.Length} m on {j.HillDeg:F1} deg, % along by the m before the end he let go");
                foreach (double v in Speeds)
                {
                    var line = new List<string>();
                    foreach (double pop in pops)
                    {
                        var h = Ride(j, v, pop, 0.7, 0, back);
                        double share = double.IsNaN(h.Down) ? 1 : h.Down / j.PlanLength;
                        all.Add(share);
                        line.Add(double.IsNaN(h.Down) ? h.Miss : $"{100 * share:F0}");
                        if (h.Miss == "over" || !double.IsNaN(h.Down) && share > 0.7)
                            far.Add($"{j.Type} {j.Profile} {j.Length} m, {v} m/s, {pop} m before the end: {line[line.Count - 1]}");
                    }
                    TestContext.Out.WriteLine($"  {v,2} m/s: " + string.Join(" ", line.Select(l => l.PadLeft(8))));
                }
            }
            Summary(slug, all);
            Assert.That(far, Is.Empty);
        }

        static void Summary(string slug, List<double> all) =>
            TestContext.Out.WriteLine($"SUMMARY {slug}: {all.Count} hops, mean {100 * all.Average():F0}% along, "
                + $"past 60% or missed {100.0 * all.Count(x => x > 0.6) / all.Count:F1}%");

        /// <summary>
        /// Every jump of the parks keeps its wind-up: ridden at down its line with jump held and the stick over, no rail or box is
        /// near enough past the lip to take the stick for his line onto it.
        /// </summary>
        [TestCase("vail")]
        [TestCase("breckenridge")]
        public void AJumpStillWindsUpASpinWithRailsBelowIt(string slug)
        {
            Open(slug);
            Assert.That(_parks.Jumps, Is.Not.Empty);
            Assert.Multiple(() =>
            {
                foreach (var jump in _parks.Jumps)
                    foreach (double v in new[] { 6.0, 10, 14, 18 })
                        foreach (double back in new[] { 1.0, 5, 10 })
                        {
                            double ux = Math.Sin(jump.Heading), uy = Math.Cos(jump.Heading), at = jump.LipS - back;
                            double x = jump.X + ux * at, y = jump.Y + uy * at;
                            var r = new Rider(_ground, null) { Jibs = _parks.Jibs };
                            r.Reset(x, y, jump.Heading);
                            r.Z = _ground.groundHeight(x, y); r.Vx = ux * v; r.Vy = uy * v;
                            r.Update(Tuning.Step, new Input { JumpHeld = true, Steer = 1 });
                            Assert.That(r.SpinCharge, Is.GreaterThan(0), $"{jump.Size} at {v} m/s, {back} m before its lip");
                        }
            });
        }

        /// <summary>
        /// The snow is built on the hill as it is, so a rail over a hump lies in it, and he rides off it onto
        /// the snow: each stands clear all the way down.
        /// </summary>
        [TestCase("vail")]
        [TestCase("breckenridge")]
        public void EachStandsClearOfItsSnow(string slug)
        {
            Open(slug);
            Assert.Multiple(() =>
            {
                foreach (var j in _parks.Jibs)
                {
                    var (low, high) = Over(j);
                    string what = $"{j.Type} {j.Profile} {j.Length} m on {j.HillDeg:F1} deg";
                    TestContext.Out.WriteLine($"{what}: its top {low:F2} to {high:F2} m over the snow, {j.Stand:F2} meant");
                    Assert.That(low, Is.GreaterThan(0.2), what);
                }
            });
        }

        /// <summary>the least and the most the top stands over the snow past its buried end (m)</summary>
        (double low, double high) Over(JibShape j)
        {
            double low = double.PositiveInfinity, high = double.NegativeInfinity;
            for (double s = JibShape.StandIn; s <= j.PlanLength; s += 0.25)
            {
                j.Point(s, 0, out double x, out double y);
                double over = j.TopAt(s, out _) - _ground.groundHeight(x, y);
                low = Math.Min(low, over); high = Math.Max(high, over);
            }
            return (low, high);
        }
    }
}
