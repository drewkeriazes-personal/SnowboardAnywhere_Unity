using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Game.Lifts;
using SnowboardAnywhere.Game.Props;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Game.World.Built;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.EngineFree.Tests
{
    /// <summary>the unload signs at a chairlift's top: where they stand, what they keep clear of and what they say</summary>
    public sealed class UnloadSignTests
    {
        static readonly SignFont Font = SignFont.Parse(File.ReadAllText(Path.Combine(Repo.Assets, "Game/Props/Resources/SignFont.json")));
        static readonly TrailGrading[] Gradings = { TrailGrading.NorthAmerica, TrailGrading.Europe, TrailGrading.Japan };

        /// <summary>a straight lift north from (x, 0), climbing `slope` m a metre, with towers this far before its top end</summary>
        static LiftFeature Line(double long_, double[] towers, bool upFromA = true, int seats = 4, string type = "chair_lift",
            double slope = 0.3, double x = 0)
        {
            double[] At(double y) => new[] { x, y, 2000 + slope * y };
            var ends = new[] { At(0), At(long_) };
            var stand = towers.Select(t => At(long_ - t)).Select(p => new[] { p[0], p[1], p[2], 11.0 }).ToList();
            // one a long way down, so the pack has towers and the contract's own spacing is not asked for
            stand.Add(new[] { x, long_ * 0.2, 2000 + slope * long_ * 0.2, 11.0 });
            stand = stand.OrderBy(t => upFromA ? t[1] : -t[1]).ToList();
            return new LiftFeature
            {
                Name = "a chair", Type = type, Stations = upFromA ? ends : ends.Reverse().ToArray(), Towers = stand.ToArray(),
                Capacity = seats == 6 ? 3200 : seats == 4 ? 2400 : 1000,
            };
        }

        static LiftRuntime Built(LiftFeature f) => LiftRuntime.Build(f, (x, y) => double.NaN, Repo.Contract.LiftTowers);

        static List<UnloadSignSpot> Signs(LiftRuntime l) => UnloadSignSites.Of(l, new[] { l });

        /// <summary>the spot the rider gets off at, on the line's middle</summary>
        static (double x, double y) Spot(LiftRuntime l)
        {
            var seat = l.SeatAt(l.RideLength, new double[3]);
            var (ux, uy) = l.UpAtTop;
            return (seat[0] - uy * l.lateralOff, seat[1] + ux * l.lateralOff);
        }

        static double Before(LiftRuntime l, UnloadSignSpot s) { var (x, y) = Spot(l); return Geom2D.Length(s.X - x, s.Y - y); }

        [TestCase(true, UnloadSignMount.Tower)]
        [TestCase(false, UnloadSignMount.OverLadder)]
        public void TheWarningIsOnTheNearestTowerFarEnoughAhead(bool upFromA, UnloadSignMount mount)
        {
            var l = Built(Line(900, new[] { 20.0, 40, 60 }, upFromA)); // 12, 32 and 52 m before the spot
            var signs = Signs(l);
            Assert.That(signs.Select(s => s.Mount), Is.EqualTo(new[] { mount, UnloadSignMount.Post }));
            Assert.That(signs[0].Y, Is.EqualTo(860).Within(0.01), "the second one");
            Assert.That(signs[0].Cable, Is.EqualTo(2000 + 0.3 * 860 + 11).Within(0.01));
            Assert.That(Before(l, signs[1]), Is.LessThan(0.05), "and the last sign at the spot");
            foreach (var s in signs) Assert.That(Math.Cos(s.Heading), Is.EqualTo(1).Within(1e-6), "read by riders going up");
        }

        [Test]
        public void ItsDistanceIsAlongTheCableOnASteepLift([Values(true, false)] bool upFromA)
        {
            // over the length of this lift the cable is 200 m longer than its map line
            var l = Built(Line(1400, new[] { 45.0 }, upFromA, slope: 0.6));
            Assert.That(l.length - 1400, Is.GreaterThan(150));
            var signs = Signs(l);
            Assert.That(signs[0].Mount, Is.Not.EqualTo(UnloadSignMount.Mast));
            Assert.That(signs[0].Y, Is.EqualTo(1355).Within(0.01));
        }

        [Test]
        public void WithNoTowerInReachAMastOfItsOwnHoldsTheWarningUnderTheCable([Values(true, false)] bool upFromA,
            [Values(0, 0.3, 0.8)] double slope)
        {
            var l = Built(Line(900, new[] { 15.0, 120 }, upFromA, slope: slope));
            var signs = Signs(l);
            Assert.That(signs[0].Mount, Is.EqualTo(UnloadSignMount.Mast));
            Assert.That(Before(l, signs[0]), Is.InRange(UnloadSignSites.Least, UnloadSignSites.Most));
            double drop = signs[0].Cable - (2000 + slope * signs[0].Y);
            Assert.That(drop, Is.GreaterThan(4));
            var mesh = new UnloadSignKit(Font, TrailGrading.NorthAmerica).Build(UnloadSignMount.Mast, drop).mesh;
            Assert.That(mesh.Pos.Max(p => p.Y), Is.LessThan(-0.7), "its top is under the cable");
            Assert.That(mesh.Pos.Min(p => p.Y), Is.LessThan(-drop - 1), "its foot is in the snow");
        }

        [TestCase("gondola")]
        [TestCase("cable_car")]
        [TestCase("magic_carpet")]
        [TestCase("t-bar")]
        [TestCase("platter")]
        public void OnlyChairliftsHaveThem(string type) => Assert.That(Signs(Built(Line(900, new[] { 40.0 }, type: type))), Is.Empty);

        [Test]
        public void ALineTooShortForAWarningHasOnlyTheLastSign()
        {
            var signs = Signs(Built(Line(28, new double[0])));
            Assert.That(signs.Select(s => s.Mount), Is.EqualTo(new[] { UnloadSignMount.Post }));
        }

        [Test]
        public void ATowerAtTheUnloadingSpotSendsTheLastSignOutside([Values(6.0, 9, 15)] double tower)
        {
            var l = Built(Line(900, new[] { tower, 40 }));
            var last = Signs(l).Last();
            Assert.That(last.X, Is.GreaterThan(l.lateralOff + LiftRuntime.ChairWidth(4) / 2), "outside the up rope, on the riders' right");
            Assert.That(last.X, Is.LessThan(4), "inside the strip LiftRide sets nobody down in");
        }

        /// <summary>every sign's own box against the chairs on both ropes, as wide as they are drawn</summary>
        [Test]
        public void NoChairTouchesASign([Values(2, 4, 6)] int seats, [Values(true, false)] bool upFromA, [Values(40.0, 120)] double tower)
        {
            var l = Built(Line(900, new[] { tower }, upFromA, seats));
            Assert.That(l.seats, Is.EqualTo(seats));
            Assert.That(Signs(l)[0].Mount == UnloadSignMount.Mast, Is.EqualTo(tower > 100), "on the tower where one is in reach");
            double half = LiftKit.Chair(seats).Pos.Max(p => Math.Abs(p.X));
            // the riders go north either way, so their right is x
            double up = l.lateralOff, down = l.lateralOff - l.gauge;
            foreach (var s in Signs(l))
                foreach (var grading in Gradings)
                {
                    var mesh = new UnloadSignKit(Font, grading).Build(s.Mount, 9).mesh;
                    double left = s.X + mesh.Pos.Min(p => p.X), right = s.X + mesh.Pos.Max(p => p.X);
                    foreach (double rope in new[] { down, up })
                        Assert.That(right < rope - half || left > rope + half,
                            $"{s.Mount} {grading}: {left:F2} to {right:F2}, chair at {rope}");
                    Assert.That(s.X, Is.InRange(down, up), "between the ropes");
                    Assert.That(Math.Abs(s.X), Is.LessThan(4), "under the cable, where LiftRide sets nobody down");
                }
        }

        [Test]
        public void OnATowerItsSignsAreInFrontOfTheTubeAndTheLadder()
        {
            foreach (double height in new[] { 6.0, 11, 14, 20, 30 })
            {
                var tower = LiftKit.Tower(height);
                foreach (var (mount, turn) in new[] { (UnloadSignMount.Tower, 1), (UnloadSignMount.OverLadder, -1) })
                {
                    var print = new UnloadSignKit(Font, TrailGrading.NorthAmerica).Build(mount, 0).print;
                    double low = print.Pos.Min(p => p.Y), top = print.Pos.Max(p => p.Y), face = print.Pos.Max(p => p.Z);
                    double most = tower.Pos.Where(p => Math.Abs(p.X) < 0.3 && p.Y - height > low - 0.4 && p.Y - height < top)
                        .Min(p => turn * p.Z);
                    Assert.That(face, Is.LessThan(most), $"{mount} on a {height} m tower");
                    Assert.That(top, Is.LessThan(-0.7), "under the crossarm");
                }
            }
        }

        [Test]
        public void OnABendTheyFollowTheLineWhereTheyStand()
        {
            var f = Line(900, new double[0]);
            // the line turns 30 degrees 60 m before its end
            double a = Math.PI / 6;
            var corner = new[] { 0.0, 840, 2252 };
            var end = new[] { 60 * Math.Sin(a), 840 + 60 * Math.Cos(a), 2270 };
            f.Stations = new[] { f.Stations[0], end };
            f.Towers = new[] { new[] { 0.0, 180, 2054, 11 }, new[] { corner[0], corner[1], corner[2], 11 } };
            var l = Built(f);
            Assume.That(l.along.First()[0], Is.Not.EqualTo(l.along.Last()[0]).Within(0.1), "it bends");
            var signs = Signs(l);
            Assert.That(signs[0].Mount, Is.EqualTo(UnloadSignMount.Tower));
            Assert.That(signs[0].Heading, Is.InRange(0.1, a - 0.1), "half way round the bend");
            Assert.That(signs[1].Heading, Is.EqualTo(a).Within(0.01));
        }

        [Test]
        public void APostKeepsClearOfALiftBeside()
        {
            var l = Built(Line(900, new[] { 120.0 }, seats: 6));
            var alone = UnloadSignSites.Of(l, new[] { l });
            // another chair crossing the line just where the mast would stand
            var other = Built(new LiftFeature
            {
                Name = "across", Type = "chair_lift",
                Stations = new[] { new[] { -300, alone[0].Y, 2200 }, new[] { 300, alone[0].Y, 2300 } },
                Towers = new[] { new[] { -200, alone[0].Y, 2210, 11 } },
            });
            Assert.That(UnloadSignSites.Room(other, alone[0].X, alone[0].Y), Is.LessThan(0));
            var both = UnloadSignSites.Of(l, new[] { l, other });
            Assert.That(UnloadSignSites.Room(other, both[0].X, both[0].Y), Is.GreaterThan(0));
            Assert.That(Before(l, both[0]), Is.InRange(UnloadSignSites.Least, UnloadSignSites.Most));
        }

        /// <summary>the room beside a six-seat lift counts from its own ropes and stations, further out on the riders' left</summary>
        [Test]
        public void RoomIsCountedFromWhereAWideLiftStands([Values] bool upFromA)
        {
            var l = Built(Line(900, new[] { 40.0 }, upFromA, seats: 6));
            double RoomAt(double right, double y) => UnloadSignSites.Room(l, right, y); // the riders go north either way
            const double Sign = UnloadSignSites.HalfWide, Chair = 1.8, Station = 5.2, Middle = -1.45;
            Assert.That(RoomAt(1.6 + Chair + Sign + 0.5, 450), Is.EqualTo(0.5).Within(1e-6), "right of the up rope");
            Assert.That(RoomAt(-4.5 - Chair - Sign - 0.5, 450), Is.EqualTo(0.5).Within(1e-6), "left of the down rope");
            Assert.That(RoomAt(Middle + Station + Sign + 0.2, 900), Is.EqualTo(0.2).Within(1e-6), "right of the station");
            Assert.That(RoomAt(Middle - Station - Sign - 0.2, 900), Is.EqualTo(0.2).Within(1e-6), "left of it");
        }

        [TestCase("synth")]
        [TestCase("vail")]
        [TestCase("breckenridge")]
        [TestCase("bigsky")]
        [TestCase("skieo-pine-creek")]
        public void EveryChairliftOfAPackHasItsSigns(string pack)
        {
            var lifts = BuiltTests.Pack(pack).Lifts.Where(f => f.Stations?.Length > 1).Select(Built).ToList();
            var chairs = lifts.Where(l => l.kind == LiftKind.chair).ToList();
            Assert.That(chairs, Is.Not.Empty);
            Assert.Multiple(() =>
            {
                foreach (var l in chairs)
                {
                    string name = l.feature.Name;
                    var signs = UnloadSignSites.Of(l, lifts);
                    Assert.That(signs.Count, Is.EqualTo(2), name);
                    Assert.That(Before(l, signs[0]), Is.InRange(UnloadSignSites.Least, UnloadSignSites.Most + 5), name);
                    Assert.That(Before(l, signs[1]), Is.LessThan(4), name);
                    double Apart(double[] end) => Geom2D.Length(end[0] - l.top[0], end[1] - l.top[1]);
                    // a pack can hold one lift twice; its own twin is not in the way
                    foreach (var o in lifts.Where(o => o != l && Apart(o.top) > 5))
                        // where the next lift starts in the same station (SuperConnect), no place at the spot is clear of it
                        foreach (var s in signs.Where(s => s.Mount == UnloadSignMount.Mast
                            || (s.Mount == UnloadSignMount.Post && Apart(o.bottom) > 25)))
                            Assert.That(UnloadSignSites.Room(o, s.X, s.Y), Is.GreaterThan(0), $"{name}'s {s.Mount} and {o.feature.Name}");
                }
            });
        }

        [Test]
        public void WhatIsPrintedStaysOnTheBoards([Values] TrailGrading grading, [Values] UnloadSignMount mount)
        {
            var (mesh, print) = new UnloadSignKit(Font, grading).Build(mount, 9);
            // a glyph's box has the field's empty margin round it, a quarter of its half width: most on the disc's 0.59 m ring
            double margin = grading == TrailGrading.Europe ? 0.075 : 0.05;
            Assert.That(print.Pos.Max(p => Math.Abs(p.X)), Is.LessThan(mesh.Pos.Max(p => p.X) + margin));
            Assert.That(print.Pos.Max(p => p.Y), Is.LessThan(mesh.Pos.Max(p => p.Y) + margin));
            Assert.That(print.Pos.All(p => !float.IsNaN(p.X) && !float.IsNaN(p.Y)));
            Assert.That(print.Uv.All(t => t.u >= 0 && t.u <= 1 && t.v >= 0 && t.v <= 1));
        }

        [Test]
        public void OnlyNorthAmericaUsesWordsAndAnUnknownCountryLooksLikeIt()
        {
            int Glyphs(TrailGrading grading, UnloadSignMount mount) =>
                new UnloadSignKit(Font, grading).Build(mount, 9).print.Pos.Count / 4;
            const int Frame = 8, Ring = 1, Figure = 1;
            int words = "PREPARETOUNLOADKEEPSKITIPSUP".Length;
            foreach (var grading in new[] { TrailGrading.NorthAmerica, TrailGrading.Unknown })
            {
                Assert.That(Glyphs(grading, UnloadSignMount.Tower), Is.EqualTo(2 * (Frame + Ring + Figure) + words));
                Assert.That(Glyphs(grading, UnloadSignMount.Post), Is.EqualTo(Frame + "UNLOADHERE".Length + 1));
            }
            Assert.That(Glyphs(TrailGrading.Europe, UnloadSignMount.Tower), Is.EqualTo(2 * (Ring + Figure)));
            Assert.That(Glyphs(TrailGrading.Japan, UnloadSignMount.Tower), Is.EqualTo(2 * (Frame + Figure)));
        }

        [Test]
        public void FarOffTheyAreAFewTrianglesInTheirMeanColour([Values] TrailGrading grading, [Values] UnloadSignMount mount)
        {
            var levels = BuiltDetail.Make(f => new UnloadSignKit(Font, grading).Build(mount, 9, f).mesh);
            for (int i = 1; i < levels.Length; i++) Assert.That(levels[i].Tri.Count, Is.LessThanOrEqualTo(levels[i - 1].Tri.Count));
            Assert.That(levels.Last().Tri.Count / 3, Is.InRange(4, 60));
            Assert.That(new UnloadSignKit(Font, grading).Build(mount, 9, BuiltDetail.Finest(2)).print, Is.Null);
        }
    }
}
