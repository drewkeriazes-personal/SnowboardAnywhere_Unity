using System;
using System.Linq;
using NUnit.Framework;

namespace SnowboardAnywhere.Sim.Tests
{
    /// <summary>
    /// How hard a press or a butter is in Realistic: each cause makes it harder, none of it is chance, an easy one stays easy and the
    /// hardest is still a thumb's to save.
    /// </summary>
    public sealed class BalanceTaskTests
    {
        /// <summary>the mean difficulty of the first second of a press, or of the time he is in it</summary>
        static double Hard(double v, On on = On.Groomer, bool butter = false, double bumps = 0.15, double slope = SwingHands.Slope, bool sw = false)
        {
            var ground = on == On.Moguls ? new MogulPlane(slope, bumps, MogulShape.Default) : (IGround)new PlaneGround(slope);
            var h = new SwingHands(v, SnowTriggers.Dig, on, slope: slope, ground: ground) { Raw = true };
            h.R.Y = on == On.Moguls ? 0 : -1; h.R.Z = ground.groundHeight(0, h.R.Y); h.R.Switch = sw;
            // past the smooth run-in
            while (on == On.Moguls && h.R.Y > -20) { Keep(h, v); h.Step(); }
            var thumb = Balancer.Expert.Fresh();
            double sum = 0; int n = 0;
            for (int i = 0; i < 180; i++)
            {
                Keep(h, v);
                h.Press(1); h.R2 = butter ? 0.8 : 0; h.Y = h.R.Pressing ? thumb.Push(h.R.PressBalance) : 0;
                h.Step();
                if (h.R.Pressing && h.R.PressT > 0) { sum += h.R.Difficulty; n++; }
                Assert.That(h.R.Difficulty, Is.InRange(1 - 0.16, BalanceTask.Most));
            }
            return sum / n;
        }

        static void Keep(SwingHands h, double v)
        {
            double k = v / Math.Max(1, Geom2D.Length(h.R.Vx, h.R.Vy));
            h.R.Vx *= k; h.R.Vy *= k;
        }

        [Test]
        public void EachCauseMakesItHarder()
        {
            double easy = Hard(5), fast = Hard(22);
            Assert.That(easy, Is.InRange(0.84, 1.1), "a slow press on a groomer");
            Assert.That(fast, Is.GreaterThan(1.5 * easy), "speed");
            Assert.That(Hard(15, On.Moguls), Is.GreaterThan(1.3 * Hard(15)), "bumps");
            Assert.That(Hard(10, On.Powder), Is.GreaterThan(1.1 * Hard(10)), "powder");
            Assert.That(Hard(10, On.Ice), Is.GreaterThan(1.15 * Hard(10)), "ice");
            Assert.That(Hard(10, slope: 35), Is.GreaterThan(1.1 * Hard(10)), "pitch");
            Assert.That(Hard(10, butter: true), Is.GreaterThan(1.05 * Hard(10)), "turning");
            Assert.That(Hard(10, sw: true), Is.EqualTo(1.1 * Hard(10)).Within(0.05), "switch");
        }

        [Test]
        public void SmoothSnowIsNotRough()
        {
            var h = Balancer.Expert.Hold(0, 22, On.Groomer, true, 3).h;
            Assert.That(h.R.Task.Rough, Is.LessThan(0.1), "turning at speed is no bump");
        }

        /// <summary>on a groomer, as crud shakes the line itself about</summary>
        [Test]
        public void TheSameLineIsTheSameBalanceWhateverTheDice()
        {
            double[] Ride(int seed)
            {
                var h = new SwingHands(12, SnowTriggers.Dig, seed: seed) { Raw = true };
                return Enumerable.Range(0, 240).Select(_ => { h.Press(1); h.Step(); return h.R.PressBalance; }).ToArray();
            }
            var one = Ride(1);
            Assert.That(one.Max(Math.Abs), Is.GreaterThan(0.1));
            for (int seed = 2; seed < 6; seed++) Assert.That(Ride(seed), Is.EqualTo(one));
        }

        [Test]
        public void NoOneBumpThrowsHimFromBalanced()
        {
            for (int line = 0; line < 6; line++)
            {
                double was = 0;
                var h = new SwingHands(18, SnowTriggers.Dig, On.Moguls) { Raw = true };
                h.R.X = 1.7 * line; h.R.PressEnded += e => Assert.That(e.How == PressEnd.Clean || Math.Abs(was) > 0.6, $"thrown from {was:0.00}");
                for (int i = 0; i < 600 && !(h.R.Crashed > 0); i++) { was = h.R.PressBalance; h.Press(1); h.Step(); }
            }
        }

        [Test]
        public void EasyStaysEasyAndHardIsAMoment()
        {
            Assert.That(Balancer.Sloppy.Holds(5, On.Groomer, true, 10), Is.EqualTo(10).Within(0.1), "anyone holds a slow butter on a groomer");
            double sloppy = Balancer.Sloppy.Holds(22, On.Moguls, true, 10, bumps: 0.15), expert = Balancer.Expert.Holds(22, On.Moguls, true, 10, bumps: 0.15);
            Assert.That(sloppy, Is.LessThan(2), "50 mph over bumps");
            Assert.That(expert, Is.InRange(2 * sloppy, 8), "the best hold it for a while");
        }

        [Test]
        public void ArcadeAndPressBalanceOffHaveNoDifficulty([Values] bool arcade)
        {
            var h = new SwingHands(20, SnowTriggers.Dig, On.Moguls, arcade ? PressMode.On : PressMode.Off);
            if (arcade) h.R.JumpMode = JumpMode.Arcade;
            for (int i = 0; i < 200; i++) { h.Press(1); h.Step(); Assert.That(h.R.Difficulty, Is.EqualTo(1)); }
        }
    }
}
