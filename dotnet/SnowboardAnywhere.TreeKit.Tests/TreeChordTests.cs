using System;
using System.Collections.Generic;
using NUnit.Framework;
using SnowboardAnywhere.Game.Trees;
using SnowboardAnywhere.Game.Trees.Kit;
using SnowboardAnywhere.Pack;

namespace SnowboardAnywhere.TreeKit.Tests
{
    /// <summary>
    /// The mid-distance LOD0 set (TreeShapes.Lod0Chords): each bent branch card as one quad from its root to its tip. It
    /// keeps the cards' tips where LOD0 has them and covers the same card area, with fewer triangles.
    /// </summary>
    public class TreeChordTests
    {
        static (KitMesh[][] full, KitMesh[][] chords) Build()
        {
            var species = PackContract.Load(TestContext.CurrentContext.TestDirectory).Species;
            var atlas = TreeAtlas.Build();
            var full = TreeShapes.Build(species, atlas.CellMean, atlas.BarkMean).lod0;
            return (full, TreeShapes.Lod0Chords(species, atlas.CellMean, atlas.BarkMean));
        }

        /// <summary>a branch card's triangle: its uvs lie in the atlas's cell rows, above the bark row</summary>
        static bool IsCard(KitMesh m, int tri)
        {
            double barkTop = TreeAtlas.BarkRect(0, 0).V1;
            for (int k = 0; k < 3; k++) if (m.Uv[m.Idx[tri * 3 + k] * 2 + 1] <= barkTop) return false;
            return true;
        }

        static double CardArea(KitMesh m)
        {
            double area = 0;
            for (int t = 0; t < m.Triangles; t++)
            {
                if (!IsCard(m, t)) continue;
                int a = m.Idx[t * 3] * 3, b = m.Idx[t * 3 + 1] * 3, c = m.Idx[t * 3 + 2] * 3;
                double ux = m.Pos[b] - m.Pos[a], uy = m.Pos[b + 1] - m.Pos[a + 1], uz = m.Pos[b + 2] - m.Pos[a + 2];
                double vx = m.Pos[c] - m.Pos[a], vy = m.Pos[c + 1] - m.Pos[a + 1], vz = m.Pos[c + 2] - m.Pos[a + 2];
                area += 0.5 * Math.Sqrt(Math.Pow(uy * vz - uz * vy, 2) + Math.Pow(uz * vx - ux * vz, 2) + Math.Pow(ux * vy - uy * vx, 2));
            }
            return area;
        }

        /// <summary>
        /// a vertex of m lies here, to float rounding: each set is scaled to height 1 by its own highest point, which moves
        /// a spire's cards by a millionth (0.03 mm on a 30 m tree)
        /// </summary>
        static bool HasPoint(KitMesh m, float x, float y, float z)
        {
            const float Round = 5e-6f;
            for (int i = 0; i < m.Pos.Length; i += 3)
                if (Math.Abs(m.Pos[i] - x) < Round && Math.Abs(m.Pos[i + 1] - y) < Round && Math.Abs(m.Pos[i + 2] - z) < Round) return true;
            return false;
        }

        [Test]
        public void ChordCardsKeepTheirTipsAndArea()
        {
            var (full, chords) = Build();
            int fewer = 0;
            for (int s = 0; s < full.Length; s++)
                for (int v = 0; v < TreeSpecies.Variants; v++)
                {
                    KitMesh f = full[s][v], c = chords[s][v];
                    string at = $"species {s} variant {v}";
                    Assert.That(c.Triangles, Is.LessThanOrEqualTo(f.Triangles), at);
                    if (c.Triangles < f.Triangles) fewer++;
                    // a snag has no cards
                    if (CardArea(f) > 0)
                        Assert.That(CardArea(c) / CardArea(f), Is.InRange(0.95, 1.05), $"{at}: chord over bent card area");
                    // every card's tip pair is a vertex of LOD0 too: at least half of each chord card's corners
                    var cardV = new HashSet<int>();
                    for (int t = 0; t < c.Triangles; t++) if (IsCard(c, t)) for (int k = 0; k < 3; k++) cardV.Add(c.Idx[t * 3 + k]);
                    int kept = 0;
                    foreach (int i in cardV) if (HasPoint(f, c.Pos[i * 3], c.Pos[i * 3 + 1], c.Pos[i * 3 + 2])) kept++;
                    Assert.That(kept, Is.GreaterThanOrEqualTo(cardV.Count / 2), $"{at}: card corners where LOD0 has them");
                }
            Assert.That(fewer, Is.GreaterThanOrEqualTo(30), "species x variants with fewer triangles");
        }
    }
}
