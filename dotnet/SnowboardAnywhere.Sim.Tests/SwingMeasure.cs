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
                    TestContext.WriteLine($"{on,-8}{v,3} | classic {Stop(v, SnowTriggers.Classic, on, 1),-18}"
                        + $" | swing .72 {Stop(v, SnowTriggers.Swing, on, 0.72),-18} 1 {Stop(v, SnowTriggers.Swing, on, 1, true),-18} | dig .72 {Stop(v, SnowTriggers.Dig, on, 0.72),-18} 1 {Stop(v, SnowTriggers.Dig, on, 1, true),-18}");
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

        [Test]
        public void Tucks()
        {
            foreach (var on in Snows)
            {
                // both squeezed `late` apart, held, and let go `late` apart
                int n = 0, missed = 0; double start = 0, end = 0;
                foreach (var v in Speeds)
                    foreach (var late in new[] { 0, 0.02, 0.04, 0.06, 0.08, 0.1 })
                        foreach (var how in new[] { SnowTriggers.Swing, SnowTriggers.Dig })
                        {
                            bool tucked = false; double s0 = 0, e0 = 0;
                            new SwingHands(v, how, on).Ride(3, s =>
                            {
                                s.L2 = s.T > 0.3 && s.T < 2 ? 0.8 : 0; s.R2 = s.T > 0.3 + late && s.T < 2 + late ? 0.8 : 0;
                                tucked |= s.R.Triggers.Tucked;
                                if (s.T < 1.9) s0 = Math.Max(s0, Math.Abs(s.Off)); else e0 = Math.Max(e0, Math.Abs(s.Off));
                            });
                            n++; if (!tucked) missed++;
                            if (on != On.Moguls || late > 0) { start = Math.Max(start, s0); end = Math.Max(end, e0); }
                        }
                // left right left, `lap` s with both down
                int swings = 0, falseTucks = 0, falls = 0;
                foreach (var v in Speeds)
                    foreach (var lap in new[] { -0.1, 0, 0.05, 0.1, 0.15, 0.2 })
                        foreach (var hold in new[] { 0.25, 0.4, 0.7 })
                        {
                            bool tucked = false;
                            var h = new SwingHands(v, SnowTriggers.Dig, on).Ride(3 * hold + 1, s =>
                            {
                                int k = (int)(s.T / hold); double u = s.T - k * hold;
                                bool left = k < 4 && k % 2 == 0, was = k > 0 && k <= 4 && u < lap;
                                s.L2 = left || was && !left ? 0.8 : 0; s.R2 = !left && k < 4 || was && left ? 0.8 : 0;
                                if (lap < 0 && u > hold + lap) s.L2 = s.R2 = 0;
                                tucked |= s.R.Triggers.Tucked;
                            });
                            swings++; if (tucked) falseTucks++; if (h.Falls.Count > 0) falls++;
                        }
                TestContext.WriteLine($"{on,-8} tuck: {n} tries, {missed} missed, board moved {f(start, 1)}' going in, {f(end, 1)}' coming out | left-right: {swings} runs, {falseTucks} tucked, {falls} fell");
            }
        }

        [Test]
        public void Carves()
        {
            // the thumb thrown side to side round the rim or straight across, up to `off` degrees off level
            foreach (var on in new[] { On.Groomer, On.Ice, On.Powder })
                foreach (var off in new[] { 10.0, 20, 30, 40 })
                    foreach (var rim in new[] { false, true })
                    {
                        int runs = 0, pressed = 0, fell = 0, fell0 = 0;
                        foreach (var v in Speeds)
                            foreach (var half in new[] { 0.4, 0.6, 1.0, 1.6 })
                                foreach (var end in new[] { 1, -1 })
                                {
                                    bool p = false;
                                    Action<SwingHands> hands = s =>
                                    {
                                        double at = (s.T % (2 * half)) < half ? 1 : -1, u = s.T % half / 0.12;
                                        double a = off * D * end;
                                        s.X = at * Math.Cos(a); s.Y = Math.Sin(a);
                                        if (rim && u < 1 && s.T > half)
                                        {
                                            double w = Math.PI / 2 + at * (Math.PI / 2 - a * end) * (2 * u - 1) * -1;
                                            s.X = Math.Cos(w);
                                            s.Y = end * Math.Sin(w);
                                            s.Raw = false;
                                        }
                                        p |= s.R.Pressing;
                                    };
                                    var h = new SwingHands(v, SnowTriggers.Dig, on).Ride(6, hands);
                                    runs++; if (p) pressed++; if (h.Falls.Count > 0) fell++;
                                    if (new SwingHands(v, SnowTriggers.Dig, on).Ride(6, s => { hands(s); s.Y = 0; }).Falls.Count > 0) fell0++;
                                }
                        TestContext.WriteLine($"{on,-8} {off} off level{(rim ? ", round the rim" : "")}: {runs} runs, {pressed} pressed, {fell} fell ({fell0} with a level thumb)");
                    }
        }

        [Test]
        public void Butters()
        {
            foreach (var on in Snows)
                foreach (var v in new[] { 3.0, 5, 8, 10, 12, 15, 18, 20, 25 })
                {
                    string row = "";
                    foreach (var end in new[] { 1, -1 })
                        foreach (var aim in new[] { 110.0, 150 })
                        {
                            int n = 0, round = 0, fell = 0; double lost = 0, took = 0;
                            for (int seed = 1; seed <= 10; seed++)
                                foreach (var side in new[] { 1, -1 })
                                {
                                    double from = -1, done = -1;
                                    var h = new SwingHands(v, SnowTriggers.Dig, on, PressMode.On, seed);
                                    bool go = false;
                                    h.Ride(3, s =>
                                    {
                                        // weight on the end, the trigger once it is down, let go when he sees it past `aim`
                                        s.Y = s.T > 0.2 && s.Tricks.Count == 0 ? end * 0.95 : 0;
                                        if (s.T > 0.5 && from < 0) { from = s.T; go = true; }
                                        if (Math.Abs(s.R.Triggers.Turned) > aim * D) go = false;
                                        double t = go ? 1 : 0;
                                        s.L2 = side < 0 ? t : 0; s.R2 = side > 0 ? t : 0;
                                        if (s.Tricks.Count > 0 && done < 0) { done = s.T; took += done - from; }
                                    });
                                    n++; if (h.R.Switch && h.Tricks.Count == 1) round++; if (h.Falls.Count > 0) fell++;
                                    lost += v - h.R.Speed;
                                }
                            row += $" | {(end > 0 ? "nose" : "tail")} to {aim}: {round}/{n} {fell} fell {f(took / Math.Max(1, round))}s";
                        }
                    TestContext.WriteLine($"{on,-8}{v,3}{row}");
                }
        }

        [Test]
        public void Against()
        {
            // carving one way, he squeezes the other: the thumb goes back to the middle `late` s after, or never
            foreach (var on in Snows)
                foreach (var how in new[] { SnowTriggers.Swing, SnowTriggers.Dig })
                    TestContext.WriteLine($"{on,-8}{how,-6}" + string.Join(" | ", new[] { -0.1, 0, 0.05, 0.1, 0.15, 0.2, 9 }.Select(late =>
                    {
                        int n = 0, fell = 0, same = 0;
                        foreach (var v in Speeds)
                            foreach (var steer in new[] { 0.4, 0.7, 1 })
                                foreach (var pull in new[] { 0.5, 0.72, 1 })
                                {
                                    var h = new SwingHands(v, how, on).Ride(1.6, s =>
                                    {
                                        s.X = s.T < 0.8 + late ? steer : 0;
                                        s.L2 = s.T > 0.8 ? pull : 0;
                                    });
                                    var w = new SwingHands(v, how, on).Ride(1.6, s =>
                                    {
                                        s.X = s.T < 0.8 + late ? steer : 0;
                                        s.R2 = s.T > 0.8 ? pull : 0;
                                    });
                                    n++; if (h.Falls.Count > 0) fell++; if (w.Falls.Count > 0) same++;
                                }
                        return $"{late}: {fell}/{n} fell, into it {same}";
                    })));
        }

        [Test]
        public void DigTurns()
        {
            foreach (var on in Snows)
                foreach (var v in new[] { 6.0, 10, 15, 20, 25 })
                {
                    string Go(SnowTriggers how, double steer, double pull, float squat)
                    {
                        var h = new SwingHands(v, how, on);
                        h.Ride(1.5, s => { s.X = s.T > 0.2 ? steer : 0; s.Now.Grab = s.T > 0.2 ? squat : 0; s.R2 = s.T > 0.7 ? pull : 0; });
                        return h.Falls.Count > 0 ? $"FALL {h.Falls[0]} {f(h.T, 1)}" : $"{f(h.Turned, 0)}' {f(h.R.Speed, 1)}";
                    }
                    TestContext.WriteLine($"{on,-8}{v,3} | carve {Go(SnowTriggers.Dig, 1, 0, 0)}"
                        + $" | squat {Go(SnowTriggers.Dig, 1, 0, 1)} | swing 1 {Go(SnowTriggers.Swing, 1, 1, 0)}"
                        + $" | dig .5 {Go(SnowTriggers.Dig, 1, 0.5, 0)} | dig .72 {Go(SnowTriggers.Dig, 1, 0.72, 0)}"
                        + $" | dig 1 {Go(SnowTriggers.Dig, 1, 1, 0)} | dig 1 stick .6 {Go(SnowTriggers.Dig, 0.6, 1, 0)}");
                }
        }
    }
}
