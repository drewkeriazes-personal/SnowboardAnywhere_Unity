using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Game.Lifts;
using SnowboardAnywhere.Game.Ride;
using SnowboardAnywhere.Game.Trees;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.EngineFree.Tests
{
    /// <summary>
    /// Which trees a lift's cut line takes (<see cref="LiftCut"/>), on lifts made here; that the drawn and the solid trees
    /// agree on it; and that no lift of the packs has a tree in its carriers' way.
    /// </summary>
    public sealed class LiftCutTests
    {
        const int K = PackReader.RecordFloats;
        /// <summary>the ground under the made lifts, how high their towers hold the rope over it, and a station's rope (m)</summary>
        const double Ground = 3000, Tower = 14, StationRope = 7.5;
        const int Spruce = 0;

        /// <summary>a lift through these points, a tower at each between its stations; `slope` m up per m north</summary>
        static LiftFeature Lift(string type, (double x, double y)[] line, double rope = Ground + Tower, double slope = 0) => new LiftFeature
        {
            Name = "made here", Type = type,
            Stations = new[] { line[0], line[line.Length - 1] }.Select(p => new[] { p.x, p.y, rope - StationRope + slope * p.y }).ToArray(),
            Towers = line.Skip(1).Take(line.Length - 2).Select(p => new[] { p.x, p.y, rope - Tower + slope * p.y, Tower }).ToArray(),
        };

        /// <summary>400 m north from the origin, towers 40 m apart, so the rope sags 1 m between them</summary>
        static LiftFeature North(string type, double slope = 0) =>
            Lift(type, Enumerable.Range(0, 11).Select(i => (0.0, i * 40.0)).ToArray(), slope: slope);

        static float[] Tree(double x, double y, double height, double ground = Ground) =>
            new[] { (float)x, (float)y, (float)ground, (float)height, 0, Spruce };

        static LiftCut Cut(params LiftFeature[] lifts) => new LiftCut(lifts, Repo.Contract, false, false);

        static bool Stays(LiftCut cut, double x, double y, double height, double ground = Ground) =>
            cut.Clear(Tree(x, y, height, ground)).Length > 0;

        static double Crown(double height) => TreeSpecies.CrownRadius(Repo.Contract.Species, Spruce, height, 0, false);

        [Test]
        public void BothRopesAreClearedAsFarAsACrownReaches([Values(true, false)] bool upFromA)
        {
            var f = North("gondola");
            f.Stations[upFromA ? 1 : 0][2] += 1;
            var cut = Cut(f);
            // the rope up is 1.6 m to the right of the way up, the one back 4.8 m to its left
            int right = upFromA ? 1 : -1;
            foreach (double rope in new[] { 1.6 * right, -4.8 * right })
            {
                Assert.IsFalse(Stays(cut, rope, 180, 13), $"in the rope at {rope}");
                double edge = rope + Math.Sign(rope) * (1.27 + 0.2 * 3.75 + 1.5 + Crown(13)), bit = 0.1 * Math.Sign(rope);
                Assert.IsTrue(Stays(cut, edge + bit, 180, 13), $"its crown clear of the rope at {rope}");
                Assert.IsFalse(Stays(cut, edge - bit, 180, 13), $"its crown too near the rope at {rope}");
            }
        }

        [TestCase("gondola", 14 - 3.75 - 1.5)]
        [TestCase("chair_lift", 14 - 2.6 - 1.5)]
        public void ALowTreeUnderAHighSpanStays(string type, double highest)
        {
            var cut = Cut(North(type));
            Assert.IsTrue(Stays(cut, 1.6, 160, highest - 0.2), "under the carriers at a tower");
            Assert.IsFalse(Stays(cut, 1.6, 160, highest + 0.1), "in their way");
            Assert.IsFalse(Stays(cut, 1.6, 180, highest - 0.2), "in their way at mid span, where the rope sags 1 m");
        }

        /// <summary>on a 45 degree line a level cabin's uphill end is 1.3 m nearer the ground than its middle</summary>
        [Test]
        public void ASteepSpanHangsLowerUphill()
        {
            var cut = Cut(North("gondola", slope: 1));
            const double flat = 14 - 3.75 - 1.5, ground = Ground + 160;
            Assert.IsTrue(Stays(cut, 1.6, 160, flat - 1.7, ground));
            Assert.IsFalse(Stays(cut, 1.6, 160, flat - 1, ground));
        }

        [Test]
        public void TheCutFollowsABend()
        {
            var cut = Cut(Lift("gondola", new[] { (0.0, 0.0), (0, 100), (0, 200), (100, 200), (200, 200) }));
            Assert.IsFalse(Stays(cut, 1.6, 100, 13), "on the first leg");
            Assert.IsFalse(Stays(cut, 100, 198.4, 13), "on the second");
            Assert.IsTrue(Stays(cut, 100, 100, 13), "on the straight way between the stations");
        }

        [TestCase("t-bar", 0.9)]
        [TestCase("platter", 0.9)]
        [TestCase("magic_carpet", 0)]
        public void NothingStandsOnATowLine(string type, double rope)
        {
            var cut = Cut(North(type));
            foreach (double x in new[] { rope, -rope }) Assert.IsFalse(Stays(cut, x, 180, 1), $"a 1 m tree at {x}");
            Assert.IsTrue(Stays(cut, 10, 180, 13), "beside the line");
        }

        [Test]
        public void ALineWithNoTowersIsClearedAtAnyHeight()
        {
            var f = North("chair_lift");
            f.Towers = new double[0][];
            Assert.IsFalse(Stays(Cut(f), 1.6, 180, 1));
        }

        [Test]
        public void NothingToCutReturnsTheRecords()
        {
            var tree = Tree(1.6, 180, 13);
            Assert.AreSame(tree, Cut().Clear(tree), "a pack with no lifts");
            LiftFeature one = North("gondola"), none = North("gondola");
            one.Stations = new[] { one.Stations[0] };
            none.Stations = null;
            Assert.AreSame(tree, Cut(one, none).Clear(tree), "lifts with no line");
            var empty = new float[0];
            Assert.AreSame(empty, Cut(North("gondola")).Clear(empty), "no trees");
        }

        [Test]
        public void TheOtherTreesKeepTheirOrder()
        {
            var t = new[] { Tree(50, 10, 9), Tree(1.6, 20, 13), Tree(51, 30, 8), Tree(1.6, 40, 13), Tree(52, 50, 7) };
            CollectionAssert.AreEqual(t[0].Concat(t[2]).Concat(t[4]), Cut(North("gondola")).Clear(t.SelectMany(r => r).ToArray()));
        }

        // ---------------------------------------------------------------- the drawn and the solid trees

        /// <summary>
        /// synth with one lift of its own: a gondola whose rope up runs over the first tree of cell 1_1, its cabins 0.5 m over
        /// the tree on the bare ground, and well over it once 3 m of snow sinks it
        /// </summary>
        static (PackReader pack, float[] trees) UnderAGondola()
        {
            var pack = PackReader.Load(Repo.PackDir("synth"));
            var trees = pack.ReadRecords("trees", "1_1");
            double x = trees[0] - 1.6, y = trees[1];
            pack.Features.Lifts.Clear();
            pack.Features.Lifts.Add(Lift("gondola", new[] { (x, y - 100), (x, y), (x, y + 100) }, trees[2] + trees[3] + 3.75 + 0.5));
            return (pack, trees);
        }

        [Test]
        public void CutTrunksAreNotSolid()
        {
            var (pack, trees) = UnderAGondola();
            var inst = pack.Meta.Instances;
            var feed = new ColliderFeed();
            var solid = new TreeColliders(pack, feed) { Reach = 1 };
            void Stream() => solid.Stream(inst.MinX + 1.5 * inst.CellSize, inst.MinY + 1.5 * inst.CellSize);
            Stream();
            int all = feed.Collider.cylinderCount;
            Assert.That(feed.Collider.near(trees[0], trees[1], 0.05), Is.Not.Empty, "solid with no cut");
            solid.Cut = LiftCut.Of(pack, Repo.Contract).Clear;
            Assert.AreEqual(0, feed.Collider.cylinderCount, "a new cut takes the old trunks out");
            Stream();
            Assert.That(feed.Collider.near(trees[0], trees[1], 0.05), Is.Empty, "the trunk under the cabins is gone");
            Assert.That(feed.Collider.cylinderCount, Is.InRange(1, all - 1), "the others are back");
        }

        [Test]
        public void TheDrawnTreesAreTheSolidOnesWhateverTheSnow()
        {
            var (pack, trees) = UnderAGondola();
            var kept = LiftCut.Of(pack, Repo.Contract).Clear(trees);
            Assert.That(kept.Length, Is.LessThan(trees.Length));
            var g = new TreeGenerator(pack, Repo.Contract);
            var bare = g.Build(1, 1, 1);
            CollectionAssert.AreEqual(kept, bare.Records.Take(kept.Length), "the collider's trees, drawn first");
            int far = g.Cut.Clear(pack.ReadRecords("farTrees", "1_1")).Length / K;
            Assert.AreEqual(kept.Length / K + far, bare.CrownCount, "crowns, then stems");
            g.Burial = new TreeBurial(pack, Snowpack.snowpackState(2, SnowDay.mid, 0, 3));
            var deep = g.Build(1, 1, 1);
            Assert.AreEqual((bare.CrownCount, bare.Count), (deep.CrownCount, deep.Count), "no tree comes or goes with the snow");
        }

        /// <summary>a chair just clear of a crown that leans over a glade line, on the side it leans to: the tree stays, upright</summary>
        [Test]
        public void ACrownDoesNotLeanIntoTheLine()
        {
            var pack = PackReader.Load(Repo.PackDir("synth"));
            var all = new TreeGenerator(pack, Repo.Contract, liftCut: false).Build(2, 2, 1);
            int tried = 0;
            for (int i = 0; i < all.Count && tried < 20; i++)
            {
                if (all.Lean[i * 2 + 1] < 2) continue;
                tried++;
                float x = all.Records[i * K], y = all.Records[i * K + 1];
                // the lean's angle is in three.js x, z (z = -north); the chair's near rope crosses its way 0.5 m past where a crown may be
                double ex = Math.Cos(all.Lean[i * 2]), ey = -Math.Sin(all.Lean[i * 2]);
                double off = LiftRuntime.ChairWidth(4) / 2 + 0.2 * 2.6 + 1.5 + all.Crown[i] + 0.5 + 1.6;
                double cx = x + ex * off, cy = y + ey * off;
                var chair = Lift("chair_lift", new[] { (cx - ey * 60, cy + ex * 60), (cx + ey * 60, cy - ex * 60) });
                pack.Features.Lifts.Clear();
                pack.Features.Lifts.Add(chair);
                var cell = new TreeGenerator(pack, Repo.Contract).Build(2, 2, 1);
                int at = Enumerable.Range(0, cell.Count).First(j => cell.Records[j * K] == x && cell.Records[j * K + 1] == y);
                if (cell.Trim[at * 3] <= 0) continue; // the cut opened its stand: no glade line to lean over
                Assert.AreEqual(0, cell.Lean?[at * 2 + 1] ?? 0, "upright beside the chairs");
                Assert.That(cell.Lean?.Where((_, j) => j % 2 == 1).Max() ?? 0, Is.GreaterThan(1), "the others still lean");
                return;
            }
            Assert.Fail($"no leaning tree kept its glade line in {tried} tries");
        }

        // ---------------------------------------------------------------- the packs

        /// <summary>
        /// Every rope of every lift as the game hangs it once its ground has loaded (which may add towers the cut does not know
        /// of), a point each metre, and the bare carrier there with no swing or clearance
        /// </summary>
        sealed class Hanging
        {
            const double Bin = 16;
            readonly Dictionary<(int, int), List<(int rope, double x, double y, double low, double half)>> _bins =
                new Dictionary<(int, int), List<(int, double, double, double, double)>>();
            readonly Dictionary<int, (double d, double low)> _near = new Dictionary<int, (double, double)>();
            public readonly List<string> Ropes = new List<string>();

            public Hanging(PackReader pack)
            {
                foreach (var s in pack.Sets) if (s != pack.Fine) s.LoadAll();
                var at = new double[3];
                foreach (var f in pack.Features.Lifts.Where(f => f.Stations?.Length > 1))
                {
                    var l = LiftRuntime.Build(f, (x, y) => LiftRuntime.RealGround(pack, x, y), Repo.Contract.LiftTowers);
                    var (half, drop) = l.kind == LiftKind.gondola ? (LiftRuntime.CABIN_W / 2, -LiftRuntime.CABIN_FLOOR_Y)
                        : l.kind == LiftKind.chair ? (LiftRuntime.ChairWidth(l.seats) / 2, LiftRuntime.SEAT_DROP)
                        : (0.6, double.PositiveInfinity); // a rider on the snow
                    foreach (int side in new[] { 1, -1 })
                    {
                        for (double d = 0; d <= l.length; d++)
                        {
                            l.OnRope(d, side, at);
                            var key = (Of(at[0]), Of(at[1]));
                            if (!_bins.TryGetValue(key, out var list))
                                _bins[key] = list = new List<(int, double, double, double, double)>();
                            list.Add((Ropes.Count, at[0], at[1], at[2] - drop, half));
                        }
                        Ropes.Add($"{f.Name ?? "unnamed"} ({f.Type}) {(side == (l.upFromA ? 1 : -1) ? "up" : "back")}");
                    }
                }
            }

            static int Of(double v) => (int)Math.Floor(v / Bin);

            public bool Cross(double x0, double y0, double size) => _bins.Keys.Any(b =>
                b.Item1 >= Of(x0) - 1 && b.Item1 <= Of(x0 + size) + 1 && b.Item2 >= Of(y0) - 1 && b.Item2 <= Of(y0 + size) + 1);

            /// <summary>adds each tree of a cell to the count of every rope whose carriers go through it</summary>
            public void Count(TreeCell c, int[] hits)
            {
                for (int i = 0; i < c.Count; i++)
                {
                    double x = c.Records[i * K], y = c.Records[i * K + 1], top = c.Records[i * K + 2] + c.Records[i * K + 3];
                    double r = c.Crown[i] + (c.Lean?[i * 2 + 1] ?? 0);
                    _near.Clear();
                    for (int by = Of(y - r - 3); by <= Of(y + r + 3); by++)
                        for (int bx = Of(x - r - 3); bx <= Of(x + r + 3); bx++)
                        {
                            if (!_bins.TryGetValue((bx, by), out var list)) continue;
                            foreach (var p in list)
                            {
                                double d = Geom2D.Length(p.x - x, p.y - y);
                                if (d < p.half + r && (!_near.TryGetValue(p.rope, out var had) || d < had.d)) _near[p.rope] = (d, p.low);
                            }
                        }
                    foreach (var n in _near) if (top > n.Value.low) hits[n.Key]++;
                }
            }
        }

        /// <summary>
        /// every tree at full Forest density, on the bare ground, against every lift. The test's output has the count TS's
        /// placement leaves in each line's way
        /// </summary>
        [TestCase("synth")]
        [TestCase("vail")]
        [TestCase("breckenridge")]
        [TestCase("bigsky")]
        public void NoTreeReachesACarrier(string slug)
        {
            var pack = PackReader.Load(Repo.PackDir(slug));
            var hanging = new Hanging(pack);
            TreeGenerator all = new TreeGenerator(pack, Repo.Contract, liftCut: false), cut = new TreeGenerator(pack, Repo.Contract);
            int[] before = new int[hanging.Ropes.Count], now = new int[before.Length];
            int gone = 0, trees = 0;
            var inst = pack.Meta.Instances;
            foreach (var (cx, cy) in all.Cells())
            {
                if (!hanging.Cross(inst.MinX + cx * inst.CellSize, inst.MinY + cy * inst.CellSize, inst.CellSize)) continue;
                TreeCell a = all.Build(cx, cy, 1), c = cut.Build(cx, cy, 1);
                hanging.Count(a, before);
                hanging.Count(c, now);
                (trees, gone) = (trees + a.Count, gone + a.Count - c.Count);
            }
            for (int i = 0; i < now.Length; i++)
                if (before[i] + now[i] > 0) TestContext.WriteLine($"{hanging.Ropes[i]}: {before[i]} before, {now[i]} now");
            TestContext.WriteLine($"{slug}: {gone} of the {trees} trees in the cells the lifts cross are cut");
            Assert.That(hanging.Ropes.Where((_, i) => now[i] > 0), Is.Empty);
        }
    }
}
