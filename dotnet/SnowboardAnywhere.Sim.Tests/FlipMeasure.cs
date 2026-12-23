using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using static SnowboardAnywhere.Sim.Tests.Plane;

namespace SnowboardAnywhere.Sim.Tests
{
    /// <summary>Flips on the park's jumps by hands that differ each time. The tables are for a reader, run by name.</summary>
    [Explicit("tables for a reader, not a check")]
    public class FlipMeasure
    {
        /// <summary>how the flip is asked for</summary>
        public enum By { Button, Late, Stick }

        internal static SwingHands At(JumpSize size, double share, out JumpShape j)
        {
            j = JumpShape.Build(size, 0, 0, 0, SwingHands.Slope);
            var g = ParkPlane.Falling(SwingHands.Slope);
            g.Edits = new TerrainEdits(); g.Edits.Add(j);
            var h = new SwingHands(j.ClearSpeed * share, SnowTriggers.Dig, ground: g);
            h.R.Y = j.LipS - j.ClearSpeed * 1.2; h.R.Z = g.groundHeight(0, h.R.Y);
            return h;
        }

        /// <summary>one jump: the flip (degrees) and spin he landed with, how, and the falls</summary>
        internal static (double flip, double spin, string how, double air) One(JumpSize size, double way, By by, Random rng, double spin = 0, double share = 0.97)
        {
            var h = At(size, share, out var j);
            double early = 0.45 + 0.3 * rng.NextDouble(), lag = 0.08 * rng.NextDouble(), see = 0.1 * rng.NextDouble() - 0.05, let = 0.02 + 0.04 * rng.NextDouble();
            double landed = double.NaN, spun = 0, last = 0, air = 0; string how = "never landed"; bool done = false;
            h.R.Landed += l => { if (double.IsNaN(landed) && air > 0.2) { landed = l.Flip; spun = l.Spin; how = l.Quality.ToString(); } };
            h.Ride(5, s =>
            {
                double to = (j.LipS - s.R.Y) / Math.Max(1, s.R.Speed);
                bool up = !s.R.OnGround && s.R.AirTime > 0;
                if (up && double.IsNaN(landed)) air = s.R.AirTime;
                s.Now.Jump = !up && to < early && to > let && double.IsNaN(landed) ? 1 : 0;
                double now = s.R.Flip * way / D, rate = (now - last) / DT; last = now;
                // he opens up as he sees the snow come round: he turns on a bit from there
                if (up && now + rate * (0.25 + see) >= 360) done = true;
                bool go = !done && double.IsNaN(landed) && (up ? by != By.Late || s.R.AirTime > lag : by != By.Late && to < early - lag);
                if (by == By.Stick) s.Y = go ? way : 0; else s.Press(go ? way : 0);
                // the meter's needle, balanced as an ordinary rider does
                if (by == By.Button && !up && s.R.Loading) s.Y = Math.Max(-1, Math.Min(1, -3 * s.R.PressBalance)); else if (by == By.Button) s.Y = 0;
                s.R2 = spin > 0 && go ? spin : 0;
            });
            return (landed, spun, h.Falls.Count > 0 ? "fell " + h.Falls[0] : how, air);
        }

        [Test]
        public void Flips()
        {
            foreach (var size in new[] { JumpSize.Small, JumpSize.Medium, JumpSize.Large })
                foreach (double way in new[] { 1.0, -1 })
                    foreach (var (by, spin) in new[] { (By.Button, 0.0), (By.Late, 0), (By.Stick, 0), (By.Button, 1) })
                    {
                        var rng = new Random(3); var all = Enumerable.Range(0, 60).Select(_ => One(size, way, by, rng, spin)).ToList();
                        TestContext.WriteLine($"{size,-7}{(way > 0 ? "front" : "back"),-6}{by,-7}{(spin > 0 ? "with R2" : ""),-8}| whole flip, clean {all.Count(a => a.flip >= 300 && a.how == "Clean")}/60"
                            + $" | flip {f(all.Average(a => a.flip), 0)}' spin {f(all.Average(a => a.spin), 0)}' air {f(all.Average(a => a.air), 2)} s | "
                            + string.Join(", ", all.GroupBy(a => a.how).OrderByDescending(g => g.Count()).Select(g => $"{g.Count()} {g.Key}")));
                    }
        }

        /// <summary>an end pressed into the lip, held on, with and without a jump; and the stick held forward the whole way: none of them asks for a flip</summary>
        [Test]
        public void Presses()
        {
            foreach (var size in new[] { JumpSize.Medium, JumpSize.Large })
                foreach (bool jumps in new[] { false, true })
                    foreach (string what in new[] { "nose", "tail", "stick forward" })
                    {
                        var rng = new Random(4); var flips = new List<double>(); int fell = 0;
                        for (int k = 0; k < 60; k++)
                        {
                            var h = At(size, 1, out var j); double from = 0.7 + 0.4 * rng.NextDouble(), early = 0.2 + 0.25 * rng.NextDouble(), most = 0; bool down = false;
                            h.R.Landed += _ => down = true;
                            h.Ride(4, s =>
                            {
                                double to = (j.LipS - s.R.Y) / Math.Max(1, s.R.Speed);
                                bool up = !s.R.OnGround && s.R.AirTime > 0;
                                s.Now.Jump = jumps && !up && !down && to < early && to > 0.03 ? 1 : 0;
                                bool on = to < from && !(down && to < 0);
                                if (what[0] == 's') s.Y = on ? 1 : 0; else s.Press(on ? what[0] == 'n' ? 1 : -1 : 0);
                                if (up && !down) most = Math.Max(most, Math.Abs(s.R.Flip) / D);
                            });
                            flips.Add(most); if (h.Falls.Count > 0) fell++;
                        }
                        TestContext.WriteLine($"{size,-7}{what,-14}{(jumps ? "and a jump" : "no jump"),-11}| turned over at most {f(flips.Max(), 0)}', past 35' {flips.Count(a => a > 35)}/60, fell {fell}");
                    }
        }
    }
}
