using System;
using System.Linq;
using NUnit.Framework;
using static SnowboardAnywhere.Sim.Tests.Plane;

namespace SnowboardAnywhere.Sim.Tests
{
    /// <summary>The numbers the snow triggers are tuned by, printed for each option next to today's brake; run by name.</summary>
    [Explicit("prints tables")]
    public class SwingMeasure
    {
        static readonly double[] Speeds = { 5, 10, 15, 20, 25 };
        static readonly On[] Snows = { On.Groomer, On.Ice, On.Powder, On.Moguls };

        static string Stop(double v, SnowTriggers how, On on, double travel, bool right = false)
        {
            var h = new SwingHands(v, how, on);
            double x = h.R.X, y = h.R.Y, d = 0, turned = 0;
            h.Each = s => { if (right) s.R2 = travel; else s.L2 = travel; };
            while (h.T < 15 && h.R.Speed > 0.5 && h.R.Crashed <= 0)
            {
                h.Step(); d += Math.Sqrt((h.R.X - x) * (h.R.X - x) + (h.R.Y - y) * (h.R.Y - y)); x = h.R.X; y = h.R.Y;
                if (h.R.Speed > 3) turned = h.Turned;
            }
            return h.R.Crashed > 0 ? "FALL " + h.Falls[0] : h.T >= 15 ? "no stop" : $"{f(d, 1)}m {f(h.T, 1)}s {f(turned, 0)}'";
        }

        [Test]
        public void Stops()
        {
            foreach (var on in Snows)
                foreach (var v in Speeds)
                    TestContext.WriteLine($"{on,-8}{v,3} | classic {Stop(v, SnowTriggers.Classic, on, 1),-18} | swing .72 {Stop(v, SnowTriggers.Swing, on, 0.72),-18} 1 {Stop(v, SnowTriggers.Swing, on, 1, true),-18} | dig .72 {Stop(v, SnowTriggers.Dig, on, 0.72),-18} 1 {Stop(v, SnowTriggers.Dig, on, 1, true),-18}");
        }

        static string Check(double v, SnowTriggers how, On on, double travel)
        {
            var h = new SwingHands(v, how, on);
            var coast = new SwingHands(v, how, on).Ride(1.5);
            double most = 0;
            h.Ride(1.5, s => { s.L2 = s.T < 0.5 ? travel : 0; most = Math.Max(most, Math.Abs(s.Off)); });
            return h.Falls.Count > 0 ? "FALL" : $"-{f(coast.R.Speed - h.R.Speed, 1)} {f(most, 0)}' line {f(h.Turned, 0)}'";
        }

        [Test]
        public void Checks()
        {
            foreach (var on in Snows)
                foreach (var v in Speeds)
                    foreach (var how in new[] { SnowTriggers.Classic, SnowTriggers.Swing, SnowTriggers.Dig })
                        TestContext.WriteLine($"{on,-8}{v,3} {how,-8}" + string.Join(" | ", new[] { 0.4, 0.5, 0.6, 0.72, 0.85, 1 }.Select(t => $"{t}: {Check(v, how, on, t),-20}")));
        }
    }
}
