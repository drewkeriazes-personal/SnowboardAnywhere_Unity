using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;

namespace SnowboardAnywhere.Sim.Tests
{
    /// <summary>
    /// Port of the TS snow conditions check (game/tools/snowcheck.mjs): the rider dropped on Vail spots at set hours and
    /// weather, the snow read at the spot, then 12 s down the fall line, a full carve from 12 m/s and a restart from a
    /// standstill, each rule with its TS label and limit. Needs packs/vail, so it runs on the PC (CI has no Vail).
    /// Not ported: the ?time=7 URL rule (Unity has no URL; the hour reaching the snow is DaySnowTests'
    /// TheDayReachesTheSnowUnderTheBoard) and "no console errors" (no browser).
    /// </summary>
    public class SnowCheckTests
    {
        const double Frame = 1.0 / 60;

        sealed class Spot
        {
            public string Id;
            public double X, Y, HeadingDeg, Hour, Storm, Cover;
            public SnowDay Day = SnowDay.mid;
        }

        /// <summary>snowcheck's Vail spots: run midpoints with the downhill heading (deg)</summary>
        static readonly Spot[] Spots =
        {
            new Spot { Id = "simba13", X = -3420, Y = 2317, HeadingDeg = 321, Hour = 13 },
            // Resort default: the clock's default hour (Sun.ResortDefaultHour) is the SnowWorld's own
            new Spot { Id = "simbaDefault", X = -3420, Y = 2317, HeadingDeg = 321, Hour = new SnowWorld().hour },
            new Spot { Id = "simba7s", X = -3420, Y = 2317, HeadingDeg = 321, Hour = 7, Day = SnowDay.spring },
            new Spot { Id = "simbaStorm", X = -3420, Y = 2317, HeadingDeg = 321, Hour = 13, Storm = 1, Cover = 1 },
            new Spot { Id = "prima13", X = -734, Y = 1728, HeadingDeg = 20, Hour = 13 },
            new Spot { Id = "wild9", X = -2453, Y = 661, HeadingDeg = 315, Hour = 9 },
            new Spot { Id = "wild13", X = -2453, Y = 661, HeadingDeg = 315, Hour = 13 },
            new Spot { Id = "trees14", X = 1827, Y = -3506, HeadingDeg = 325, Hour = 14 },
            // a full-strength baked line 24 m beside Steep and Deep, 50 m below trees14, heading down it
            new Spot { Id = "line14", X = 1851, Y = -3548.1, HeadingDeg = 3, Hour = 14 },
            new Spot { Id = "chicken15", X = -698, Y = -612, HeadingDeg = 160, Hour = 15 },
            new Spot { Id = "chicken9", X = -698, Y = -612, HeadingDeg = 160, Hour = 9 },
            new Spot { Id = "chickenSpring", X = -698, Y = -612, HeadingDeg = 160, Hour = 16.5, Day = SnowDay.spring },
            // Tea Cup Glades: under a closed stand on the canopy grid
            new Spot { Id = "golden15", X = 235, Y = -1831, HeadingDeg = 80, Hour = 15 },
            new Spot { Id = "goldenSpring", X = 235, Y = -1831, HeadingDeg = 80, Hour = 16.5, Day = SnowDay.spring },
            // the open bowl above Two Elk Connector (the connector itself is a groomed catwalk, which scours less)
            new Spot { Id = "twoElk13", X = 3676, Y = -72, HeadingDeg = 180, Hour = 13 },
            // a powder morning (Powder day cover, Fresh snow): Steep and Deep's closed timber (canopy grid 1) against the open
            // north-facing bowl at Prima (grid 0), both north aspects so the shade term matches
            new Spot { Id = "treesPow", X = 1827, Y = -3506, HeadingDeg = 325, Hour = 10, Cover = 1, Day = SnowDay.fresh },
            new Spot { Id = "primaPow", X = -734, Y = 1728, HeadingDeg = 20, Hour = 10, Cover = 1, Day = SnowDay.fresh },
        };

        /// <summary>what one spot measured, as snowcheck's results row</summary>
        sealed class Result
        {
            public SnowKind Kind;
            /// <summary>the kind weights, rounded to 0.01 as TS prints and compares them: groomed, powder, chop, ice, slush, rock</summary>
            public double[] W;
            public double Grip, Drag, Depth, Worn, Mog, Top, ChopPeak, R, SkidPeak, Restart, Slope, Sink;
            public bool Crashed;
            public string CrashCause;
            public double CrashCanopy;
        }

        sealed class Sample
        {
            public double Speed, Travel, Chop, Skid, R;
        }

        static Dictionary<string, Result> results;

        [OneTimeSetUp]
        public void RideTheSpots()
        {
            var v = VailRide.Get(MogulShape.Ported); // snowcheck's limits are TS's, on TS's mogul field
            results = new Dictionary<string, Result>();
            foreach (var sp in Spots) results[sp.Id] = RideSpot(v, sp);
            foreach (var kv in results)
            {
                var r = kv.Value;
                string w = string.Join(" ", r.W.Select(x => x.ToString("F2")));
                TestContext.Progress.WriteLine($"{kv.Key,-13} {r.Kind,-8} w {w} slope {r.Slope:F0}"
                    + $" top {r.Top:F1} R {r.R:F0} skid {r.SkidPeak:F2} chop {r.ChopPeak:F2} restart {r.Restart:F1} sink {r.Sink:F2}"
                    + $" depth {r.Depth:F2} drag {r.Drag:F2}{(r.Crashed ? $" CRASHED ({r.CrashCause}, canopy {r.CrashCanopy:F2})" : "")}");
            }
        }

        static double Wrap(double a) => Math.Atan2(Math.Sin(a), Math.Cos(a));

        /// <summary>
        /// `frames` frames of the physics with the input held (1/60 s, two steps each). Every 10th frame is sampled; a crash
        /// records its cause (LastHit cleared before each frame, so it is this frame's: a trunk "wall", an edge "catch",
        /// else a washout or slam) and the canopy there.
        /// </summary>
        static List<Sample> Run(Rider r, int frames, Input inp, Result res)
        {
            var o = new List<Sample>();
            for (int i = 0; i < frames; i++)
            {
                double was = r.Crashed;
                if (was <= 0) r.LastHit = "";
                r.Update(Frame, inp);
                if (was <= 0 && r.Crashed > 0 && res != null && res.CrashCause == null)
                {
                    res.CrashCause = r.LastHit.Length > 0 ? r.LastHit : "washout or slam";
                    res.CrashCanopy = r.Surface.Canopy;
                }
                if (r.Crashed > 0 && res != null) res.Crashed = true;
                if (i % 10 == 9)
                    o.Add(new Sample { Speed = r.Speed, Travel = Math.Atan2(r.Vx, r.Vy), Chop = r.Chop, Skid = r.Skid, R = r.TurnRadius });
            }
            return o;
        }

        static Result RideSpot(VailRide v, Spot sp)
        {
            v.LoadAround(sp.X, sp.Y, 600);
            var r = v.NewRider();
            r.LandKnobs = LandTune.Off; // the snow is measured, on limits that are TS's: a drop TS rides out is no fall here
            v.SetDay(r, sp.Hour, sp.Day, sp.Storm, sp.Cover);
            double h0 = sp.HeadingDeg * Math.PI / 180;
            var idle = new Input();
            r.Reset(sp.X, sp.Y, h0);
            Run(r, 2, idle, null);
            Run(r, 10, idle, null);
            var s = r.Snow;
            var res = new Result
            {
                Kind = s.kind,
                W = new[] { s.groomed, s.powder, s.chop, s.ice, s.slush, s.rock }.Select(x => Math.Round(x, 2)).ToArray(),
                Grip = s.grip, Drag = s.drag0 + s.drag1 * 10, Depth = s.depth, Worn = r.Surface.Worn, Mog = r.Surface.Moguls,
            };

            // 1. the fall line for 12 s from where it stands, steering toward it gently
            var run = new List<Sample>();
            var inp = new Input();
            for (int k = 0; k < 12; k++)
            {
                double fall = Math.Atan2(r.Normal[0], r.Normal[1]);
                inp.Steer = Math.Max(-0.4, Math.Min(0.4, Wrap(fall - r.Heading) * 1.5));
                run.AddRange(Run(r, 60, inp, res));
            }
            res.Top = run.Max(q => q.Speed);
            res.ChopPeak = run.Max(q => q.Chop);

            // 2. a full carve from about 12 m/s: the speed set along the heading, steer 1 held for 1.5 s
            r.Vx = Math.Sin(r.Heading) * 12; r.Vy = Math.Cos(r.Heading) * 12; r.Edge = 0;
            var carve = Run(r, 90, new Input { Steer = 1 }, null);
            var rs = carve.Skip(3).Select(q => q.R).Where(x => !double.IsInfinity(x) && !double.IsNaN(x)).ToList();
            res.R = rs.Count > 0 ? rs.Average() : double.PositiveInfinity;
            res.SkidPeak = carve.Max(q => q.Skid);

            // 3. stopped with the board down the fall line: back at the spot, or the nearest start across the slope with
            // 15 m of fall line clear of trunks (a run can end pinned against a trunk, and trees14 stands 1.5 m above one)
            r.Reset(sp.X, sp.Y, h0);
            r.Update(Frame, idle);
            double nl = Geom2D.Length(r.Normal[0], r.Normal[1]), fx = r.Normal[0] / (nl > 0 ? nl : 1), fy = r.Normal[1] / (nl > 0 ? nl : 1);
            foreach (double off in new double[] { 0, 3, -3, 6, -6, 9, -9, 12, -12 })
            {
                double x = sp.X - fy * off, y = sp.Y + fx * off, z = v.Ground.groundHeight(x, y) + 1;
                double ex = x + fx * 15, ey = y + fy * 15;
                bool blocked = v.Collider.near(x, y, 1.5).Count > 0
                    || v.Collider.segmentHit(x, y, z, ex, ey, v.Ground.groundHeight(ex, ey) + 1, 1) < 1;
                if (blocked) continue;
                r.Reset(x, y, h0);
                break;
            }
            Run(r, 2, idle, null);
            r.Vx = r.Vy = 0; r.Edge = 0; r.Heading = Math.Atan2(r.Normal[0], r.Normal[1]); r.SquareBoard();
            double sink = 0;
            for (int i = 0; i < 240; i++) { r.Update(Frame, idle); sink = Math.Max(sink, r.NoseSink); }
            res.Restart = r.Speed; res.Slope = r.SlopeDeg; res.Sink = sink;
            return res;
        }

        static Result R(string id) => results[id];

        [Test]
        public void SimbaGroomerReadsGroomedAt1pm() =>
            Assert.That(R("simba13").Kind, Is.EqualTo(SnowKind.groomed));

        [Test]
        public void SimbaIsIceAt7amInSpringAndHoldsLess()
        {
            Assert.That(R("simba7s").Kind, Is.EqualTo(SnowKind.ice));
            Assert.That(R("simba7s").Grip, Is.LessThan(R("simba13").Grip - 0.15), "grip against the 1 pm groomer");
        }

        [Test]
        public void ResortDefaultReadsTheSame1pmSnowAsThe1pmSetting()
        {
            Assert.That(R("simbaDefault").Kind, Is.EqualTo(R("simba13").Kind));
            Assert.That(Math.Abs(R("simbaDefault").Grip - R("simba13").Grip), Is.LessThan(1e-6));
        }

        [Test]
        public void IceSkidsInACarveTheGroomerHolds() =>
            Assert.That(R("simba7s").SkidPeak, Is.GreaterThan(R("simba13").SkidPeak + 0.1));

        [Test]
        public void AStormOnAPowderDayMakesTheGroomerSoftWithMoreDrag()
        {
            Assert.That(R("simbaStorm").W[1], Is.GreaterThan(0.3), "powder share");
            Assert.That(R("simbaStorm").Drag, Is.GreaterThan(R("simba13").Drag * 1.2), "drag at 10 m/s");
        }

        [Test]
        public void TheNorthFaceIsPowderAt1pm() =>
            Assert.That(R("prima13").Kind, Is.EqualTo(SnowKind.powder));

        [Test]
        public void PowderTurnsWiderThanTheGroomer() =>
            Assert.That(R("prima13").R, Is.GreaterThan(R("simba13").R * 1.15));

        [Test]
        public void PowderDoesNotRattle()
        {
            Assert.That(R("prima13").ChopPeak, Is.LessThan(0.1), "Prima Browns Face");
            Assert.That(R("wild9").ChopPeak, Is.LessThan(0.1), "Wildcard at 9 am");
        }

        [Test]
        public void TheMorningHasClearlyLessChopThanTheAfternoon()
        {
            Assert.That(R("wild9").W[2], Is.LessThan(R("wild13").W[2] - 0.15), "Wildcard");
            Assert.That(R("chicken9").W[2], Is.LessThan(R("chicken15").W[2] - 0.2), "Chicken Yard");
        }

        [Test]
        public void TheOpenSouthFaceIsChopAt3pmAndRattles()
        {
            Result c = R("chicken15"), g = R("golden15");
            Assert.That(c.Kind == SnowKind.chop || g.Kind == SnowKind.chop, $"Chicken Yard {c.Kind}, Tea Cup Glades {g.Kind}");
            Assert.That(Math.Max(c.ChopPeak, g.ChopPeak), Is.GreaterThan(0.3), "the rattle");
        }

        [Test]
        public void TheTreesAreDeepPowder()
        {
            Assert.That(R("trees14").Kind, Is.EqualTo(SnowKind.powder));
            Assert.That(R("trees14").Depth, Is.GreaterThan(0.25), "loose depth, m");
        }

        [Test]
        public void AStoppedRiderGetsGoingAgainInDeepPowderOnThisPitch() =>
            Assert.That(R("trees14").Restart > 1 || R("trees14").Slope < 8,
                $"restart {R("trees14").Restart:F1} m/s on {R("trees14").Slope:F0} deg, nose sink {R("trees14").Sink:F2}");

        /// <summary>a line's bumps ease off below 25 deg, to 0.3 of the line's 0.85 at 15 deg (this spot is about 14)</summary>
        [Test]
        public void AWornTreeLineIsTrackedShallowerThanTheTreesAndAMogulLineEasedByItsPitch()
        {
            Result l = R("line14");
            Assert.That(l.Worn, Is.GreaterThan(0.5), "worn");
            Assert.That(l.W[2], Is.GreaterThan(l.W[1]), "chop over powder");
            Assert.That(l.Depth, Is.LessThan(R("trees14").Depth * 0.6), "depth against the trees beside it");
            Assert.That(l.Mog, Is.GreaterThan(0.2), "mogul amplitude");
        }

        /// <summary>
        /// Canopy interception: on a powder morning the closed timber's crowns held part of the storm and its shelter is no
        /// edge, so the open bowl is the deeper powder; the trees are still powder
        /// </summary>
        [Test]
        public void OnAPowderMorningSteepAndDeepsTreesAreShallowerThanTheOpenBowl()
        {
            Result t = R("treesPow"), o = R("primaPow");
            Assert.That(t.Kind, Is.EqualTo(SnowKind.powder), "the trees");
            Assert.That(o.Kind, Is.EqualTo(SnowKind.powder), "the bowl");
            Assert.That(t.Depth, Is.LessThan(o.Depth - 0.02), $"loose depth, m: trees {t.Depth:F3}, open bowl {o.Depth:F3}");
        }

        [Test]
        public void SpringAfternoonLowIsSlushWithMoreDragThanMidSeason()
        {
            Assert.That(R("chickenSpring").Kind, Is.EqualTo(SnowKind.slush));
            Assert.That(R("chickenSpring").Drag, Is.GreaterThan(R("chicken15").Drag * 1.3), "drag at 10 m/s");
        }

        [Test]
        public void ASpringAfternoonUnderTheGladeIsNotSlush()
        {
            Assert.That(R("goldenSpring").Kind, Is.Not.EqualTo(SnowKind.slush));
            Assert.That(R("goldenSpring").W[4], Is.LessThan(R("chickenSpring").W[4]), "slush share against the open face");
        }

        [Test]
        public void TheHighRidgeIsFirmerThanTheNorthFace() =>
            Assert.That(R("twoElk13").W[3], Is.GreaterThan(0.3), $"ice share ({R("twoElk13").Kind})");

        /// <summary>
        /// A trunk hit under a closed canopy is the forest a 12 s run reaches below the open face (Prima Browns Face runs into
        /// the trees at about 140 m), not the snow; any other crash on these spots (an edge catch, a washout) fails.
        /// </summary>
        [Test]
        public void NoCrashesRunningTheGroomerOrTheOpenNorthFace()
        {
            var bad = new[] { "simba13", "simba7s", "simbaStorm", "prima13", "wild9", "wild13" }
                .Where(id => R(id).Crashed && !(R(id).CrashCause == "wall" && R(id).CrashCanopy > 0.5))
                .Select(id => $"{id} ({R(id).CrashCause})").ToList();
            Assert.That(bad, Is.Empty);
        }
    }
}
