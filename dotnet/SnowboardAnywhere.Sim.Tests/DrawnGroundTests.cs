using System;
using NUnit.Framework;

namespace SnowboardAnywhere.Sim.Tests
{
    /// <summary>
    /// U-43: mogulcheck's BUG-065 drawn-snow checks (TS game/tools/mogulcheck.mjs, the three DrawnGround lines) on its
    /// bumpPack: a plane falling to -y at 16 degrees with a 0.61 mogul field from 10 to 15 m below the start, every point
    /// in a 1 m fine set whose grid starts at -5000. The other six BUG-065 checks (the legs and the chase camera,
    /// world/BumpAbsorb.ts) wait for the rider view's port.
    /// </summary>
    public class DrawnGroundTests
    {
        static (DrawnGround dg, Func<double, double, double> ground) BumpPack(double deg, double amp)
        {
            double sl = Math.Tan(deg * Math.PI / 180);
            double RunIn(double y) { double t = Math.Min(1, Math.Max(0, (-10 - y) / 5)); return t * t * (3 - 2 * t); }
            double Bump(double x, double y) => Moguls.mogulHeight(MogulShape.Default, x, y, amp * RunIn(y), 0, -sl, 0);
            double H(double x, double y) => sl * y + Bump(x, y);
            return (new DrawnGround(Bump, H, (x, y) => 1, -5000, -5000), H);
        }

        static void Check(string name, bool ok, string detail = "")
        {
            Console.WriteLine($"{(ok ? "ok  " : "FAIL")} {name}{(detail != "" ? ": " + detail : "")}");
            Assert.IsTrue(ok, name);
        }

        [Test]
        public void DrawnSnowFollowsTheMesh()
        {
            // the 1 m vertices carry the exact bump and the triangles (split along (i, j) to (i + 1, j + 1)) interpolate it
            var (dg, h) = BumpPack(16, 0.61);
            double atVert = 0, vsMesh = 0, vsExact = 0;
            for (int k = 0; k < 4000; k++)
            {
                double x = 7.3 + (k % 63) * 0.71, y = -30 - Math.Floor(k / 63.0) * 0.83;
                double i = Math.Floor(x + 5000), j = Math.Floor(y + 5000), tx = x + 5000 - i, ty = y + 5000 - j;
                double V(int di, int dj) => h(i - 5000 + di, j - 5000 + dj);
                double mesh = tx >= ty ? V(0, 0) * (1 - tx) + V(1, 0) * (tx - ty) + V(1, 1) * ty : V(0, 0) * (1 - ty) + V(0, 1) * (ty - tx) + V(1, 1) * tx;
                // the plane itself is linear, so the mesh of the base is exact and only the bumps differ
                vsMesh = Math.Max(vsMesh, Math.Abs(dg.height(x, y) - mesh));
                vsExact = Math.Max(vsExact, Math.Abs(h(x, y) - mesh));
                double rx = Math.Round(x), ry = Math.Round(y);
                atVert = Math.Max(atVert, Math.Abs(dg.height(rx, ry) - h(rx, ry)));
            }
            Check("drawn snow: the tracks sit on the bumps the mesh draws (within 1 mm)", vsMesh < 1e-3, $"{vsMesh * 100:F2} cm off, the exact bumps {vsExact * 100:F1} cm");
            Check("drawn snow: the same as the exact bumps at the vertices", atVert < 1e-6, $"{atVert:0.0e+0} m");
            var (dgf, hf) = BumpPack(16, 0);
            Check("drawn snow: off the fields it is the ground height", Math.Abs(dgf.height(3.3, -40.6) - hf(3.3, -40.6)) < 1e-9);
        }
    }
}
