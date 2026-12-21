using System;
using System.Collections.Generic;
using SnowboardAnywhere.Game.Trees.Kit;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.TreeKit.Tests
{
    /// <summary>trees on flat ground for TreeBrush to brush (TS treepuffcheck's forest()): species, x, y, z, h, cr each</summary>
    internal sealed class FlatForest : ICrownSource
    {
        public readonly List<double[]> Trees;
        readonly CrownHit c = new CrownHit();

        public FlatForest(params double[][] trees) { Trees = new List<double[]>(trees); }

        /// <summary>TS treepuffcheck's seeded Math.random (mulberry32), so the puffs draw what TS's draw</summary>
        public static Func<double> Seeded(uint seed)
        {
            uint a = seed;
            return () =>
            {
                unchecked
                {
                    a += 0x6d2b79f5;
                    int t = DetMath.imul((int)(a ^ (a >> 15)), (int)(a | 1));
                    t ^= t + DetMath.imul(t ^ (int)((uint)t >> 7), t | 61);
                    return ((uint)(t ^ (int)((uint)t >> 14))) / 4294967296.0;
                }
            };
        }

        public bool TrunkAt(double x, double y, double z, double reach, CrownHit o)
        {
            double best = double.PositiveInfinity;
            foreach (var t in Trees)
            {
                if (z < t[3] - 1 || z > t[3] + t[4]) continue;
                double gap = DetMath.hypot(x - t[1], y - t[2]) - Math.Max(0.15, t[4] * 0.02);
                if (gap < reach && gap < best) { best = gap; o.Set(t[1], t[2], t[3], t[4], t[5], (int)t[0], 1, z + 0.9, t[5]); }
            }
            return best < double.PositiveInfinity;
        }

        public void TreesNear(double x, double y, double r, CrownHit o, Action<CrownHit> visit)
        {
            foreach (var t in Trees)
            {
                if (Math.Abs(t[1] - x) > r || Math.Abs(t[2] - y) > r) continue;
                o.Set(t[1], t[2], t[3], t[4], t[5], (int)t[0], 0, 0, 0);
                visit(o);
            }
        }

        public bool CrownContact(double x, double y, double z, CrownHit o)
        {
            double best = 0;
            foreach (var t in Trees)
            {
                double k = TreeBrush.CrownOverlap((int)t[0], t[1], t[2], t[3], t[4], t[5], x, y, z, c);
                if (k > best) { best = k; o.Set(t[1], t[2], t[3], t[4], t[5], (int)t[0], k, c.At, c.R); }
            }
            return best > 0;
        }
    }
}
