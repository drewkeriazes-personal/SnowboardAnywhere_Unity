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
            public double Scale, Left, MeterUp, BoardDown, Across;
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
                var g = r.Rail;
                var shot = new Shot
                {
                    Pose = pose, Off = pose.Position - him, Scale = Cam.TimeScale, On = r.Grinding, Lifted = g.Lifted, Air = !r.OnGround,
                    Left = r.Grinding ? (g.Dir > 0 ? Jib.PlanLength - g.S : g.S) / Math.Max(1, g.Speed) : double.NaN,
                    MeterUp = my / (pose.Fov / 2), BoardDown = -by / (pose.Fov / 2), Across = Math.Max(Math.Abs(mx), Math.Abs(bx)),
                };
                Assert.That(double.IsFinite(pose.Position.SqrMagnitude + pose.Target.SqrMagnitude + pose.Fov + shot.Scale), "a real view");
                Film.Add(shot);
                return shot;
            }

            /// <summary>frames under `input` (held, his steer on the rail added), at the time scale the last one asked for</summary>
            public Ride Go(double seconds, Func<Ride, Input> input = null, Func<Ride, bool> until = null)
            {
                for (double t = 0; t < seconds; t += Dt)
                {
                    var i = input?.Invoke(this) ?? new Input();
                    if (Rider.Grinding && i.Steer == 0) i.Steer = Math.Clamp(-6 * Rider.Rail.Balance, -1, 1);
                    Rider.Update(Dt * Cam.TimeScale, i);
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
            double plain = Jerk(OnHill(length, on: false).Go(8, hop ? Hop(0.1) : null, x => x.S > x.Jib.PlanLength + 4).Film, 30);
            int on = f.FindIndex(s => s.On), end = f.FindLastIndex(s => s.On);
            double far = f[60].Off.Magnitude, near = Near(f), slow = f.Min(s => s.Scale);
            TestContext.Out.WriteLine($"{length} m {(hop ? "hopped" : "ridden")}: {far:F1} m off, {f[on].Off.Magnitude:F1} at the lock, {near:F1} nearest, "
                + $"{f[end].Off.Magnitude:F1} at the end; time {f[on].Scale:F2} at the lock, {slow:F2} least, {f[end].Scale:F3} at the end; "
                + $"{(end - on) * Dt:F2} s on; jerk {Jerk(f, 30):F2} m/s, {plain:F2} without it");
            Assert.That(f[on].Off.Magnitude, Is.LessThan(far - 0.5 * (far - near)), "most of the way in as he locks");
            Assert.That(f[on - 1].Scale, Is.LessThan(0.85), "time has eased on the way in");
            Assert.That(slow, Is.InRange(0.79, 0.83), "to about 80%, on a short rail too");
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
            Assert.That(whole, Is.LessThan(3.3));
            Assert.That(six, Is.InRange(whole + 0.6, none - 1));
        }

        [Test]
        public void HeStaysInFrameOnEveryFraming([ValueSource(nameof(Chases))] CameraMode mode, [Values(6, 14)] double length, [Values] bool hop,
            [Values(JibProfile.Down, JibProfile.Flat, JibProfile.Rainbow, JibProfile.Kinked)] JibProfile profile)
        {
            var q = OnHill(length, mode: mode, profile: profile).Go(8, hop ? Hop(0.1) : null, x => x.S > x.Jib.PlanLength);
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

        // ---- every way off

        [TestCase("pop"), TestCase("tip"), TestCase("fall"), TestCase("moved")]
        public void EveryWayOffEasesOut(string how)
        {
            Ride To(bool on)
            {
                var q = OnHill(20, on: on).Go(8, null, x => x.Rider.Grinding && x.Rider.Rail.Time > 0.6);
                q.Film.RemoveRange(0, q.Film.Count - 3); // what the way off starts from
                if (how == "fall") q.Rider.Crash(1.3);
                if (how == "moved") q.Rider.DropGrind();
                int n = 0;
                return q.Go(1.5, x => how == "pop" ? new Input { JumpHeld = n++ < 12, JumpReleased = n == 13 }
                    : new Input { Steer = how == "tip" && x.Rider.Grinding ? 1 : 0 });
            }
            var with = To(true);
            Assert.That(with.Film[2].Off.Magnitude, Is.LessThan(3.4), "in close");
            int off = with.Film.FindLastIndex(s => s.On) + 1;
            Assert.That(off, Is.InRange(2, 60), "off the rail well before its end");
            double jerk = Jerk(with.Film, 2), plain = Jerk(To(false).Film, 2);
            TestContext.Out.WriteLine($"{how}: off after {off * Dt:F2} s, jerk {jerk:F2} m/s, {plain:F2} without the grind camera");
            Assert.That(jerk, Is.LessThan(plain + 2), "no jump: he is what moves");
            Assert.That(with.Film[^1].Off.Magnitude, Is.GreaterThan(4.5), "back out");
            Assert.That(with.Cam.TimeScale, Is.EqualTo(1).Within(1e-3));
        }

        [Test]
        public void ARestartStartsClean()
        {
            var q = OnHill(20).Go(8, null, x => x.Rider.Grinding);
            Assert.That(q.Cam.TimeScale, Is.LessThan(0.9));
            var fresh = OnHill(20);
            foreach (var x in new[] { q, fresh })
            {
                x.Film.Clear();
                x.Rider.Reset(0, 0, 0);
                x.Cam.Snap(68);
                x.Go(0.5);
            }
            Assert.That(q.Film.Select(s => s.Pose.Position), Is.EqualTo(fresh.Film.Select(s => s.Pose.Position)), "nothing left of the grind");
            Assert.That(q.Film.All(s => s.Scale == 1));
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

        [Test]
        public void ALateSpinOffAndBackOnDoesNotPumpIt([Values(7, 12)] double v)
        {
            bool gone = false;
            var q = OnHill(20, v: v).Go(8, x =>
            {
                var r = x.Rider;
                if (gone) return new Input { Steer = !r.Grinding && Math.Abs(r.Spin) < 2.9 ? 1 : 0 };
                if (r.Grinding) r.SpinCharge = 1;
                gone = r.Grinding && r.Rail.Time >= 0.05;
                return new Input { JumpHeld = !gone && x.S > -7, JumpReleased = gone, Steer = gone ? 1 : 0 };
            }, x => x.S > 14);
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
            Assert.That(last.Off.Magnitude, Is.LessThan(3.2));
            Assert.That(last.Pose.Target.Z, Is.LessThan(last.Pose.Position.Z), "south, the way he rides");
            Assert.That(last.Pose.Target.Y, Is.GreaterThan(last.Pose.Position.Y - last.Off.Y + 0.55), "at the rail's top, which climbs ahead");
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
            Assert.That(q.Film.All(s => s.Scale > 0.79 && s.Scale <= 1));
        }

        // ---- nothing

        [TestCase(JumpMode.Arcade, true), TestCase(JumpMode.Real, false)]
        public void ArcadeAndTheSwitchOffAreTheHillsCamera(JumpMode jump, bool on)
        {
            var q = OnHill(30, jump: jump, on: on).Go(6, Hop(0.1));
            var plain = OnHill(30, jump: jump, on: false).Go(6, Hop(0.1));
            Assert.That(q.Film.Any(s => s.On), "on the rail");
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
            Assert.That(Near(OnHill(14, press: PressMode.Off).Go(8, null, x => x.S > x.Jib.PlanLength).Film), Is.LessThan(3.3));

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
        public void TheSlowKnobSetsHowMuch([Values(0, 0.4)] double slow)
        {
            var q = OnHill(14);
            q.Rider.GrindKnobs = GrindTune.Parse($"slow={slow.ToString(System.Globalization.CultureInfo.InvariantCulture)}", JumpMode.Real);
            q.Go(8, null, x => x.S > 5);
            Assert.That(q.Film.Min(s => s.Scale), Is.EqualTo(1 - slow).Within(0.03));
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
            Assert.Multiple(() =>
            {
                foreach (var j in parks.Jibs)
                    foreach (double v in new[] { 7.0, 10, 13 })
                        foreach (var mode in Chases)
                        {
                            var q = new Ride(session.Ground, j, parks.Jibs, v, from: 8, mode: mode).Go(8, Hop(0.1), x => x.S > x.Jib.PlanLength || x.Rider.Crashed > 0);
                            string what = $"{mode}, {j.Type} {j.Profile} {j.Length} m on {j.HillDeg:F0} deg at {v} m/s";
                            if (!q.Film.Any(s => s.On)) continue;
                            ridden++;
                            InFrame(q, what);
                            if (mode == CameraMode.chase)
                                TestContext.Out.WriteLine($"{what}: {q.Film.Count(s => s.On) * Dt:F2} s on, nearest {Near(q.Film):F1} m, meter {q.Film.Where(s => s.On).Max(s => s.MeterUp):F2} up, "
                                    + $"board {q.Film.Where(s => s.On).Max(s => s.BoardDown):F2} down, time {q.Film.Min(s => s.Scale):F2}, jerk {Jerk(q.Film, 20):F1}");
                        }
            });
            Assert.That(ridden, Is.GreaterThan(parks.Jibs.Count * 8), "most of them were ridden");
        }
    }
}
