using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using NUnit.Framework;
using SnowboardAnywhere.Game.Ride;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.Trees.Tests
{
    /// <summary>
    /// The rules of TS collidercheck.mjs on real streaming: Vail's tree cells (TreeColliders) and rock cells (Rocks) stream
    /// out and back round one collider, twice, with a landmark-style post and fixed cylinders added once beside them. The
    /// post and the fixed cylinders stay through every drop, each rock is held once after every return, the count comes
    /// back the same, and far away only the post and the fixed cylinders are left. The static people's cylinders are the
    /// same case as the post (owned by their spot, never by a cell). Needs packs/vail (SBA_PACKS); skipped without it.
    /// </summary>
    public sealed class ColliderStreamCheckTests
    {
        /// <summary>a point in the middle of Vail with trees and rocks round it (as RocksTests), pack m</summary>
        const double X = 700, Y = 650;
        const int FixedN = 3;

        PackStream _stream;
        ColliderFeed _feed;
        TreeColliders _trees;
        Rocks _rocks;

        [SetUp]
        public void Open()
        {
            string dir = Path.Combine(PackStream.DefaultPacksDir(), "vail");
            if (!File.Exists(Path.Combine(dir, "meta.json"))) Assert.Ignore($"no vail pack in {dir} (set SBA_PACKS)");
            _stream = new PackStream(PackReader.Load(dir));
            _feed = new ColliderFeed();
            _trees = new TreeColliders(_stream.Reader, _feed);
            _rocks = new Rocks(_stream, new DemGround(_stream.Reader, false), null, _feed);
        }

        /// <summary>stream the trees and rocks round (x, y) until nothing is pending; the collider's count then</summary>
        int At(double x, double y)
        {
            var clock = Stopwatch.StartNew();
            do
            {
                _stream.Apply();
                _trees.Stream(x, y);
                _rocks.Update(x, y, x, y);
                if (_rocks.Pending > 0) Thread.Sleep(1);
                Assert.That(clock.Elapsed.TotalSeconds, Is.LessThan(300), $"the cells round ({x}, {y}) never settled");
            } while (_rocks.Pending > 0);
            return _feed.Collider.cylinderCount;
        }

        /// <summary>how many cylinders sit at each point [x, y, radius] (a rock held twice reads 2), as collidercheck's held</summary>
        int[] Held(IEnumerable<float[]> pts) => pts.Select(p =>
            _feed.Collider.near(p[0], p[1], 0.01).Count(c => Math.Abs(c[0] - p[0]) < 1e-3 && Math.Abs(c[1] - p[1]) < 1e-3 && Math.Abs(c[2] - p[2]) < 1e-3)).ToArray();

        /// <summary>every cylinder within r of (x, y): the collider's near reads a few metres, so walk it in 8 m steps</summary>
        List<float[]> Around(double x, double y, double r)
        {
            var seen = new HashSet<float[]>();
            for (double gy = y - r; gy <= y + r; gy += 8)
                for (double gx = x - r; gx <= x + r; gx += 8)
                    foreach (var c in _feed.Collider.near(gx, gy, 12)) if (Math.Abs(c[0] - x) <= r && Math.Abs(c[1] - y) <= r) seen.Add(c);
            return seen.ToList();
        }

        static bool IsTrunk(float[] c) => Math.Abs(c[2] - Math.Max(0.15f, 0.02f * (c[4] - c[3] - 1))) < 1e-3f && c[5] == 0;

        static string Times(int[] held) => string.Join("/", held.Distinct().OrderBy(n => n));

        [Test]
        public void CellsStreamOutAndBackRoundTheFixedCylinders()
        {
            var fixedOnes = new List<float[]>();
            for (int i = 0; i < FixedN; i++) fixedOnes.Add(_feed.Cylinder("fixed", X + 40 + 7 * i, Y - 30, 0.5, 0, 10));
            var post = _feed.Cylinder("post", X, Y, 0.3, 0, 10);
            var fails = new List<string>();
            void Check(bool ok, string label) { TestContext.WriteLine($"{(ok ? "ok  " : "FAIL")} {label}"); if (!ok) fails.Add(label); }
            bool Kept() => Held(fixedOnes).All(n => n == 1) && Held(new[] { post })[0] == 1;

            int far = At(X + 60000, Y + 60000);
            Check(far == FixedN + 1, $"far away: only the fixed cylinders and the post left ({far})");
            int homeN = -1;
            List<float[]> rocks = null;
            for (int trip = 1; trip <= 2; trip++)
            {
                int n = At(X, Y);
                if (rocks == null)
                {
                    // the rocks: every cylinder that is not a trunk (radius max(0.15, 0.02 h), from z - 1 to z + h) or one of ours
                    rocks = Around(X, Y, 300).Where(c => !IsTrunk(c) && !fixedOnes.Contains(c) && c != post).ToList();
                    homeN = n;
                    Check(rocks.Count > 0, $"back home ({trip}): rocks loaded ({rocks.Count} solid rocks)");
                    Check(_trees.CellCount > 0 && homeN > FixedN + 1 + rocks.Count,
                        $"the start streamed trees into the collider ({homeN} at home, {rocks.Count} rocks, {FixedN + 1} fixed)");
                }
                else Check(n == homeN, $"back home ({trip}): the same count as the first time ({n} vs {homeN})");
                var held = Held(rocks);
                Check(held.All(h => h == 1), $"back home ({trip}): each rock held once (held {Times(held)} times)");
                Check(Kept(), $"back home ({trip}): the post and the fixed cylinders are there");

                At(X + 1800, Y);
                held = Held(rocks);
                Check(held.All(h => h == 1), $"1.8 km off ({trip}): the rocks still solid (held {Times(held)} times)");
                Check(Kept(), $"1.8 km off ({trip}): the post and the fixed cylinders stay");
                At(X + 4500, Y);
                held = Held(rocks);
                Check(held.All(h => h == 0), $"4.5 km off ({trip}): the rocks left the collider (held {Times(held)} times)");
                Check(Kept(), $"4.5 km off ({trip}): the post and the fixed cylinders stay");
                int back = At(X, Y);
                held = Held(rocks);
                Check(held.All(h => h == 1) && back == homeN, $"back from 4.5 km ({trip}): each rock held once ({Times(held)}, {back} vs {homeN})");
                far = At(X + 60000, Y + 60000);
                Check(far == FixedN + 1 && Kept(), $"far away ({trip}): trees and rocks gone, only the fixed cylinders and the post left ({far})");
            }
            Assert.IsEmpty(fails, string.Join("\n", fails));
        }
    }
}
