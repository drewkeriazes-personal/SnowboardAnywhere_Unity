using System;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using NUnit.Framework;
using static SnowboardAnywhere.Sim.Tests.Plane;

namespace SnowboardAnywhere.Sim.Tests
{
    /// <summary>
    /// The paint on a park's run-ins as the terrain shader's table carries it: the speed check mark where a gliding rider
    /// picks up a jump's clear speed, the strokes down a rail's or box's run-up, and the rows the shader reads them from.
    /// </summary>
    public sealed class ParkMarksTests
    {
        const double Hill = 15;

        static double[] Row(IParkFeature f, int at)
        {
            var r = new double[JumpShape.PackedLength];
            f.Pack(r, 0);
            return r.AsSpan(at, 4).ToArray();
        }

        [Test]
        public void TheShaderReadsAsManyRowsAsArePacked()
        {
            string file = null;
            for (var d = new DirectoryInfo(AppContext.BaseDirectory); d != null && file == null; d = d.Parent)
            {
                string at = Path.Combine(d.FullName, "unity/Assets/Game/Terrain/Shaders/TerrainPark.hlsl");
                if (File.Exists(at)) file = at;
            }
            Assert.That(file, Is.Not.Null, "TerrainPark.hlsl");
            string hlsl = File.ReadAllText(file);
            Assert.That(int.Parse(Regex.Match(hlsl, @"#define PARK_ROWS (\d+)").Groups[1].Value) * 4, Is.EqualTo(JumpShape.PackedLength));
            Assert.That(hlsl, Does.Contain($"ln = _ParkJumps[r + {JumpShape.LaneRow / 4}]"), "the lane's row");
            Assert.That(hlsl, Does.Contain($"mk = _ParkJumps[r + {JumpShape.MarkRow / 4}]"), "the marks' row");
            Assert.That(double.Parse(Regex.Match(hlsl, @"#define PARK_LANE_EDGE ([\d.]+)").Groups[1].Value, CultureInfo.InvariantCulture),
                Is.EqualTo(TerrainEdits.LaneEdge), "the lane's soft edge, ridden and drawn");
        }

        [Test]
        public void ARailOrBoxPacksItsLaneAndItsRunUpWhereTheShaderReadsThem([Values] JibType type)
        {
            var j = JibShape.Build(type, JibProfile.Flat, 6, 0, 0, 0, 12, 0);
            var lane = Row(j, JumpShape.LaneRow);
            Assert.That(lane[1], Is.EqualTo(JibShape.LaneHalf));
            Assert.That(lane[2], Is.EqualTo(-JibShape.LaneLeadMin));
            var marks = Row(j, JumpShape.MarkRow);
            Assert.That(marks[0], Is.EqualTo(-JibShape.MarkRunUp), "strokes from");
            Assert.That(marks[1], Is.EqualTo(-JibShape.MarkGap), "strokes to, short of the feature");
            Assert.That(marks[2], Is.EqualTo(JumpShape.NoMark), "no speed check");
            Assert.That(marks[3], Is.GreaterThan(j.HalfTop), "the end line reaches past the top's sides");
        }

        [Test]
        public void AJumpPacksItsSpeedCheckAndNoStrokes([Values] JumpSize size)
        {
            var j = JumpShape.Build(size, 0, 0, 0, Hill);
            var marks = Row(j, JumpShape.MarkRow);
            Assert.That(marks[2], Is.EqualTo(-j.DropMark));
            Assert.That(marks[3], Is.EqualTo(0), "no end line, so no strokes");
        }

        /// <summary>a rider let go at the mark, no input, comes over the lip near its clear speed and lands clean</summary>
        // on the gentlest hills the glide gets a rider up to a bigger jump's speed only from hundreds of metres back
        [TestCase(JumpSize.Small, 7)]
        [TestCase(JumpSize.Small, 13)]
        [TestCase(JumpSize.Small, 15)]
        [TestCase(JumpSize.Small, 18)]
        [TestCase(JumpSize.Medium, 8)]
        [TestCase(JumpSize.Medium, 10)]
        [TestCase(JumpSize.Medium, 13)]
        [TestCase(JumpSize.Medium, 15)]
        [TestCase(JumpSize.Medium, 18)]
        [TestCase(JumpSize.Large, 10)]
        [TestCase(JumpSize.Large, 13)]
        [TestCase(JumpSize.Large, 15)]
        [TestCase(JumpSize.Large, 18)]
        public void AStraightGlideFromTheMarkLandsTheJump(JumpSize size, double hill)
        {
            var j = JumpShape.Build(size, 0, 0, 0, hill);
            GlideFromTheMark(j, ParkPlane.Falling(hill));
        }

        /// <summary>ground falling at 13 deg from the jump's run-in down, and at `above` deg over it, eased from one to the other</summary>
        static ParkPlane Approach(double above)
        {
            double a = Math.Tan(above * Math.PI / 180), b = Math.Tan(Hill13 * Math.PI / 180);
            double Ease(double y) => (1 + Math.Tanh((y + 12) / 4)) / 2;
            return new ParkPlane((x, y) => -a * y - (b - a) * (y / 2 + 2 * Math.Log(Math.Cosh((y + 12) / 4))),
                (x, y) => (0, -a - (b - a) * Ease(y)));
        }
        const double Hill13 = 13;

        [Test]
        public void TheMarkCountsAnApproachUnlikeTheJumpsHill([Values] JumpSize size, [Values(10, 18)] double above)
        {
            var g = Approach(above);
            GlideFromTheMark(JumpLine.At(g, 0, 0, 0, size, out _), g);
        }

        [Test]
        public void NoMarkWhereTheApproachNeverGetsHimThere() =>
            Assert.That(JumpLine.At(Approach(0), 0, 0, 0, JumpSize.Medium, out _).DropMark, Is.NaN);

        static void GlideFromTheMark(JumpShape j, ParkPlane g)
        {
            Assert.That(j.DropMark, Is.GreaterThan(5).And.LessThan(250));
            g.Edits = new TerrainEdits();
            g.Edits.Add(j);
            var r = new Rider(g, null) { PressMode = PressMode.Off };
            r.Surface.Groomed = 1;
            j.PointAt(-j.DropMark, out double x, out double y);
            r.Reset(x, y, j.Heading);
            LandingQuality? landed = null;
            double lip = 0, down = double.NaN;
            r.Landed += l => landed ??= l.Quality;
            var idle = input();
            for (double t = 0; t < 90 && double.IsNaN(down); t += DT)
            {
                bool was = r.OnGround;
                r.Update(DT, idle);
                j.Local(r.X, r.Y, out double s, out _);
                if (r.OnGround && s < j.LipS) lip = Geom2D.Length(r.Vx, r.Vy);
                if (!was && r.OnGround && s > j.LipS) down = s;
            }
            TestContext.WriteLine($"{j.Size} on {j.HillDeg:F1} deg: from {j.DropMark:F0} m, lip {lip:F2} m/s " +
                $"(clear {j.ClearSpeed:F2}), down at {down:F1}, {landed}");
            Assert.That(lip, Is.EqualTo(j.ClearSpeed).Within(0.05 * j.ClearSpeed));
            Assert.That(down, Is.InRange(j.LandingS, j.RunOutS));
            Assert.That(landed, Is.EqualTo(LandingQuality.Clean));
        }

        [Test]
        public void AFeatureAboveCloserThanTheMarkTakesItAway()
        {
            var above = JumpShape.Build(JumpSize.Small, 0, 0, 0, Hill);
            double drop = JumpShape.Build(JumpSize.Medium, 0, 0, 0, Hill).DropMark;
            var near = JumpShape.Build(JumpSize.Medium, 0, above.EndS + drop - 5, 0, Hill);
            var far = JumpShape.Build(JumpSize.Medium, 0, above.EndS + drop + 5, 0, Hill);
            near.JoinLane(above);
            far.JoinLane(above);
            Assert.That(near.DropMark, Is.NaN);
            Assert.That(near.LaneLead, Is.EqualTo(Math.Max(near.Lead, drop - 5)).Within(1e-9), "no mark: up to the one above");
            Assert.That(Row(near, JumpShape.MarkRow)[2], Is.EqualTo(JumpShape.NoMark));
            Assert.That(far.DropMark, Is.EqualTo(drop).Within(1e-9));
        }

        [Test]
        public void AMarkIsNeverPaintedOnAnotherLinesSnow()
        {
            var j = JumpShape.Build(JumpSize.Medium, 0, 0, 0, Hill);
            var beside = JumpShape.Build(JumpSize.Small, 60, -j.DropMark, 0, Hill);
            j.KeepMarkOff(new ITerrainEdit[] { j, beside });
            Assert.That(j.DropMark, Is.Not.NaN, "another line's jump off to the side");
            var under = JumpShape.Build(JumpSize.Small, 0, -j.DropMark - 5, 0, Hill);
            j.KeepMarkOff(new ITerrainEdit[] { j, under });
            Assert.That(j.DropMark, Is.NaN, "on the snow of a jump above");
            Assert.That(j.LaneLead, Is.EqualTo(j.Lead), "and no lane up to where it was");
        }
    }
}
