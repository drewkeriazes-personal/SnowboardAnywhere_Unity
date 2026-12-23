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
                        TestContext.WriteLine($"{on,-8}{v,3} {how,-8}" + string.Join(" | ", new[] { 0.05, 0.1, 0.2, 0.35, 0.5, 0.72, 0.85, 1 }.Select(t => $"{t}: {Check(v, how, on, t),-20}")));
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
                                        s.Press(s.T > 0.2 && s.Tricks.Count == 0 ? end : 0);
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

        /// <summary>the stick held forward: how long to within 15 degrees of straight down and there to stay, and how far past it</summary>
        [Test]
        public void Downhill()
        {
            foreach (var on in Snows)
                foreach (var v in new[] { 0.0, 2, 8, 15, 25 })
                    TestContext.WriteLine($"{on,-8}{v,3}" + string.Join(" | ", new[] { SnowTriggers.Classic, SnowTriggers.Dig }.Select(how =>
                        $"{how}: " + string.Join("  ", new[] { 30.0, 60, 90, 120, 170 }.Select(off =>
                        {
                            double past = 0, last = 0;
                            var h = new SwingHands(v, how, on).Across(off, v);
                            h.Ride(6, s =>
                            {
                                s.Y = 1;
                                double a = s.R.Speed > 0.5 ? s.Turned : angle(s.R.Heading - s.Heading0);
                                if (Math.Abs(a) > 15) last = s.T; else past = Math.Max(past, 0);
                                past = Math.Max(past, -a * Math.Sign(off));
                            });
                            return h.Falls.Count > 0 ? $"{off} FELL {h.Falls[0]}" : $"{off}: {f(last, 1)}s past {f(past, 0)}' {f(h.R.Speed, 0)}m/s";
                        })))));
        }

        /// <summary>
        /// A spin over a park jump at its clear speed by a player who lets go as `turn` comes round, up to 0.06 s early or late: with
        /// the trigger or the stick, from the charge on or from after the pop
        /// </summary>
        [Test]
        public void Spins()
        {
            foreach (var size in new[] { JumpSize.Small, JumpSize.Medium })
                foreach (double turn in new[] { 180.0, 360 })
                    foreach (bool wound in new[] { true, false })
                        TestContext.WriteLine($"{size,-7} {turn} {(wound ? "from the charge" : "after the pop"),-15} | " + string.Join(" | ",
                            new[] { false, true }.Select(trigger => $"{(trigger ? "trigger" : "stick")}: {Spun(size, turn, wound, trigger)}")));
        }

        static string Spun(JumpSize size, double turn, bool wound, bool trigger)
        {
            int n = 0, right = 0, fell = 0; double off = 0, line = 0;
            var rng = new Random(5);
            for (int k = 0; k < 60; k++, n++)
            {
                double early = 0.3 + 0.4 * rng.NextDouble(), press = 0.03 + 0.12 * rng.NextDouble(), see = 0.12 * rng.NextDouble() - 0.06;
                double depth = 0.8 + 0.2 * rng.NextDouble(), side = k % 2 * 2 - 1, rate = 0, last = 0, lipOff = 0, landed = double.NaN, spun = 0;
                var j = JumpShape.Build(size, 0, 0, 0, SwingHands.Slope);
                var g = ParkPlane.Falling(SwingHands.Slope);
                g.Edits = new TerrainEdits(); g.Edits.Add(j);
                var h = new SwingHands(j.ClearSpeed * 0.93, SnowTriggers.Dig, ground: g);
                h.R.Y = j.LipS - j.ClearSpeed * 1.2; h.R.Z = g.groundHeight(0, h.R.Y);
                h.R.Landed += l => { if (double.IsNaN(landed)) { landed = l.Spin; } };
                bool done = false;
                double wants = 0;
                h.Ride(4, s =>
                {
                    double to = (j.LipS - s.R.Y) / Math.Max(1, s.R.Speed);
                    bool air = !s.R.OnGround && s.R.AirTime > 0;
                    s.Now.Jump = !air && to < early && to > 0.02 && double.IsNaN(landed) ? 1 : 0;
                    spun = Math.Abs(s.R.Spin) / D; rate = (spun - last) / DT; last = spun;
                    if (!air && to > 0) lipOff = Math.Max(lipOff, Math.Abs(s.Turned));
                    // off the triggers he comes out by himself, so he lets go a third of the last half turn early
                    if (air && spun + rate * see >= turn - (trigger ? 60 : 0)) done = true;
                    bool go = !done && double.IsNaN(landed) && (air ? wound || s.R.AirTime > press : wound && to < early - 0.05);
                    wants = go ? side : 0;
                    if (trigger) { s.R2 = wants > 0 ? depth : 0; s.L2 = wants < 0 ? depth : 0; } else s.X = wants;
                });
                line = Math.Max(line, lipOff);
                if (h.Falls.Count > 0) fell++;
                else if (Math.Abs(landed - turn) < 45) right++;
                off += Math.Abs(landed - turn);
            }
            return $"{right}/{n} landed it, {fell} fell, {f(off / n, 0)}' off, {f(line, 0)}' off line at the lip";
        }

        /// <summary>a rider checking his speed with a trigger as he goes off a jump, and popping it: how far that spins him</summary>
        [Test]
        public void Checked()
        {
            foreach (bool pop in new[] { false, true })
                foreach (double from in new[] { 1.0, 0.6, 0.4, 0.3, 0.2, 0.1, 0.05 })
                {
                    double most = 0; int fell = 0;
                    var j = JumpShape.Build(JumpSize.Small, 0, 0, 0, SwingHands.Slope);
                    foreach (double travel in new[] { 0.4, 0.7, 1 })
                    {
                        var g = ParkPlane.Falling(SwingHands.Slope);
                        g.Edits = new TerrainEdits(); g.Edits.Add(j);
                        var h = new SwingHands(j.ClearSpeed + 3, SnowTriggers.Dig, ground: g);
                        h.R.Y = j.LipS - j.ClearSpeed * 1.2; h.R.Z = g.groundHeight(0, h.R.Y);
                        h.Ride(4, s =>
                        {
                            double to = (j.LipS - s.R.Y) / Math.Max(1, s.R.Speed);
                            s.L2 = to < from && to > -0.5 ? travel : 0; s.Now.Jump = pop && to < 0.3 && to > 0.02 ? 1 : 0;
                            most = Math.Max(most, Math.Abs(s.R.Spin) / D);
                        });
                        fell += h.Falls.Count;
                    }
                    TestContext.WriteLine($"{(pop ? "popped" : "rode off"),-9} squeezed {from} s before the lip | spun {f(most, 0)}', {fell} fell");
                }
        }

        /// <summary>held at touchdown off a jump: what the first second costs, against no trigger</summary>
        [Test]
        public void Landings()
        {
            foreach (string held in new[] { "nothing", "checked before the lip", "spun and held on" })
                foreach (var size in new[] { JumpSize.Small, JumpSize.Medium })
                {
                    var j = JumpShape.Build(size, 0, 0, 0, SwingHands.Slope);
                    var g = ParkPlane.Falling(SwingHands.Slope);
                    g.Edits = new TerrainEdits(); g.Edits.Add(j);
                    var h = new SwingHands(j.ClearSpeed + (held[0] == 'c' ? 2 : 0), SnowTriggers.Dig, ground: g);
                    h.R.Y = j.LipS - j.ClearSpeed * 1.2; h.R.Z = g.groundHeight(0, h.R.Y);
                    double at = double.NaN, v0 = 0, v1 = 0, v2 = 0, most = 0, off = 0; bool flew = false;
                    h.Ride(5, s =>
                    {
                        double to = (j.LipS - s.R.Y) / Math.Max(1, s.R.Speed);
                        flew |= s.R.AirTime > 0.3;
                        if (flew && s.R.OnGround && double.IsNaN(at)) { at = s.T; v0 = v1 = v2 = s.R.Speed; }
                        if (s.T <= at + 0.2) { most = Math.Max(most, v1 - s.R.Speed); v2 = s.R.Speed; off = Math.Abs(s.Off); }
                        if (s.T <= at + 1) v1 = s.R.Speed;
                        s.L2 = held[0] == 'c' ? (to < 0.4 ? 0.8 : 0) : held[0] == 's' ? (flew ? 0.8 : 0) : 0;
                    });
                    TestContext.WriteLine($"{size,-7} {held,-23} | lost {f(v0 - v2, 1)} in 0.2 s, {f(v0 - v1, 1)} in 1 s, board {f(off, 0)}' at 0.2 s, falls {string.Join(",", h.Falls)}");
                }
        }
    }
}
