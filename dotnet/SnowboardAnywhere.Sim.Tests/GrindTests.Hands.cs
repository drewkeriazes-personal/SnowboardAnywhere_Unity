using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using static SnowboardAnywhere.Sim.Tests.Plane;

namespace SnowboardAnywhere.Sim.Tests
{
    /// <summary>
    /// Getting across a rail with a player's hands in Realistic: the stick holds his line, and L2 or R2 squeezed from the
    /// release of jump on brings the board across to the left or the right.
    /// </summary>
    public partial class GrindTests
    {
        /// <summary>a trigger's squeeze: -1 L2 or +1 R2, its travel 0..1, and from when to when (s after the release of jump)</summary>
        readonly struct Pull
        {
            public readonly double Side, Travel, From, To;
            /// <summary>he means to let go with the board this far round (degrees), as well as he can judge it</summary>
            public readonly double Till;
            public Pull(double side, double travel, double from, double to = 99, double till = 90)
            {
                Side = side; Travel = travel; From = from; To = to; Till = till;
            }
        }

        /// <summary>one try at a jib: the way in and what the hands do</summary>
        sealed class Try
        {
            public JibShape Jib;
            /// <summary>the jump: how long it is held and how soon before the end it is let go (s); none for a ride on</summary>
            public double Speed = 10, Charge = 0.6, Early = 0.15, Off;
            public bool Hop = true;
            /// <summary>the steer that holds his line, till the release and for `Held` s after it</summary>
            public double Line, Held = 9;
            /// <summary>small steers to and fro in the air</summary>
            public double Fix;
            /// <summary>how late his squeeze comes (s), and its travel</summary>
            public double At = 0.15, Travel = 1;
            public Pull[] Pulls = Array.Empty<Pull>();
            /// <summary>the stick all the way over for this long before the release (s) and kept there, its sign the way</summary>
            public double Wind;
        }

        /// <summary>the way he came through a try</summary>
        sealed class Tried
        {
            public Run Run;
            /// <summary>he got onto it, and whether his hop came down on the snow before it</summary>
            public bool On, Short;
            /// <summary>s after the release the board first stood past 45 degrees on the jib, once settled on it (NaN never), and which way</summary>
            public double Across = double.NaN, Side;
            public GrindStyle? Style => Run.Ends.Count > 0 ? Run.Ends[0].Style : (GrindStyle?)null;
            public bool Slid => Style == GrindStyle.Boardslide;
        }

        /// <summary>the thumb's and the finger's fastest (full throws a second), and how late he sees a tip (s)</summary>
        const double Thumb = 12, Sees = 0.15, TriggerDead = 0.3;
        /// <summary>the finger takes this long to let the board go (s), and he lets up that much ahead</summary>
        const double Slack = 0.04;

        static Tried Go(Try t)
        {
            // the line held bends his way in: ride it with no jib to see where to, and start so that it ends at the rail
            var j = t.Jib;
            double pop = -t.Early * t.Speed, from = pop - t.Speed * (t.Charge + 0.5), h0 = 0;
            j.Point(from, t.Off, out double x0, out double y0);
            for (int pass = 0; pass < 3; pass++)
            {
                var look = OnSnow(Start(j, x0, y0, h0, t.Speed));
                look.R.Jibs = null;
                Hands(look, t, double.PositiveInfinity, r => { j.Local(r.X, r.Y, out double s, out _); return s >= pop; });
                j.Local(look.R.X, look.R.Y, out _, out double off);
                h0 -= Math.Atan2(look.R.Vx, look.R.Vy);
                x0 -= off - t.Off;
            }
            var run = OnSnow(Start(j, x0, y0, h0, t.Speed, PressMode.On));
            return Hands(run, t, pop, r => run.Ends.Count > 0 || run.Falls.Count > 0);
        }

        /// <summary>a start is half a metre up; these ride in on the snow</summary>
        static Run OnSnow(Run run)
        {
            var r = run.R;
            r.Z = run.Ground.groundHeight(r.X, r.Y);
            r.Vz = -Math.Tan(Hill * D) * r.Vy;
            return run;
        }

        static Tried Hands(Run run, Try t, double pop, Func<Rider, bool> until)
        {
            var o = new Tried { Run = run };
            var i = new Input();
            double since = double.NaN, stick = 0, left = 0, right = 0;
            var seen = new Queue<double>();
            double Ease(double now, double want) => now + Math.Max(-Thumb * DT, Math.Min(Thumb * DT, want - now));
            var done = new HashSet<Pull>();
            double Pulled(double side, double now) => t.Pulls.Where(p => p.Side == side && now >= p.From && now < p.To && !done.Contains(p))
                .Select(p => p.Travel).DefaultIfEmpty(0).Max();
            double Depth(double travel) => Math.Max(0, (travel - TriggerDead) / (1 - TriggerDead));
            Ride(run, 6, r =>
            {
                t.Jib.Local(r.X, r.Y, out double s, out _);
                double to = (pop - s) / Math.Max(1, r.Speed);
                bool go = double.IsNaN(since) && s >= pop, popped;
                since = go ? 0 : since + DT;
                popped = !double.IsNaN(since);
                i.JumpHeld = t.Hop && !popped && to < t.Charge;
                i.JumpReleased = t.Hop && go;
                double want = t.Wind == 0 ? t.Line : popped || to < Math.Abs(t.Wind) ? Math.Sign(t.Wind) : 0;
                if (popped && since > t.Held) want = 0;
                if (popped && !r.Grinding) want += t.Fix * Math.Sin(since * 14);
                seen.Enqueue(r.Grinding ? r.Rail.Balance : 0);
                double tip = seen.Count > Sees * 120 ? seen.Dequeue() : 0;
                if (r.Grinding && r.Rail.Time > Sees) want = Clamp1(-4 * tip);
                i.Steer = stick = Ease(stick, want);
                double now = popped ? since : -to;
                if (popped)
                    foreach (var p in t.Pulls)
                        if (now >= p.From && r.Rail.Rate * p.Side > 0 && Toward(r, (p.Till - Slack * Math.Abs(r.Rail.Rate) / D) * p.Side) != p.Side) done.Add(p);
                left = Ease(left, Pulled(-1, now)); right = Ease(right, Pulled(1, now));
                // as RideMapping reads them: tuck and brake, a lean while jump is held
                i.AcrossLeft = Depth(left); i.AcrossRight = Depth(right);
                bool tuck = i.AcrossRight > 0 && !r.Grinding, brake = i.AcrossLeft > 0 && !r.Grinding;
                i.Lean = i.JumpHeld ? (tuck ? 1 : 0) - (brake ? 1 : 0) : 0;
                i.Tuck = tuck && !i.JumpHeld; i.Brake = brake && !i.JumpHeld;
                i.TuckDepth = tuck ? i.AcrossRight : 1; i.BrakeDepth = brake ? i.AcrossLeft : 1;
                return i;
            }, r =>
            {
                o.On |= r.Grinding;
                o.Short |= since > 0.05 && r.OnGround && !o.On;
                double a = r.Grinding ? RailTurn.Turned(r) / D : 0;
                // a brake he rode in with has the board across for a moment, and lets it go
                bool across = r.Grinding && Math.Abs(a) > 45 && Math.Abs(a) < 135 && (r.Rail.ToLeft.Live || r.Rail.ToRight.Live || r.Rail.Time > 0.2);
                if (across && (double.IsNaN(o.Across) || o.Side != Math.Sign(a))) { o.Across = since; o.Side = Math.Sign(a); }
                return until(r);
            });
            return o;
        }

        static readonly JibShape[] PushJibs =
        {
            Sized(JibType.Rail, 0, profile: JibProfile.Down, length: 10),
            Sized(JibType.Rail, 0, profile: JibProfile.Flat, length: 10),
            Sized(JibType.Box, 0.3, profile: JibProfile.Down, length: 10),
            Sized(JibType.Box, 0, profile: JibProfile.Down, length: 10),
            Sized(JibType.Box, 1.2, profile: JibProfile.FlatDown, length: 10),
        };

        static double U(Random g, double lo, double hi) => lo + g.NextDouble() * (hi - lo);
        static double Way(Random g) => g.Next(2) * 2 - 1;
        static double LineOf(Random g) => Way(g) * U(g, 0.1, 0.5);

        static void Squeeze(Random g, Try t) => t.Pulls = t.Pulls.Append(new Pull(Way(g), t.Travel, t.At, till: U(g, 70, 110))).ToArray();
        /// <summary>tucked (+1) or braked (-1) in, from well before the jump till `to` s after its release</summary>
        static void Came(Random g, Try t, double side, double to) =>
            t.Pulls = t.Pulls.Append(new Pull(side, U(g, 0.4, 1), -U(g, 0.2, 1.2), to)).ToArray();

        /// <summary>the least that must get the slide he meant (%); a late one down a short fast grind is still named a 50-50</summary>
        static readonly (string Name, double Least, Action<Random, Try> Set)[] Slides =
        {
            ("squeezed after the release", 98, (g, t) => Squeeze(g, t)),
            ("the same, line held", 96, (g, t) => { t.Line = LineOf(g); Squeeze(g, t); }),
            ("line held, let go in the air", 96, (g, t) => { t.Line = LineOf(g); t.Held = 0.05; Squeeze(g, t); }),
            ("a light squeeze (0.3 to 0.6)", 0, (g, t) => { t.Travel = U(g, 0.3, 0.6); Squeeze(g, t); }),
            ("up to 0.1 s before the release", 99, (g, t) => { t.At = -U(g, 0, 0.1); Squeeze(g, t); }),
            ("tucked in, up, squeezed again", 93, (g, t) => { Came(g, t, 1, 0); t.At += 0.15; Squeeze(g, t); }),
            ("braked in, up, squeezed again", 89, (g, t) => { Came(g, t, -1, 0); t.At += 0.15; Squeeze(g, t); }),
            ("tucked in, held, then L2", 97, (g, t) => { Came(g, t, 1, 99); t.Pulls = t.Pulls.Append(new Pull(-1, t.Travel, t.At)).ToArray(); }),
            ("the other one first", 87, (g, t) => { double w = Way(g); t.Pulls = new[] { new Pull(-w, 1, t.At, t.At + 0.2), new Pull(w, 1, t.At + 0.15) }; }),
            ("rode on, then squeezed", 72, (g, t) => { t.Hop = false; t.At += t.Early + 0.1; Squeeze(g, t); }),
        };

        static readonly (string Name, Action<Random, Try> Set)[] Straights =
        {
            ("50-50: nothing held", (g, t) => { }),
            ("50-50: line held through", (g, t) => t.Line = LineOf(g)),
            ("50-50: small fixes in the air", (g, t) => { t.Line = LineOf(g); t.Held = 0.05; t.Fix = U(g, 0.05, 0.3); }),
            ("50-50: tucked in, held", (g, t) => Came(g, t, 1, 99)),
            ("50-50: tucked in, let up", (g, t) => Came(g, t, 1, t.At)),
            ("50-50: braked in, held", (g, t) => Came(g, t, -1, 99)),
            ("50-50: braked in, let up", (g, t) => Came(g, t, -1, t.At)),
            ("50-50: rode on tucked", (g, t) => { t.Hop = false; Came(g, t, 1, 99); }),
            ("50-50: rode on braking", (g, t) => { t.Hop = false; Came(g, t, -1, t.At + 0.3); }),
        };

        /// <summary>
        /// Every way a player gets onto a jib, at 6 to 16 m/s, on hops short and full, onto five rails and boxes, his squeeze 0.05 to
        /// 0.25 s after the release and 0.6 to 1.0 deep: a meant slide is one, to the side of the trigger, and a 50-50 stays one.
        /// The table it prints is the one to read after a change to <see cref="RailAim"/>.
        /// </summary>
        [Test]
        public void EveryWayAcrossGetsWhatHeMeant() => Assert.Multiple(() =>
        {
            foreach (var (name, least, set) in Slides) Assert.That(Share(name, true, set), Is.GreaterThanOrEqualTo(least), name);
            foreach (var (name, set) in Straights) Assert.That(Share(name, false, set), Is.EqualTo(0), name);
        });

        /// <summary>the same on five short and five long ones: how each way across fares by the jib's length (m)</summary>
        [Test, Explicit("a table to read after a change to how fast the board comes round")]
        public void EveryWayAcrossByLength([Values(6, 10, 15)] double length)
        {
            var jibs = new[]
            {
                Sized(JibType.Rail, 0, profile: JibProfile.Down, length: length), Sized(JibType.Rail, 0, profile: JibProfile.Flat, length: length),
                Sized(JibType.Box, 0.3, profile: JibProfile.Down, length: length), Sized(JibType.Box, 0, profile: JibProfile.Down, length: length),
                Sized(JibType.Box, 1.2, profile: JibProfile.FlatDown, length: length),
            };
            TestContext.Out.WriteLine($"{length} m, % on");
            foreach (var (name, _, set) in Slides) Share(name, true, set, jibs);
            foreach (var (name, set) in Straights) Share(name, false, set, jibs);
        }

        /// <summary>the tries that ended in a slide (%): the one he meant, or any at all when he meant none</summary>
        static double Share(string name, bool slide, Action<Random, Try> set, JibShape[] jibs = null)
        {
            int all = 0, got = 0, on = 0, off = 0, across = 0;
            double late = 0;
            foreach (var j in jibs ?? PushJibs)
            {
                var g = new Random(11);
                foreach (double v in new[] { 6.0, 8, 10, 12, 14, 16 })
                    foreach (double charge in new[] { 0.2, 0.7 })
                        for (int k = 0; k < 6; k++, all++)
                        {
                            var t = new Try
                            {
                                Jib = j, Speed = v, Charge = charge, Early = U(g, 0.03, 0.35), Off = U(g, -0.3, 0.3),
                                At = U(g, 0.05, 0.25), Travel = U(g, 0.6, 1),
                            };
                            set(g, t);
                            var o = Go(t);
                            if (o.On) on++;
                            if (o.Run.Falls.Count > 0 || o.Run.Ends.Any(e => e.How != GrindExit.End)) off++;
                            bool meant = o.Slid && o.Side == t.Pulls.LastOrDefault().Side;
                            if (slide ? meant : o.Slid || !double.IsNaN(o.Across)) got++;
                            if (o.Side == t.Pulls.LastOrDefault().Side && !double.IsNaN(o.Across)) across++;
                            if (meant) late = Math.Max(late, o.Across - t.Pulls.Last().From);
                        }
            }
            double share = 100.0 * got / all;
            TestContext.Out.WriteLine($"{name,-32}{(slide ? "slides" : "slid"),-7}{share,5:F1}%  on {100.0 * on / all,4:F0}%  "
                + $"tipped off {100.0 * off / all,4:F1}%  board across {100.0 * across / all,5:F1}%  across {late:F2} s after the squeeze at the latest");
            return share;
        }

        /// <summary>the trigger to the right held `early` s before the release, and on; is it the board's as he comes down?</summary>
        [TestCase(0.05, true)]
        [TestCase(0.1, true)]
        [TestCase(0.2, false)]
        [TestCase(0.6, false)]
        public void ATriggerAlreadyDownAtTheReleaseIsHisTuck(double early, bool turns)
        {
            var t = new Try { Jib = PushJibs[0], Pulls = new[] { new Pull(1, 1, -early) } };
            Assert.That(Go(t).Slid, Is.EqualTo(turns));
            t.Pulls = new[] { new Pull(1, 1, -early, 0.05), new Pull(1, 1, 0.15) };
            Assert.That(Go(t).Slid, "let up and squeezed again");
        }

        [Test]
        public void HowDeepIsHowFast([Values(-1.0, 1.0)] double side)
        {
            double At(double depth)
            {
                var run = Drop(FlatRail(40), 1, 0, v: 7, press: PressMode.Off);
                Ride(run, 1, _ => Across(new Input(), side, depth));
                Assert.That(run.R.Grinding);
                return RailTurn.Turned(run.R) / D * side;
            }
            Assert.That(At(0.15), Is.InRange(16, 24), "a light one is fine work");
            Assert.That(At(0.4), Is.InRange(80, 104));
            Assert.That(At(0.85), Is.InRange(276, 288), "0.8 turns a second, before the last of the trigger");
            Assert.That(At(1), Is.EqualTo(At(0.85)).Within(1e-6));
            Assert.That(At(double.NaN), Is.EqualTo(0));
        }

        [TestCase(35, GrindStyle.FiftyFifty)]
        [TestCase(55, GrindStyle.Boardslide)]
        public void ASmallAngleIsAFiftyFiftyAndPastHalfWayABoardslide(double to, GrindStyle style)
        {
            var run = Hopped(Jib(length: 10), Ask(1, to: to));
            Assert.That((run.Ends.Single().Style, run.Ends[0].How), Is.EqualTo((style, GrindExit.End)));
        }

        [Test]
        public void WithBothTheLaterTriggerHasTheBoardAndLetGoTheOtherHasItBack([Values(-1.0, 1.0)] double first)
        {
            var run = Drop(FlatRail(30), 1, 0, v: 7);
            var r = run.R;
            var sides = new List<double>();
            foreach (double later in new[] { 0.0, 1, 0 })
            {
                Ride(run, 0.3, _ => new Input
                {
                    AcrossLeft = first < 0 ? 1 : later, AcrossRight = first < 0 ? later : 1, Steer = Clamp1(-6 * r.Rail.Balance),
                });
                sides.Add(Math.Sign(r.Rail.Rate));
            }
            Assert.That(sides, Is.EqualTo(new[] { first, -first, first }));
        }

        [Test]
        public void SqueezedInAHopThatComesDownShortItStillTurnsHim([Values(-1.0, 1.0)] double side)
        {
            var t = new Try { Jib = PushJibs[0], Charge = 0.2, Early = 0.3, Pulls = new[] { new Pull(side, 1, 0.08) } };
            var run = Go(t);
            Assert.That((run.Slid, run.Side), Is.EqualTo((true, side)));
            Assert.That(run.Short, "it came down on the run-up first");
        }

        [Test]
        public void TheLineHeldOnTheWayToARailWindsNothing([Values(0.3, 0.5)] double line, [Values] bool rail)
        {
            var j = Jib(length: 10);
            j.Point(-6, 0, out double x, out double y);
            var run = OnSnow(Start(j, x, y, 0, 9));
            if (!rail) run.R.Jibs = null;
            Ride(run, 0.4, _ => new Input { JumpHeld = true, Steer = line });
            Assert.That(run.R.SpinCharge > 0.3, Is.EqualTo(!rail), "with no rail ahead it winds as ever");
            Ride(run, 2 / 120.0, _ => new Input { JumpReleased = run.R.OnGround, Steer = line });
            Assert.That((run.R.OnGround, run.R.SpinCharge > 0), Is.EqualTo((false, !rail)));
            Ride(run, 0.2, _ => new Input { Steer = line });
            Assert.That(run.R.Spin > 0.1, Is.EqualTo(!rail), "nor does the stick spin him");
        }

        [Test]
        public void AWindUpFromFurtherBackIsGoneAtTheRelease()
        {
            var j = Jib(length: 10);
            j.Point(-1, 0, out double x, out double y);
            var wound = OnSnow(Start(j, x, y, 0, 9));
            wound.R.SpinCharge = 0.8; wound.R.JumpCharge = 1;
            Ride(wound, 1 / 120.0, _ => new Input { JumpReleased = true, Steer = 0.5 });
            Assert.That((wound.R.OnGround, wound.R.SpinCharge), Is.EqualTo((false, 0.0)));
        }

        [Test]
        public void NoStickHoweverFarOverTurnsHimOnTheWayOn([Values(-1.0, 1.0)] double side, [Values(0.1, 0.25)] double wind)
        {
            var o = Go(new Try { Jib = PushJibs[4], Speed = 9, Charge = 0.7, Wind = wind * side });
            Assert.That((o.Style, o.Run.Ends[0].From), Is.EqualTo((GrindStyle.FiftyFifty, "")));
        }

        [Test]
        public void ASpinWoundUpOnARailStillSpinsHimOffIt()
        {
            var run = Hopped(Jib(length: 12), (r, t) => new Input
                {
                    JumpHeld = r.Rail.Time < 0.5, JumpReleased = r.Rail.Time >= 0.5, Steer = r.Rail.Time > 0.1 ? 1 : 0,
                },
                until: r => !r.OnGround && r.Rail.Left != null && r.Spin > 0.5);
            Assert.That(run.R.Spin, Is.GreaterThan(0.5));
        }

        [Test]
        public void HeadedForARailNoTriggerFlipsHim([Values(-1, 1)] int trigger, [Values] bool loaded)
        {
            double most = 0;
            var j = PushJibs[0];
            j.Point(-1, 0, out double x, out double y);
            var run = OnSnow(Start(j, x, y, 0, 9));
            var r = run.R;
            r.JumpCharge = 1; r.Lean = loaded ? trigger : 0;
            bool go = true;
            Ride(run, 1, _ =>
            {
                var i = Across(new Input { JumpReleased = go }, trigger);
                go = false; most = Math.Max(most, Math.Abs(r.Flip));
                return i;
            }, _ => r.Grinding);
            Assert.That(r.Grinding && run.Falls.Count == 0);
            Assert.That(most, Is.LessThan(loaded ? 0.5 : 1e-9), "a loaded pop tips him a little, as ever");
        }

        [Test]
        public void ATriggerHeldOffTheEndDoesNotFlipUntilItIsLetUp([Values(-1.0, 1.0)] double side)
        {
            var run = Hopped(Jib(length: 6), Ask(side));
            var r = run.R;
            r.FlipLoaded = true; r.Z += 3;
            Ride(run, 0.12, _ => Across(new Input(), side));
            Assert.That((r.OnGround, r.Flip), Is.EqualTo((false, 0.0)));
            Ride(run, 2 / 120.0);
            Ride(run, 0.4, _ => Across(new Input(), side));
            Assert.That(r.Flip * side, Is.GreaterThan(0), "squeezed again off the rail it flips");
        }

        [Test]
        public void ATriggerHeldOffTheEndDoesNotSwingTheSnowUntilItIsLetUp([Values(-1.0, 1.0)] double side)
        {
            Input Pulled() => new Input
            {
                AcrossLeft = side < 0 ? 1 : 0, AcrossRight = side > 0 ? 1 : 0, SwingLeft = side < 0 ? 1 : 0, SwingRight = side > 0 ? 1 : 0,
            };
            var run = Hopped(Jib(length: 6), (r, t) => { r.SnowTriggers = SnowTriggers.Dig; return Ask(side)(r, t); });
            var r = run.R;
            Ride(run, 1, _ => Pulled());
            Assert.That((r.OnGround, r.Grinding, r.BrakeAmt), Is.EqualTo((true, false, 0.0)));
            Ride(run, 2 / 120.0);
            Ride(run, 0.8, _ => Pulled());
            Assert.That(r.BrakeAmt * r.BrakeSide, Is.EqualTo(side).Within(0.01), "squeezed again it swings");
        }

        [Test]
        public void ArcadesTriggersAreTheTuckTheBrakeAndTheFlips()
        {
            Run On(Input i) => Hopped(Jib(length: 10), (r, t) => i, mode: JumpMode.Arcade, until: r => r.Grinding && r.Rail.Time > 0.3 || r.Flip != 0);
            Assert.That(On(Across(new Input(), 1)).R.Flip, Is.GreaterThan(0));
            Assert.That(On(new Input { AcrossRight = 1 }).R.BrakeAmt, Is.EqualTo(0));
        }

        [Test]
        public void AFullBrakeRiddenOntoARailComesBackStraight()
        {
            int rode = 0;
            // braked hard on the run-up, at every speed, and still squeezing as he rides on
            foreach (double v in new[] { 6.0, 8, 10, 12 }) foreach (double from in new[] { -0.9, -0.5, -0.3 })
            {
                var o = Go(new Try { Jib = PushJibs[1], Speed = v, Hop = false, Pulls = new[] { new Pull(-1, 1, from) } });
                if (!o.On) continue;
                rode++;
                Assert.That((o.Slid, double.IsNaN(o.Across)), Is.EqualTo((false, true)), $"{v} m/s, braking from {from} s");
            }
            Assert.That(rode, Is.GreaterThan(3));
        }
    }
}
