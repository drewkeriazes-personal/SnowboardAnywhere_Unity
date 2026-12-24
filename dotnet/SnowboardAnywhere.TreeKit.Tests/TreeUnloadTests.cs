using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Game.Trees.Kit;
using SnowboardAnywhere.Game.Trees;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.TreeKit.Tests
{
    /// <summary>
    /// Trees letting go of their snow by themselves (TreeUnload over TreeBrush): no event on a bare day, outside a stand or
    /// with the option off; a forced event shedding the upper crown and taking a shed slot behind the rider's brushes; the
    /// same events from the same replay clock at any frame rate; never over the spray's frame cap.
    /// </summary>
    public class TreeUnloadTests
    {
        const int FrameCap = 96;

        /// <summary>after a storm: a full load, no melt</summary>
        static TreeSnowDay Storm() => new TreeSnowDay { Load = 1, Melt = 0, Ghost = 0 };

        /// <summary>a 15 m tree of species (0 Engelmann spruce, 1 aspen) at (x, y) on flat ground</summary>
        static double[] Tree(int species, double x, double y, double h = 15) =>
            new[] { species, x, y, 0, h, (species == 1 ? 0.17 : 0.13) * h };

        sealed class Sink : IPuffSink
        {
            public readonly List<(double x, double y, double z, int kind)> All = new List<(double, double, double, int)>();
            public void Emit(double x, double y, double z, double vx, double vy, double vz, double life, double size, int kind) =>
                All.Add((x, y, z, kind));
            public void Commit() { }
        }

        sealed class Rig
        {
            public readonly FlatForest Forest;
            public readonly Sink Sink = new Sink();
            public readonly TreeBrush Brush;
            public readonly TreeUnload Unload;
            public Rig(TreeSnowDay day, params double[][] trees)
            {
                Forest = new FlatForest(trees);
                Brush = new TreeBrush(Forest, Sink, day, FlatForest.Seeded(1));
                Unload = new TreeUnload(Forest, Brush);
            }
        }

        /// <summary>a frame with the rider at the origin, the camera 4 m behind (south) looking north; a full storm load and gust</summary>
        static TreeUnload.Frame At(double clock, double rate = 1, double stand = 0.8,
            double storm = 1, double gust = 1, double warmth = 0) =>
            new TreeUnload.Frame
            {
                Clock = clock, Stand = stand, Storm = storm, Gust = gust, Warmth = warmth, Rate = rate, WindEast = 3, WindNorth = 0,
                RiderX = 0, RiderY = 0, RiderZ = 0, CameraX = 0, CameraY = -4, CameraZ = 2, ViewEast = 0, ViewNorth = 1,
            };

        /// <summary>frames of dt s from clock 0 to seconds; each frame's brush update then the trigger, as TreeSnowShed runs them</summary>
        static List<(double clock, TreeUnload.Event e)> Run(Rig g, double seconds, double dt, Func<double, TreeUnload.Frame> frame)
        {
            var events = new List<(double, TreeUnload.Event)>();
            var rider = new BrushRider { LastHit = "" };
            for (double t = 0; t <= seconds; t += dt)
            {
                g.Brush.Update(rider, dt);
                if (g.Unload.Step(frame(t), out var e)) events.Add((t, e));
            }
            return events;
        }

        [Test]
        public void TheRateIsNoneOnABareDayOutsideAStandOrWithTheOptionOff()
        {
            Assert.That(TreeUnload.Rate(0.8, 1, 1, 0.3, 1), Is.EqualTo(0.25 * 1.3).Within(1e-12));
            Assert.That(TreeUnload.Rate(0.8, 0, 1, 0.3, 1), Is.Zero, "bare day: the warm term needs storm snow too");
            Assert.That(TreeUnload.Rate(0.3, 1, 1, 0.3, 1), Is.Zero, "the stand must be over 0.3");
            Assert.That(TreeUnload.Rate(0.8, 1, 1, 0.3, 0), Is.Zero, "-unload 0");
            Assert.That(TreeSnowDay.StormLoad(0, SnowDay.fresh, 2), Is.Zero, "no new snow, no storm load");
            Assert.That(TreeSnowDay.StormLoad(1, SnowDay.mid, 2), Is.GreaterThan(0.4));
        }

        [Test]
        public void TheStormLoadIsWhatNewSnowAddsToTheDaysLoad()
        {
            double bare = TreeSnowDay.OfDay(0, SnowDay.mid, 2, 9, 1).Load;
            var full = TreeSnowDay.OfDay(0.5, SnowDay.mid, 2, 9, 1);
            Assert.That(full.Load, Is.EqualTo(bare + TreeSnowDay.StormLoad(0.5, SnowDay.mid, 2)).Within(1e-15));
            Assert.That(full.Storm, Is.EqualTo(TreeSnowDay.StormLoad(0.5, SnowDay.mid, 2)), "one home: OfDay's storm part is StormLoad");
        }

        [Test]
        public void TheGustTermFollowsTheCardsSmoothstep()
        {
            Assert.That(TreeUnload.GustOf(0), Is.Zero);
            Assert.That(TreeUnload.GustOf(3.5), Is.Zero);
            Assert.That(TreeUnload.GustOf(4.5), Is.EqualTo(0.5).Within(1e-12));
            Assert.That(TreeUnload.GustOf(6), Is.EqualTo(1));
        }

        [Test]
        public void NoEventOnABareDayOrOutsideTheForest()
        {
            var g = new Rig(Storm(), Tree(0, 0, 12));
            Assert.That(Run(g, 60, 1.0 / 60, t => At(t, rate: 100, storm: 0)), Is.Empty, "bare day");
            Assert.That(Run(g, 60, 1.0 / 60, t => At(t, rate: 100, stand: 0.2)), Is.Empty, "open slope");
            Assert.That(Run(g, 60, 1.0 / 60, t => At(t, rate: 100, gust: 0)), Is.Empty, "no gust and no warmth");
            Assert.That(Run(g, 60, 1.0 / 60, t => At(t, rate: 0)), Is.Empty, "-unload 0");
            Assert.That(g.Sink.All, Is.Empty);
        }

        [Test]
        public void AForcedEventShedsTheUpperCrownIntoASlot()
        {
            var g = new Rig(Storm(), Tree(0, 0, 12));
            var events = Run(g, 1, 1.0 / 60, t => At(t, rate: 1e6));
            Assert.That(events, Has.Count.EqualTo(1));
            var e = events[0].e;
            Assert.That((e.X, e.Y, e.Bomb), Is.EqualTo((0.0, 12.0, false)));
            Assert.That(e.Distance, Is.EqualTo(Geom2D.Length(0, 16, 9 - 2)).Within(1e-9), "from the camera to the crown");
            Assert.That(e.Thump, Is.GreaterThan(0));
            Run(g, 1, 1.0 / 60, t => At(10 + t, rate: 0)); // let the particles out
            var s = TreeSpecies.All[0];
            double middle = 15 * (s.CrownBase + (1 - s.CrownBase) * 0.5);
            Assert.That(g.Sink.All, Has.Count.GreaterThan(200));
            Assert.That(g.Sink.All.All(p => p.z >= middle - 1e-9), Is.True, "only the upper half of the crown lets go");
            Assert.That(g.Sink.All.Any(p => p.kind == 0) && g.Sink.All.Any(p => p.kind == 1), Is.True, "clumps and a cloud");
            Assert.That(g.Brush.ShownCount, Is.EqualTo(1));
            var v = g.Brush.Shown[0];
            Assert.That(v.Top, Is.EqualTo(1));
            Assert.That(v.All, Is.Zero);
            Assert.That(v.At, Is.EqualTo(middle + 0.3).Within(1e-9), "over the drawn base, 0.3 m under the ground");
            Assert.That(g.Brush.Left(0, 12), Is.LessThan(0.6));
        }

        [Test]
        public void EachFilterLeavesTheTreeAlone()
        {
            Assert.That(Run(new Rig(Storm(), Tree(0, 0, 5)), 2, 1.0 / 60, t => At(t, rate: 1e6)), 
                Is.Empty, "too near (crown 1.95 m, 5 m off)");
            Assert.That(Run(new Rig(Storm(), Tree(0, 0, 36)), 2, 1.0 / 60, t => At(t, rate: 1e6)), Is.Empty, "too far");
            Assert.That(Run(new Rig(Storm(), Tree(0, 0, -12)), 2, 1.0 / 60, t => At(t, rate: 1e6)), Is.Empty, "behind the camera");
            Assert.That(Run(new Rig(Storm(), Tree(0, 20, 3)), 2, 1.0 / 60, t => At(t, rate: 1e6)), Is.Empty, "70 degrees off the view");
            Assert.That(Run(new Rig(Storm(), Tree(1, 0, 12)), 2, 1.0 / 60, t => At(t, rate: 1e6)), Is.Empty, "aspen hold no snow");
            var spring = new TreeSnowDay { Load = 0.0912 };
            Assert.That(Run(new Rig(spring, Tree(0, 0, 12)), 2, 1.0 / 60, t => At(t, rate: 1e6)), Is.Empty, "too little snow on it");
            Assert.That(Run(new Rig(Storm(), Tree(0, 10, 12)), 2, 1.0 / 60, t => At(t, rate: 1e6)), 
                Has.Count.EqualTo(1), "40 degrees off is in view");
        }

        [Test]
        public void ATreeAlreadyBareIsNotPickedAgain()
        {
            var g = new Rig(Storm(), Tree(0, 0, 12));
            Assert.That(Run(g, 30, 1.0 / 60, t => At(t, rate: 1e6)), Has.Count.EqualTo(1));
        }

        [Test]
        public void ACrownOverTheRiderDropsOnTheCamera()
        {
            // a 30 m spruce (crown 3.9 m) 4 m off: inside 1.5 m of its crown edge, though nearer than 6 m and off to the side
            var g = new Rig(Storm(), Tree(0, 4, 0, 30));
            var events = Run(g, 1, 1.0 / 60, t => At(t, rate: 1e6));
            Assert.That(events, Has.Count.EqualTo(1));
            Assert.That(events[0].e.Bomb, Is.True);
            Run(g, 1, 1.0 / 60, t => At(10 + t, rate: 0));
            int round = g.Sink.All.Count(p => Geom2D.Length(p.x - 0, p.y + 4) <= 1.4 + 1e-9 && Math.Abs(p.z - 2) <= 1.3);
            Assert.That(round, Is.GreaterThanOrEqualTo(48), "the cloud round the camera");
        }

        static List<(double, double, double)> Events(double dt, IEnumerable<double> clocks)
        {
            var g = new Rig(Storm(), Tree(0, 0, 12), Tree(0, 3, 15), Tree(0, -4, 20), Tree(0, 6, 25), Tree(0, -2, 9), Tree(0, 1, 30));
            var list = new List<(double, double, double)>();
            var rider = new BrushRider { LastHit = "" };
            foreach (double c in clocks)
            {
                g.Brush.Update(rider, dt);
                if (g.Unload.Step(At(c, rate: 3), out var e)) list.Add((e.Clock, e.X, e.Y));
            }
            return list;
        }

        static IEnumerable<double> Clock(double seconds, double dt) { for (double t = 0; t <= seconds; t += dt) yield return t; }

        [Test]
        public void TheSameReplayClockGivesTheSameEventsAtAnyFrameRate()
        {
            var a = Events(1.0 / 60, Clock(120, 1.0 / 60));
            Assert.That(a, Is.Not.Empty);
            Assert.That(Events(1.0 / 60, Clock(120, 1.0 / 60)), Is.EqualTo(a), "a second pass");
            Assert.That(Events(1.0 / 30, Clock(120, 1.0 / 30)), Is.EqualTo(a), "30 fps");
            Assert.That(Events(1.0 / 144, Clock(120, 1.0 / 144)), Is.EqualTo(a), "144 fps");
            Assert.That(Events(0.25, Clock(120, 0.25)), Is.EqualTo(a), "a 4 fps stall: two or three ticks a frame, each rolled");
        }

        [Test]
        public void AClockThatRunsBackOrJumpsRollsNothing()
        {
            var g = new Rig(Storm(), Tree(0, 0, 12));
            var rider = new BrushRider { LastHit = "" };
            g.Brush.Update(rider, 0.1);
            Assert.That(g.Unload.Step(At(50, rate: 1e6), out _), Is.False, "the first frame only syncs");
            Assert.That(g.Unload.Step(At(40, rate: 1e6), out _), Is.False, "back (a scrub or a rewind)");
            Assert.That(g.Unload.Step(At(45, rate: 1e6), out _), Is.False, "a jump over 2 s");
            Assert.That(g.Unload.Step(At(double.NaN, rate: 1e6), out _), Is.False, "no clock");
            Assert.That(g.Unload.Step(At(45.5, rate: 1e6), out _), Is.False, "after no clock it syncs again");
            Assert.That(g.Unload.Step(At(45.6, rate: 1e6), out _), Is.True, "then rolls");
        }

        [Test]
        public void AnUnloadNeverTakesASlotFromABrushedTree()
        {
            // brush a spruce at the origin, ride 15 m on, then eight trees let go around the rider nearer than the brushed one
            var trees = new List<double[]> { Tree(0, 0, 0) };
            for (int i = 0; i < 8; i++) trees.Add(Tree(0, 8 * Math.Cos(i * Math.PI / 4), 15 + 8 * Math.Sin(i * Math.PI / 4)));
            var g = new Rig(Storm(), trees.ToArray());
            for (double y = -3; y <= 15; y += 10.0 / 60)
                g.Brush.Update(new BrushRider { X = 1.2, Y = y, Vy = 10, LastHit = "" }, 1.0 / 60);
            Assert.That(g.Brush.Left(0, 0), Is.LessThan(1), "the brush shed it");
            var hit = new CrownHit();
            foreach (var t in trees.Skip(1))
            {
                hit.Set(t[1], t[2], t[3], t[4], t[5], (int)t[0], 0, 0, 0);
                Assert.That(g.Brush.Unload(hit, 0.5, 0, 0, FlatForest.Seeded(2)), Is.GreaterThan(0));
            }
            g.Brush.Update(new BrushRider { X = 0, Y = 15, LastHit = "" }, 1.0 / 60);
            Assert.That(g.Brush.ShownCount, Is.EqualTo(TreeBrush.ShedMax));
            Assert.That((g.Brush.Shown[0].X, g.Brush.Shown[0].Y), Is.EqualTo((0.0, 0.0)), "the brushed tree, 15 m back, first");
            Assert.That(g.Brush.Shown[0].Top, Is.Zero);
            Assert.That(g.Brush.Shown.Skip(1).All(v => v.Top == 1), Is.True);
        }

        [Test]
        public void AReplaysUnloadLeavesTheLiveTreesAlone()
        {
            var g = new Rig(Storm(), Tree(0, 0, 12));
            g.Brush.Update(new BrushRider { LastHit = "" }, 1.0 / 60, live: false);
            var hit = new CrownHit();
            hit.Set(0, 12, 0, 15, 1.95, 0, 0, 0, 0);
            Assert.That(g.Brush.Unload(hit, 0.5, 0, 0, FlatForest.Seeded(2)), Is.GreaterThan(0));
            Assert.That(g.Brush.Shedding(0, 12), Is.True, "bare in the replay");
            Assert.That(g.Brush.Left(0, 12), Is.EqualTo(1), "untouched live");
        }

        [Test]
        public void ABrushASlamAndAnUnloadTogetherStayUnderTheFrameCap()
        {
            var g = new Rig(Storm(), Tree(0, 0, 0), Tree(0, 3, 12), Tree(0, -3, 14));
            var hit = new CrownHit();
            int most = 0;
            for (int f = 0; f < 120; f++)
            {
                double y = -3 + f * 10.0 / 60;
                var r = new BrushRider { X = 0.8, Y = y, Vy = 10, LastHit = f == 20 ? "wall" : "", HitSpeed = 8 };
                g.Brush.Update(r, 1.0 / 60);
                most = Math.Max(most, g.Brush.Released);
                if (f % 30 == 0)
                {
                    hit.Set(f % 60 == 0 ? 3 : -3, f % 60 == 0 ? 12 : 14, 0, 15, 1.95, 0, 0, 0, 0);
                    g.Brush.Unload(hit, 0.5, 0, 0, FlatForest.Seeded((uint)f + 3), f == 30 ? (0, -4, 2) : ((double, double, double)?)null);
                }
            }
            Assert.That(most, Is.EqualTo(FrameCap), "the cap is reached and never passed");
        }
    }
}
