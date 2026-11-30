using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using NUnit.Framework;
using SnowboardAnywhere.Game.RiderBody;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Rider.Tests
{
    /// <summary>
    /// FEAT-451 (U-62): the crash slide and the ragdoll on steep, blue, flat, ice and powder, against the TS numbers in
    /// fixtures/crash-slides.json (tools/ts_crash_slides.mjs: fallcheck's slide at 20 m/s down the fall line, stepped in
    /// 60 Hz frames, with world/Ragdoll.ts beside it). The slide is the sim's (Crash.cs); the ragdoll is RagdollBody.
    /// Beyond equal numbers: crashcheck.mjs's checks that the body stays with the slide and travels as far, and that no
    /// particle ends a frame under the snow.
    /// </summary>
    public class CrashSlideTests
    {
        const double FRAME = 1.0 / 60;
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
        static JsonElement fixture;

        static JsonElement Case(string name)
        {
            if (fixture.ValueKind == JsonValueKind.Undefined)
                for (var d = new DirectoryInfo(TestContext.CurrentContext.TestDirectory); d != null && fixture.ValueKind == JsonValueKind.Undefined; d = d.Parent)
                {
                    var f = Path.Combine(d.FullName, "fixtures", "crash-slides.json");
                    if (File.Exists(f)) fixture = JsonDocument.Parse(File.ReadAllText(f)).RootElement;
                }
            return fixture.GetProperty("cases").EnumerateArray().First(c => c.GetProperty("name").GetString() == name);
        }

        static double D(JsonElement e, string k) => e.GetProperty(k).GetDouble();
        static double[] A(JsonElement e) => e.EnumerateArray().Select(v => v.GetDouble()).ToArray();
        static string F(double v, int d = 2) => v.ToString("F" + d, Inv);

        [TestCase("steep")]
        [TestCase("blue")]
        [TestCase("flat")]
        [TestCase("ice")]
        [TestCase("powder")]
        public void SlideAndRagdollMatchTs(string name)
        {
            var c = Case(name);
            JsonElement ts = c.GetProperty("sim"), tr = c.GetProperty("ragdoll");
            string snow = c.GetProperty("snow").GetString();
            var ground = new PlaneGround(D(c, "deg"));
            var r = new Sim.Rider(ground, null) { fallLine = 1 };
            r.surface.groomed = snow == "powder" ? 0 : 1;
            if (snow == "ice") { r.snowWorld.day = SnowDay.spring; r.snowWorld.hour = 7; }
            if (snow == "powder") { r.snowWorld.day = SnowDay.fresh; r.snowWorld.newSnow = 1; }
            r.reset(0, 0, 0);
            r.vx = 0; r.vy = 20;
            r.crash(1.3);
            double tumble = D(c, "tumble"), z0 = r.z;
            var joints = A(c.GetProperty("joints"));
            var trace = c.GetProperty("trace").EnumerateArray().Select(A).ToArray();
            var rd = new RagdollBody();
            var input = new Input();
            double t = 0, gaps = 0, gapMax = 0, low = double.PositiveInfinity, fx = 0, fz = 0, worstTrace = 0;
            int n = 0;
            string kind = null;
            while (r.crashed > 0 && t < 10)
            {
                r.update(FRAME, input); t += FRAME;
                kind ??= r.snow.kind.ToString();
                if (r.crashed <= 0) break;
                bool first = !rd.active;
                if (first) rd.Start(joints, r.vx, r.vz, -r.vy, 0, 0, () => tumble, ground, null);
                rd.Step(FRAME, r.x, r.z, -r.y, r.crashMu);
                if (first) { fx = rd.px[0]; fz = rd.pz[0]; }
                for (int i = 0; i < RagdollBody.N; i++)
                    low = Math.Min(low, rd.py[i] - ground.groundHeight(rd.px[i], -rd.pz[i]) - RagdollBody.Radius(i));
                double g = Js.hypot(rd.px[0] - r.x, -rd.pz[0] - r.y);
                gaps += g; gapMax = Math.Max(gapMax, g); n++;
                if (n % 30 == 0)
                {
                    var e = trace[n / 30 - 1];
                    Assert.That(e[0], Is.EqualTo(n), "trace frame");
                    worstTrace = Math.Max(worstTrace, Math.Max(Math.Abs(e[1] - r.x), Math.Abs(e[2] - r.y)));
                    worstTrace = Math.Max(worstTrace, Js.hypot(e[4] - rd.px[0], e[5] - rd.py[0], e[6] - rd.pz[0]));
                }
            }
            double dist = Js.hypot(r.x, r.y), ragDist = Js.hypot(rd.px[0] - fx, rd.pz[0] - fz), gapMean = gaps / n;
            TestContext.WriteLine($"{name} {D(c, "deg")} deg {kind}: slide {F(dist)} m (TS {F(D(ts, "dist"))}) in {F(t)} s (TS {F(D(ts, "t"))}), " +
                $"{F(z0 - r.z)} m down, up at {F(r.speed, 1)} m/s; ragdoll {F(ragDist)} m (TS {F(D(tr, "dist"))}), off the sim {F(gapMean)} m " +
                $"on average ({F(gapMax)} at most; TS {F(D(tr, "gapMean"))}, {F(D(tr, "gapMax"))}), lowest {F(low, 4)} m; " +
                $"worst gap to the TS trace {worstTrace:E1} m");
            Assert.That(kind, Is.EqualTo(c.GetProperty("kind").GetString()), "snow");
            // the slide: the sim's, equal to TS
            Assert.That(n, Is.EqualTo(c.GetProperty("frames").GetInt32()), "crashed frames");
            Assert.That(t, Is.EqualTo(D(ts, "t")).Within(1e-9), "slide time");
            Assert.That(dist, Is.EqualTo(D(ts, "dist")).Within(1e-6), "slide length");
            Assert.That(r.speed, Is.EqualTo(D(ts, "end")).Within(1e-6), "up at");
            // the ragdoll: TS's, the pelvis where TS puts it
            var pel = A(tr.GetProperty("pelvis"));
            Assert.That(Js.hypot(rd.px[0] - pel[0], rd.py[0] - pel[1], rd.pz[0] - pel[2]), Is.LessThan(1e-3), "pelvis at the end");
            Assert.That(worstTrace, Is.LessThan(1e-3), "the trace every 30 frames");
            Assert.That(ragDist, Is.EqualTo(D(tr, "dist")).Within(1e-3), "ragdoll travel");
            // crashcheck.mjs: the body carries the speed with the sim and gets up where it is; on the snow, not under it
            Assert.That(ragDist, Is.GreaterThan(0.8 * dist), "the ragdoll travels with the slide");
            Assert.That(gapMean, Is.LessThan(2.5), "the ragdoll stays with the sim, on average");
            Assert.That(gapMax, Is.LessThan(6), "the ragdoll stays with the sim, at most");
            Assert.That(low, Is.GreaterThan(-1e-6), "no particle under the snow");
        }

        [Test]
        public void SlidesOrderBySurface()
        {
            // the snow's friction orders the 20 deg slides: ice longest, powder shortest; the flat stops soonest, the steep runs on
            double L(string n) => D(Case(n).GetProperty("sim"), "dist");
            Assert.That(L("ice"), Is.GreaterThan(L("blue")));
            Assert.That(L("powder"), Is.LessThan(L("blue")));
            Assert.That(L("flat"), Is.LessThan(L("powder")));
            Assert.That(L("steep"), Is.GreaterThan(L("blue")));
        }

        [Test]
        public void SameTumbleSameBody()
        {
            // a replay starts the ragdoll the same way twice: the random tumble comes from the caller
            var joints = A(Case("blue").GetProperty("joints"));
            var ground = new PlaneGround(20);
            RagdollBody Run()
            {
                var rd = new RagdollBody();
                rd.Start(joints, 0, -5, -15, 0, 0, () => 0.42, ground, null);
                for (int i = 0; i < 120; i++) rd.Step(FRAME, 0, -i * 0.1, -i * 0.25, 0.3);
                return rd;
            }
            RagdollBody a = Run(), b = Run();
            for (int i = 0; i < RagdollBody.N; i++) Assert.That((a.px[i], a.py[i], a.pz[i]), Is.EqualTo((b.px[i], b.py[i], b.pz[i])));
        }
    }
}
