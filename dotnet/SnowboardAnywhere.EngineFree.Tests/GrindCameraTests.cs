using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Game.Cameras;
using SnowboardAnywhere.Game.Ride;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;
using SnowboardAnywhere.Sim.Tests;

namespace SnowboardAnywhere.EngineFree.Tests
{
    /// <summary>
    /// <see cref="ChaseCamera"/> on rails and boxes: in before he is on, out before the end, smaller on a short one, never a jump,
    /// and nothing at all in Arcade or with it off
    /// </summary>
    public sealed class GrindCameraTests
    {
        const float Dt = 1 / 60f;
        const double Deg = Math.PI / 180, Hill = 15;
        static readonly CameraMode[] Chases = { CameraMode.chase, CameraMode.close, CameraMode.far, CameraMode.cine };

        /// <summary>one drawn frame: the lens, the lens from him, the time scale it ran at, and him</summary>
        struct Shot
        {
            public CameraPose Pose;
            public Float3 Off;
            public double Scale, Left, MeterUp, BoardDown, TailDown, Across, Right, Turned, RailFrom, Room;
            public bool On, Lifted, Air;
        }

        sealed class Ride : ICameraSubject
        {
            public readonly IGround Ground;
            public readonly JibShape Jib;
            public readonly ChaseCamera Cam;
            public readonly List<Shot> Film = new List<Shot>();
            public CameraInput Look;
            float _fov = 68;

            public Ride(IGround ground, JibShape jib, IReadOnlyList<JibShape> all, double v, double from = 20, double off = 0,
                CameraMode mode = CameraMode.chase, JumpMode jump = JumpMode.Real, bool on = true, bool back = false, PressMode press = PressMode.On)
            {
                (Ground, Jib) = (ground, jib);
                jib.Point(back ? jib.PlanLength + from : -from, off, out double x, out double y);
                Rider = new Rider(ground, null) { Jibs = all, JumpMode = jump, PressMode = press };
                Rider.Surface.Groomed = 1;
                Rider.Reset(x, y, jib.Heading + (back ? Math.PI : 0));
                Rider.Z = ground.groundHeight(x, y);
                var n = ground.groundNormal(x, y);
                (Rider.Vx, Rider.Vy) = (Math.Sin(Rider.Heading) * v, Math.Cos(Rider.Heading) * v);
                Rider.Vz = -(Rider.Vx * n[0] + Rider.Vy * n[1]) / n[2];
                Cam = new ChaseCamera(this, () => 0.5f) { Mode = mode, GrindCam = on };
                Cam.Snap(_fov);
            }

            public Rider Rider { get; }
            public bool Tuck => false;
            public bool OnLift { get; set; }
            public bool LiftAirborne => false;
            public bool Eye(out Float3 eye) { eye = default; return false; }
            public double GroundHeight(double x, double y) => Ground.groundHeight(x, y);
            public double BumpAt(double x, double y) => 0;
            public bool Absorb(double x, double y, out double z, out double vz, out double weight) { z = vz = weight = 0; return false; }
            public Float3 TurnAboutUp(float degrees, Float3 v) => EngineFree.Tests.TurnAboutUp.Of(degrees, v);

            public double S { get { Jib.Local(Rider.X, Rider.Y, out double s, out _); return s; } }

            public Shot Draw()
            {
                var pose = Cam.Update(Dt, Look, _fov);
                _fov = pose.Fov;
                var r = Rider;
                r.ApplyRenderPose();
                var him = WorldFrame.Point(r.X, r.Y, r.Z);
                r.RestoreSimPose();
                var view = (pose.Target - pose.Position).Normalized;
                var side = new Float3(view.Z, 0, -view.X).Normalized;
                var up = Cross(view, side);
                (double across, double up) At(Float3 p)
                {
                    var d = p - pose.Position;
                    double deep = Dot(d, view);
                    return deep <= 0 ? (90, 90) : (Math.Atan(Dot(d, side) / deep) / Deg, Math.Atan(Dot(d, up) / deep) / Deg);
                }
                // the meter's foot is 0.4 m over the eyes
                var (mx, my) = At(him + Float3.Up * 2.0f);
                var (bx, by) = At(him);
                var ahead = new Float3((float)r.Vx, 0, (float)r.Vy).Normalized;
                var tail = him - new Float3((float)Math.Sin(r.BoardYaw), 0, (float)Math.Cos(r.BoardYaw)) * 0.78f;
                var g = r.Rail;
                var shot = new Shot
                {
                    Pose = pose, Off = pose.Position - him, Scale = Cam.TimeScale, On = r.Grinding, Lifted = g.Lifted, Air = !r.OnGround,
                    Left = r.Grinding ? (g.Dir > 0 ? Jib.PlanLength - g.S : g.S) / Math.Max(1, g.Speed) : double.NaN,
                    MeterUp = my / (pose.Fov / 2), BoardDown = -by / (pose.Fov / 2), Across = Math.Max(Math.Abs(mx), Math.Abs(bx)),
                    TailDown = -At(tail).up / (pose.Fov / 2), Right = Dot(pose.Position - him, new Float3(ahead.Z, 0, -ahead.X)),
                    Turned = Math.Sin(r.BoardYaw - r.TravelYaw), Room = r.Grinding ? g.Dir > 0 ? Jib.PlanLength - g.S : g.S : 0, RailFrom = r.Grinding ? RailSeen(pose.Position, him, ahead) : double.NaN,
                };
                Assert.That(double.IsFinite(pose.Position.SqrMagnitude + pose.Target.SqrMagnitude + pose.Fov + shot.Scale), "a real view");
                Film.Add(shot);
                return shot;
            }

            /// <summary>
            /// how far ahead of him the rail's top comes out from behind his body (m), over his head or past his side; NaN when
            /// none of what is left of it does. The body stands 1.75 m: legs and chest 0.2 m either way, the head 0.13 m round.
            /// </summary>
            double RailSeen(Float3 lens, Float3 him, Float3 ahead)
            {
                double seen = double.NaN;
                var g = Rider.Rail;
                double left = g.Dir > 0 ? Jib.PlanLength - g.S : g.S;
                for (double d = left; d > 0.8; d -= 0.1)
                {
                    var p = him + ahead * (float)d;
                    p.Y = (float)(Jib.TopAt(g.S + g.Dir * d, out _) - WorldFrame.Origin.z);
                    bool hidden = false;
                    for (double y = 0.2; y <= 1.62; y += 0.05)
                    {
                        var c = him + Float3.Up * (float)y;
                        var way = (p - lens).Normalized;
                        double off = Cross(c - lens, way).Magnitude;
                        hidden |= off < (y > 1.45 ? 0.13 : 0.2);
                    }
                    if (hidden) break;
                    seen = d;
                }
                return seen;
            }

            /// <summary>frames under `input` (held, his steer on the rail added), at the time scale the last one asked for</summary>
            public Ride Go(double seconds, Func<Ride, Input> input = null, Func<Ride, bool> until = null)
            {
                for (double t = 0; t < seconds; t += Dt)
                {
                    var i = input?.Invoke(this) ?? new Input();
                    if (Rider.Grinding && i.Steer == 0) i.Steer = Math.Clamp(-6 * Rider.Rail.Balance, -1, 1);
                    Rider.Update(Dt * Math.Min(Cam.TimeScale, Grind.TimeScale(Rider)), i);
                    Draw();
                    if (until != null && until(this)) break;
                }
                return this;
            }
        }

        static float Dot(Float3 a, Float3 b) => a.X * b.X + a.Y * b.Y + a.Z * b.Z;
        static Float3 Cross(Float3 a, Float3 b) => new Float3(a.Y * b.Z - a.Z * b.Y, a.Z * b.X - a.X * b.Z, a.X * b.Y - a.Y * b.X);

        static Ride OnHill(double length, double v = 9, CameraMode mode = CameraMode.chase, JumpMode jump = JumpMode.Real, bool on = true,
            double off = 0, bool back = false, PressMode press = PressMode.On, JibProfile profile = JibProfile.Down, double hill = Hill)
        {
            var g = ParkPlane.Falling(hill);
            var j = JibShape.Build(JibType.Rail, profile, length, 0, 40, 0, hill, -Math.Tan(hill * Deg) * 40);
            g.Edits = new TerrainEdits();
            g.Edits.Add(j);
            return new Ride(g, j, new[] { j }, v, off: off, mode: mode, jump: jump, on: on, back: back, press: press);
        }

        /// <summary>the jump held on the way in and let go `before` s ahead of the uphill end (under 0: after it)</summary>
        static Func<Ride, Input> Hop(double before)
        {
            bool gone = false;
            return q =>
            {
                double to = -q.S / Math.Max(1, q.Rider.Speed);
                if (gone || to > 0.7) return new Input();
                gone = to <= before;
                return new Input { JumpHeld = !gone, JumpReleased = gone };
            };
        }

        /// <summary>the biggest change in the lens's own velocity in one frame (m/s), which is what a jerk is</summary>
        static double Jerk(IReadOnlyList<Shot> film, int from)
        {
            double most = 0;
            for (int i = Math.Max(2, from); i < film.Count; i++)
                most = Math.Max(most, (film[i].Pose.Position - film[i - 1].Pose.Position * 2 + film[i - 2].Pose.Position).Magnitude / Dt);
            return most;
        }

        static double Near(IEnumerable<Shot> film) => film.Min(s => s.Off.Magnitude);

        // ---- in and out

        [TestCase(14, false), TestCase(14, true), TestCase(6, false), TestCase(6, true)]
        public void ItIsInAsHeLocksAndOutByTheEnd(double length, bool hop)
        {
            var q = OnHill(length).Go(8, hop ? Hop(0.1) : null, x => x.S > x.Jib.PlanLength + 4);
            var f = q.Film;
            // the biggest is his landing off the end, more or less of it by where in a frame he touches: so the worse of the two ways on
            double plain = new[] { null, Hop(0.1) }.Max(way => Jerk(OnHill(length, on: false).Go(8, way, x => x.S > x.Jib.PlanLength + 4).Film, 30));
            int on = f.FindIndex(s => s.On), end = f.FindLastIndex(s => s.On);
            double far = f[60].Off.Magnitude, near = Near(f), slow = f.Min(s => s.Scale);
            TestContext.Out.WriteLine($"{length} m {(hop ? "hopped" : "ridden")}: {far:F1} m off, {f[on].Off.Magnitude:F1} at the lock, {near:F1} nearest, "
                + $"{f[end].Off.Magnitude:F1} at the end; time {f[on].Scale:F2} at the lock, {slow:F2} least, {f[end].Scale:F3} at the end; "
                + $"{(end - on) * Dt:F2} s on; jerk {Jerk(f, 30):F2} m/s, {plain:F2} without it");
            Assert.That(f[on].Off.Magnitude, Is.LessThan(far - 0.5 * (far - near)), "most of the way in as he locks");
            Assert.That(f[on - 1].Scale, Is.LessThan(0.78), "time has eased on the way in");
            Assert.That(slow, Is.InRange(0.69, 0.74), "to about 70%, on a short rail too");
            Assert.That(f[end].Scale, Is.GreaterThan(0.97), "and is back by the end");
            Assert.That(f[end].Off.Magnitude, Is.GreaterThan(near + 0.4 * (far - near)), "pulling out before the end");
            Assert.That(f[^1].Scale, Is.EqualTo(1).Within(0.01));
            Assert.That(Jerk(f, 30), Is.LessThan(plain + 0.5), "no jerk");
        }

        [Test]
        public void AShortRailGetsASmallerMove()
        {
            double Most(double length) => Near(OnHill(length).Go(8, null, x => x.S > x.Jib.PlanLength).Film);
            double none = Near(OnHill(14, on: false).Go(8, null, x => x.S > x.Jib.PlanLength).Film), six = Most(6), ten = Most(10), whole = Most(14);
            TestContext.Out.WriteLine($"nearest: {none:F1} m without it, {six:F1} on 6 m, {ten:F1} on 10 m, {whole:F1} on 14 m");
            Assert.That(whole, Is.LessThan(4.1));
            Assert.That(six, Is.InRange(whole + 0.6, none - 1));
        }

        [Test]
        public void HeStaysInFrameOnEveryFraming([ValueSource(nameof(Chases))] CameraMode mode, [Values(6, 14)] double length, [Values] bool hop,
            [Values(JibProfile.Down, JibProfile.Flat, JibProfile.Rainbow, JibProfile.Kinked)] JibProfile profile)
        {
            var q = OnHill(length, mode: mode, profile: profile).Go(8, hop ? Hop(0.1) : null, x => x.S > x.Jib.PlanLength);
            if (length > 10) Assert.That(Near(q.Film), Is.LessThan(4.3), "as near in every framing");
            InFrame(q, $"{mode} {profile} {length} m");
        }

        static void InFrame(Ride q, string what)
        {
            var on = q.Film.Where(s => s.On).ToList();
            Assert.That(on, Is.Not.Empty, what);
            Assert.That(on.Max(s => s.MeterUp), Is.LessThan(0.92), $"{what}: the meter over his head");
            Assert.That(on.Max(s => s.BoardDown), Is.LessThan(0.95), $"{what}: the board");
            Assert.That(on.Max(s => s.Across), Is.LessThan(40), $"{what}: across, half the width is 50 degrees");
            foreach (var s in q.Film)
            {
                var (x, y, z) = WorldFrame.ToPack(s.Pose.Position);
                Assert.That(z - q.Ground.groundHeight(x, y), Is.GreaterThan(0.75), $"{what}: over the snow");
            }
        }

        // ---- left, right and the middle

        /// <summary>the board asked across to `side` (-1 left, 1 right): the brake, with the steer picking the side as it starts</summary>
        /// <summary>the trigger to `side`, let go in time for the board to stop `to` degrees round</summary>
        static Input Ask(Ride q, double side, double to = 90)
        {
            double stops = Math.Abs(q.Rider.Rail.Rate) / Deg * 0.03;
            bool on = side * RailTurn.Turned(q.Rider) * 180 / Math.PI < to - stops - 2;
            return new Input { AcrossLeft = side < 0 && on ? 1 : 0, AcrossRight = side > 0 && on ? 1 : 0 };
        }

        /// <summary>the board across to `side` from the lock on</summary>
        static Func<Ride, Input> Slide(double side) => q => q.Rider.Grinding && side != 0 ? Ask(q, side) : new Input();

        static Ride Across(double side, bool goofy = false, bool sw = false, bool back = false, CameraMode mode = CameraMode.chase)
        {
            var q = back ? OnHill(20, v: 11, back: true, hill: 3, mode: mode) : OnHill(20, mode: mode);
            (q.Rider.Goofy, q.Rider.Switch) = (goofy, sw);
            return q.Go(8, x => x.Rider.Grinding || !back ? Slide(side)(x) : Hop0(x), x => x.Rider.Grinding && x.Rider.Rail.Time > 0.75);
        }

        [Test]
        public void AFiftyFiftyIsSeenFromTheMiddleAndTheRailOverHisHead([Values(JibProfile.Down, JibProfile.Flat)] JibProfile profile, [Values(8, 11)] double v)
        {
            var q = OnHill(20, v: v, profile: profile).Go(8, null, x => x.S > x.Jib.PlanLength);
            Assert.That(q.Film.Max(s => Math.Abs(s.Right)), Is.LessThan(0.05), "straight behind, all the way in and out");
            var whole = q.Film.Where(s => s.On && s.Left > 0.55).ToList();
            var s0 = whole[^1];
            TestContext.Out.WriteLine($"{profile} {v} m/s: {s0.Off.Magnitude:F2} m off ({-s0.Off.Z:F2} back, {s0.Off.Y:F2} up), rail seen from {s0.RailFrom:F1} m, "
                + $"meter {s0.MeterUp:F2}, board {s0.BoardDown:F2}, its tail {s0.TailDown:F2}");
            Assert.That(s0.RailFrom, Is.InRange(0, 5.5), "the rail, from half a second ahead");
            Assert.That(s0.TailDown, Is.LessThan(1), "his whole board");
            Assert.That(s0.Off.Magnitude, Is.LessThan(4.3), "and still in close");
        }

        [Test]
        public void ItGoesToTheSideTheBoardIsAcrossTo([Values(-1, 1)] int side, [Values] bool goofy, [Values] bool sw, [Values] bool back)
        {
            var q = Across(side, goofy, sw, back);
            var s = q.Film[^1];
            Assert.That((q.Rider.Grinding, q.Rider.Switch, q.Rider.Rail.Dir), Is.EqualTo((true, sw, back ? -1.0 : 1.0)));
            Assert.That(s.Turned * side, Is.GreaterThan(0.9), "the board is across to it");
            Assert.That(s.Right * side, Is.InRange(0.6, 0.85), "the lens to his left or right, as the view has it");
            Assert.That(s.RailFrom, Is.InRange(0, 3), "the rail past his side");
        }

        [Test]
        public void ASmallAngleIsASmallMove()
        {
            var q = OnHill(20).Go(8, null, x => x.Rider.Grinding);
            q.Go(0.9, x => { (x.Rider.BrakeSide, x.Rider.BrakeAmt) = (1, 0.4); return new Input(); }); // a board held part way
            double turned = q.Film.TakeLast(20).Average(s => s.Turned);
            Assert.That(turned, Is.InRange(0.25, 0.6));
            Assert.That(q.Film[^1].Right, Is.EqualTo(0.8 * turned).Within(0.06));
        }

        [TestCase(-1), TestCase(1)]
        public void ChangingSidesGoesThroughTheMiddleWithNoJump(int first)
        {
            var q = OnHill(40, v: 7).Go(8, Slide(first), x => x.Rider.Grinding && x.Rider.Rail.Time > 0.8);
            int from = q.Film.Count;
            Assert.That(q.Film[^1].Right * first, Is.GreaterThan(0.6));
            q.Go(0.4, x => new Input()).Go(1.1, Slide(-first));
            Assert.That(q.Rider.Grinding);
            Assert.That(q.Film[^1].Right * first, Is.LessThan(-0.6), "over on the other side");
            double jerk = Jerk(q.Film, from), step = Enumerable.Range(from, q.Film.Count - from).Max(i => Math.Abs(q.Film[i].Right - q.Film[i - 1].Right));
            TestContext.Out.WriteLine($"side to side: jerk {jerk:F2} m/s, most {step / Dt:F2} m/s across");
            Assert.That(jerk, Is.LessThan(0.6));
            for (int i = from + 1; i < q.Film.Count; i++)
                Assert.That(q.Film[i].Right * first, Is.LessThan(q.Film[i - 1].Right * first + 0.02), "one way, with no swing back");
        }

        /// <summary>all the way round and on: over to the side he turns to, and no swinging to and fro as the board goes by</summary>
        [Test]
        public void AWholeTurnKeepsItOnOneSide([Values(-1, 1)] int side, [Values(180, 360, 500)] double to)
        {
            var q = OnHill(40, v: 7).Go(8, null, x => x.Rider.Grinding && x.Rider.Rail.Time > 0.3);
            int from = q.Film.Count;
            q.Go(2.2, x => Ask(x, side, to), x => !x.Rider.Grinding);
            Assert.That(q.Rider.Grinding);
            Assert.That(side * RailTurn.Turned(q.Rider) / Deg, Is.EqualTo(to).Within(8));
            var right = q.Film.Skip(from).Select(s => s.Right * side).ToList();
            int far = right.IndexOf(right.Max());
            TestContext.Out.WriteLine($"{to} deg: out to {right.Max():F2} m after {far * Dt:F2} s, {right[^1]:F2} at the end; jerk {Jerk(q.Film, from):F2} m/s");
            Assert.That(right.Max(), Is.GreaterThan(0.35));
            Assert.That(right.Min(), Is.GreaterThan(-0.05), "never over on the other side");
            Assert.That(Enumerable.Range(1, far).Max(i => right.Take(i).Max() - right[i]), Is.LessThan(0.03), "out in one move");
            Assert.That(Enumerable.Range(far + 1, right.Count - far - 1).Max(i => right[i] - right.Skip(far).Take(i - far).Min()), Is.LessThan(0.03),
                "and back in one");
            Assert.That(Jerk(q.Film, from), Is.LessThan(0.6));
        }

        /// <summary>with the grind's own slowing on, the way in, the rail and the way off are one slow stretch: down, level, up</summary>
        [Test]
        public void TheWayInRunsIntoTheSlowRail([Values(6, 25)] double length, [Values(0.2, 0.5)] double slow)
        {
            var q = OnHill(length);
            q.Rider.GrindKnobs = GrindTune.Parse(FormattableString.Invariant($"slow={slow}"), JumpMode.Real);
            var ran = new List<double>();
            q.Go(12, null, x => { ran.Add(Math.Min(x.Cam.TimeScale, Grind.TimeScale(x.Rider))); return x.S > x.Jib.PlanLength + 6; });
            var on = Enumerable.Range(0, ran.Count).Where(i => q.Film[q.Film.Count - ran.Count + i].On).ToList();
            double least = 1 - slow;
            Assert.That(ran.Min(), Is.EqualTo(least).Within(0.005), "one depth, on the way in too");
            Assert.That(on.Skip(12).Select(i => ran[i]), Has.All.EqualTo(least).Within(0.01), "all along it");
            Assert.That(ran[on[0]], Is.LessThan(1 - 0.6 * slow), "most of it before he is on");
            for (int i = 1; i < ran.Count; i++)
            {
                if (i <= on[0] + 12) Assert.That(ran[i], Is.LessThan(ran[i - 1] + 0.004), "no bump on the way in");
                else if (i > on[^1]) Assert.That(ran[i], Is.GreaterThan(ran[i - 1] - 1e-6), "nor on the way out");
                Assert.That(Math.Abs(ran[i] - ran[i - 1]), Is.LessThan(0.1), "no jump");
            }
            Assert.That(ran[^1], Is.EqualTo(1).Within(0.01));
        }

        [Test]
        public void AQuickWobbleDoesNotSwingIt()
        {
            int n = 0;
            var q = OnHill(20).Go(8, null, x => x.Rider.Grinding && x.Rider.Rail.Time > 0.2);
            q.Go(0.9, x => { int k = n++ / 6; return k % 2 == 0 ? Ask(x, k % 4 == 0 ? 1 : -1) : new Input(); });
            TestContext.Out.WriteLine($"the board to {q.Film.Max(s => Math.Abs(s.Turned)):F2}, the lens {q.Film.Max(s => Math.Abs(s.Right)):F2} m");
            Assert.That(q.Film.Max(s => Math.Abs(s.Turned)), Is.GreaterThan(0.2), "the board does wobble");
            Assert.That(q.Film.Max(s => Math.Abs(s.Right)), Is.LessThan(0.2));
        }

        [Test]
        public void ASpinBackOntoItSwingsItNowhere()
        {
            var q = SpinOffAndOn(9);
            int on = q.Film.FindIndex(s => s.On), again = q.Film.FindLastIndex(s => !s.On);
            Assert.That(again, Is.GreaterThan(on));
            Assert.That(q.Film.Take(again + 1).Max(s => Math.Abs(s.Right)), Is.LessThan(0.1), "in the air it waits for where he lands");
        }

        // ---- every way off

        [Test]
        public void EveryWayOffEasesOut([Values("pop", "tip", "fall", "moved")] string how, [Values(-1, 0, 1)] int side)
        {
            Ride To(bool on)
            {
                var q = OnHill(20, on: on).Go(8, side != 0 ? Slide(side) : null, x => x.Rider.Grinding && x.Rider.Rail.Time > 0.6);
                q.Film.RemoveRange(0, q.Film.Count - 3); // what the way off starts from
                if (how == "fall") q.Rider.Crash(1.3);
                if (how == "moved") q.Rider.DropGrind();
                int n = 0;
                return q.Go(1.5, x => how == "pop" ? new Input { JumpHeld = n++ < 12, JumpReleased = n == 13 }
                    : new Input { Steer = how == "tip" && x.Rider.Grinding ? 1 : 0 });
            }
            var with = To(true);
            Assert.That(with.Film[2].Off.Magnitude, Is.LessThan(4.3), "in close");
            int off = with.Film.FindLastIndex(s => s.On) + 1;
            Assert.That(off, Is.InRange(2, 66), "off the rail well before its end");
            double jerk = Jerk(with.Film, 2), plain = Jerk(To(false).Film, 2);
            TestContext.Out.WriteLine($"{how} {side}: off after {off * Dt:F2} s, jerk {jerk:F2} m/s, {plain:F2} without the grind camera");
            Assert.That(jerk, Is.LessThan(plain + 2), "no jump: he is what moves");
            Assert.That(with.Film[^1].Off.Magnitude, Is.GreaterThan(4.5), "back out");
            Assert.That(with.Cam.TimeScale, Is.EqualTo(1).Within(1e-3));
        }

        [Test]
        public void ARestartStartsClean()
        {
            var q = OnHill(20).Go(8, Slide(1), x => x.Rider.Grinding && x.Rider.Rail.Time > 0.4);
            Assert.That(q.Film[^1].Right, Is.GreaterThan(0.3), "in, and off to a side");
            var fresh = OnHill(20);
            foreach (var x in new[] { q, fresh })
            {
                x.Film.Clear();
                x.Rider.Reset(0, 0, 0);
                x.Cam.Snap(68);
                x.Draw(); // the frame a restart fires draws with no step
                x.Go(0.5);
            }
            Assert.That(q.Film.Select(s => s.Pose.Position), Is.EqualTo(fresh.Film.Select(s => s.Pose.Position)), "nothing left of the grind");
            Assert.That(q.Film.All(s => s.Scale == 1));
        }

        [Test]
        public void ARestartInASlideForgetsTheSide()
        {
            var q = OnHill(20).Go(8, Slide(1), x => x.Rider.Grinding && x.Rider.Rail.Time > 0.6);
            q.Rider.Reset(0, 37, 0);
            (q.Rider.Z, q.Rider.Vy, q.Rider.Vz) = (q.Ground.groundHeight(0, 37), 9, -9 * Math.Tan(Hill * Deg));
            q.Cam.Snap(68);
            q.Film.Clear();
            q.Go(3, null, x => x.Rider.Grinding && x.Rider.Rail.Time > 0.3);
            Assert.That(q.Rider.Grinding);
            Assert.That(q.Film.Max(s => Math.Abs(s.Right)), Is.LessThan(0.03), "the middle, from the first frame");
        }

        // ---- staying in

        [Test]
        public void ALateHopKeepsItIn()
        {
            var q = OnHill(14).Go(8, Hop(-0.1), x => x.Rider.Grinding && x.Rider.Rail.Time > 0.55);
            int up = q.Film.FindIndex(s => s.Lifted), on = q.Film.FindIndex(s => s.On);
            Assert.That(up, Is.GreaterThan(on), "a hop after the lock");
            for (int i = on + 1; i < q.Film.Count; i++)
                Assert.That(q.Film[i].Off.Magnitude, Is.LessThan(q.Film[i - 1].Off.Magnitude + 0.02), $"still coming in, {(i - on) * Dt:F2} s on");
        }

        /// <summary>popped just after the lock with a spin wound up, down on the same rail again</summary>
        static Ride SpinOffAndOn(double v)
        {
            bool gone = false;
            return OnHill(20, v: v).Go(8, x =>
            {
                var r = x.Rider;
                if (gone) return new Input { Steer = !r.Grinding && Math.Abs(r.Spin) < 2.9 ? 1 : 0 };
                if (r.Grinding) r.SpinCharge = 1;
                gone = r.Grinding && r.Rail.Time >= 0.05;
                return new Input { JumpHeld = !gone && x.S > -7, JumpReleased = gone, Steer = gone ? 1 : 0 };
            }, x => x.S > 14);
        }

        [Test]
        public void ALateSpinOffAndBackOnDoesNotPumpIt([Values(7, 12)] double v)
        {
            var q = SpinOffAndOn(v);
            var f = q.Film;
            int on = f.FindIndex(s => s.On), off = f.FindIndex(on, s => !s.On), again = f.FindIndex(off, s => s.On);
            Assert.That(again, Is.GreaterThan(off), "off the rail and back on it");
            double near = double.PositiveInfinity;
            for (int i = on; i <= again; i++)
            {
                near = Math.Min(near, f[i].Off.Magnitude);
                Assert.That(f[i].Off.Magnitude, Is.LessThan(near + 0.9), $"{(i - on) * Dt:F2} s after the lock");
            }
        }

        [Test]
        public void AFrameWithNoStepKeepsIt()
        {
            var q = OnHill(14).Go(8, null, x => x.Rider.Rail.Coming(x.Rider) && x.Rider.Rail.NextIn < 0.2);
            Assert.That(q.Rider.Grinding, Is.False);
            double near = q.Film[^1].Off.Magnitude;
            q.Rider.Update(0, new Input());
            Assert.That(q.Draw().Off.Magnitude, Is.LessThan(near), "still coming in");
        }

        [Test]
        public void GoingUpOneItLooksUpIt()
        {
            var q = OnHill(14, v: 11, back: true, hill: 3).Go(8, Hop0, x => x.Rider.Grinding && x.Rider.Rail.Time > 0.5);
            Assert.That((q.Rider.Grinding, q.Rider.Rail.Dir), Is.EqualTo((true, -1.0)));
            var last = q.Film[^1];
            Assert.That(last.Off.Magnitude, Is.LessThan(3.6));
            Assert.That(last.Pose.Target.Z, Is.LessThan(last.Pose.Position.Z), "south, the way he rides");
            Assert.That(last.Pose.Target.Y, Is.GreaterThan(last.Pose.Position.Y - last.Off.Y + 0.08), "at the rail's top, which climbs ahead");
            q.Go(3, null, x => !x.Rider.Grinding);
            Assert.That(q.Film[^2].Off.Magnitude, Is.GreaterThan(last.Off.Magnitude + 0.8), "and out by the end he comes to");
        }

        /// <summary>a hop onto the downhill end, which stands clear of the snow</summary>
        static Input Hop0(Ride q)
        {
            double to = (q.S - q.Jib.PlanLength) / Math.Max(1, q.Rider.Speed);
            return new Input { JumpHeld = to > 0.3 && to < 1, JumpReleased = to <= 0.3 && to > 0.2 };
        }

        [Test]
        public void StoppingOnTheRailIsFinite()
        {
            var q = OnHill(20, profile: JibProfile.Flat, hill: 3).Go(8, null, x => x.Rider.Grinding);
            q.Go(1, x => { x.Rider.Rail.Speed = Math.Min(x.Rider.Rail.Speed, 0.05); return new Input(); });
            Assert.That(q.Film.All(s => s.Scale > 0.69 && s.Scale <= 1));
        }

        // ---- nothing

        [TestCase(JumpMode.Arcade, true), TestCase(JumpMode.Real, false)]
        public void ArcadeAndTheSwitchOffAreTheHillsCamera(JumpMode jump, bool on)
        {
            var q = OnHill(30, jump: jump, on: on).Go(6, Hop(0.4));
            var plain = OnHill(30, jump: jump, on: false).Go(6, Hop(0.4));
            Assert.That(q.Film.Count(s => s.On), Is.GreaterThan(50), "well on the rail");
            for (int i = 0; i < q.Film.Count; i++)
            {
                Assert.That(GoldenHex.Of(q.Film[i].Off.X) + GoldenHex.Of(q.Film[i].Off.Y) + GoldenHex.Of(q.Film[i].Off.Z),
                    Is.EqualTo(GoldenHex.Of(plain.Film[i].Off.X) + GoldenHex.Of(plain.Film[i].Off.Y) + GoldenHex.Of(plain.Film[i].Off.Z)), $"frame {i}");
                Assert.That(q.Film[i].Scale, Is.EqualTo(1));
            }
            // and the hill's camera is where it was before there was a grind camera
            Assert.That(q.Film.Where(s => s.On).Min(s => s.Off.Magnitude), Is.GreaterThan(4.5));
        }

        [Test]
        public void PressBalanceOffHasItToo() =>
            Assert.That(Near(OnHill(14, press: PressMode.Off).Go(8, null, x => x.S > x.Jib.PlanLength).Film), Is.LessThan(4.1));

        [Test]
        public void RidingPastGivesNone()
        {
            var q = OnHill(14, off: 2.5).Go(4);
            Assert.That(q.Film.Any(s => s.On), Is.False);
            Assert.That(q.Film.All(s => s.Scale == 1));
        }

        [Test]
        public void SteeringAwayLetsItGo()
        {
            var q = OnHill(14).Go(8, null, x => x.Rider.Rail.Coming(x.Rider) && x.Rider.Rail.NextIn < 0.25);
            double near = q.Film[^1].Off.Magnitude;
            q.Rider.Vx += 4; // thrown off the line
            q.Go(1.2);
            Assert.That(q.Film.Any(s => s.On), Is.False);
            Assert.That(q.Film[^1].Off.Magnitude, Is.GreaterThan(near + 0.5));
            for (int i = q.Film.Count - 60; i < q.Film.Count; i++)
                Assert.That((q.Film[i].Off - q.Film[i - 1].Off).Magnitude, Is.LessThan(0.15), "out with no jump");
            Assert.That(q.Film[^1].Scale, Is.EqualTo(1).Within(1e-3));
        }

        [Test]
        public void ALiftOrTheReplayEndsIt([Values] bool lift)
        {
            var q = OnHill(14).Go(8, null, x => x.Rider.Rail.Coming(x.Rider) && x.Rider.Rail.NextIn < 0.2);
            Assert.That(q.Cam.TimeScale, Is.LessThan(0.95));
            var replay = new Replay();
            replay.samples.Add(new ReplaySample { t = 0, x = q.Rider.X, y = q.Rider.Y, z = q.Rider.Z, vy = 9, f = 1 });
            if (lift) q.OnLift = true; // which stops his steps
            else replay.overlay(q.Rider, replay.at(0), q.Ground);
            for (int i = 0; i < 90; i++) q.Draw();
            Assert.That(q.Cam.TimeScale, Is.EqualTo(1).Within(1e-3));
            Assert.That(q.Film[^1].Off.Magnitude, Is.GreaterThan(4.5), "the hill's camera again");
        }

        [Test]
        public void FirstPersonKeepsItsViewAndItsTime([Values(CameraMode.fp, CameraMode.helmet)] CameraMode mode)
        {
            var q = OnHill(14, mode: mode).Go(4);
            var plain = OnHill(14, mode: mode, on: false).Go(4);
            Assert.That(q.Film.Any(s => s.On));
            Assert.That(q.Film.Select(s => (s.Pose.Position, s.Pose.Euler, s.Scale)), Is.EqualTo(plain.Film.Select(s => (s.Pose.Position, s.Pose.Euler, 1.0))));
        }

        [TestCase(CameraMode.fp), TestCase(CameraMode.free)]
        public void ChangingTheCameraGivesTheTimeBack(CameraMode to)
        {
            var q = OnHill(14).Go(8, null, x => x.Rider.Grinding);
            Assert.That(q.Cam.TimeScale, Is.LessThan(0.9));
            q.Cam.Mode = to;
            for (int i = 0; i < 90; i++) q.Draw();
            Assert.That(q.Cam.TimeScale, Is.EqualTo(1));
        }

        [Test]
        public void LookBehindAndFreeLookStillWork([Values] bool behind)
        {
            var q = OnHill(20).Go(8, null, x => x.Rider.Grinding);
            q.Look = behind ? new CameraInput { glance = true } : new CameraInput { looking = true, lookDx = 8 };
            q.Go(0.6);
            Assert.That(q.Rider.Grinding);
            var pose = q.Film[^1].Pose;
            var way = (pose.Target - pose.Position).Normalized;
            if (behind) Assert.That((way.Z < -0.8, q.Film[^1].Off.Magnitude > 4.2), Is.EqualTo((true, true)), "back up the hill, from the hill's distance");
            else Assert.That(Math.Abs(way.X), Is.GreaterThan(0.5), "round to the side");
        }

        [Test]
        public void TheKnobsMoveIt()
        {
            var q = OnHill(14);
            q.Cam.GrindView = Framing.Parse("side=0,dist=4", ChaseCamera.OnRail);
            q.Go(8, null, x => x.Rider.Grinding && x.Rider.Rail.Time > 0.4);
            Assert.That(q.Film[^1].Off.X, Is.EqualTo(0).Within(0.1));
            Assert.That(-q.Film[^1].Off.Z, Is.EqualTo(4).Within(0.4));
            Assert.That(q.Cam.GrindView.Height, Is.EqualTo(ChaseCamera.OnRail.Height), "the rest is the default's");
        }

        [Test]
        public void TheSlowingDoesNotDrawTheLensIn()
        {
            double Nearest(string knob)
            {
                var q = OnHill(30);
                q.Rider.GrindKnobs = GrindTune.Parse(knob, JumpMode.Real);
                return q.Go(8, null, x => x.S > 12).Film.Min(s => -s.Off.Z);
            }
            double slowed = Nearest("slow=0.6"), plain = Nearest("slow=0");
            TestContext.Out.WriteLine($"nearest: {slowed:F2} m behind him slowed, {plain:F2} not");
            Assert.That(slowed, Is.EqualTo(plain).Within(0.12));
        }

        // ---- the packs' own

        [TestCase("vail")]
        [TestCase("breckenridge")]
        public void OnEveryRailAndBoxInTheParks(string slug)
        {
            var pack = PackReader.Load(Repo.PackDir(slug));
            if (pack.Features.Parks == null) Assert.Ignore($"the {slug} pack has no parks in it");
            var session = new RideSession(new PackStream(pack, new ConcurrentQueue<string>().Enqueue));
            PackParks.LoadGround(pack.Fine, pack.Features.Parks, pack.Moguls);
            var parks = PackParks.Lay(pack.Features, session.Ground);
            foreach (var j in parks.Jibs) session.Surround(j.X, j.Y);
            session.Ground.edits = parks.Ridden();
            int ridden = 0;
            List<bool> middle = new List<bool>(), sides = new List<bool>(); // the frames that see the rail within 6 m
            Assert.Multiple(() =>
            {
                foreach (var j in parks.Jibs)
                    foreach (double v in new[] { 7.0, 10, 13 })
                        foreach (var mode in Chases)
                        foreach (int side in new[] { -1, 0, 1 })
                        {
                            var q = new Ride(session.Ground, j, parks.Jibs, v, from: 8, mode: mode);
                            var hop = Hop(0.1);
                            var slide = Slide(side);
                            q.Go(8, x => side != 0 && x.Rider.Grinding ? slide(x) : hop(x), x => x.S > x.Jib.PlanLength || x.Rider.Crashed > 0);
                            string what = $"{mode}, {(side < 0 ? "left" : side > 0 ? "right" : "middle")}, {j.Type} {j.Profile} {j.Length} m on {j.HillDeg:F0} deg at {v} m/s";
                            if (!q.Film.Any(s => s.On)) continue;
                            ridden++;
                            InFrame(q, what);
                            // with rail enough left to look at, and time for the camera to come round to the side
                            int on = q.Film.FindIndex(s => s.On);
                            (side == 0 ? middle : sides).AddRange(q.Film.Skip(on + (side == 0 ? 6 : 35))
                                .Where(s => s.On && s.Room > 6 && s.Left > 0.5).Select(s => s.RailFrom < 6));
                            if (mode == CameraMode.chase)
                                TestContext.Out.WriteLine($"{what}: {q.Film.Count(s => s.On) * Dt:F2} s on, nearest {Near(q.Film):F1} m, meter {q.Film.Where(s => s.On).Max(s => s.MeterUp):F2} up, "
                                    + $"board {q.Film.Where(s => s.On).Max(s => s.BoardDown):F2} down, time {q.Film.Min(s => s.Scale):F2}, jerk {Jerk(q.Film, 20):F1}");
                        }
            });
            double Share(List<bool> seen) => seen.Count(x => x) / (double)seen.Count;
            TestContext.Out.WriteLine($"the rail within 6 m ahead is past his body in {Share(middle):P0} of {middle.Count} frames from the middle, {Share(sides):P0} of {sides.Count} from a side");
            Assert.That(Share(middle), Is.GreaterThan(0.75), "the rest are the way in on a short rail");
            Assert.That(Share(sides), Is.EqualTo(1));
            Assert.That(ridden, Is.GreaterThan(parks.Jibs.Count * 24), "most of them were ridden");
        }
    }
}
