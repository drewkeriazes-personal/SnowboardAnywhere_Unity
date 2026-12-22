using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Game.Trees.Kit;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.TreeKit.Tests
{
    /// <summary>
    /// The rules of TS tools/treepuffcheck.mjs over <see cref="TreeBrush"/>, each with its own limit: rides past trees on
    /// flat ground with the real crown profile, no pack. The unload TS sends to the tree shader (uTreeShed, uTreeShedN) is
    /// <see cref="TreeBrush.Shown"/> and <see cref="TreeBrush.ShownCount"/>, which TreeSnowShed hands the near shader.
    /// The draws are seeded as TS seeds Math.random (seed 1), so the counts are the same every run.
    /// </summary>
    public class TreePuffCheckTests
    {
        const double DT = 1.0 / 60;

        /// <summary>
        /// The day's snow on the trees as TS treeSnowState gives it at 9 am under a clear sky (Unity sets TreeRenderer's
        /// load, melt and ghost directly): after a storm in February load 1, a mid-winter February day 0.35, a spring
        /// March day 0.0912 (under the 0.15 a puff needs), no melt before 10:30, a ghost share of 1 in winter.
        /// </summary>
        static TreeSnowDay Storm() => new TreeSnowDay { Load = 1, Melt = 0, Ghost = 1 };
        static TreeSnowDay MidWinter() => new TreeSnowDay { Load = 0.35, Melt = 0, Ghost = 1 };
        static TreeSnowDay Spring() => new TreeSnowDay { Load = 0.0912, Melt = 0, Ghost = 0 };

        /// <summary>one shared stream for the whole check, as TS draws every puff from the one Math.random</summary>
        Func<double> random;

        [SetUp]
        public void Seed() => random = FlatForest.Seeded(1);

        /// <summary>species ids 0 Engelmann spruce, 1 aspen, 4 lodgepole; the crown radius per metre of height</summary>
        static readonly Dictionary<int, double> Radius = new Dictionary<int, double> { { 0, 0.13 }, { 1, 0.17 }, { 4, 0.09 } };

        static double[] Tree(int species, double x, double y, double z = 0, double h = 15) =>
            new[] { species, x, y, z, h, Radius[species] * h };

        /// <summary>counts what comes out, and where (pack metres: x east, z up)</summary>
        sealed class Sink : IPuffSink
        {
            public int N, Clumps, Cloud, Commits;
            public double Xs;
            public readonly List<double> Zs = new List<double>();
            public void Emit(double x, double y, double z, double vx, double vy, double vz, double life, double size, int kind)
            {
                N++; if (kind != 0) Cloud++; else Clumps++;
                Xs += x; Zs.Add(z);
            }
            public void Commit() => Commits++;
        }

        TreeBrush Brush(FlatForest f, TreeSnowDay day, Sink s = null) => new TreeBrush(f, s ?? new Sink(), day, random);

        struct Ride { public int N, Most, Frames; public double Thump; }

        /// <summary>ride north at speed m/s along x = off from y -12 to 12 on ground z (a tree at the origin)</summary>
        static Ride Pass(TreeBrush b, double off, double speed = 10, double z = 0, bool live = true)
        {
            var r = new BrushRider { X = off, Y = -12, Z = z, Vy = speed };
            var o = new Ride();
            while (r.Y < 12)
            {
                o.Thump = Math.Max(o.Thump, b.Update(r, DT, true, live));
                o.N += b.Released; o.Most = Math.Max(o.Most, b.Released);
                r.Y += speed * DT;
            }
            return o;
        }

        /// <summary>a slam into the trunk at speed m/s: the rider pushed out to x from it, moving away at 2 m/s after the bounce</summary>
        static Ride Slam(TreeBrush b, double speed, double x = 0.7, int frames = 60)
        {
            var r = new BrushRider { X = x, Vx = 2, LastHit = "wall", HitSpeed = speed };
            var o = new Ride();
            for (int f = 0; f < frames; f++)
            {
                o.Thump = Math.Max(o.Thump, b.Update(r, DT));
                o.N += b.Released; o.Most = Math.Max(o.Most, b.Released);
                if (b.Released > 0) o.Frames++;
                r.LastHit = ""; r.HitSpeed = 0; r.X += 2 * DT;
            }
            return o;
        }

        static void Idle(TreeBrush b, double seconds)
        {
            var far = new BrushRider { X = 50, Y = 50 };
            for (double t = 0; t < seconds; t += 1) b.Update(far, 1);
        }

        /// <summary>a storm-loaded 15 m spruce (crown 1.95 m) brushed at 10 m/s, the rider's side 1.8 m from the trunk</summary>
        [Test]
        public void BrushingAStormLoadedSprucePuffs()
        {
            var s = new Sink();
            var storm = Pass(Brush(new FlatForest(Tree(0, 0, 0)), Storm(), s), 1.8);
            Assert.That(storm.N, Is.GreaterThanOrEqualTo(30), "a storm-loaded spruce puffs (particles)");
            Assert.That(s.Clumps > 0 && s.Cloud > 0 && s.Clumps > s.Cloud, $"clumps and a cloud: {s.Clumps} clumps, {s.Cloud} cloud");
            Assert.That(storm.Thump, Is.GreaterThan(0.2), "a thump on the way in");
            Assert.That(s.Xs / s.N, Is.GreaterThan(0.4), "on the near side: mean x (m), the rider at +1.8");
            double lo = s.Zs.Min(), hi = s.Zs.Max();
            Assert.That(lo > -0.01 && hi < 4.5 && hi > 1.5, $"from bough height around the rider: {lo:F2} .. {hi:F2} m");
            Assert.That(storm.Most, Is.LessThanOrEqualTo(96), "no frame over the cap");
            Assert.That(s.Commits > 0 && s.Commits <= Math.Ceiling(24 / 10.0 / DT), $"one upload per puff frame: {s.Commits} commits");
        }

        /// <summary>the storm's snow sheds through a clear mid-winter day after a powder night, so a 3 pm brush drops less than a 9 am one</summary>
        [Test]
        public void AnAfternoonBrushDropsLessThanAMorningOne()
        {
            Ride At(double hour) => Pass(Brush(new FlatForest(Tree(0, 0, 0)), TreeShedTests.Day(TreeSnowDay.OfDay(1, SnowDay.mid, 2, hour, 1, 2))), 1.8);
            int am = At(9).N, pm = At(15).N;
            Assert.That(pm, Is.LessThan(0.8 * am), $"{pm} particles at 3 pm vs {am} at 9 am");
        }

        /// <summary>the unload drawn on the tree: at its base, bare on the near side, partly gone at the contact height</summary>
        [Test]
        public void TheShakenTreeGoesToTheShader()
        {
            var b = Brush(new FlatForest(Tree(0, 0, 0)), Storm());
            Pass(b, 1.8);
            var a = b.Shown[0];
            Assert.That(b.ShownCount == 1 && Math.Sqrt(a.X * a.X + a.Y * a.Y) < 1e-6, $"{b.ShownCount} tree at ({a.X:F2}, {a.Y:F2})");
            Assert.That(a.Dx, Is.GreaterThan(0.8), "bare on the near side (the rider passed at +x)");
            Assert.That(a.Gone > 0.3 && a.Gone < 1 && a.At > 0.3 && a.At < 2.5,
                $"its snow partly gone ({a.Gone:F2}), at the contact height ({a.At:F2} m)");
        }

        /// <summary>a second pass drops less (under 0.7), it builds back over RECOVER_S (over 0.85 after 300 s), the bare side
        /// fills in</summary>
        [Test]
        public void ASecondPassDropsLessAndItBuildsBack()
        {
            var b = Brush(new FlatForest(Tree(0, 0, 0)), Storm());
            var storm = Pass(b, 1.8);
            var again = Pass(b, 1.8);
            Assert.That(again.N, Is.LessThan(0.7 * storm.N), "a second pass drops less");
            Idle(b, 300);
            var back = Pass(b, 1.8);
            Assert.That(back.N, Is.GreaterThan(0.85 * storm.N), "builds back over minutes");
            int n0 = b.ShownCount;
            Idle(b, 300);
            Assert.That((n0, b.ShownCount), Is.EqualTo((1, 0)), "and the bare side fills back in");
        }

        /// <summary>a row of 12 spruces 10 m apart brushed in turn: the ShedMax nearest the rider (at 116 m north) are drawn</summary>
        [Test]
        public void TheNearestShakenTreesAreDrawn()
        {
            var row = Enumerable.Range(0, 12).Select(i => Tree(0, 0, i * 10)).ToArray();
            var b = Brush(new FlatForest(row), Storm());
            var r = new BrushRider { X = 1.8, Y = -6, Vy = 10 };
            while (r.Y < 116) { b.Update(r, DT); r.Y += 10 * DT; }
            var ys = b.Shown.Take(b.ShownCount).Select(v => v.Y).ToArray();
            Assert.That(ys.Length, Is.EqualTo(TreeBrush.ShedMax));
            Assert.That(ys.Min(), Is.EqualTo(40), "from 40 m north: the nearest are drawn");
        }

        /// <summary>a replay draws its own unload, drops what the live pass did (within 2) and leaves the live memory alone
        /// (within 3)</summary>
        [Test]
        public void AReplayDropsWhatTheLivePassDid()
        {
            var b = Brush(new FlatForest(Tree(0, 0, 0)), Storm());
            var live = Pass(b, 1.8);
            var reference = Brush(new FlatForest(Tree(0, 0, 0)), Storm());
            Pass(reference, 1.8);
            var replay = Pass(b, 1.8, live: false);
            Assert.That(b.ShownCount, Is.EqualTo(1), "a replay draws its own unload");
            Assert.That(Math.Abs(replay.N - live.N), Is.LessThanOrEqualTo(2), $"{replay.N} replayed vs {live.N} live");
            var after = Pass(b, 1.8);
            var second = Pass(reference, 1.8);
            Assert.That(Math.Abs(after.N - second.N), Is.LessThanOrEqualTo(3),
                $"{after.N} on the next live pass, like a second pass ({second.N})");
        }

        /// <summary>the day's load: a mid-winter day drops less (under 0.7 of a storm), a snow ghost more (1.5 x), spring nothing</summary>
        [Test]
        public void TheDaysLoad()
        {
            var storm = Pass(Brush(new FlatForest(Tree(0, 0, 0)), Storm()), 1.8);
            var mid = Pass(Brush(new FlatForest(Tree(0, 0, 0)), MidWinter()), 1.8);
            Assert.That(mid.N > 0 && mid.N < 0.7 * storm.N, $"a mid-winter day drops less than a storm: {mid.N} vs {storm.N}");
            var ghost = Pass(Brush(new FlatForest(Tree(0, 0, 0, 3600)), MidWinter()), 1.8, 10, 3600);
            Assert.That(ghost.N, Is.GreaterThan(1.5 * mid.N), $"a snow ghost drops more: {ghost.N} at 3,600 m vs {mid.N}");
            Assert.That(Pass(Brush(new FlatForest(Tree(0, 0, 0)), Spring()), 1.8).N, Is.EqualTo(0), "nothing in spring");
        }

        /// <summary>what holds no snow or is out of reach drops nothing; deeper in drops more</summary>
        [Test]
        public void WhatHoldsNoSnowOrIsOutOfReach()
        {
            Assert.That(Pass(Brush(new FlatForest(Tree(1, 0, 0)), Storm()), 1.8).N, Is.EqualTo(0), "aspen holds none");
            Assert.That(Pass(Brush(new FlatForest(Tree(4, 0, 0)), Storm()), 0.6).N, Is.EqualTo(0),
                "a lodgepole's bare trunk (crown from 9.6 m)");
            Assert.That(Pass(Brush(new FlatForest(Tree(0, 0, 0)), Storm()), 3.3).N, Is.EqualTo(0), "clear of the crown (1 m outside)");
            var edge = Pass(Brush(new FlatForest(Tree(0, 0, 0)), Storm()), 1.8);
            var deep = Pass(Brush(new FlatForest(Tree(0, 0, 0)), Storm()), 0.9);
            Assert.That(deep.N, Is.GreaterThan(edge.N), "deeper in drops more (0.9 m from the trunk vs 1.8 m)");
        }

        /// <summary>a slam into the trunk at 8 m/s shakes the whole tree: many times a brush, all round, over frames, drawn bare</summary>
        [Test]
        public void ASlamShakesTheWholeTree()
        {
            var brush = Pass(Brush(new FlatForest(Tree(0, 0, 0)), Storm()), 1.8);
            var s = new Sink();
            var b = Brush(new FlatForest(Tree(0, 0, 0)), Storm(), s);
            var hard = Slam(b, 8);
            Assert.That(hard.N, Is.GreaterThan(4 * brush.N), $"a slam shakes the whole tree: {hard.N} vs {brush.N} brushing its edge");
            Assert.That(hard.Most <= 96 && hard.Frames > 4, $"spread over frames under the cap: {hard.Frames} frames, most {hard.Most}");
            double lo = s.Zs.Min(), hi = s.Zs.Max();
            Assert.That(lo < 2 && hi > 12 && Math.Abs(s.Xs / s.N) < 0.3,
                $"from the whole crown, all round: {lo:F1} .. {hi:F1} m, mean x {s.Xs / s.N:F2}");
            var a = b.Shown[0];
            Assert.That(b.ShownCount == 1 && a.Gone > 0.99 && a.All > 0.99,
                $"drawn bare all round: gone {a.Gone:F2}, all round {a.All:F2}");
            Assert.That(Slam(b, 8).N, Is.LessThan(0.01 * hard.N), "a second slam has nothing left");
            Assert.That(Pass(b, 1.8).N, Is.EqualTo(0), "and a brush after it nothing");
        }

        /// <summary>how hard: a 2 m/s bump only brushes, 4.75 m/s shakes part (0.2 to 0.8 of 8 m/s), a lodgepole's high crown
        /// comes down</summary>
        [Test]
        public void TheSlamFollowsTheSpeedAndTheTree()
        {
            var hard = Slam(Brush(new FlatForest(Tree(0, 0, 0)), Storm()), 8);
            var bump = Slam(Brush(new FlatForest(Tree(0, 0, 0)), Storm()), 2);
            var touch = Slam(Brush(new FlatForest(Tree(0, 0, 0)), Storm()), 0);
            Assert.That(bump.N, Is.EqualTo(touch.N), "a bump only brushes (the same as the crown without a hit)");
            var half = Slam(Brush(new FlatForest(Tree(0, 0, 0)), Storm()), 4.75);
            Assert.That(half.N > 0.2 * hard.N && half.N < 0.8 * hard.N, $"half the speed shakes part of it: {half.N} vs {hard.N}");
            var lp = new Sink();
            var lodge = Slam(Brush(new FlatForest(Tree(4, 0, 0)), Storm(), lp), 8, 0.6);
            Assert.That(lodge.N > 0 && lp.Zs.Min() > 8, "a lodgepole's high crown comes down (from over 8 m up)");
            Assert.That(Slam(Brush(new FlatForest(Tree(1, 0, 0)), Storm()), 8, 0.75).N, Is.EqualTo(0), "no aspen snow");
            Assert.That(Slam(Brush(new FlatForest(Tree(0, 0, 0)), Spring()), 8).N, Is.EqualTo(0), "nothing to slam off in spring");
        }

        [Test]
        public void StandingStillInACrownDropsNothingMore()
        {
            var s = new Sink();
            var b = Brush(new FlatForest(Tree(0, 0, 0)), Storm(), s);
            var r = new BrushRider { X = 1.5 };
            b.Update(r, DT);
            int first = s.N;
            for (int i = 0; i < 120; i++) b.Update(r, DT);
            Assert.That(s.N, Is.EqualTo(first), $"{first} on the touch, {s.N - first} over 2 s after");
        }
    }
}
