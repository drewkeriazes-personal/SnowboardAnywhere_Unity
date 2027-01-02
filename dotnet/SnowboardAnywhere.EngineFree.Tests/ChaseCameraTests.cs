using System;
using NUnit.Framework;
using SnowboardAnywhere.Game.Cameras;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.EngineFree.Tests
{
    /// <summary><see cref="ChaseCamera"/>'s edges that the golden ride does not pin by name</summary>
    public sealed class ChaseCameraTests
    {
        const float Dt = 1 / 60f;

        /// <summary>a rider riding TS's 15 degree plane (or another pitch, among trees); the ground can go missing or throw</summary>
        sealed class Plane : ICameraSubject
        {
            public readonly PlaneGround Ground;
            public bool NoGround, Throws;
            /// <summary>the posed head in Unity space, or none</summary>
            public Float3? EyeAt;

            public Plane(double degrees = 15, ICollider trees = null)
            {
                Ground = new PlaneGround(degrees);
                Rider = new Rider(Ground, trees);
                Rider.Reset(0, 0, 0);
            }

            public Rider Rider { get; }
            public bool Tuck => false;
            public bool OnLift { get; set; }
            public bool LiftAirborne => false;

            public bool Eye(out Float3 eye)
            {
                eye = EyeAt ?? default;
                return EyeAt.HasValue;
            }

            public double GroundHeight(double x, double y) =>
                Throws ? throw new InvalidOperationException("ground") : NoGround ? double.NaN : Ground.groundHeight(x, y);

            public double BumpAt(double x, double y) => 0;

            public bool Absorb(double x, double y, out double z, out double vz, out double weight)
            {
                z = vz = weight = 0;
                return false;
            }

            public Func<float, Float3, Float3> Turned = EngineFree.Tests.TurnAboutUp.Of;
            public Float3 TurnAboutUp(float degrees, Float3 v) => Turned(degrees, v);
        }

        static ChaseCamera Riding(Plane p, int frames, out CameraPose pose, float fov = 70)
        {
            var cam = new ChaseCamera(p, () => 0.5f);
            cam.Snap(fov);
            pose = default;
            var input = new Sim.Input();
            for (int i = 0; i < frames; i++)
            {
                p.Rider.Update(Dt, input);
                pose = cam.Update(Dt, default, fov);
                fov = pose.Fov;
            }
            return cam;
        }

        [Test]
        public void TheFovEasesFromWhatTheCameraHasNow()
        {
            var p = new Plane();
            var cam = Riding(p, 120, out var settled);
            Assert.AreEqual(68, settled.Fov, 0.5, "settled on the base fov");
            // something else (the trackside camera, the monster) set the camera's fov to 15 between frames
            p.Rider.Update(Dt, new Sim.Input());
            var next = cam.Update(Dt, default, 15);
            Assert.AreEqual(15 + (68 - 15) * Math.Min(1, Dt * 4), next.Fov, 1e-4, "eases from 15, not from its last pose");
        }

        /// <summary>first person has a lens of its own; the camera on the helmet is still 40 degrees past the chase view</summary>
        [Test]
        public void FirstPersonsFovIsItsOwn()
        {
            float Settled(CameraMode mode, float baseFov, float fpFov, bool speedFov = false)
            {
                var p = new Plane();
                var cam = new ChaseCamera(p, () => 0.5f) { Mode = mode, BaseFov = baseFov, FpFov = fpFov, SpeedFov = speedFov };
                cam.Snap(70);
                CameraPose pose = default;
                for (int i = 0; i < 300; i++)
                {
                    p.Rider.Update(Dt, new Sim.Input());
                    pose = cam.Update(Dt, default, i == 0 ? 70 : pose.Fov);
                }
                return pose.Fov;
            }
            Assert.AreEqual(83, Settled(CameraMode.fp, 68, 83), 0.5);
            Assert.AreEqual(83, Settled(CameraMode.fp, 95, 83), 0.5, "the chase setting leaves it alone");
            Assert.AreEqual(95, Settled(CameraMode.fp, 68, 95), 0.5, "its own moves it, and the boost and zoom in it");
            Assert.Greater(Settled(CameraMode.fp, 68, 83, speedFov: true), 86, "and speed still widens it");
            Assert.AreEqual(108, Settled(CameraMode.helmet, 68, 83), 0.5);
            Assert.AreEqual(108, Settled(CameraMode.helmet, 68, 95), 0.5, "the helmet cam keeps TS's");
        }

        [Test]
        public void ARiderPosedForTheFrameIsPutBackEvenWhenTheFrameThrows()
        {
            var p = new Plane();
            Riding(p, 30, out _);
            var cam = new ChaseCamera(p, () => 0.5f);
            p.Rider.Update(Dt * 0.5, new Sim.Input()); // half a step: the render pose differs from the sim's
            double x = p.Rider.X, y = p.Rider.Y, z = p.Rider.Z, h = p.Rider.Heading;
            p.Throws = true;
            Assert.Throws<InvalidOperationException>(() => cam.Update(Dt, default, 70));
            Assert.AreEqual((x, y, z, h), (p.Rider.X, p.Rider.Y, p.Rider.Z, p.Rider.Heading), "back at the sim pose");
        }

        /// <summary>
        /// a camera in <paramref name="mode"/> after 5 s riding the plane: metres to the rider's middle, degrees the view
        /// looks down, and degrees off the view's axis to the rider's middle
        /// </summary>
        static (float dist, float down, float offAxis) Framed(CameraMode mode, Framing? close = null)
        {
            const float fov = 68;
            var p = new Plane();
            var cam = new ChaseCamera(p, () => 0.5f) { Mode = mode };
            if (close.HasValue) cam.CloseView = close.Value;
            cam.Snap(fov);
            CameraPose pose = default;
            var input = new Sim.Input();
            for (int i = 0; i < 300; i++)
            {
                p.Rider.Update(Dt, input);
                pose = cam.Update(Dt, default, fov);
            }
            Assert.Greater(p.Rider.Speed, 8, "up to speed");
            var view = (pose.Target - pose.Position).Normalized;
            var toRider = WorldFrame.Point(p.Rider.X, p.Rider.Y, p.Rider.Z + 0.9) - pose.Position;
            var dir = toRider.Normalized;
            double off = Math.Acos(Math.Min(1, (double)view.X * dir.X + (double)view.Y * dir.Y + (double)view.Z * dir.Z));
            return (toRider.Magnitude, (float)(Math.Asin(-view.Y) * 180 / Math.PI), (float)(off * 180 / Math.PI));
        }

        [Test]
        public void TheCloseCameraSitsNearAndLooksDownAndForwardALittleSteeperThanFar()
        {
            var close = Framed(CameraMode.close);
            var chase = Framed(CameraMode.chase);
            var far = Framed(CameraMode.far);
            Assert.Less(close.dist, chase.dist * 0.8f, "nearer the rider than chase, so the rider is bigger in frame");
            Assert.Greater(close.down, 12, "looks down over the rider");
            Assert.Greater(close.down, far.down, "a little steeper than far");
            // Drew's 25 degrees, measured here before Sight; on this 15 degree slope Sight lifts it about 5 more
            Assert.AreEqual(25, Framed(CameraMode.close, Framing.Parse("sight=0", ChaseCamera.Close)).down, 2, "about 25 degrees down");
            Assert.AreEqual(30, close.down, 2, "swung up over the rider on the slope");
            Assert.Less(close.offAxis, 34 * 0.6f, "the rider well inside the frame");
        }

        /// <summary>
        /// The close camera after 4 s straight down a 35 degree plane: how far over the rider's head top (1.8 m over the board,
        /// straight up) the line from the lens to the snow 10 m ahead passes, and the lens's distance from the board
        /// </summary>
        static (float overHead, float dist, float offAxis) SteepClose(Framing close, double degrees = 35)
        {
            var p = new Plane(degrees);
            var cam = new ChaseCamera(p, () => 0.5f) { Mode = CameraMode.close, CloseView = close };
            cam.Snap(68);
            CameraPose pose = default;
            for (int i = 0; i < 240; i++)
            {
                p.Rider.Update(Dt, new Sim.Input());
                pose = cam.Update(Dt, default, 68);
            }
            var r = p.Rider;
            var board = WorldFrame.Point(r.X, r.Y, r.Z);
            double vl = Math.Sqrt(r.Vx * r.Vx + r.Vy * r.Vy);
            double ax = r.X + r.Vx / vl * 10, ay = r.Y + r.Vy / vl * 10;
            var snow = WorldFrame.Point(ax, ay, p.Ground.groundHeight(ax, ay));
            // the lens-to-snow line where it passes the rider, in the vertical plane of travel
            var lens = pose.Position;
            float toBoard = Flat(board - lens), toSnow = Flat(snow - lens);
            float atRider = lens.Y + (snow.Y - lens.Y) * toBoard / toSnow;
            var view = (pose.Target - lens).Normalized;
            var dir = (WorldFrame.Point(r.X, r.Y, r.Z + 0.9) - lens).Normalized;
            double off = Math.Acos(Math.Min(1, (double)view.X * dir.X + (double)view.Y * dir.Y + (double)view.Z * dir.Z));
            return (atRider - (board.Y + 1.8f), (board - lens).Magnitude, (float)(off * 180 / Math.PI));
        }

        static float Flat(Float3 v) => (float)Math.Sqrt((double)v.X * v.X + (double)v.Z * v.Z);

        [Test]
        public void OnTheSteepTheCloseCameraKeepsTheRunAheadOverTheRidersHead()
        {
            var steep = SteepClose(ChaseCamera.Close);
            Assert.Greater(steep.overHead, 0.3f, "the snow 10 m ahead shows over the rider's head");
            var c = ChaseCamera.Close;
            float flat = (float)Math.Sqrt(c.Dist * c.Dist + c.Height * c.Height);
            Assert.AreEqual(flat, steep.dist, flat * 0.15f, "swung up over the rider, about as near as on the flat");
            Assert.Less(steep.offAxis, 34 * 0.8f, "the rider still in frame");
        }

        /// <summary>the close camera at speed down a plane, then look behind held 1.2 s: the run above, over the rider</summary>
        [TestCase(15, "")]
        [TestCase(20, "")]
        [TestCase(25, "")]
        [TestCase(20, "height=6")]
        public void LookingBehindTheCloseCameraSeesTheRunAbove(double degrees, string knobs)
        {
            var p = new Plane(degrees);
            var cam = new ChaseCamera(p, () => 0.5f)
                { Mode = CameraMode.close, CloseView = Framing.Parse(knobs, ChaseCamera.Close) };
            cam.Snap(68);
            CameraPose pose = default;
            for (int i = 0; i < 312; i++)
            {
                p.Rider.Update(Dt, new Sim.Input());
                pose = cam.Update(Dt, new CameraInput { glance = i >= 240 }, 68);
            }
            var r = p.Rider;
            var lens = pose.Position;
            var view = (pose.Target - lens).Normalized;
            Assert.Less(view.X * r.Vx + view.Z * r.Vy, 0, "looks back up the hill");
            // on a plane: how high the lens is over the snow, and how fast the centre of the view closes on it
            var (x, y, z) = WorldFrame.ToPack(lens);
            double fall = Math.Tan(degrees * Math.PI / 180), closing = fall * Flat(view) - view.Y;
            double reach = closing <= 0 ? double.PositiveInfinity : (z - p.Ground.groundHeight(x, y)) / closing * Flat(view);
            var toRider = WorldFrame.Point(r.X, r.Y, r.Z + 1) - lens;
            Assert.Greater(reach - Flat(toRider), 15, "the centre of the view on the run over 15 m above the rider");
            double below = Math.Asin(view.Y) - Math.Asin(toRider.Normalized.Y);
            Assert.That(Math.Tan(below) / Math.Tan(34 * Math.PI / 180), Is.InRange(0.05, 0.9), "the rider low in the frame");
        }

        [Test]
        public void LettingGoOfLookBehindPutsTheCloseCameraBack()
        {
            var p = new Plane(20);
            var glanced = new ChaseCamera(p, () => 0.5f) { Mode = CameraMode.close };
            var ahead = new ChaseCamera(p, () => 0.5f) { Mode = CameraMode.close };
            glanced.Snap(68);
            ahead.Snap(68);
            CameraPose a = default, b = default;
            for (int i = 0; i < 552; i++)
            {
                p.Rider.Update(Dt, new Sim.Input());
                a = glanced.Update(Dt, new CameraInput { glance = i >= 240 && i < 312 }, 68);
                b = ahead.Update(Dt, default, 68);
                if (i == 311) Assert.Greater((a.Position - b.Position).Magnitude, 4, "swung round while held");
            }
            Assert.Less((a.Position - b.Position).Magnitude, 0.02f, "back in its riding place 4 s after");
            Assert.Less((a.Target - b.Target).Magnitude, 0.02f, "looking where it did");
        }

        /// <summary>trunks beside the fall line, one every 5 m on alternate sides, each crossing the camera's padded line</summary>
        static Collider Glade()
        {
            var c = new Collider();
            for (int i = 0; i < 16; i++) c.add(i % 2 == 0 ? 1.2 : -1.2, 20 + i * 5, 0.3, -1e4, 1e4);
            return c;
        }

        /// <summary>
        /// <paramref name="mode"/> 15 s straight down the 15 degree plane through <paramref name="trees"/>: the metres the lens
        /// moved back out from the head in the glade (each pull-in let out again is that much), the frames a trunk stood within
        /// 0.9 m of its line to the head there, and the lens's distance from the head at the end, 4 s past the last trunk
        /// </summary>
        static (float outward, int hidden, int frames, float end) ThroughTheGlade(CameraMode mode, Collider trees)
        {
            var p = new Plane(15, trees);
            var c = Glade();
            var cam = new ChaseCamera(p, () => 0.5f) { Mode = mode };
            cam.Snap(68);
            float outward = 0, last = float.NaN;
            int hidden = 0, frames = 0;
            for (int i = 0; i < 900; i++)
            {
                p.Rider.Update(Dt, new Sim.Input());
                var pose = cam.Update(Dt, default, 68);
                var r = p.Rider;
                var head = WorldFrame.Point(r.X, r.Y, r.Z + 1.2);
                float d = (pose.Position - head).Magnitude;
                last = r.Y < 40 ? float.NaN : last;
                if (i == 899) return (outward, hidden, frames, d);
                if (r.Y < 40 || r.Y > 95) continue;
                frames++;
                if (!float.IsNaN(last) && d > last) outward += d - last;
                last = d;
                var (lx, ly, lz) = WorldFrame.ToPack(pose.Position);
                if (c.segmentHit(r.X, r.Y, r.Z + 1.2, lx, ly, lz, 0.9) < 1) hidden++;
            }
            throw new InvalidOperationException("unreachable");
        }

        [TestCase(CameraMode.close)]
        [TestCase(CameraMode.chase)]
        public void ThroughAGladeTheCameraHoldsInRatherThanPumpingInAndOut(CameraMode mode)
        {
            var g = ThroughTheGlade(mode, Glade());
            var open = ThroughTheGlade(mode, null);
            TestContext.WriteLine($"{mode}: out {g.outward:F2} m (open {open.outward:F2}), hidden {g.hidden} of {g.frames} frames");
            Assert.Greater(g.frames, 200, "rode the glade");
            Assert.Less(g.outward, open.outward + 1, "let back out once or twice, not after every trunk");
            // with no pull-in a trunk is that near on a third to a half of the frames
            Assert.Less(g.hidden, g.frames / 5, "and kept the lens 0.9 m clear of the trunks");
            Assert.AreEqual(open.end, g.end, 0.05f, "back out to its framing once past the glade");
        }

        [Test]
        public void TheCloseKnobsMoveTheCloseCamera()
        {
            var lifted = Framed(CameraMode.close, Framing.Parse("height=4,ahead=1", ChaseCamera.Close));
            Assert.Greater(lifted.down, Framed(CameraMode.close).down + 5, "higher and aimed nearer looks further down");
        }

        [Test]
        public void FramingParseLaysTheKnobsOverTheFraming()
        {
            var c = ChaseCamera.Close;
            var f = Framing.Parse(" dist=4 , Up=0.2,ahead=1e0", c);
            Assert.AreEqual((4f, 0.2f, 1f), (f.Dist, f.LookUp, f.LookAhead));
            Assert.AreEqual((c.Height, c.Clear, c.TuckDrop, c.Lead), (f.Height, f.Clear, f.TuckDrop, f.Lead), "the rest kept");
            Assert.AreEqual(c, Framing.Parse(null, c));
            Assert.AreEqual(c, Framing.Parse("  ", c));
            var clamped = Framing.Parse("dist=0,height=-2,clear=99", c);
            Assert.AreEqual((Framing.MinDist, 0f, Framing.MaxKnob), (clamped.Dist, clamped.Height, clamped.Clear), "clamped");
        }

        [TestCase("tilt=3")]
        [TestCase("dist")]
        [TestCase("dist=far")]
        [TestCase("dist=1=2")]
        [TestCase("height=NaN")]
        [TestCase("height=Infinity")]
        public void FramingParseRefusesWhatIsNotAKnob(string text)
        {
            Assert.Throws<FormatException>(() => Framing.Parse(text, ChaseCamera.Close));
        }

        [TestCase(CameraMode.chase)]
        [TestCase(CameraMode.cine)]
        [TestCase(CameraMode.fp)]
        [TestCase(CameraMode.free)]
        public void NoGroundUnderThePackNeverPutsANaNInThePose(CameraMode mode)
        {
            var p = new Plane();
            var cam = Riding(p, 60, out _);
            cam.Mode = mode;
            p.NoGround = true;
            var input = new Sim.Input();
            CameraPose pose = default;
            for (int i = 0; i < 60; i++)
            {
                p.Rider.Update(Dt, input);
                pose = cam.Update(Dt, default, 70);
            }
            foreach (float v in new[] { pose.Position.X, pose.Position.Y, pose.Position.Z, pose.Target.X, pose.Target.Y, pose.Fov })
                Assert.False(float.IsNaN(v), $"{mode}: {pose.Position} {pose.Target}");
        }

        [Test]
        public void CyclingOntoFreeFlyStartsItAtTheCameraAndKeepsHome()
        {
            var cam = new ChaseCamera(new Plane(), () => 0.5f) { Mode = CameraMode.helmet, Home = CameraMode.helmet };
            var at = new Float3(1, 2, 3);
            cam.Keys(new CameraInput { cycle = true }, at, new Float3(0, 0, 1));
            Assert.AreEqual(CameraMode.free, cam.Mode);
            Assert.AreEqual(CameraMode.helmet, cam.Home, "free fly is never home");
            var pose = cam.Update(Dt, default, 70);
            Assert.AreEqual(at, pose.Position, "starts where the camera was");
            Assert.AreEqual(new Float3(1, 2, 4), pose.Target, "looking along the camera's forward");
            cam.Keys(new CameraInput { cycle = true, fly = true }, at, new Float3(0, 0, 1));
            Assert.AreEqual(CameraMode.chase, cam.Home, "C cycled off free fly onto chase, which becomes home");
            Assert.AreEqual(CameraMode.free, cam.Mode, "then ` on the same frame flew again");
        }

        [Test]
        public void TheKickDrawsThreeRandomValuesAFrameUntilItDiesAway()
        {
            int drawn = 0;
            var p = new Plane();
            var cam = new ChaseCamera(p, () => { drawn++; return 0.5f; }) { Kick = 1 };
            cam.Snap(70);
            cam.Update(Dt, default, 70);
            Assert.AreEqual(3, drawn, "x, y, z");
            for (int i = 0; i < 120; i++) cam.Update(Dt, default, 70);
            int settled = drawn;
            cam.Update(Dt, default, 70);
            Assert.AreEqual(settled, drawn, "none once the kick is under 0.001");
        }

        [Test]
        public void UnityMathKeepsMathfsNaNRules()
        {
            Assert.AreEqual(1f, UnityMath.Min(float.NaN, 1), "Mathf.Min(NaN, 1)");
            Assert.IsNaN(UnityMath.Min(1, float.NaN));
            Assert.AreEqual(1f, UnityMath.Max(float.NaN, 1));
            Assert.IsNaN(UnityMath.Clamp(float.NaN, 0, 1), "NaN passes Mathf.Clamp");
            Assert.AreEqual(0.0174532924f, UnityMath.Deg2Rad);
        }

        [Test]
        public void TheFreeLookOrbitTurnsThroughTheHost()
        {
            var p = new Plane();
            var cam = Riding(p, 120, out _);
            int asked = 0;
            p.Turned = (deg, v) => { asked++; return EngineFree.Tests.TurnAboutUp.Of(deg, v); };
            for (int i = 0; i < 30; i++)
            {
                p.Rider.Update(Dt, new Sim.Input());
                cam.Update(Dt, new CameraInput { looking = true, lookDx = 20 }, 68);
            }
            Assert.AreEqual(30, asked, "one turn a frame, from the host");
        }

        /// <summary>
        /// Two first person cameras on one rider in the air, one seeing the flip and one with it held at 0, so their poses
        /// differ only by what the flip does. The sim is not stepped: the frames set the rider's air state as the sim does.
        /// </summary>
        sealed class FlipPair
        {
            readonly Plane _p;
            readonly ChaseCamera _flipped, _level;
            public CameraPose Flipped, Level;

            public FlipPair(Plane p, CameraMode mode = CameraMode.fp, bool glance = false)
            {
                _p = p;
                Riding(p, 120, out _);
                _flipped = new ChaseCamera(p, () => 0.5f) { Mode = mode, Glance = glance };
                _level = new ChaseCamera(p, () => 0.5f) { Mode = mode, Glance = glance };
            }

            /// <summary>one frame with the rider at <paramref name="flip"/>, airborne unless <paramref name="onGround"/></summary>
            public void Frame(double flip, bool onGround = false)
            {
                var r = _p.Rider;
                r.OnGround = onGround;
                r.Flip = 0;
                Level = _level.Update(Dt, default, 70);
                r.Flip = flip;
                Flipped = _flipped.Update(Dt, default, 70);
            }

            /// <summary>how far the flip pitches the flipped view down past the level one (radians)</summary>
            public double Pitch => (Flipped.Euler.X - Level.Euler.X) * Math.PI / 180;
        }

        [TestCase(0.5)]
        [TestCase(Math.PI)]
        [TestCase(-2.0)]
        public void InTheAirTheViewTurnsOverWithTheFlip(double flip)
        {
            var pair = new FlipPair(new Plane());
            pair.Frame(flip);
            Assert.AreEqual(flip, pair.Pitch, 1e-4, "a front flip (+) pitches the view down by the flip, past the look clamp");
            Assert.AreEqual(pair.Level.Euler.Y, pair.Flipped.Euler.Y, "the yaw is the spin's, as before");
        }

        [Test]
        public void LookingBehindAFrontFlipPitchesTheViewUp()
        {
            var pair = new FlipPair(new Plane(), glance: true);
            for (int i = 0; i < 60; i++) pair.Frame(0);
            pair.Frame(0.5);
            Assert.AreEqual(0.5 * Math.Cos(Math.PI * 0.95), pair.Pitch, 0.01);
        }

        [TestCase(Math.PI * 2 + 0.3, 0.3)]
        [TestCase(-Math.PI * 2 - 0.3, -0.3)]
        public void ALandedFlipSettlesFromTheNearestWholeTurn(double landedAt, double left)
        {
            var pair = new FlipPair(new Plane());
            for (int i = 1; i <= 60; i++) pair.Frame(landedAt * i / 60);
            double before = pair.Pitch;
            for (int i = 0; i < 60; i++)
            {
                pair.Frame(0, onGround: true);
                double now = pair.Pitch;
                if (i == 0) Assert.AreEqual(left * Math.Exp(-Dt * 6), now, 1e-3, "the landing frame keeps what was left over");
                else Assert.Less(Math.Abs(now - before), 5 * Math.PI / 180, $"frame {i} after touchdown jolts");
                before = now;
            }
            Assert.Less(Math.Abs(before), 0.5 * Math.PI / 180, "upright within a second");
        }

        [Test]
        public void ASlamFromHalfATurnRightsTheViewWithoutOvershooting()
        {
            var pair = new FlipPair(new Plane());
            for (int i = 1; i <= 30; i++) pair.Frame(Math.PI * i / 30);
            pair.Frame(0, onGround: true);
            double before = pair.Pitch;
            Assert.Greater(Math.Abs(before), 2.5, "still most of half a turn on the slam's frame");
            for (int i = 0; i < 59; i++)
            {
                pair.Frame(0, onGround: true);
                double now = pair.Pitch;
                Assert.Less(Math.Abs(now), Math.Abs(before), $"frame {i}: easing toward upright");
                Assert.GreaterOrEqual(now * before, 0, $"frame {i}: never past upright");
                before = now;
            }
            Assert.Less(Math.Abs(before), 0.5 * Math.PI / 180, "upright within a second");
        }

        [Test]
        public void OnFootAStaleFlipDoesNotTurnTheViewOver()
        {
            var p = new Plane();
            var pair = new FlipPair(p);
            p.Rider.IsOnFoot = true;
            pair.Frame(2);
            Assert.AreEqual(0, pair.Pitch, 1e-6, "Reset leaves Flip set, and a hop is airborne");
        }

        [Test]
        public void OnALiftTheViewDoesNotFlip()
        {
            var p = new Plane();
            var pair = new FlipPair(p);
            p.OnLift = true;
            pair.Frame(2);
            Assert.AreEqual(0, pair.Pitch, 1e-6);
        }

        [Test]
        public void UpsideDownTheHelmetCamIsStillOnTopOfTheHelmet()
        {
            var p = new Plane();
            var pair = new FlipPair(p, CameraMode.helmet);
            var r = p.Rider;
            var eye = WorldFrame.Point(r.X, r.Y, r.Z + 6);
            p.EyeAt = eye;
            pair.Frame(Math.PI);
            Assert.Greater(pair.Level.Position.Y, eye.Y + 0.15f, "upright: on top of the head");
            Assert.Less(pair.Flipped.Position.Y, eye.Y - 0.15f, "upside down: the helmet's top is under the eye");
        }

        [Test]
        public void Float3NormalizedIsZeroUnderUnitysEpsilon()
        {
            Assert.AreEqual(new Float3(0, 0, 0), new Float3(0.000005f, 0, 0).Normalized);
            Assert.AreEqual(new Float3(1, 0, 0), new Float3(0.00002f, 0, 0).Normalized);
            Assert.AreEqual(new Float3(3, -1, 7), Float3.LerpUnclamped(new Float3(1, 1, 1), new Float3(2, 0, 4), 2));
        }
    }
}
