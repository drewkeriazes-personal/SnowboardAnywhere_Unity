using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;

namespace SnowboardAnywhere.Sim.Tests
{
    /// <summary>
    /// U-23: TS game/tools/collidercheck.mjs (BUG-082) on the Collider alone. The TS check streams Vegetation's tree
    /// cells and Rocks' rock cells in and out round a far point and home, twice; here each streamed cell is an owner
    /// that adds its cylinders on load and takes them out with removeAll on unload, as those modules do (the streaming
    /// itself is U-29's). Same checks: fixed cylinders (landmark and building posts, the static people's) and a post
    /// added once in a tree cell stay through every drop, each rock is held once, the count after each return is the
    /// same, the rocks stay solid while only the trees drop, and removeAll on a copy leaves nothing.
    /// </summary>
    public class ColliderCheckTests
    {
        /// <summary>a streamed cell: its cylinders [x, y, radius, zBase, zTop, kind] and what it added while loaded</summary>
        sealed class Owner
        {
            public readonly List<double[]> data = new List<double[]>();
            public List<float[]> own;
            public void Load(Collider c) { own ??= data.Select(d => c.add(d[0], d[1], d[2], d[3], d[4], (int)d[5])).ToList(); }
            public void Drop(Collider c) { if (own != null) c.removeAll(own); own = null; }
        }

        /// <summary>how many cylinders sit at each point [x, y, radius] (a rock held twice reads 2), as collidercheck's held</summary>
        static int[] Held(Collider c, IEnumerable<float[]> pts) => pts.Select(p =>
            c.near(p[0], p[1], 0.01).Count(e => Math.Abs(e[0] - p[0]) < 1e-3 && Math.Abs(e[1] - p[1]) < 1e-3 && Math.Abs(e[2] - p[2]) < 1e-3)).ToArray();

        /// <summary>the entries of `list` the collider no longer holds (by identity)</summary>
        static int Missing(Collider c, IEnumerable<float[]> list) => list.Count(e => !c.near(e[0], e[1], 0.01).Contains(e));

        [Test]
        public void StreamingKeepsEachOwnersCylinders()
        {
            var col = new Collider();
            var rand = new Random(82);
            double U(double a, double b) => a + (b - a) * rand.NextDouble();

            // the session's fixed cylinders and two static people (FEAT-307), round the start at (2500, 1200)
            var fixedCyl = Enumerable.Range(0, 12).Select(i => col.add(U(2400, 2700), U(1100, 1400), 0.3, -5, 8)).ToList();
            var people = Enumerable.Range(0, 2).Select(i => col.add(2510 + i, 1210, 0.25, 0, 1.8)).ToList();
            int fixedN = col.cylinderCount;

            // 3x3 tree cells of 64 m, 120 trunks each, a few just short of an 8 m cell edge (BUG-154), and one rock cell
            // over the middle tree cells, so trunks, rocks and the fixed cylinders share collider cells
            var trees = new List<Owner>();
            for (int cj = 0; cj < 3; cj++) for (int ci = 0; ci < 3; ci++)
            {
                var o = new Owner();
                for (int k = 0; k < 120; k++)
                {
                    double x = 2432 + ci * 64 + U(0, 64), y = 1136 + cj * 64 + U(0, 64);
                    if (k % 30 == 0) { x = 8 * Math.Round(x / 8) - 1e-5; y = 8 * Math.Round(y / 8) - 3e-6; }
                    double h = U(3, 25);
                    o.data.Add(new[] { x, y, Math.Max(0.15, 0.02 * h), -1, h, 0 });
                }
                trees.Add(o);
            }
            var rocks = new Owner();
            for (int j = 0; j < 6; j++) for (int i = 0; i < 6; i++)
                rocks.data.Add(new[] { 2470 + i * 23.3, 1170 + j * 21.7, 0.6 * (3 + (i + j) % 4), -0.5, U(0.5, 3), (i + 2 * j) % 3 == 0 ? 1 : 0 });

            // a post in a tree cell, added once like a landmark's
            var post = col.add(2470 - 9.5, 1170 - 7.25, 0.45, -10, 10);
            fixedN++;
            var fixedAll = fixedCyl.Concat(people).Append(post).ToList();

            int? homeN = null;
            for (int trip = 1; trip <= 2; trip++)
            {
                foreach (var t in trees) t.Load(col);
                rocks.Load(col);
                int n = col.cylinderCount;
                Assert.That(Held(col, rocks.own), Is.All.EqualTo(1), $"back home ({trip}): each rock held once");
                Assert.That(Missing(col, fixedAll), Is.Zero, $"back home ({trip}): the post and the fixed cylinders are there");
                if (homeN == null) homeN = n;
                else Assert.That(n, Is.EqualTo(homeN), $"back home ({trip}): the same count as the first time");

                // the trees drop, the rocks stay
                foreach (var t in trees) t.Drop(col);
                Assert.That(Held(col, rocks.own), Is.All.EqualTo(1), $"trees dropped ({trip}): the rocks still solid");
                Assert.That(Missing(col, fixedAll), Is.Zero, $"trees dropped ({trip}): the post and the fixed cylinders stay");
                Assert.That(col.cylinderCount, Is.EqualTo(fixedN + rocks.data.Count));

                // the rocks drop too, then come back with the trees
                var rockPts = rocks.own;
                rocks.Drop(col);
                Assert.That(Held(col, rockPts), Is.All.Zero, $"rocks dropped ({trip}): the rocks left the collider");
                Assert.That(Missing(col, fixedAll), Is.Zero, $"rocks dropped ({trip}): the post and the fixed cylinders stay");
                foreach (var t in trees) t.Load(col);
                rocks.Load(col);
                Assert.That(Held(col, rocks.own), Is.All.EqualTo(1), $"back from the rocks' drop ({trip}): each rock held once");
                Assert.That(col.cylinderCount, Is.EqualTo(homeN));

                // far away: everything streamed drops
                foreach (var t in trees) t.Drop(col);
                rocks.Drop(col);
                Assert.That(col.cylinderCount, Is.EqualTo(fixedN), $"far away ({trip}): only the fixed cylinders and the post left");
                Assert.That(Missing(col, fixedAll), Is.Zero, $"far away ({trip}): the post, the people and the fixed cylinders stay");
            }
            Assert.That(homeN, Is.GreaterThan(fixedN + rocks.data.Count), "the start streamed trees into the collider");

            // the removal itself, on a copy: every cell's own trunks added to a new collider, then removed cell by cell
            var copy = new Collider();
            var lists = trees.Select(t => t.data.Select(d => copy.add(d[0], d[1], d[2], d[3], d[4], (int)d[5])).ToList()).ToList();
            Assert.That(copy.cylinderCount, Is.EqualTo(trees.Sum(t => t.data.Count)));
            foreach (var l in lists) copy.removeAll(l);
            Assert.That(copy.cylinderCount, Is.Zero, "removeAll leaves nothing behind");
        }
    }
}
