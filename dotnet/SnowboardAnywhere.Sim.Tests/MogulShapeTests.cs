using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;

namespace SnowboardAnywhere.Sim.Tests
{
    /// <summary>
    /// The mogul shape knobs (<see cref="MogulShape"/>): parsing over the default shape, the ported field untouched, the
    /// slope still the height's derivative with every knob on, and each knob doing what it says on a plane against TS's
    /// field (<see cref="MogulShape.Ported"/>).
    /// </summary>
    public class MogulShapeTests
    {
        const double Deg = 30, Amp = 1;
        static readonly double FallY = -Math.Tan(Deg * Math.PI / 180); // a plane falling to -y

        [Test]
        public void ParsesAnySubsetAndClamps()
        {
            var s = MogulShape.Parse("ported,drop=0.5, Height=1.4,shelf=2");
            Assert.That((s.Height, s.Variety, s.Skew, s.Drop, s.Wander, s.Shelf, s.Tight),
                Is.EqualTo((1.4, 0.3, 0.0, 0.5, 0.0, MogulShape.MaxShelf, 0.0)));
            Assert.That(MogulShape.Parse("skew=2,drop=3").Skew, Is.EqualTo(MogulShape.MaxSkew));
            Assert.That(MogulShape.Parse("skew=2,drop=3").Drop, Is.EqualTo(MogulShape.MaxDrop));
            Assert.Throws<FormatException>(() => MogulShape.Parse("tall=2"));
            Assert.Throws<FormatException>(() => MogulShape.Parse("height=big"));
            Assert.Throws<FormatException>(() => MogulShape.Parse("height=NaN"));
            Assert.Throws<FormatException>(() => MogulShape.Parse("shelf=Infinity"));
            Assert.Throws<FormatException>(() => MogulShape.Parse("ported=1"));
        }

        [Test]
        public void NoOptionIsTheDefaultAndKnobsGoOverIt()
        {
            Assert.That(MogulShape.Parse(null), Is.SameAs(MogulShape.Default));
            Assert.That(MogulShape.Parse(" "), Is.SameAs(MogulShape.Default));
            Assert.That(MogulShape.Parse("ported,shelf=0.7,tight=0.7,variety=0.4,wander=0.15,skew=0.3").ToString(),
                Is.EqualTo(MogulShape.Default.ToString()), "the default is the preset Drew rode");
            var d = MogulShape.Default;
            var s = MogulShape.Parse("height=1.4");
            Assert.That((s.Height, s.Variety, s.Skew, s.Drop, s.Wander, s.Shelf, s.Tight),
                Is.EqualTo((1.4, d.Variety, d.Skew, d.Drop, d.Wander, d.Shelf, d.Tight)), "a knob over the default");
            Assert.That(MogulShape.Parse("PORTED").ToString(), Is.EqualTo(MogulShape.Ported.ToString()), "TS's field");
            Assert.That(MogulShape.Parse("height=1.4,ported").ToString(), Is.EqualTo(MogulShape.Ported.ToString()), "a later word wins");
        }

        [Test]
        public void KnobsAtTheirPortedValuesLeaveTheFieldBitForBit()
        {
            var ported = Field(MogulShape.Ported);
            Assert.That(Field(new MogulShape(1, MogulShape.PortedVariety, 0, 0, 0, 0, 0)), Is.EqualTo(ported));
        }

        [Test]
        public void SlopeIsTheHeightsDerivativeWithEveryKnobOn()
        {
            var shape = MogulShape.Parse("height=1.5,variety=0.7,skew=0.8,drop=0.8,wander=0.3,shelf=1,tight=1");
            var o = new double[3];
            const double e = 1e-5;
            double worst = 0;
            for (double y = 0; y < 80; y += 0.37) for (double x = 0; x < 80; x += 0.53)
            {
                Moguls.mogulHeightGrad(shape, x, y, Amp, 0, FallY, 0, o);
                double dx = (H(shape, x + e, y) - H(shape, x - e, y)) / (2 * e), dy = (H(shape, x, y + e) - H(shape, x, y - e)) / (2 * e);
                worst = Math.Max(worst, Math.Max(Math.Abs(o[1] - dx), Math.Abs(o[2] - dy)) / (1 + Math.Abs(dx) + Math.Abs(dy)));
            }
            Assert.That(worst, Is.LessThan(1e-3));
        }

        [Test]
        public void DropMakesTheDownhillFacesTheSteepOnes()
        {
            double ported = FaceRatio(MogulShape.Ported);
            double dropped = FaceRatio(MogulShape.Parse("ported,drop=0.8"));
            Assert.That(ported, Is.InRange(0.85, 1.15), "the ported bumps are about symmetric down the fall line");
            Assert.That(dropped, Is.GreaterThan(1.3 * ported), "downhill faces steeper than uphill ones");
        }

        [Test]
        public void HeightAndVarietyRaiseTheTallestCrestsAndTheSteepestFaces()
        {
            var (crest, face) = Extremes(MogulShape.Ported);
            var (crest2, face2) = Extremes(MogulShape.Parse("ported,height=1.4,variety=0.6"));
            Assert.That(crest2, Is.GreaterThan(1.4 * crest));
            Assert.That(face2, Is.GreaterThan(1.3 * face));
        }

        [Test]
        public void ShelfTurnsTheFieldIntoAStaircase()
        {
            var (level, drop) = Stairs(MogulShape.Ported, 40);
            var (level2, drop2) = Stairs(MogulShape.Parse("ported,shelf=1"), 40);
            Assert.That(level2, Is.GreaterThan(1.3 * level), "more of the slope near level: the shelves");
            Assert.That(drop2, Is.GreaterThan(drop + 10), "steeper lips, degrees from horizontal");
        }

        /// <summary>over a 200 m square of a plane at `deg`: the share of ground within 12 degrees of level down the fall
        /// line, and the 99th percentile steepest descent in degrees from horizontal (shelves are full from 38 degrees)</summary>
        static (double level, double drop) Stairs(MogulShape shape, double deg)
        {
            var o = new double[3];
            var descent = new List<double>();
            double t = Math.Tan(deg * Math.PI / 180);
            for (double y = 0; y < 200; y += 0.4) for (double x = 0; x < 200; x += 0.4)
            {
                Moguls.mogulHeightGrad(shape, x, y, Amp, 0, -t, 0, o);
                descent.Add(t + o[2]); // the drop per metre walking downhill (-y), the plane's included
            }
            double flat = Math.Tan(12 * Math.PI / 180);
            return (descent.Count(d => Math.Abs(d) < flat) / (double)descent.Count, Math.Atan(Pct(descent, 0.99)) * 180 / Math.PI);
        }

        [Test]
        public void TightPacksMoreBumpsOnTheSteepOnly()
        {
            double steep = Crests(MogulShape.Ported, 40), gentle = Crests(MogulShape.Ported, 20);
            var tight = MogulShape.Parse("ported,tight=1");
            Assert.That(Crests(tight, 40), Is.GreaterThan(1.8 * steep), "about 1 / 0.6^2 as many bumps at 40 degrees");
            Assert.That(Crests(tight, 20), Is.EqualTo(gentle), "none below 25 degrees");
        }

        /// <summary>local maxima of the bumps (over +-1 m) in an 80 m square of a plane at `deg`</summary>
        static double Crests(MogulShape shape, double deg)
        {
            double t = Math.Tan(deg * Math.PI / 180), px = 0.25;
            int n = 320, count = 0;
            var h = new double[n * n];
            for (int j = 0; j < n; j++) for (int i = 0; i < n; i++) h[j * n + i] = Moguls.mogulHeight(shape, i * px, j * px, Amp, 0, -t, 0);
            for (int j = 4; j < n - 4; j++) for (int i = 4; i < n - 4; i++)
            {
                double v = h[j * n + i];
                bool peak = v > 0.1;
                for (int q = -4; q <= 4 && peak; q++)
                    for (int r = -4; r <= 4 && peak; r++) peak = (q == 0 && r == 0) || h[(j + q) * n + i + r] <= v;
                if (peak) count++;
            }
            return count;
        }

        static double H(MogulShape shape, double x, double y) => Moguls.mogulHeight(shape, x, y, Amp, 0, FallY, 0);

        static double[] Field(MogulShape shape)
        {
            var o = new double[3];
            var v = new List<double>();
            for (double y = 0; y < 60; y += 0.7) for (double x = 0; x < 60; x += 0.9)
            {
                Moguls.mogulHeightGrad(shape, x, y, Amp, 0, FallY, 0.4, o, (x + y) % 3 < 1 ? 0.7 : 0);
                v.AddRange(o);
            }
            return v.ToArray();
        }

        /// <summary>slopes down the fall line over a 200 m square: the 95th percentile of the faces falling away
        /// downhill over that of the faces rising</summary>
        static double FaceRatio(MogulShape shape)
        {
            var o = new double[3];
            var down = new List<double>();
            var up = new List<double>();
            for (double y = 0; y < 200; y += 0.4) for (double x = 0; x < 200; x += 0.4)
            {
                Moguls.mogulHeightGrad(shape, x, y, Amp, 0, FallY, 0, o);
                double along = -o[2]; // height change per metre downhill (-y)
                if (along < 0) down.Add(-along); else up.Add(along);
            }
            return Pct(down, 0.95) / Pct(up, 0.95);
        }

        /// <summary>the 99th percentile height and the 95th percentile slope (any direction) over a 200 m square</summary>
        static (double crest, double face) Extremes(MogulShape shape)
        {
            var o = new double[3];
            var h = new List<double>();
            var g = new List<double>();
            for (double y = 0; y < 200; y += 0.4) for (double x = 0; x < 200; x += 0.4)
            {
                h.Add(Moguls.mogulHeightGrad(shape, x, y, Amp, 0, FallY, 0, o));
                g.Add(Math.Sqrt(o[1] * o[1] + o[2] * o[2]));
            }
            return (Pct(h, 0.99), Pct(g, 0.95));
        }

        static double Pct(List<double> v, double p)
        {
            var s = v.OrderBy(x => x).ToArray();
            return s[Math.Min(s.Length - 1, (int)(s.Length * p))];
        }
    }
}
