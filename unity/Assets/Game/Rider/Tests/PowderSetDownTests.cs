using System;
using System.Collections.Generic;
using NUnit.Framework;
using SnowboardAnywhere.Sim;
using UnityEngine;
using Object = UnityEngine.Object;

namespace SnowboardAnywhere.Game.RiderBody.Tests
{
    /// <summary>
    /// TS powdercheck.mjs's numbers through the shipped RiderView: the board set down in loose snow (the tail low, the
    /// nose up, both coming up with speed), the snow over the gear and the sag held ahead, a press moving the hold, the
    /// air lifting it out, shallow powder setting down less, and the groomers, ice and rock setting nothing down. The sim
    /// rider rides a plane with its own snow conditions (a powder day or a groomer day), held at each speed along its
    /// heading as powdercheck holds it. The on-foot check (boots down by the boot sink) is FootPoseTests in Rider/PlayTests.
    /// </summary>
    public sealed class PowderSetDownTests
    {
        const double Dt = 1 / 60.0;
        const float Half = 0.72f;
        static readonly int CoverK = Shader.PropertyToID("_RiderSnowCoverK");
        readonly List<Object> made = new List<Object>();

        [TearDown]
        public void TearDown()
        {
            foreach (var o in made) Object.DestroyImmediate(o);
            made.Clear();
            Shader.SetGlobalFloat(CoverK, 0);
        }

        /// <summary>a plane falling `deg` to the north (`north`) or to the south: facing south it is in the sun all day</summary>
        sealed class Slope : IGround
        {
            readonly double t, k, s;
            public Slope(double deg, bool north) { t = Math.Tan(deg * Math.PI / 180); k = 1 / Math.Sqrt(t * t + 1); s = north ? 1 : -1; }
            public double groundHeight(double x, double y, double z = double.NaN) => -s * t * y;
            public double[] groundNormal(double x, double y, double[] o = null, double z = double.NaN)
            {
                o ??= new double[3];
                o[0] = 0; o[1] = s * t * k; o[2] = k;
                return o;
            }
            public double mogulAmp(double x, double y, bool render, double[] line) => 0;
            public double wornAt(double x, double y) => 0;
            public double[] maskSample(double x, double y, double[] o) => null;
            public double[] exposureAt(double x, double y, double[] o) => o;
            public int coarseFallbacks => 0;
            public bool physicsSampling { get; set; }
        }

        sealed class Ride
        {
            public Rider r;
            public RiderView view;
            public readonly Sim.Input input = new Sim.Input();
            public double shift; // the held sag along the travel from the rider (m, + ahead)
        }

        /// <summary>
        /// the rider off-piste on a powder day (powdercheck's day(true): new snow, fresh, 10 am) or a mid-season day with no
        /// new snow at 1 pm, on a shady north slope or a sunny south one
        /// </summary>
        Ride OnTheSnow(bool powder, bool north = true, RiderView view = null)
        {
            var ground = new Slope(10, north);
            var r = new Rider(ground, null);
            r.Surface.Groomed = 0;
            r.SnowWorld.newSnow = powder ? 1 : 0;
            r.SnowWorld.day = powder ? SnowDay.fresh : SnowDay.mid;
            r.SnowWorld.hour = powder ? 10 : 13;
            r.Reset(0, 0, 0);
            if (!north) r.Heading = r.BoardYaw = Math.PI;
            r.Z = ground.groundHeight(r.X, r.Y);
            if (view == null)
            {
                var root = new GameObject("powder check");
                made.Add(root);
                view = new RiderView(root.transform);
            }
            return new Ride { r = r, view = view };
        }

        /// <summary>powdercheck's hold: `n` frames at `speed` m/s along the heading, the edge flat</summary>
        static void Hold(Ride d, int n, double speed)
        {
            var r = d.r;
            for (int i = 0; i < n; i++)
            {
                r.Vx = Math.Sin(r.Heading) * speed; r.Vy = Math.Cos(r.Heading) * speed; r.Edge = 0;
                Step(d);
            }
        }

        static void Step(Ride d)
        {
            var r = d.r;
            r.Update(Dt, d.input);
            r.ApplyRenderPose();
            d.view.Update(r, (float)Dt, false, false);
            var h = d.view.PowderHold;
            d.shift = (h.x - r.X) * h.fx + (h.y - r.Y) * h.fy;
            r.RestoreSimPose();
        }

        struct Bury
        {
            public double speed, depth, tail, nose, pitchDeg, cover, hold, noseSink;
            public override string ToString() =>
                $"{speed:F1} m/s in {depth * 100:F0} cm: tail {tail * 100:F1} cm, nose {nose * 100:F1} cm, pitch {pitchDeg:F1} deg, " +
                $"cover {cover:F2}, hold {hold:F2}, dig {noseSink:F2}";
        }

        static Bury Read(Ride d)
        {
            var v = d.view;
            float s = Mathf.Sin(v.BuryPitch);
            return new Bury
            {
                speed = d.r.Speed, depth = d.r.Snow.depth, tail = v.Bury + Half * s, nose = v.Bury - Half * s,
                pitchDeg = v.BuryPitch * 180 / Math.PI, cover = v.SnowCover, hold = v.PowderHold.k, noseSink = d.r.NoseSink,
            };
        }

        /// <summary>powdercheck's run on the powder day: 1.5 s at each speed, the 0.1 s ease long settled</summary>
        Dictionary<double, Bury> PowderRun(out Ride d)
        {
            d = OnTheSnow(true);
            Hold(d, 20, 0);
            var P = new Dictionary<double, Bury>();
            foreach (double v in new[] { 1.5, 5, 12, 22 })
            {
                Hold(d, 90, v);
                P[v] = Read(d);
                TestContext.WriteLine($"powder {P[v]}");
            }
            return P;
        }

        [Test]
        public void TheBoardSitsTailLowNoseUpAndComesUpWithSpeed()
        {
            var P = PowderRun(out _);
            Bury slow = P[1.5], mid = P[5], plane = P[12], fast = P[22];
            Assert.That(slow.depth, Is.GreaterThanOrEqualTo(0.3), "the snow is deep on the powder day");
            Assert.That(slow.tail, Is.InRange(0.7 * slow.depth, 0.91 * slow.depth), "slow, the tail sits about 0.8 of the depth down");
            Assert.That(mid.tail < slow.tail + 0.005 && plane.tail < mid.tail && fast.tail < plane.tail, "the tail comes up with speed");
            Assert.That(plane.tail, Is.InRange(0.35 * plane.depth, 0.55 * plane.depth), "about half the slow tail depth by PLANE_SPEED");
            Assert.That(fast.tail, Is.GreaterThan(0.01).And.LessThanOrEqualTo(0.045), "a few cm at high speed");
            foreach (var s in new[] { mid, plane })
                Assert.That(s.nose <= 0.3 * s.tail && s.nose < 0.1, $"riding, the nose floats near the surface while the tail sinks: {s}");
            Assert.That(mid.pitchDeg, Is.InRange(5.0, 12.0), "nose up, tail low at 5 m/s");
            Assert.That(plane.pitchDeg, Is.GreaterThanOrEqualTo(4), "nose up at 12 m/s");
            Assert.That(slow.nose, Is.GreaterThan(0.5 * slow.tail), "slow, the nose dig takes the nose down");
            foreach (var s in P.Values)
                Assert.That(Math.Max(s.tail, s.nose), Is.LessThanOrEqualTo(0.91 * s.depth), $"no end past 0.9 of the loose snow: {s}");
            Assert.That(slow.cover, Is.EqualTo(1).Within(1e-6), "snow covers the buried gear");
            Assert.That(slow.hold, Is.EqualTo(1).Within(1e-6), "the sag is held ahead of it");
        }

        [Test]
        public void TheRiderIsDrawnDownIntoTheSnowAndCoveredThere()
        {
            var d = OnTheSnow(true);
            Hold(d, 90, 1.5);
            var r = d.r;
            r.ApplyRenderPose();
            float surface = World.WorldFrame.ToUnity(r.X, r.Y, r.Z).y;
            r.RestoreSimPose();
            Assert.That(surface - d.view.Group.position.y, Is.GreaterThan(0.5f * d.view.Bury).And.GreaterThan(0.05f),
                "the whole rider is lowered into the snow");
            Assert.That(Shader.GetGlobalFloat(CoverK), Is.EqualTo(1).Within(1e-6), "the player's materials take the cover");
        }

        [Test]
        public void ARiderNotOnTheSnowShaderLeavesTheCoverAlone()
        {
            var root = new GameObject("ghost");
            made.Add(root);
            var ghost = OnTheSnow(true, view: new RiderView(root.transform, RiderRig.DefaultMaterials()));
            Shader.SetGlobalFloat(CoverK, 0.25f);
            Hold(ghost, 90, 1.5);
            Assert.That(ghost.view.SnowCover, Is.EqualTo(1).Within(1e-6), "it is set down all the same");
            Assert.That(Shader.GetGlobalFloat(CoverK), Is.EqualTo(0.25f), "but the player's cover is not its to write");
        }

        [Test]
        public void APressMovesTheHeldSagToTheEndThatIsDown()
        {
            var d = OnTheSnow(true);
            Hold(d, 20, 0);
            d.input.Lean = -1;
            Hold(d, 60, 10);
            double tailLean = d.r.Lean, tailShift = d.shift;
            d.input.Lean = 0;
            Hold(d, 30, 10);
            d.input.Lean = 1;
            Hold(d, 60, 2);
            double noseLean = d.r.Lean, noseShift = d.shift;
            TestContext.WriteLine($"tail press lean {tailLean:F2} shift {tailShift:F2} m; nose {noseLean:F2}, {noseShift:F2} m");
            Assert.That(tailLean < -0.9 && tailShift < -0.3, "a held tail press leans back and moves the held sag back over the tail");
            Assert.That(noseLean > 0.9 && noseShift > 0.3, "a held nose press leans forward and moves the held sag forward");
        }

        [Test]
        public void InTheAirTheBoardComesUpOutOfTheSnow()
        {
            var d = OnTheSnow(true);
            Hold(d, 90, 1.5);
            Assume.That(d.view.Bury, Is.GreaterThan(0.1f), "set down first");
            var r = d.r;
            r.Z += 1.5; r.Vz = 3; r.OnGround = false;
            for (int i = 0; i < 25; i++) Step(d);
            Assert.That(r.OnGround || d.view.Bury < 0.01f, $"sink {d.view.Bury * 100:F1} cm, {(r.OnGround ? "landed" : "airborne")}");
        }

        [Test]
        public void ShallowPowderSetsDownLess()
        {
            var slow = PowderRun(out _)[1.5];
            var d = OnTheSnow(false, north: false);
            Hold(d, 30, 0);
            Hold(d, 90, 1.5);
            var sh = Read(d);
            Hold(d, 90, 12);
            var fast = Read(d);
            TestContext.WriteLine($"groomer day {sh}; {fast}; kind {d.r.Snow.kind}");
            Assert.That(sh.depth, Is.LessThan(0.15), "no new snow: the loose snow is shallow");
            Assert.That(sh.tail > 0.3 * sh.depth && sh.tail < slow.tail && fast.tail < sh.tail, "in shallow powder the board sets down less");
        }

        [Test]
        public void OnAGroomerIceAndRockNothingIsSetDown()
        {
            // SnowConditions K: 2.5, 0.4 and 0.8 cm loose
            foreach (double depth in new[] { 0.025, 0.004, 0.008 })
                foreach (double v in new[] { 0, 1.5, 5, 12, 22 })
                {
                    var b = SnowBury.At(depth, v, 1, Half);
                    Assert.That(b.sink == 0 && b.pitch == 0 && b.tail == 0 && b.nose == 0, $"{depth} m at {v} m/s");
                }
            // and through the view on a groomed plane: drawn at the sim's height, no cover, no hold
            var d = OnTheSnow(true);
            d.r.Surface.Groomed = 1;
            d.r.SnowWorld.newSnow = 0;
            Hold(d, 60, 5);
            Assert.That(d.r.Snow.depth, Is.LessThan(BuryFrom), "groomed");
            var w = d.view;
            Assert.That(w.Bury == 0 && w.BuryPitch == 0 && w.SnowCover == 0 && w.PowderHold.k == 0, "nothing set down on the groomer");
        }

        const double BuryFrom = SnowBury.BURY_FROM;

        [Test]
        public void TheSnowCoverShaderBuildsAndItsTemplateUsesIt()
        {
            var mat = Resources.Load<Material>(RiderRig.SNOW_TEMPLATE);
            Assert.That(mat.shader.name, Is.EqualTo("SnowboardAnywhere/RiderSnow"));
            Assert.That(UnityEditor.ShaderUtil.ShaderHasError(mat.shader), Is.False, "the shader compiles");
            Assert.That(mat.shader.passCount, Is.GreaterThanOrEqualTo(4), "Lit's forward, shadow, depth and depth-normals passes");
            Assert.That(Resources.Load<Material>("RiderLit").shader.name, Is.EqualTo(RiderRig.PLAIN_SHADER),
                "the people and the monster's prints take none of his snow and wind");
        }
    }
}
