using System;
using System.Collections.Generic;
using SnowboardAnywhere.Sim;
using static SnowboardAnywhere.Game.Trees.Kit.KitParts;

namespace SnowboardAnywhere.Game.Trees.Kit
{
    /// <summary>
    /// The grown spire conifers (spruce, fir, Douglas, hemlock) and the limber pine: one tapering crown to a single fine
    /// leader. The boughs climb a spiral, closer together as they shorten, so each lies over the next all the way up and the
    /// trunk shows only in small gaps; the low ones droop and turn up at the tip. Behind them a shaded
    /// middle hangs round the trunk from the top down, narrow above and wide below. Both LODs stand on
    /// <see cref="CrownProfile"/>, which the brushing reads. Unit height, crown radius 1.
    /// </summary>
    static partial class SpireShapes
    {
        /// <summary>how a species carries its boughs</summary>
        sealed class Habit
        {
            /// <summary>boughs up the tree, and how much closer they stand where the crown narrows (0: even)</summary>
            public int Boughs;
            public double Closer = 0.6;
            /// <summary>a bough's fall (rad, + is down) at the crown's base, middle and top, and its tip's turn up at the base</summary>
            public double Low, Mid, High, TipUp;
            /// <summary>a bough's width over its reach</summary>
            public double Width = 1.2;
            /// <summary>how far out the shaded middle hangs (shares of the crown)</summary>
            public double Inside = 0.5;
            /// <summary>how far a LOD1 tier's points hang (crown radii)</summary>
            public double Hang;
            /// <summary>a LOD1 cone's reach over the boughs': a cone is solid where they are ragged, and must cover the same sky</summary>
            public double Solid = 0.96;
        }

        static Habit HabitOf(TreeForm form) => form switch
        {
            TreeForm.Spruce => new Habit { Boughs = 140, Low = 0.85, Mid = 0.8, High = 0.5, TipUp = 0.35, Hang = 0.35 },
            TreeForm.Fir => new Habit
            {
                Boughs = 160, Low = 0.6, Mid = 0.55, High = 0.25, TipUp = 0.2, Width = 1.4, Inside = 0.6, Hang = 0.2, Solid = 0.88,
            },
            TreeForm.Douglas => new Habit { Boughs = 140, Low = 0.45, Mid = 0.3, High = -0.3, TipUp = 0.35, Width = 1.15, Hang = 0.2, Solid = 1.08 },
            TreeForm.Hemlock => new Habit { Boughs = 150, Low = 0.4, Mid = 0.4, High = 0.2, TipUp = -0.3, Width = 1.15, Hang = 0.3, Solid = 1.12 },
            TreeForm.Limber => new Habit
            {
                Boughs = 90, Closer = 0.3, Low = 0.2, Mid = 0, High = -0.5, TipUp = 0.3, Width = 1.05, Hang = 0,
            },
            _ => null,
        };

        /// <summary>what sets one tree of a species apart from the next</summary>
        sealed class Character
        {
            /// <summary>the bare spike over the last bough, and the bare trunk under the first (shares of the height)</summary>
            public double Spike, Bare;
            /// <summary>how far the crown draws in between its skirt and its top</summary>
            public double Waist;
            /// <summary>how much shorter the boughs are on the side the wind comes from</summary>
            public double Flag;
            /// <summary>heights in the crown (0..1) where most boughs are gone</summary>
            public double[] Gaps = Array.Empty<double>();
            /// <summary>how unevenly long the boughs are</summary>
            public double Ragged;
            /// <summary>the share of the species' boughs</summary>
            public double Dense = 1;
        }

        static readonly Character[] Characters =
        {
            new Character { Spike = 0.035, Waist = 0.02, Ragged = 0.16 },
            new Character { Spike = 0.03, Waist = 0.14, Ragged = 0.14 },
            new Character { Spike = 0.045, Bare = 0.03, Waist = 0.05, Ragged = 0.3, Gaps = new[] { 0.62 }, Dense = 0.95 },
            new Character { Spike = 0.08, Waist = 0.08, Flag = 0.3, Ragged = 0.22, Gaps = new[] { 0.48 } },
        };

        /// <summary>the crown swells out from the profile's straight taper by this power, less so toward the fine tip</summary>
        const double Rounder = 0.82;
        const double GapHalf = 0.035, GapShare = 0.6;
        /// <summary>the golden angle: no bough stands right over the one below</summary>
        const double Turn = 2.4;
        /// <summary>the crown's share a bough is spaced and drawn by at the least, so the top still has some</summary>
        const double Least = 0.1;
        /// <summary>above this share of the crown a bough is too short for its bend to show: one quad</summary>
        const double BentTo = 0.5;

        /// <summary>whether a form is built here</summary>
        public static bool Builds(TreeForm form) => HabitOf(form) != null;

        /// <summary>one tree's fixed parts, the same at every LOD</summary>
        sealed class Tree
        {
            public Species Sp;
            public Habit Habit;
            public Character Own;
            public double R, FlagAz;
            public int Seed;
            public double Base => Sp.CrownBase + Own.Bare;
            public double Top => 1 - Own.Spike;
            /// <summary>the crown's radius at height y, over the species' profile where it draws in</summary>
            public double Reach(double y)
            {
                double t = Clamp01((y - Sp.CrownBase) / (1 - Sp.CrownBase));
                double round = Math.Pow(CrownProfile.At(Sp.Form, t), Lerp(Rounder, 1, t * t));
                return R * round * (1 - Own.Waist * Math.Sin(Math.PI * Math.Sqrt(t)));
            }
            /// <summary>a bough's share of its reach on the side it grows</summary>
            public double Side(double az) => 1 - Own.Flag * (0.5 + 0.5 * Math.Cos(az - FlagAz));
        }

        static Tree Make(Species sp, double R, int variant, int seed) => new Tree
        {
            Sp = sp, Habit = HabitOf(sp.Form), Own = Characters[variant], R = R, Seed = seed, FlagAz = seed * 0.7,
        };

        /// <summary>LOD0, or its one-quad cards (<see cref="KitBuilder.Chords"/>)</summary>
        public static KitBuilder Lod0(Species sp, double R, int variant, int seed, double[] cellMean, double[] barkMean, bool chords)
        {
            var tree = Make(sp, R, variant, seed);
            var r = TreeSpecies.Rng(seed + 1);
            var tints = TreeShapes.TintsOf(sp, variant, cellMean, barkMean, r);
            var b = new KitBuilder { NormR = R, NormY = TreeShapes.NormY(sp.Form), Chords = chords };
            TrunkOf(b, tree, tints.Bark, 7);
            Middle(b, tree, tints.Needle);
            b.Kind = KitMesh.BranchCard;
            Boughs(b, tree, r, tints.Needle);
            Leader(b, tree, tints.Needle);
            return b;
        }

        /// <summary>the trunk; the boughs keep the wind's snow off all but its foot (TreeKit.hlsl TreeTrunkOpen reads the hold)</summary>
        static void TrunkOf(KitBuilder b, Tree tree, Rgb bark, int sides) =>
            TreeShapes.NearTrunk(b, TreeShapes.TrunkPath(tree.Sp, tree.Seed, 4, 1, 0.08), sides, TreeAtlas.BarkRect(tree.Sp.BarkSwatch),
                bark, y => 0.4 + 0.2 * y, false, t => TUBE_HOLD * Math.Max(0, 1 - 4 * t));

        /// <summary>one bough of a tree's plan, the same at every LOD that draws boughs</summary>
        struct Bough
        {
            public V3 Root, Dir;
            /// <summary>length, reach from the trunk, width and roll as one card, and how far the outer half bends down (- up)</summary>
            public double Len, Reach, Width, Roll, Bend;
            /// <summary>its height in the crown, 0 at the lowest bough .. 1 at the top, and its number from the lowest</summary>
            public double T;
            public int N;
        }

        static void Boughs(KitBuilder b, Tree tree, Func<double> r, Rgb needle)
        {
            foreach (var g in PlanBoughs(tree, r))
                Card(b, g.Root, g.Dir, g.Len, g.Width, g.Roll, g.Bend, CellOf(tree, g.N), needle,
                    (x, y, z, s) => BoughShade(x, y, z, g.Reach) * (0.9 + 0.1 * s), g.T >= BentTo);
        }

        static UvRect CellOf(Tree tree, int n) => TreeAtlas.CellRect(tree.Sp.Cells[n % tree.Sp.Cells.Length]);

        /// <summary>a bough's own shade: darker toward the trunk and low in the tree</summary>
        static double BoughShade(double x, double y, double z, double reach) =>
            (0.5 + 0.5 * Clamp01(Geom2D.Length(x, z) / reach)) * (0.78 + 0.22 * Clamp01(y));

        /// <summary>the tree's boughs from the lowest up</summary>
        static IEnumerable<Bough> PlanBoughs(Tree tree, Func<double> r)
        {
            var (h, own, sp) = (tree.Habit, tree.Own, tree.Sp);
            double Near(double y) => Math.Pow(Math.Max(Least, tree.Reach(y) / tree.R), -h.Closer);
            double sum = 0;
            const int Steps = 200;
            for (int i = 0; i < Steps; i++) sum += Near(Lerp(tree.Base, tree.Top, (i + 0.5) / Steps)) / Steps;
            double gap = (tree.Top - tree.Base) * sum / (h.Boughs * own.Dense), az = tree.Seed;
            int n = 0;
            for (double y = tree.Base + 0.01; y < tree.Top; y += gap / Near(y), n++)
            {
                az += Turn;
                // every draw is made before a bough is left out, so a gap moves no other bough
                double turn = az + 0.5 * (r() - 0.5), at = y + 0.012 * (r() - 0.5), tilt = 0.24 * (r() - 0.5);
                double size = 1 + own.Ragged * (r() - 0.6), roll = (n % 2 == 1 ? 1 : -1) * (0.25 + 0.45 * r()), keep = r();
                double t = (y - tree.Base) / (tree.Top - tree.Base);
                if (keep < GapShare && Array.Exists(own.Gaps, g => Math.Abs(t - g) < GapHalf)) continue;
                double reach = Math.Max(Least * tree.R, tree.Reach(y)) * size * tree.Side(turn);
                double fall = (t < 0.5 ? Lerp(h.Low, h.Mid, t * 2) : Lerp(h.Mid, h.High, t * 2 - 1)) + tilt;
                double up = t < BentTo ? h.TipUp * (1 - t) * (0.7 + 0.6 * r()) : 0;
                double len = reach * 0.95 / Math.Cos(fall - up / 2);
                // the lowest boughs lie out on the snow, not through it
                fall = Math.Min(fall, Math.Asin(Clamp01(at / len)));
                double stem = sp.Trunk * (1 - y * 0.85);
                yield return new Bough
                {
                    Root = new V3(Math.Cos(turn) * stem, at, Math.Sin(turn) * stem),
                    Dir = new V3(Math.Cos(turn) * Math.Cos(fall), -Math.Sin(fall), Math.Sin(turn) * Math.Cos(fall)),
                    Len = len, Reach = reach, Width = reach * h.Width, Roll = roll, Bend = -up, T = t, N = n,
                };
            }
        }

        /// <summary>
        /// the shaded middle: tiers of three cards round the trunk like a tent, so one stands before it from every side. Each
        /// hangs from its top, where a spray is narrow. Snow on it would run down the tree as a stripe, so it takes none
        /// </summary>
        static void Middle(KitBuilder b, Tree tree, Rgb needle)
        {
            const int Tiers = 5, Sides = 3;
            const double Across = 1.5, Overlap = 1.35, Shade = 0.5;
            (b.HoldK, b.Kind) = (0, KitMesh.Plain);
            double foot = tree.Base + 0.02, step = (tree.Top - foot) / Tiers;
            for (int k = 0; k < Tiers; k++)
                for (int j = 0; j < Sides; j++)
                {
                    double top = tree.Top - k * step, low = Math.Max(foot, top - step * Overlap), wide = tree.Reach(low);
                    double az = tree.Seed + k * 1.1 + j * Math.PI * 2 / Sides;
                    double hung = tree.Reach(top) * tree.Habit.Inside * 0.5, outward = wide * tree.Habit.Inside - hung;
                    var from = new V3(Math.Cos(az) * hung, top, Math.Sin(az) * hung);
                    var dir = new V3(Math.Cos(az) * outward, low - top, Math.Sin(az) * outward);
                    Card(b, from, dir, Math.Sqrt(dir.LengthSq), wide * Across, 0, 0,
                        TreeAtlas.CellRect(tree.Sp.Cells[j % tree.Sp.Cells.Length]), needle, (x, y, z, t) => Shade, true);
                }
            b.HoldK = 1;
        }

        /// <summary>the year's leader: the trunk's bare point with a narrow sleeve of twigs hung round it</summary>
        static void Leader(KitBuilder b, Tree tree, Rgb needle)
        {
            b.HoldK = 0.5;
            double len = tree.Own.Spike + 0.05;
            for (int k = 0; k < 2; k++)
                Card(b, new V3(0, 0.992, 0), new V3(0, -1, 0), len, tree.R * 0.26, k * Math.PI / 2 + 0.3, 0,
                    TreeAtlas.CellRect(tree.Sp.Cells[0]), needle, (x, y, z, t) => 1, true);
            b.HoldK = 1;
        }

        /// <summary>LOD1: the trunk's foot and four star-edged dense cones on the same crown, the last to the leader's tip</summary>
        public static KitBuilder Lod1(Species sp, double R, int variant, int seed, double[] cellMean, double[] barkMean)
        {
            const int Tiers = 4;
            var tree = Make(sp, R, variant, seed);
            var r = TreeSpecies.Rng(seed + 1);
            var tints = TreeShapes.TintsOf(sp, variant, cellMean, barkMean, r);
            var b = new KitBuilder { NormR = R, NormY = TreeShapes.NormY(sp.Form) };
            TreeShapes.Trunk(b, TreeShapes.TrunkPath(sp, seed, 1, 0.3, 0.6), 5, TreeAtlas.BarkRect(sp.BarkSwatch), tints.Bark, _ => 0.7);
            var dense = TreeAtlas.CellRect(TreeSpecies.Dense);
            double thin = tree.Own.Flag * 0.5;
            for (int k = 0; k < Tiers; k++)
            {
                double y = k == 0 ? Math.Max(0.015, tree.Base - 0.03) : Lerp(tree.Base, tree.Top, (double)k / Tiers);
                double next = Lerp(tree.Base, tree.Top, (k + 1.0) / Tiers);
                double reach = tree.Reach(y) * tree.Habit.Solid * (1 - thin), lean = -thin * reach;
                double top = k == Tiers - 1 ? 1 : next + 0.3 * (tree.Top - tree.Base);
                StarCone(b, y, top, reach, 5, r() * Math.PI * 2, tree.Habit.Hang * (k == 0 ? 0.3 : 1), dense, tints.NeedleDense * 0.82, 0.6,
                    Math.Cos(tree.FlagAz) * lean, Math.Sin(tree.FlagAz) * lean);
            }
            return b;
        }
    }
}
