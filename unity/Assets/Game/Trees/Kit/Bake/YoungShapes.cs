using System;
using static SnowboardAnywhere.Game.Trees.Kit.KitParts;

namespace SnowboardAnywhere.Game.Trees.Kit
{
    /// <summary>
    /// The young spruce and pine of the shrub layer (<see cref="ShrubKit"/>), a sapling to a few metres high, built from
    /// branch cards as the grown trees are. A spruce is a full skirt of boughs, level at the ground and rising to a bare
    /// leader; a lodgepole is a few clear rings of bare branches sweeping up, each ending in a thick brush of needles, one
    /// ring a year. Each stays within the triangles of the cone it stands in for (<see cref="TreeKitBudget"/>). Unit
    /// height, crown radius 1.
    /// </summary>
    static class YoungShapes
    {
        /// <summary>crown radius over height as shaped: the middle of Vail's young conifers as drawn (ShrubKit.Look)</summary>
        const double Radius = 0.26;
        /// <summary>young boughs are short and springy: they hold a little less snow than a grown tree's</summary>
        const double SnowHold = 0.85;

        /// <summary>a ring of branches: height, reach (crown radii), cards, rise and outer bend (rad, up is +), one quad a card</summary>
        readonly struct Ring
        {
            public readonly double Y, Reach, Rise, Bend;
            public readonly int Cards;
            public readonly bool Single;
            public Ring(double y, double reach, int cards, double rise, double bend, bool single = false)
            {
                Y = y; Reach = reach; Cards = cards; Rise = rise; Bend = bend; Single = single;
            }
        }

        static readonly Ring[] SpruceRings =
        {
            new Ring(0.08, 1, 5, 0, 0.15), new Ring(0.2, 0.92, 4, 0.05, 0.15), new Ring(0.32, 0.8, 4, 0.12, 0.15),
            new Ring(0.43, 0.74, 4, 0.15, 0, true), new Ring(0.54, 0.62, 4, 0.22, 0, true), new Ring(0.65, 0.48, 3, 0.3, 0, true),
            new Ring(0.75, 0.35, 2, 0.45, 0, true), new Ring(0.83, 0.2, 2, 0.6, 0, true),
        };

        static readonly Ring[] PineRings =
        {
            new Ring(0.06, 0.95, 5, 0.62, 0, true), new Ring(0.2, 1, 5, 0.76, 0, true), new Ring(0.36, 0.8, 4, 0.9, 0, true),
            new Ring(0.52, 0.56, 4, 1.02, 0, true), new Ring(0.66, 0.34, 3, 1.1, 0, true),
        };

        /// <summary>a young lodgepole's needles against a grown one's: a deeper, bluer green</summary>
        static readonly Rgb Fresh = new Rgb(0.4, 0.6, 0.55);

        public static KitMesh Spruce(int variant, double[] cellMean, double[] barkMean)
        {
            var (b, r, tints) = Start(TreeSpecies.All[0], variant, cellMean, barkMean);
            // the boughs hide the stem above its foot, and the middle cards carry their own
            Trunk(b, 0.12, 0.012, 3, 0, tints.Bark);
            b.Kind = KitMesh.BranchCard;
            // hung from the top, a spray is a cone: narrow at the leader, its twigs falling outward
            Middle(b, 0.92, -0.88, 1.5, TreeSpecies.SpruceA, tints.Needle);
            Rings(b, r, SpruceRings, new[] { TreeSpecies.SpruceA, TreeSpecies.SpruceB }, 1.3, tints.Needle);
            Leader(b, 0.82, 0.18, 0.2, TreeAtlas.CellRect(TreeSpecies.SpruceB), tints.Needle);
            return b.Build(Radius);
        }

        public static KitMesh Pine(int variant, double[] cellMean, double[] barkMean)
        {
            const int Lodgepole = 4;
            var (b, r, tints) = Start(TreeSpecies.All[Lodgepole], variant, cellMean, barkMean);
            Trunk(b, 0.95, 0.014, 4, 3, tints.Bark);
            b.Kind = KitMesh.BranchCard;
            var needle = new Rgb(tints.Needle.R * Fresh.R, tints.Needle.G * Fresh.G, tints.Needle.B * Fresh.B);
            Brushes(b, r, PineRings, needle);
            Leader(b, 0.7, 0.3, 0.5, ShootPaint.Brush(TreeAtlas.CellRect(TreeSpecies.LodgepoleCell)), needle);
            return b.Build(Radius);
        }

        static (KitBuilder, Func<double>, TreeShapes.Tints) Start(Species sp, int variant, double[] cellMean, double[] barkMean)
        {
            var r = TreeSpecies.Rng(6100 + sp.Id * 101 + variant * 47);
            // the two variants take the ends of the species' needle colours
            var tints = TreeShapes.TintsOf(sp, variant * (TreeSpecies.Variants - 1), cellMean, barkMean, r);
            return (new KitBuilder { NormR = Radius, NormY = 0.45 }, r, tints);
        }

        static void Trunk(KitBuilder b, double top, double radius, int sides, int swatch, Rgb bark) =>
            Tube(b, new[] { new Pt(0, 0, 0, radius), new Pt(0, top, 0, radius * 0.3) }, sides, TreeAtlas.BarkRect(swatch),
                bark, y => 0.65 + 0.25 * y);

        static void Rings(KitBuilder b, Func<double> r, Ring[] rings, int[] cells, double width, Rgb needle)
        {
            b.HoldK = SnowHold;
            double turn = 0;
            for (int i = 0; i < rings.Length; i++)
            {
                var ring = rings[i];
                turn += 2.4; // the golden angle: no branch stands right over the one below
                for (int j = 0; j < ring.Cards; j++)
                {
                    double az = turn + (j + 0.35 * (r() - 0.5)) * Math.PI * 2 / ring.Cards, rise = ring.Rise + 0.16 * (r() - 0.5);
                    double len = Radius * ring.Reach * (0.88 + 0.2 * r()) / Math.Cos(rise + ring.Bend / 2), reach = Radius * ring.Reach;
                    var dir = new V3(Math.Cos(az) * Math.Cos(rise), Math.Sin(rise), Math.Sin(az) * Math.Cos(rise));
                    double roll = (j % 2 == 1 ? 1 : -1) * (0.2 + 0.35 * r());
                    Card(b, new V3(0, ring.Y + 0.02 * (r() - 0.5), 0), dir, len, len * width, roll, -ring.Bend,
                        TreeAtlas.CellRect(cells[i % cells.Length]),
                        needle, (x, y, z, t) => (0.6 + 0.4 * Clamp01(Sim.Geom2D.Length(x, z) / reach)) * (0.85 + 0.15 * y), ring.Single);
                }
            }
        }

        /// <summary>a pine's rings: a branch is two crossed cards of the one brush, so it is as thick from every side</summary>
        static void Brushes(KitBuilder b, Func<double> r, Ring[] rings, Rgb needle)
        {
            b.HoldK = SnowHold;
            var uv = ShootPaint.Brush(TreeAtlas.CellRect(TreeSpecies.LodgepoleCell));
            double turn = 0;
            foreach (var ring in rings)
            {
                turn += 2.4;
                for (int j = 0; j < ring.Cards; j++)
                {
                    double az = turn + (j + 0.4 * (r() - 0.5)) * Math.PI * 2 / ring.Cards, rise = ring.Rise + 0.2 * (r() - 0.5);
                    double len = Radius * ring.Reach * (0.85 + 0.2 * r()) / Math.Cos(rise), y = ring.Y + 0.03 * (r() - 0.5);
                    var dir = new V3(Math.Cos(az) * Math.Cos(rise), Math.Sin(rise), Math.Sin(az) * Math.Cos(rise));
                    for (int k = 0; k < 2; k++)
                        Card(b, new V3(0, y, 0), dir, len, Radius * 0.7, k * Math.PI / 2 + 0.4, 0, uv, needle,
                            (x, yy, z, t) => 0.65 + 0.35 * t, true);
                }
            }
        }

        /// <summary>the shaded middle of the crown, so no sky shows between the boughs: two crossed cards from y up (or down)</summary>
        static void Middle(KitBuilder b, double y, double height, double width, int cell, Rgb needle)
        {
            // upright and behind the boughs: snow on it would run down the tree as a stripe, so it takes next to none
            (b.HoldK, b.Kind) = (0, KitMesh.Plain);
            for (int k = 0; k < 2; k++)
                Card(b, new V3(0, y, 0), new V3(0, Math.Sign(height), 0), Math.Abs(height), Radius * width, k * Math.PI / 2 + 0.8, 0,
                    TreeAtlas.CellRect(cell), needle, (x, yy, z, t) => 0.6, true);
            b.Kind = KitMesh.BranchCard;
        }

        /// <summary>the year's leader: two crossed upright cards at the top</summary>
        static void Leader(KitBuilder b, double y, double height, double width, UvRect uv, Rgb needle)
        {
            b.HoldK = SnowHold * 0.3;
            for (int k = 0; k < 2; k++)
                Card(b, new V3(0, y, 0), new V3(0, 1, 0), height, Radius * width, k * Math.PI / 2 + 0.3, 0,
                    uv, needle, (x, yy, z, t) => 1, true);
        }
    }
}
