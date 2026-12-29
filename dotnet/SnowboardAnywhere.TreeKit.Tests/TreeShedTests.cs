using System;
using System.IO;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Game.Trees.Kit;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.TreeKit.Tests
{
    /// <summary>
    /// The trees shed the storm's snow through the day (<see cref="TreeSnowDay.OfDay"/>'s Keep, docs/research/canopy-snow.md
    /// section 4): the doc's table at its wind, none while it snows, a storm that ends in the session on its own clock, faster
    /// in more wind, each tree at its own rate (the shader's), and the rime staying.
    /// </summary>
    public class TreeShedTests
    {
        static double Keep(SnowDay day, double hour, double clear, double wind = TreeSnowDay.ReferenceWind,
            double since = double.PositiveInfinity) =>
            TreeSnowDay.OfDay(1, day, 2, hour, clear, wind, since).Keep;

        /// <summary>the doc's table: the share of the storm's load left at 9, 13 and 16 h, within 2 %</summary>
        [TestCase(SnowDay.fresh, 0.1, 0.84, 0.57, 0.40, TestName = "a cold cloudy day")]
        [TestCase(SnowDay.mid, 1, 0.84, 0.40, 0.05, TestName = "a clear mid-winter day")]
        [TestCase(SnowDay.spring, 1, 0.84, 0.27, 0.01, TestName = "a clear spring day")]
        public void KeepsTheDocsShare(SnowDay day, double clear, double at9, double at13, double at16)
        {
            Assert.That(TreeSnowDay.ReferenceWind, Is.EqualTo(2.6).Within(1e-9), "the doc's 0.06 / h is the wind rule at 2.6 m/s");
            Assert.That(Keep(day, 9, clear), Is.EqualTo(at9).Within(0.02), "9:00");
            Assert.That(Keep(day, 13, clear), Is.EqualTo(at13).Within(0.02), "13:00");
            Assert.That(Keep(day, 16, clear), Is.EqualTo(at16).Within(0.02), "16:00");
        }

        [Test]
        public void FullWhileItSnows() => Assert.That(Keep(SnowDay.mid, 16, 1, since: 0), Is.EqualTo(1));

        /// <summary>the night's storm ends at 7: nothing sheds before, and after midnight it reads as the next night's storm</summary>
        [TestCase(6.5)] [TestCase(3)] [TestCase(0)]
        public void FullBeforeSeven(double hour) => Assert.That(Keep(SnowDay.mid, hour, 1), Is.EqualTo(1));

        [Test]
        public void AStormThatEndsInTheSessionStartsItsOwnClock()
        {
            var clock = new StormClock();
            Assert.That(clock.Step(false, 1), Is.EqualTo(double.PositiveInfinity), "no storm yet: the hour rule");
            clock.Step(true, 1);
            for (int t = 0; t < 300; t++) clock.Step(false, StormClock.StandInHoursPerSecond);
            Assert.That(clock.Hours, Is.EqualTo(1).Within(1e-9), "five minutes is an hour of shedding");
            double session = Keep(SnowDay.mid, 16, 1, since: clock.Hours), night = Keep(SnowDay.mid, 16, 1);
            Assert.That(session, Is.GreaterThan(5 * night).And.LessThan(0.9),
                $"keeps {session:P0} at 4 pm, {night:P0} after a night storm");
            clock.Step(false, -5);
            clock.Step(false, double.NaN);
            Assert.That(clock.Hours, Is.EqualTo(1).Within(1e-9), "a bad step leaves it");
            Assert.That(clock.Step(true, 0), Is.EqualTo(0), "it snows again: full again");
        }

        /// <summary>
        /// Powder set with no storm in the session reads as a night storm that ended at 7: the trees of a powder morning
        /// are shedding by the afternoon
        /// </summary>
        [Test]
        public void APowderMorningShedsByTheAfternoon()
        {
            var am = TreeSnowDay.OfDay(1, SnowDay.mid, 2, 9, 0.7, 2);
            var pm = TreeSnowDay.OfDay(1, SnowDay.mid, 2, 16, 0.7, 2);
            Assert.That((am.Load, am.Storm), Is.EqualTo((pm.Load, pm.Storm)), "the load just after the storm is the day's");
            Assert.That(pm.Keep, Is.LessThan(0.5 * am.Keep));
        }

        [Test]
        public void MoreWindShedsFaster()
        {
            double[] keeps = new[] { 0, 1.65, 3.3, 6 }.Select(u => Keep(SnowDay.fresh, 13, 0.1, u)).ToArray();
            for (int i = 1; i < keeps.Length; i++) Assert.That(keeps[i], Is.LessThan(keeps[i - 1]), string.Join(" ", keeps));
            Assert.That(Keep(SnowDay.fresh, 13, 0.1, double.NaN), Is.EqualTo(keeps[0]), "a NaN wind is still air");
            Assert.That(Keep(SnowDay.fresh, 13, 0.1, -3), Is.EqualTo(keeps[0]), "so is a negative one");
            Assert.That(Keep(SnowDay.fresh, 16, 0, 3.3), Is.EqualTo(Math.Exp(-(0.03 + 3.3 * 3600 / 1.56e5) * 9)).Within(1e-12),
                "no sun through the cloud: cold and wind alone");
        }

        /// <summary>a fixed load (the stills' and the kit shots', Storm 0) draws the same whatever Keep is</summary>
        [Test]
        public void AFixedLoadDoesNotShed()
        {
            var full = new TreeSnowDay { Load = 1, Ghost = 0 };
            var shed = new TreeSnowDay { Load = 1, Ghost = 0, Keep = 0.05 };
            for (double h = 0; h < 1; h += 0.037) Assert.That(shed.LoadFor(h, 2800), Is.EqualTo(full.LoadFor(h, 2800)));
        }

        [Test]
        public void TheRimeStays()
        {
            double At(double hour) { var d = Day(TreeSnowDay.OfDay(1, SnowDay.fresh, 2, hour, 1, 3)); return d.LoadFor(0.3, 3700); }
            Assert.That(At(16), Is.EqualTo(At(9)).And.GreaterThan(0.99), "a snow ghost above the band at 9 am and 4 pm");
            double Below(double hour) => Day(TreeSnowDay.OfDay(1, SnowDay.fresh, 2, hour, 1, 3)).LoadFor(0.3, 2800);
            Assert.That(Below(16), Is.LessThan(Below(9) - 0.2), "a tree below it sheds");
        }

        /// <summary>some trees go bare first: the spread of loads over 200 trees widens through a clear day</summary>
        [Test]
        public void SomeTreesGoBareFirst()
        {
            double Spread(double hour)
            {
                var d = Day(TreeSnowDay.OfDay(1, SnowDay.mid, 2, hour, 1, 2));
                var loads = Enumerable.Range(0, 200).Select(i => d.LoadAt(i * 7.3 - 700, i % 13 * 11.1 + 40, 2800)).ToArray();
                return loads.Max() - loads.Min();
            }
            double r7 = Spread(7), r13 = Spread(13);
            Assert.That(r13, Is.GreaterThan(r7 + 0.1), $"load range {r7:F2} at 7 am, {r13:F2} at 1 pm");
        }

        /// <summary>
        /// The CPU load is the shader's: the second draw in integer bits (TreeKit.hlsl) is exactly ShedRate's double form for
        /// every 2^-24 step of the hash, and TreeSnowLoad sheds by the same formula
        /// </summary>
        [Test]
        public void TheRateIsTheShadersBitForBit()
        {
            var rng = new Random(7);
            for (int i = 0; i < 100_000; i++)
            {
                uint bits = (uint)rng.Next(1 << 24);
                double h = bits / 16777216.0, gpu = 0.7 + 0.6 * (((bits * 13u) & 0xFFFFFFu) / 16777216.0);
                Assert.That(TreeSnowDay.ShedRate(h), Is.EqualTo(gpu), $"bits {bits}");
            }
            string hlsl = File.ReadAllText(Path.Combine(Repo(), "unity", "Assets", "Game", "Trees", "Shaders", "TreeKit.hlsl"));
            StringAssert.Contains("float rate = 0.7 + 0.6 * (((bits * 13u) & 0xFFFFFFu) / 16777216.0);", hlsl);
            StringAssert.Contains("float load = _TreeSnow.x - _TreeStorm.x * (1.0 - pow(_TreeStorm.y, rate));", hlsl);
            StringAssert.Contains("return float2(max(saturate(load * (0.85 + 0.3 * h)), g), g);", hlsl);
        }

        internal static TreeSnowDay Day(in TreeSnowState s) =>
            new TreeSnowDay { Load = s.Load, Storm = s.Storm, Keep = s.Keep, Melt = s.Melt, Ghost = s.Ghost };

        internal static string Repo()
        {
            for (var d = new DirectoryInfo(TestContext.CurrentContext.TestDirectory); d != null; d = d.Parent)
                if (Directory.Exists(Path.Combine(d.FullName, "unity", "Assets"))) return d.FullName;
            throw new DirectoryNotFoundException("no unity/Assets above the test directory");
        }
    }
}
