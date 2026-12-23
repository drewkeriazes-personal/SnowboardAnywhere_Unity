using System;
using NUnit.Framework;

namespace SnowboardAnywhere.Sim.Tests
{
    /// <summary>
    /// The terrain shader's park table (<see cref="JumpShape.Pack"/>, read by unity/Assets/Game/Terrain/Shaders/TerrainPark.hlsl):
    /// read back the way the shader reads it, it gives each jump's exact slope (not the flat hill's), its dye lines run
    /// cross the lip and the knuckle of every size and nothing else, and its groomed lane takes in the in-run.
    /// </summary>
    public class ParkShaderTests
    {
        static readonly JumpSize[] Sizes = { JumpSize.Small, JumpSize.Medium, JumpSize.Large };
        /// <summary>where TerrainPark.hlsl's ParkAt reads the deck's start (the fourth piece's), the dye, the widths and the lane</summary>
        const int Floor = 8 + 4 * 3, DyeRow = 8 + 4 * JumpProfile.Pieces, Wide = DyeRow + 4, LaneRow = JumpShape.LaneRow;
        const double Foot = 0.25, LaneEdge = JumpShape.LaneEdge; // TerrainPark.hlsl's PARK_FOOT and PARK_LANE_EDGE

        /// <summary>TerrainPark.hlsl's ParkAt for one packed jump, line for line but for the spray's noise: the slope, built or not, the dye's bands, the lane</summary>
        static bool Read(double[] r, double px, double py, double pix, out double gx, out double gy, out double dye, out double lane)
        {
            gx = 0; gy = 0; dye = 0; lane = 0;
            double dx = px - r[0], dy = py - r[1], s = dx * r[2] + dy * r[3], t = dx * r[3] - dy * r[2];
            if (s <= r[LaneRow + 2] || s >= r[LaneRow + 3] || Math.Abs(t) >= r[LaneRow + 1]) return false;
            lane = SmoothStep(0, LaneEdge, Math.Min(Math.Min(s - r[LaneRow + 2], r[LaneRow + 3] - s), r[LaneRow + 1] - Math.Abs(t)));
            if (s <= 0 || s >= r[6] || Math.Abs(t) >= r[7]) return false;
            int i = 0;
            for (int q = 1; q < JumpProfile.Pieces; q++) if (s >= r[8 + 4 * q]) i = q;
            int p = 8 + 4 * i;
            double u = s - r[p], k = r[p + 3], a = r[p + 2];
            double along = Math.Tan(a + k * u) + r[4];
            double rise = Math.Abs(k) < 1e-6 ? Math.Tan(a) * u : (Math.Log(Math.Cos(a)) - Math.Log(Math.Cos(a + k * u))) / k;
            double h = r[p + 1] + rise + r[4] * s;
            double fu = Math.Min(1, Math.Max(0, (s - r[Floor]) / r[LaneRow]));
            double b = fu * fu * (3 - 2 * fu), db = 6 * fu * (1 - fu) / r[LaneRow];
            double fan = s > r[DyeRow + 1] ? JumpShape.LandingFan : 0;
            double hw = r[5] + (r[Wide] - r[5]) * b + fan * (s - r[DyeRow + 1]), kw = r[Wide + 1] + (r[Wide + 2] - r[Wide + 1]) * b;
            double sr = JumpShape.KickerShoulder + (JumpShape.DeckShoulder - JumpShape.KickerShoulder) * b;
            h -= Side(Math.Abs(t) - hw, kw, sr, out double dd, out double dk, out double dr);
            if (h <= 0) return false;
            double hs = along + dd * ((r[Wide] - r[5]) * db + fan)
                - (dk * (r[Wide + 2] - r[Wide + 1]) + dr * (JumpShape.DeckShoulder - JumpShape.KickerShoulder)) * db;
            double ht = -dd * Math.Sign(t);
            double fade = SmoothStep(0, Foot, h);
            gx = (hs * r[2] + ht * r[3]) * fade; gy = (hs * r[3] - ht * r[2]) * fade;
            double onTop = Math.Abs(t) <= hw ? 1 : 0, w = r[DyeRow + 2];
            double leg = s <= r[DyeRow] && s >= r[DyeRow] - r[DyeRow + 3] ? Band(Math.Abs(t), hw - w, 0.8 * w, pix) : 0;
            dye = Math.Max(leg, Math.Max(Band(s, r[DyeRow] - w, w, pix), Band(s, r[DyeRow + 1], w, pix))) * onTop;
            return true;
        }

        static double Side(double d, double k, double r, out double dd, out double dk, out double dr)
        {
            dd = 0; dk = 0; dr = 0;
            if (d <= 0) return 0;
            if (d < r * k) { dd = d / r; dr = -d * d / (2 * r * r); return d * d / (2 * r); }
            dd = k; dk = d - r * k; dr = -k * k / 2;
            return d * k - 0.5 * r * k * k;
        }

        static double SmoothStep(double a, double b, double x)
        {
            double f = Math.Min(1, Math.Max(0, (x - a) / (b - a)));
            return f * f * (3 - 2 * f);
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
                    bool on = Read(r, x, y, 0.01, out double gx, out double gy, out _, out _);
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
        public void TheDyeCrossesTheLipAndTheKnuckleOnly([ValueSource(nameof(Sizes))] JumpSize size)
        {
            var j = JumpShape.Build(size, 0, 0, 0, 15); // heading north: s is y, t is x
            var r = Packed(j);
            double w = JumpShape.DyeWidth, kick = j.Spec.Width / 2, deck = j.Spec.LandingWidth / 2;
            double Dye(double s, double t) { Read(r, t, s, 0.01, out _, out _, out double d, out _); return d; }
            foreach (double t in new[] { -kick + 0.4, 0, kick - 0.4 })
            {
                Assert.AreEqual(1, Dye(j.LipS - w / 2, t), $"the lip's band, across at {t}");
                Assert.AreEqual(0, Dye(j.LipS + 1, t), "the deck behind the lip is snow");
                Assert.AreEqual(0, Dye(j.LipS - w - 0.2, t), "the face below the lip's band is snow");
            }
            foreach (double t in new[] { -deck + 0.4, 0, deck - 0.4 })
                Assert.AreEqual(1, Dye(j.KnuckleS, t), $"the knuckle's band, across the deck's width at {t}");
            double face = j.LipS - 1;
            Assert.AreEqual(0, Dye(face, kick), "no line down the kicker's edges: no U round the takeoff");
            Assert.AreEqual(0, Dye(face, -kick));
            Assert.AreEqual(1, Dye(j.LipS - 0.6, kick - 0.2), "but a short leg up from each corner");
            Assert.AreEqual(0, Dye(j.LipS - JumpShape.DyeCorner - 0.3, kick - 0.2), "which ends there");
            Assert.AreEqual(0, Dye((j.LipS + j.KnuckleS) / 2, deck), "no box round the deck");
            Assert.AreEqual(0, Dye(j.LandingS + j.LandingLength / 2, 0), "nor a line across the landing");
        }

        [Test]
        public void TheLaneIsGroomedFromTheInRunToPastTheRunOut([ValueSource(nameof(Sizes))] JumpSize size)
        {
            var j = JumpShape.Build(size, 0, 0, 0, 15);
            var r = Packed(j);
            double Lane(double s, double t) { Read(r, t, s, 0.01, out _, out _, out _, out double l); return l; }
            Assert.That(j.Lead, Is.InRange(JumpShape.MinLead, JumpShape.MaxLead));
            Assert.AreEqual(1, Lane(-j.Lead + LaneEdge + 0.1, 0), "the in-run");
            Assert.That(j.LaneLead, Is.GreaterThanOrEqualTo(j.DropMark + LaneEdge), "up past the speed check mark");
            Assert.AreEqual(1, Lane(-j.DropMark, 0), "a rider on the mark stands on groomed snow");
            Assert.AreEqual(1, Lane(j.LipS, j.Spec.LandingWidth / 2 + 1), "beside the kicker");
            Assert.AreEqual(1, Lane(j.EndS + JumpShape.LaneTail - LaneEdge - 0.1, 0), "past the run-out");
            Assert.AreEqual(0, Lane(-j.LaneLead - 0.1, 0), "above the lane: the run's own snow");
            Assert.AreEqual(0, Lane(j.KnuckleS, r[LaneRow + 1] + 0.1), "beside the lane");
            // the in-run is what reaching the clear speed from a standstill takes: faster jumps get longer in-runs
            double small = JumpShape.Build(JumpSize.Small, 0, 0, 0, 15).Lead;
            Assert.That(JumpShape.Build(JumpSize.Large, 0, 0, 0, 15).Lead, Is.GreaterThan(small));
        }

        [Test]
        public void ALinesLanesJoinUpToTheJumpAbove()
        {
            var above = JumpShape.Build(JumpSize.Medium, 0, 0, 0, 15); // heading north
            var next = JumpShape.Build(JumpSize.Medium, 0, 90, 0, 15);
            var far = JumpShape.Build(JumpSize.Medium, 0, 90 + JumpShape.MaxJoin + above.EndS, 0, 15);
            next.JoinLane(above);
            far.JoinLane(above);
            Assert.AreEqual(90 - above.EndS, next.LaneLead, 1e-9, "groomed from the run-out above");
            Assert.AreEqual(Math.Max(far.Lead, far.DropMark + LaneEdge), far.LaneLead, "too far: its own in-run, up to its mark");
            var r = Packed(next);
            Read(r, 0, above.EndS + 0.5 * JumpShape.LaneTail, 0.01, out _, out _, out _, out double lane);
            Assert.AreEqual(1, lane, "the gap between them is groomed");
        }

        [Test]
        public void ARailOrBoxIsGroomedButLeavesItsShapeToTheChunks()
        {
            var j = JibShape.Build(JibType.Box, JibProfile.Flat, 6, 0, 0, 0, 12, 0); // heading north
            var r = new double[JumpShape.PackedLength];
            j.Pack(r, 0);
            double Lane(double s, double t, out double gy) { Read(r, t, s, 0.01, out _, out gy, out double dye, out double l); return l + dye; }
            Assert.AreEqual(1, Lane(3, 0, out double gy), "groomed along the box");
            Assert.AreEqual(0, gy, "no slope from the table: the chunks carry an unshaded edit");
            Assert.AreEqual(1, Lane(-JibShape.LaneLeadMin + LaneEdge + 0.1, 0, out _), "the in-run");
            Assert.AreEqual(1, Lane(j.PlanLength + JibShape.OutPad, JibShape.LaneHalf - LaneEdge - 0.1, out _), "the outrun");
            Assert.AreEqual(0, Lane(3, JibShape.LaneHalf + 0.1, out _), "beside the lane");
            Assert.AreEqual(0, Lane(-JibShape.LaneLeadMin - 0.1, 0, out _), "above the in-run");
        }

        [Test]
        public void ALinesJumpsRailsAndBoxesShareOneLane()
        {
            var jump = JumpShape.Build(JumpSize.Small, 0, 0, 0, 15);
            var rail = JibShape.Build(JibType.Rail, JibProfile.Down, 8, 0, jump.EndS + 30, 0, 15, 0);
            var next = JumpShape.Build(JumpSize.Small, 0, jump.EndS + 90, 0, 15);
            rail.JoinLane(jump);
            next.JoinLane(rail);
            Assert.AreEqual(30, rail.LaneLead, 1e-9, "the rail's lane reaches up to the jump's run-out");
            rail.LaneEnd(out _, out double railEnd);
            Assert.AreEqual(jump.EndS + 90 - railEnd, next.LaneLead, 1e-9, "the next jump's up to the rail's outrun");
            Assert.That(JumpShape.PackNearest(new ITerrainEdit[] { jump, rail, next }, 0, 0, new double[3 * JumpShape.PackedLength], 3),
                Is.EqualTo(3), "rails and boxes take a row in the table");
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
