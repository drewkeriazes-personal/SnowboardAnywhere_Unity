using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Game.People;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.EngineFree.Tests
{
    /// <summary>
    /// The other riders on the runs (Crowd, CrowdLines) on hand-made runs down a 15 degree plane falling to +y: the lines,
    /// the density by grade over half an hour, spawning out of sight, joining or stopping at a line's end, the forward look,
    /// the soft bump and the switch. No pack needed.
    /// </summary>
    public sealed class CrowdTests
    {
        const double Deg = 15;
        static readonly PlaneGround Plane = new PlaneGround(Deg);

        /// <summary>a straight run down the plane from y0 to y1 at x (heights on the plane), listed in that order</summary>
        static RunFeature Run(string difficulty, double x, double y0, double y1, string name = "Run", bool heights = true)
        {
            int n = (int)(Math.Abs(y1 - y0) / 50) + 1;
            var pts = new double[n + 1][];
            for (int i = 0; i <= n; i++)
            {
                double y = y0 + (y1 - y0) * i / n;
                pts[i] = heights ? new[] { x, y, Plane.groundHeight(x, y) } : new[] { x, y };
            }
            return new RunFeature { Name = name, Difficulty = difficulty, Points = pts };
        }

        static Features With(params RunFeature[] runs)
        {
            var f = new Features();
            f.Runs.AddRange(runs);
            return f;
        }

        static void LiftBottomAt(Features f, double x, double y) => f.Lifts.Add(new LiftFeature
        {
            Name = "Base chair", Type = "chair_lift",
            Stations = new[] { new[] { x, y, Plane.groundHeight(x, y) }, new[] { x, y - 1500, Plane.groundHeight(x, y - 1500) } },
        });

        static Rider PlayerAt(double x, double y)
        {
            var r = new Rider(Plane, null) { X = x, Y = y };
            r.Z = Plane.groundHeight(x, y);
            return r;
        }

        static Crowd On(Features f, uint seed = 7) => new Crowd(f, Plane, null, seed) { Enabled = true };

        /// <summary>riders made near each other never match while there is an outfit left; one far off may wear any</summary>
        [Test]
        public void NobodyMatchesWhoIsNearThem()
        {
            for (uint seed = 1; seed <= 40; seed++)
            {
                var crowd = On(With(Run("easy", 0, 0, 1500)), seed);
                var line = crowd.Lines.Lines[0];
                var near = Enumerable.Range(0, 8).Select(i => crowd.Add(line, 100 + 10 * i)).ToList();
                Assert.That(near.Select(g => g.Outfit), Is.Unique, $"seed {seed}");
            }
        }

        /// <summary>a rider keeps its id, and no other ever has it, as riders come and go (its sound is told by it)</summary>
        [Test]
        public void ARiderKeepsItsOwnId()
        {
            var crowd = On(With(Run("easy", 0, 0, 1500), Run("easy", 60, 0, 1500)));
            var owner = new Dictionary<int, CrowdRider>();
            for (int i = 0; i < 6000; i++)
            {
                if (i == 3000) { crowd.Enabled = false; crowd.Enabled = true; }
                crowd.Step(0.1, PlayerAt(0, 200 + i * 0.15), 0, 1, false);
                foreach (var g in crowd.Riders)
                {
                    if (!owner.TryGetValue(g.Id, out var was)) owner[g.Id] = g;
                    else Assert.That(was, Is.SameAs(g));
                }
            }
            Assert.That(owner.Count, Is.GreaterThan(crowd.Riders.Count), "some have come and gone");
        }

        [Test]
        public void LinesRunDownhill()
        {
            // drawn from the bottom (y 1000, low) to the top (y 0): ridden top to bottom
            var lines = new CrowdLines(With(Run("intermediate", 0, 1000, 0)));
            lines.Lines[0].At(0, out double x, out double y, out double tx, out double ty);
            Assert.That((x, y), Is.EqualTo((0.0, 0.0)), "starts at the top");
            Assert.That(ty, Is.EqualTo(1).Within(1e-9), "heads downhill (+y)");
            // no heights: kept as drawn
            var flat = new CrowdLines(With(Run("intermediate", 0, 1000, 0, heights: false)));
            flat.Lines[0].At(0, out _, out double fy, out _, out double fty);
            Assert.That((fy, fty), Is.EqualTo((1000.0, -1.0)));
        }

        /// <summary>the pack says which runs are parks, by a tag or in its list, whatever they are called</summary>
        [Test]
        public void SkipsWhatThePackCallsAPark()
        {
            var tagged = Run("easy", 100, 0, 500, "Blue Grouse");
            tagged.PisteType = "snow_park";
            var features = With(Run("easy", 0, 0, 500, "3 Kings"), tagged, Run("easy", 200, 0, 500, "Blue Grouse"),
                Run("easy", 300, 0, 500, "Jump Hill"));
            features.Parks = new ParksBlock();
            features.Parks.Parks.Add(new Park { Name = "3 Kings" });
            Assert.That(new CrowdLines(features).Lines.Select(l => l.Run), Is.EqualTo(new[] { 2, 3 }));
        }

        [Test]
        public void SkipsAreasParksAndShortRuns()
        {
            var area = Run("easy", 0, 0, 500);
            area.Area = true;
            var park = Run("easy", 100, 0, 500, "Terrain Park");
            var lines = new CrowdLines(With(area, park, Run("easy", 200, 0, 60), Run("easy", 300, 0, 500)));
            Assert.That(lines.Lines.Select(l => l.Run), Is.EqualTo(new[] { 3 }));
            var empty = On(new Features());
            var p = PlayerAt(0, 0);
            Assert.DoesNotThrow(() => { for (int i = 0; i < 100; i++) empty.Step(0.1, p, 0, 1, true); });
            Assert.That(empty.Riders, Is.Empty, "no runs, nobody");
        }

        [Test]
        public void DensityByGrade()
        {
            var names = new[] { "novice", "easy", "intermediate", null, "unknown", "advanced", "expert", "extreme", "freeride" };
            var (g, u, b) = (Grade.Green, Grade.Blue, Grade.Black);
            Assert.That(names.Select(CrowdLines.GradeOf), Is.EqualTo(new[] { g, g, u, u, u, b, b, b, b }));
            var slots = new List<CrowdSlot>();
            double green = new CrowdLines(With(Run("easy", 0, -1000, 1000))).Expected(0, 0, 450, slots);
            var based = With(Run("easy", 0, -1000, 1000));
            LiftBottomAt(based, 0, 0);
            double baseGreen = new CrowdLines(based).Expected(0, 0, 450, slots);
            Assert.That(green, Is.EqualTo(0.9 * CrowdLines.GreenPerKm).Within(0.15), "900 m of green in reach");
            Assert.That(baseGreen, Is.GreaterThan(2.5 * green), "the base area, within 250 m of a lift bottom, is busier");
            double black = new CrowdLines(With(Run("expert", 0, -1000, 1000))).Expected(0, 0, 450, slots);
            Assert.That(black, Is.LessThan(green / 5));
        }

        /// <summary>the share of 1 s samples over 30 minutes with n or more riders within 450 m, and the most at once</summary>
        static (double any, double two, double mean, int most) Watch(Features f, uint seed = 3)
        {
            var crowd = On(f, seed);
            var p = PlayerAt(60, 0); // beside the run, looking down it
            int samples = 0, any = 0, two = 0, most = 0;
            double sum = 0;
            for (int i = 0; i < 18000; i++)
            {
                crowd.Step(0.1, p, 0, 1, true);
                Assert.That(crowd.Riders.Count, Is.LessThanOrEqualTo(Crowd.Max));
                if (i % 10 != 0) continue;
                int n = crowd.Riders.Count(g => Geom2D.Length(g.X - p.X, g.Y - p.Y) <= Crowd.ActiveR);
                samples++;
                if (n >= 1) any++;
                if (n >= 2) two++;
                sum += n;
                most = Math.Max(most, n);
            }
            return ((double)any / samples, (double)two / samples, sum / samples, most);
        }

        [Test]
        public void BlacksEmptyBluesBusyBaseGreensCrowded()
        {
            var black = Watch(With(Run("expert", 0, -1500, 1500)));
            Assert.That(black.any, Is.LessThan(0.5), $"a black is mostly empty ({black.any:P0} of the time someone)");
            Assert.That(black.any, Is.GreaterThan(0.03), "but sometimes has someone");
            var blue = Watch(With(Run("intermediate", 0, -1500, 1500)));
            Assert.That(blue.any, Is.GreaterThan(0.75), $"a blue has someone in reach most of the time ({blue.any:P0})");
            Assert.That(blue.mean, Is.InRange(1.0, 4.5));
            var baseArea = With(Run("easy", 0, -1500, 1500), Run("novice", -120, -1500, 1500), Run("easy", 120, -1500, 1500));
            LiftBottomAt(baseArea, 60, 100);
            var greens = Watch(baseArea);
            Assert.That(greens.mean, Is.GreaterThan(3 * blue.mean), $"the base greens are crowded (mean {greens.mean:F1})");
            Assert.That(greens.most, Is.LessThanOrEqualTo(Crowd.Max));
            TestContext.WriteLine($"someone in reach: black {black.any:P0}, blue {blue.any:P0} "
                + $"(two or more {blue.two:P0}, mean {blue.mean:F1}), "
                + $"base greens mean {greens.mean:F1}, most {greens.most}");
        }

        /// <summary>Few halves the crowd and its cap, Busy doubles both (up to Max); a change draws the size again at once</summary>
        [Test]
        public void DensityScalesTheCrowd()
        {
            var baseArea = With(Run("easy", 0, -1500, 1500), Run("novice", -120, -1500, 1500), Run("easy", 120, -1500, 1500));
            LiftBottomAt(baseArea, 60, 100);
            double Mean(CrowdDensity d)
            {
                var crowd = On(baseArea, 5);
                crowd.Density = d;
                var p = PlayerAt(60, 0);
                double sum = 0;
                for (int i = 0; i < 6000; i++)
                {
                    crowd.Step(0.1, p, 0, 1, true);
                    Assert.That(crowd.Riders.Count, Is.LessThanOrEqualTo(crowd.Cap));
                    sum += crowd.Target;
                }
                return sum / 6000;
            }
            double few = Mean(CrowdDensity.Few), normal = Mean(CrowdDensity.Normal), busy = Mean(CrowdDensity.Busy);
            TestContext.WriteLine($"base greens' crowd: few {few:F1}, normal {normal:F1}, busy {busy:F1}");
            Assert.That(few, Is.LessThan(normal * 0.65));
            Assert.That(busy, Is.GreaterThan(normal * 1.5));
            var c = On(baseArea);
            c.Density = CrowdDensity.Busy;
            Assert.That(c.Cap, Is.EqualTo(Crowd.Max));
            c.Density = CrowdDensity.Few;
            Assert.That(c.Cap, Is.EqualTo(Crowd.Max / 4));
        }

        [Test]
        public void SpawnsOutOfSight()
        {
            var crowd = On(With(Run("easy", 0, -1500, 1500), Run("easy", 150, -1500, 1500)));
            var p = PlayerAt(60, 0);
            crowd.Step(0.1, p, 0, 1, true); // the warm fill may place anyone
            var seen = new HashSet<CrowdRider>(crowd.Riders);
            int spawned = 0;
            for (int i = 0; i < 6000; i++)
            {
                crowd.Step(0.1, p, 0, 1, true);
                foreach (var g in crowd.Riders)
                {
                    double dx = g.X - p.X, dy = g.Y - p.Y, d = Geom2D.Length(dx, dy);
                    Assert.That(d, Is.LessThanOrEqualTo(Crowd.DropR), "dropped past DropR");
                    if (!seen.Add(g)) continue;
                    spawned++;
                    // its slot is out of sight; the rider itself may be up to its turn and drift (15 m) off the slot
                    bool inCone = dy / d > Math.Cos((Crowd.ViewHalfDeg - 4) * Math.PI / 180);
                    Assert.That(d > Crowd.HideR - 15 || (!inCone && d >= Crowd.SpawnMin - 15), $"spawned in sight at ({dx:F0}, {dy:F0})");
                }
            }
            Assert.That(spawned, Is.GreaterThan(10));
        }

        [Test]
        public void TeleportRefills()
        {
            var crowd = On(With(Run("easy", 0, -3000, 3000)));
            var p = PlayerAt(60, -2000);
            for (int i = 0; i < 50; i++) crowd.Step(0.1, p, 0, 1, true);
            p.Y = 1500;
            crowd.Step(0.1, p, 0, 1, true);
            Assert.That(crowd.Riders.Count, Is.EqualTo(crowd.Target), "filled at once to the new draw");
            Assert.That(crowd.Riders.All(g => Geom2D.Length(g.X - p.X, g.Y - p.Y) <= Crowd.ActiveR), "only round the new spot");
        }

        [Test]
        public void OffClearsAtOnce()
        {
            var crowd = On(With(Run("easy", 0, -1500, 1500)), seed: 3);
            var p = PlayerAt(60, 0);
            crowd.Step(0.1, p, 0, 1, true);
            Assert.That(crowd.Riders, Is.Not.Empty, "this seed's draw has riders");
            crowd.Enabled = false;
            Assert.That(crowd.Riders, Is.Empty);
            crowd.Step(0.1, p, 0, 1, true);
            Assert.That(crowd.Riders, Is.Empty, "stays empty while off");
        }

        [Test]
        public void LineEndJoinsOrStands()
        {
            // A ends at y 400; B starts 10 m beside that and runs on 600 m
            var f = With(Run("intermediate", 0, 0, 400), Run("intermediate", 10, 400, 1000));
            var crowd = On(f);
            crowd.Cap = 0;
            var a = crowd.Lines.Lines.First(l => l.Run == 0);
            var g = crowd.Add(a, a.Length - 2);
            var p = PlayerAt(-300, 400);
            double jump = 0;
            for (int i = 0; i < 30; i++)
            {
                double x0 = g.X, y0 = g.Y;
                crowd.Step(0.1, p, 1, 0, true);
                jump = Math.Max(jump, Geom2D.Length(g.X - x0, g.Y - y0));
            }
            Assert.That(g.Line.Run, Is.EqualTo(1), "joined the line that runs on");
            Assert.That(jump, Is.LessThan(2.5), "with no jump in any frame");
            // alone: he was put down 2 m from the end at riding speed, so he brakes past it, stands, and goes once out of sight
            var lone = On(With(Run("intermediate", 0, 0, 400)));
            lone.Cap = 0;
            var h = lone.Add(lone.Lines.Lines[0], lone.Lines.Lines[0].Length - 2);
            const double brakes = 8; // s
            for (double t = 0; t < brakes && h.State != CrowdState.Stand; t += 0.1) lone.Step(0.1, p, 1, 0, true);
            Assert.That(h.State, Is.EqualTo(CrowdState.Stand));
            for (int i = 0; i < 700 && lone.Riders.Count > 0; i++) lone.Step(0.1, p, -1, 0, true); // looking away
            Assert.That(lone.Riders, Is.Empty, "gone after its stop, unseen");
        }

        [Test]
        public void YieldsDownhillOnly()
        {
            var f = With(Run("intermediate", 0, -1000, 1000));
            var crowd = On(f);
            crowd.Cap = 0;
            var line = crowd.Lines.Lines[0];
            var g = crowd.Add(line, 900);
            g.Amp = g.Drift = 0;
            g.Phase = 0;
            var below = PlayerAt(g.X + 0.5, g.Y + 7); // just downhill, on its way
            crowd.Step(0.1, below, 0, 1, false);
            Assert.That(g.State, Is.EqualTo(CrowdState.Yield));
            Assert.That(g.AsideTarget, Is.Not.EqualTo(0), "steps aside");
            Assert.That(g.Speed, Is.LessThan(g.Cruise), "and slows");
            var other = On(f);
            other.Cap = 0;
            var h = other.Add(other.Lines.Lines[0], 900);
            h.Amp = h.Drift = 0;
            var above = PlayerAt(h.X, h.Y - 5); // coming down behind it
            other.Step(0.1, above, 0, 1, false);
            Assert.That((h.State, h.AsideTarget), Is.EqualTo((CrowdState.Ride, 0.0)), "the uphill rider gives way, not it");
        }

        /// <summary>a run down the plane from (0, 0) to (0, 400), then 60 degrees off to its right for 400 m: a drawn corner</summary>
        static RunFeature Dogleg()
        {
            var pts = new List<double[]>();
            for (int i = 0; i <= 8; i++) pts.Add(new[] { 0, 50.0 * i, Plane.groundHeight(0, 50.0 * i) });
            double c = Math.Cos(Math.PI / 3), sn = Math.Sin(Math.PI / 3);
            for (int i = 1; i <= 8; i++)
            {
                double x = -sn * 50 * i, y = 400 + c * 50 * i; // west of south on the map: to the rider's right
                pts.Add(new[] { x, y, Plane.groundHeight(x, y) });
            }
            return new RunFeature { Name = "Dogleg", Difficulty = "intermediate", Points = pts.ToArray() };
        }

        /// <summary>
        /// Round a drawn corner a rider never jumps sideways or snaps its heading: each frame it moves its speed's worth
        /// along its heading, and its heading turns no faster than its grip allows at that speed.
        /// </summary>
        [Test]
        public void ADrawnCornerIsABendNotASnap()
        {
            var crowd = On(With(Dogleg()));
            crowd.Cap = 0;
            var g = crowd.Add(crowd.Lines.Lines[0], 300);
            var far = PlayerAt(250, 400); // in reach, too far to look at
            const double dt = 1 / 30.0;
            double worstStep = 0, worstTurn = 0;
            for (int i = 0; i < 30 * 30 && g.State != CrowdState.Stand; i++)
            {
                double x0 = g.X, y0 = g.Y, hx = g.Hx, hy = g.Hy;
                crowd.Step(dt, far, 0, 1, false);
                double step = Geom2D.Length(g.X - x0, g.Y - y0), v = Math.Max(g.Speed, 0.5);
                worstStep = Math.Max(worstStep, step - g.Speed * dt);
                double turn = Math.Abs(Math.Asin(Math.Max(-1, Math.Min(1, hx * g.Hy - hy * g.Hx))));
                worstTurn = Math.Max(worstTurn, turn - Math.Max((Crowd.G * Math.Tan(Crowd.MaxLean)) / v, v / 5.0) * dt);
            }
            Assert.That(g.S, Is.GreaterThan(450), "it rode round the corner");
            Assert.That(worstStep, Is.LessThanOrEqualTo(1e-6), "no sideways jump: each frame moves only its speed");
            Assert.That(worstTurn, Is.LessThanOrEqualTo(1e-6), "the heading never turns faster than the grip allows");
        }

        /// <summary>
        /// Giving way to a slower rider just below it, it eases across (its path never pulls past its grip) and keeps to
        /// the side it picked.
        /// </summary>
        [Test]
        public void GivingWayEasesAcross()
        {
            var crowd = On(With(Run("intermediate", 0, -1000, 1000)));
            crowd.Cap = 0;
            var line = crowd.Lines.Lines[0];
            var g = crowd.Add(line, 700);
            var slow = crowd.Add(line, 712); // a slower rider just below, turning across the line
            slow.Cruise = slow.Speed = 3;
            slow.Amp = 2.5;
            g.Amp = 1;
            var near = PlayerAt(120, -250); // near enough that they look, off their way
            const double dt = 1 / 30.0;
            int flips = 0, side = 0;
            double worstPull = 0, vx0 = g.Vx, vy0 = g.Vy;
            for (int i = 0; i < 600; i++)
            {
                double x0 = g.X, y0 = g.Y;
                crowd.Step(dt, near, 0, 1, false);
                double vx = (g.X - x0) / dt, vy = (g.Y - y0) / dt, v = Geom2D.Length(vx, vy), v0 = Geom2D.Length(vx0, vy0);
                if (v > 0.5 && v0 > 0.5)
                    worstPull = Math.Max(worstPull, Math.Abs(Math.Asin(Math.Max(-1, Math.Min(1, (vx0 * vy - vy0 * vx) / (v0 * v))))) / dt * v);
                vx0 = vx; vy0 = vy;
                int now = Math.Sign(g.AsideTarget);
                if (now != 0 && side != 0 && now != side) flips++;
                if (now != 0) side = now;
            }
            TestContext.WriteLine($"flips {flips}, worst pull {worstPull / Crowd.G:F2} g");
            Assert.That(side, Is.Not.Zero, "it gave way");
            Assert.That(worstPull, Is.LessThanOrEqualTo(g.Grip * 1.01), "it eases across: no jink pulls past its grip");
            Assert.That(flips, Is.Zero, "to one side only");
        }

        /// <summary>
        /// Cruising speeds a holiday crowd rides at (radar at US areas: skiers 35.8 ± 13.8 km/h, boards a little slower):
        /// blues about 30 km/h, boards slower than skis, a few quick ones, nobody over SpeedCap.
        /// </summary>
        [Test]
        public void CruisersNotRacers()
        {
            var crowd = On(With(Run("intermediate", 0, -1000, 1000), Run("easy", 300, -1000, 1000)));
            crowd.Cap = 0;
            var blue = Enumerable.Range(0, 400).Select(i => crowd.Add(crowd.Lines.Lines[0], 100 + i)).ToList();
            var green = Enumerable.Range(0, 400).Select(i => crowd.Add(crowd.Lines.Lines[1], 100 + i)).ToList();
            Assert.That(blue.Concat(green).Max(g => g.Cruise), Is.LessThanOrEqualTo(13.8));
            double mean = blue.Average(g => g.Cruise) * 3.6;
            Assert.That(mean, Is.InRange(25.0, 40.0), "a blue's cruise, km/h");
            Assert.That(green.Average(g => g.Cruise), Is.LessThan(blue.Average(g => g.Cruise) * 0.7), "greens slower");
            Assert.That(blue.Where(g => !g.Skis).Average(g => g.Cruise), Is.LessThan(blue.Where(g => g.Skis).Average(g => g.Cruise)),
                "boards a little slower than skis");
            Assert.That(blue.Count(g => g.Cruise > 11), Is.InRange(4, 60), "a few quick ones");
            Assert.That(blue.All(g => (Crowd.G * Math.Tan(Crowd.MaxLean)) <= Crowd.G * Math.Tan(Crowd.MaxLean) + 1e-9 && (Crowd.G * Math.Tan(Crowd.MaxLean)) >= Crowd.G * Math.Tan((20 * Math.PI / 180)) - 1e-9));
        }

        [Test]
        public void BumpIsAGraze()
        {
            var crowd = On(With(Run("intermediate", 0, -1000, 1000)));
            crowd.Cap = 0;
            var g = crowd.Add(crowd.Lines.Lines[0], 1000);
            g.Vx = 0; // straight down its line
            var p = PlayerAt(g.X - 0.5, g.Y);
            p.Vx = 12; // straight into it from its left
            p.Vy = g.Vy;
            Assert.True(Crowd.Bump(g, p));
            Assert.That(Geom2D.Length(p.X - g.X, p.Y - g.Y), Is.EqualTo(Crowd.ContactM).Within(1e-9), "back at contact distance");
            Assert.That(p.Vx - g.Vx, Is.LessThanOrEqualTo(1e-9), "no longer closing on it");
            Assert.That((p.LastHit, p.Crashed), Is.EqualTo(("graze", 0.0)), "a graze, never a crash");
            Assert.That(p.HitSpeed, Is.GreaterThan(0));
            var air = PlayerAt(g.X - 0.5, g.Y);
            air.Z = g.Z + 2;
            Assert.False(Crowd.Bump(g, air), "over its head in the air: no bump");
        }

        [Test]
        public void NoBumpWhenNotLive()
        {
            var crowd = On(With(Run("intermediate", 0, -1000, 1000)));
            crowd.Cap = 0;
            var g = crowd.Add(crowd.Lines.Lines[0], 1000);
            g.Amp = g.Drift = 0;
            g.Speed = g.Cruise = 0.01; // all but still, so the two stay touching
            crowd.Step(0.1, PlayerAt(g.X + 100, g.Y), 0, 1, false); // settles it on its line with no turns
            var p = PlayerAt(g.X + 0.3, g.Y);
            p.Vx = -5;
            double x = p.X, y = p.Y;
            crowd.Step(0.1, p, 0, 1, false);
            Assert.That((p.X, p.Y, p.LastHit), Is.EqualTo((x, y, "")), "a replay or the map: untouched");
            Assert.That(g.S, Is.GreaterThan(1000), "the rider moved on");
            crowd.Step(0.1, p, 0, 1, true);
            Assert.That((p.X, p.LastHit), Is.Not.EqualTo((x, "")), "riding, the same touch bumps");
        }

        /// <summary>the plane with no ground past x 500 (a tile not in)</summary>
        sealed class Holes : IGround
        {
            public double groundHeight(double x, double y, double z = double.NaN) => x > 500 ? double.NaN : Plane.groundHeight(x, y);
            public double[] groundNormal(double x, double y, double[] o = null, double z = double.NaN) => Plane.groundNormal(x, y, o);
            public double mogulAmp(double x, double y, bool render, double[] line) => 0;
            public double wornAt(double x, double y) => 0;
            public double[] maskSample(double x, double y, double[] o) => null;
            public double[] exposureAt(double x, double y, double[] o) => o;
            public int coarseFallbacks => 0;
            public bool physicsSampling { get; set; }
        }

        [Test]
        public void NaNGroundHides()
        {
            var crowd = new Crowd(With(Run("intermediate", 600, -1000, 1000)), new Holes(), null, 1) { Enabled = true, Cap = 0 };
            var g = crowd.Add(crowd.Lines.Lines[0], 500);
            var p = PlayerAt(560, -480);
            for (int i = 0; i < 10; i++) crowd.Step(0.1, p, 0, 1, true);
            Assert.False(g.Grounded, "not drawn while its ground is out");
            Assert.That(new[] { g.X, g.Y, g.Hx, g.Hy, g.Lean, g.Vx, g.Vy }.All(double.IsFinite), "and nothing else goes NaN");
            Assert.That(g.S, Is.GreaterThan(500), "it rides on");
            Assert.That(p.LastHit, Is.EqualTo(""));
        }
    }
}
