using System;
using NUnit.Framework;

namespace SnowboardAnywhere.Sim.Tests
{
    /// <summary>
    /// The terrain shader's park table (<see cref="JumpShape.Pack"/>, read by unity/Assets/Game/Terrain/Shaders/TerrainPark.hlsl):
    /// read back the way the shader reads it, it gives each jump's exact slope (not the flat hill's), and its dye lines
    /// cover the lip, the knuckle, the sweet spot's end and the table's edges of every size.
    /// </summary>
    public class ParkShaderTests
    {
        static readonly JumpSize[] Sizes = { JumpSize.Small, JumpSize.Medium, JumpSize.Large };
        const double TanSide = 0.7002075, Foot = 0.25; // TerrainPark.hlsl's PARK_TAN_SIDE and PARK_FOOT

        /// <summary>TerrainPark.hlsl's ParkAt for one packed jump, line for line: the slope, built or not, and the dye</summary>
        static bool Read(double[] r, double px, double py, double pix, out double gx, out double gy, out double dye)
        {
            gx = 0; gy = 0; dye = 0;
            double dx = px - r[0], dy = py - r[1], s = dx * r[2] + dy * r[3], t = dx * r[3] - dy * r[2];
            if (s <= 0 || s >= r[6] || Math.Abs(t) >= r[7]) return false;
            int i = 0;
            for (int q = 1; q < 6; q++) if (s >= r[8 + 4 * q]) i = q;
            int p = 8 + 4 * i;
            double u = s - r[p], k = r[p + 3], a = r[p + 2];
            double along = Math.Tan(a + k * u) + r[4];
            double rise = Math.Abs(k) < 1e-6 ? Math.Tan(a) * u : (Math.Log(Math.Cos(a)) - Math.Log(Math.Cos(a + k * u))) / k;
            double h = r[p + 1] + rise + r[4] * s, side = Math.Abs(t) - r[5];
            if (side > 0) h -= side * TanSide;
            if (h <= 0) return false;
            gx = along * r[2]; gy = along * r[3];
            if (side > 0) { double c = TanSide * Math.Sign(t); gx -= c * r[3]; gy += c * r[2]; }
            double f = Math.Min(1, h / Foot), fade = f * f * (3 - 2 * f);
            gx *= fade; gy *= fade;
            double w = r[35], top = Math.Abs(t) <= r[5] ? 1 : 0;
            double across = Math.Max(Math.Max(Band(s, r[32] - w, w, pix), Band(s, r[33], w, pix)), Band(s, r[34], w, pix));
            double table = s >= r[32] && s <= r[33] ? 1 : 0;
            dye = Math.Max(across * top, Band(Math.Abs(t), r[5] - w, w, pix) * table);
            return true;
        }

        static double Band(double x, double c, double w, double pix)
        {
            double we = Math.Max(w, 0.5 * pix), d = Math.Abs(x - c);
            return (d <= we - 0.5 * pix ? 1 : d >= we + 0.5 * pix ? 0 : 0.5) * (w / we);
        }

        static double[] Packed(JumpShape j)
        {
            var r = new double[JumpShape.PackedLength];
            j.Pack(r, 0);
            return r;
        }

        [Test]
        public void TheTableGivesTheJumpsExactSlopeNotTheHills([ValueSource(nameof(Sizes))] JumpSize size)
        {
            var j = JumpShape.Build(size, 40, -25, 0.7, 15);
            var r = Packed(j);
            int built = 0, tilted = 0;
            for (double x = j.MinX; x <= j.MaxX; x += 0.37)
                for (double y = j.MinY; y <= j.MaxY; y += 0.37)
                {
                    double h = j.Offset(x, y, out double ex, out double ey);
                    bool on = Read(r, x, y, 0.01, out double gx, out double gy, out _);
                    if (h < Foot) continue; // the foot, where the tilt fades into the mesh's (and float and double can part)
                    Assert.IsTrue(on, $"built at ({x:F2}, {y:F2})");
                    Assert.AreEqual(ex, gx, 1e-6, "dz/dx");
                    Assert.AreEqual(ey, gy, 1e-6, "dz/dy");
                    built++;
                    if (Math.Abs(gx) + Math.Abs(gy) > 0.05) tilted++;
                }
            Assert.That(built, Is.GreaterThan(100));
            Assert.That(tilted, Is.GreaterThan(built / 2), "most of the jump leans off the flat hill's normal");
        }

        [Test]
        public void TheDyeCoversTheLipKnuckleSweetSpotAndTableEdges([ValueSource(nameof(Sizes))] JumpSize size)
        {
            var j = JumpShape.Build(size, 0, 0, 0, 15); // heading north: s is y, t is x
            var r = Packed(j);
            double w = JumpShape.DyeWidth, edge = j.Spec.Width / 2;
            double Dye(double s, double t) { Read(r, t, s, 0.01, out _, out _, out double d); return d; }
            foreach (double t in new[] { -edge + 0.4, 0, edge - 0.4 })
            {
                Assert.AreEqual(1, Dye(j.LipS - w / 2, t), $"the lip's band, across at {t}");
                Assert.AreEqual(1, Dye(j.KnuckleS, t), "the knuckle's");
                Assert.AreEqual(1, Dye(j.SweetEndS, t), "the sweet spot's end");
                Assert.AreEqual(0, Dye(j.LipS + 1, t), "the table between the lines is snow");
                Assert.AreEqual(0, Dye(j.LipS - w - 0.2, t), "the face below the lip's band is snow");
            }
            Assert.AreEqual(1, Dye((j.LipS + j.KnuckleS) / 2, edge - w / 2), "the table's edge");
            Assert.AreEqual(1, Dye((j.LipS + j.KnuckleS) / 2, -edge + w / 2), "both edges");
            Assert.AreEqual(0, Dye(j.SweetEndS + 2, edge - w / 2), "no edge line down the landing");
            Assert.That(j.SweetEndS, Is.GreaterThan(j.LandingS + j.LandingLength / 3), "past where ClearSpeed lands");
        }

        [Test]
        public void TheNearestJumpsArePackedFirst()
        {
            var edits = new System.Collections.Generic.List<ITerrainEdit>
            {
                JumpShape.Build(JumpSize.Small, 500, 0, 0, 15), JumpShape.Build(JumpSize.Large, 0, 0, 0, 15),
                JumpShape.Build(JumpSize.Medium, 200, 0, 0, 15),
            };
            var dst = new double[2 * JumpShape.PackedLength];
            Assert.AreEqual(2, JumpShape.PackNearest(edits, 0, 0, dst, 2));
            Assert.AreEqual(0, dst[0], "the Large at the origin first");
            Assert.AreEqual(200, dst[JumpShape.PackedLength], "then the Medium; the far Small is left out");
        }
    }
}
