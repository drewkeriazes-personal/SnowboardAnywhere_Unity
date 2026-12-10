using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Pack;

namespace SnowboardAnywhere.Sim.Tests
{
    /// <summary>
    /// U-27: the analytic world the gameplay vectors were printed on (gen.mjs in FEAT-416's PR), rebuilt op for op: a
    /// hill falling toward +y with a 6 m bump every 80 m, a chair and a gondola, a village by the chair's bottom, rocks
    /// round the chair's top; and the scripted rider the legs describe.
    /// </summary>
    static class GameplayWorld
    {
        static double bump(double y) => ((y % 80) + 80) % 80 - 40;

        public static double height(double x, double y)
        {
            double u = bump(y), b = u * u < 400 ? 1 - u * u / 400 : 0;
            return -0.35 * y + 0.04 * x + 6 * b;
        }

        public static readonly FnGround ground = new FnGround(height, (x, y, o) =>
        {
            double u = bump(y), hy = -0.35 + (u * u < 400 ? -12 * u / 400 : 0), hx = 0.04;
            double L = DetMath.hypot(hx, hy, 1); o[0] = -hx / L; o[1] = -hy / L; o[2] = 1 / L;
        });

        static LiftLine lift(LiftKind kind, double bx, double by, double tx, double ty, double speed, double[] towers)
        {
            double d = DetMath.hypot(tx - bx, ty - by);
            return new LiftLine
            {
                kind = kind, speed = speed, riderDrop = 2, length = d + 16, lateral = new[] { (ty - by) / d, -(tx - bx) / d }, upFromA = true,
                bottom = new[] { bx, by, height(bx, by) }, top = new[] { tx, ty, height(tx, ty) }, towerUp = towers,
            };
        }

        public static readonly LiftLine[] LIFTS =
        {
            lift(LiftKind.chair, 0, 600, 0, 100, 2.5, new double[] { 60, 160, 260, 360, 460 }),
            lift(LiftKind.gondola, 300, 640, 320, 120, 6, new double[] { 100, 300 }),
        };

        public sealed class Network : ILiftNetwork
        {
            public LiftLine nearestBoardable(double x, double y, double maxDist = double.PositiveInfinity)
            {
                LiftLine best = null; double bd = maxDist;
                foreach (var l in LIFTS) { double d = DetMath.hypot(l.bottom[0] - x, l.bottom[1] - y); if (d < bd) { bd = d; best = l; } }
                return best;
            }
            public IReadOnlyList<LiftLine> boardableNear(double x, double y, double maxDist) =>
                LIFTS.Select(l => (l, d: DetMath.hypot(l.bottom[0] - x, l.bottom[1] - y))).Where(e => e.d < maxDist).OrderBy(e => e.d).Select(e => e.l).ToList();
            public double rideLength(LiftLine l) => l.length - 16;
            public Vec3 seatAt(LiftLine l, double up, Vec3 o)
            {
                double u = up / (l.length - 16);
                o.x = l.bottom[0] + (l.top[0] - l.bottom[0]) * u; o.y = l.bottom[1] + (l.top[1] - l.bottom[1]) * u; o.z = l.bottom[2] + (l.top[2] - l.bottom[2]) * u + 6;
                return o;
            }
        }
        public static readonly Network network = new Network();

        static double[][] square(double cx, double cy, double h) => new[] { new[] { cx - h, cy - h }, new[] { cx + h, cy - h }, new[] { cx + h, cy + h }, new[] { cx - h, cy + h } };

        public static Features features()
        {
            var f = new Features();
            foreach (var (x, y) in new[] { (30.0, 640.0), (55, 640), (30, 665), (55, 665), (42, 690), (70, 652) })
                f.Buildings.Add(new BuildingFeature { Points = square(x, y, 5), ZBase = height(x, y), Height = 6 });
            f.Buildings.Add(new BuildingFeature { Points = square(330, 105, 6), Height = 4 });
            f.Buildings.Add(new BuildingFeature { Points = square(-4, 92, 4), Height = 4 });
            foreach (var l in LIFTS) f.Lifts.Add(new LiftFeature { Stations = new[] { l.bottom, l.top } });
            return f;
        }

        static readonly double[][] rocks = { new[] { 6, 95, 3.0 }, new[] { 12, 101, 2.0 }, new[] { -14, 100, 2.5 }, new[] { 325, 122, 3.0 } };
        public static bool blocked(double x, double y, double z, double clear) => rocks.Any(r => DetMath.hypot(x - r[0], y - r[1]) < r[2] + clear);

        public sealed class Ride : IRideState
        {
            public bool riding { get; set; }
            public LiftLine lift { get; set; }
            public double up { get; set; }
            public bool fast { get; set; }
        }

        /// <summary>
        /// gen.mjs `script`: legs ["go", x, y, v, edge] ride to (x, y) at v m/s; ["air", x, y, v, spin] the same 2 m up;
        /// ["stop", s] stand still; ["lift", i, fastFrom] ride LIFTS[i], stepping off at the top. legs[0] is ["start", x, y].
        /// </summary>
        public static void script(List<object> legs, double dt, int frames, Action<int, Rider, Ride> each)
        {
            var L = legs.Cast<List<object>>().ToList();
            string kind(int i) => (string)L[i][0];
            double num(int i, int k) => (double)L[i][k];
            var r = new Rider(ground, null);
            r.Reset(num(0, 1), num(0, 2), 0);
            int leg = 1; double legT = 0, up = 0;
            var ride = new Ride();
            var p = new Vec3();
            for (int i = 0; i < frames; i++)
            {
                int li = Math.Min(leg, L.Count - 1);
                ride.riding = false; ride.lift = null; ride.fast = false;
                r.OnGround = true; r.Spin = 0; r.Edge = 0; r.LandingShock = 0;
                if (leg >= L.Count || kind(li) == "stop")
                {
                    r.Vx = r.Vy = 0; r.Speed = 0; legT += dt;
                    if (leg < L.Count && legT >= num(li, 1)) { leg++; legT = 0; }
                }
                else if (kind(li) == "go" || kind(li) == "air")
                {
                    double v = num(li, 3), dx = num(li, 1) - r.X, dy = num(li, 2) - r.Y;
                    double d = DetMath.hypot(dx, dy), st = Math.Min(d, v * dt);
                    if (d > 0) { r.X += dx / d * st; r.Y += dy / d * st; r.Vx = dx / d * v; r.Vy = dy / d * v; }
                    r.Speed = v;
                    bool air = kind(li) == "air";
                    if (air) { r.OnGround = false; r.Spin = num(li, 4); } else r.EdgeAngle = num(li, 4);
                    if (d - st < 1e-9) { leg++; legT = 0; if (air) r.LandingShock = 0.1; }
                }
                else
                {
                    var l = LIFTS[(int)num(li, 1)]; double len = network.rideLength(l);
                    ride.fast = up >= num(li, 2);
                    up += l.speed * dt * 4 * (ride.fast ? 5 : 1);
                    if (up >= len) { up = 0; leg++; r.X = l.top[0] + l.lateral[0] * 9.5; r.Y = l.top[1] + l.lateral[1] * 9.5; r.Vx = r.Vy = 0; r.Speed = 2.5; }
                    else { network.seatAt(l, up, p); r.X = p.x; r.Y = p.y; r.Speed = l.speed; ride.riding = true; ride.lift = l; ride.up = up; }
                }
                r.Z = height(r.X, r.Y) + (r.OnGround ? 0 : 2);
                if (ride.riding) r.Z = network.seatAt(ride.lift, ride.up, new Vec3()).z - 2;
                each(i, r, ride);
            }
        }

        static readonly Dictionary<string, Dictionary<string, object>> cache = new Dictionary<string, Dictionary<string, object>>();

        /// <summary>fixtures/sim/&lt;name&gt;, found above the test directory</summary>
        public static Dictionary<string, object> fixture(string name)
        {
            if (cache.TryGetValue(name, out var v)) return v;
            for (var d = new DirectoryInfo(TestContext.CurrentContext.TestDirectory); d != null; d = d.Parent)
            {
                string p = Path.Combine(d.FullName, "fixtures", "sim", name);
                if (File.Exists(p)) return cache[name] = (Dictionary<string, object>)Json.Parse(File.ReadAllText(p));
            }
            throw new FileNotFoundException($"no fixtures/sim/{name} above the test directory");
        }

        public static List<object> list(object o) => (List<object>)o;
        public static double num(object o) => o is bool b ? (b ? 1 : 0) : (double)o;
        /// <summary>TS `+v.toFixed(6)`, the precision the traces were printed at</summary>
        public static double r6(double v) => double.Parse(v.ToString("F6", System.Globalization.CultureInfo.InvariantCulture), System.Globalization.CultureInfo.InvariantCulture);

        /// <summary>within 1e-6 (the trace's 6 decimals, plus a last-bit trig split) or relatively 1e-9</summary>
        public static void near(double want, double got, string what)
        {
            if (want == got) return;
            Assert.That(Math.Abs(want - got) <= 1.5e-6 + 1e-9 * Math.Abs(want), $"{what}: C# {got:R} vs TS {want:R}");
        }
    }
}
