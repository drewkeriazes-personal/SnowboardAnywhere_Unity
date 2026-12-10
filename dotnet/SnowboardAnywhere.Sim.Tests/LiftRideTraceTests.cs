using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using static SnowboardAnywhere.Sim.Tests.GameplayWorld;

namespace SnowboardAnywhere.Sim.Tests
{
    /// <summary>
    /// LiftRide against TS (fixtures/sim/liftride-trace.json): walking into the chair's ring too fast (blocked), slowing,
    /// boarding, riding with tuck from frame 300, stepping off beside the top station clear of its roof, the cable and the
    /// rocks; then the gondola, out on foot. Every frame's rider pose and lift state, plus dropSpot and unloadSpot.
    /// </summary>
    public class LiftRideTraceTests
    {
        static double nul(object o) => o == null ? double.PositiveInfinity : num(o);

        [Test]
        public void MatchesTs()
        {
            var fx = (Dictionary<string, object>)fixture("liftride-trace.json")["liftRide"];
            var rows = list(fx["rows"]);
            var lr = new LiftRide(ground, features().Buildings, network, blocked);
            var r = new Rider(ground, null);
            double dt = 1.0 / 60;
            int row = 0;
            void check(int i, string tag)
            {
                var w = list(rows[row++]); string at = $"frame {i} ({tag})";
                Assert.That(num(w[0]), Is.EqualTo(i), at);
                Assert.That((string)w[1], Is.EqualTo(tag), at);
                double[] got = { r.X, r.Y, r.Z, r.Heading, r.Vx, r.Vy, r.Speed };
                for (int j = 0; j < got.Length; j++) near(num(w[2 + j]), r6(got[j]), $"{at}: rider field {j}");
                Assert.That(r.IsOnFoot ? 1 : 0, Is.EqualTo((int)num(w[9])), $"{at}: onFoot");
                Assert.That(r.OnGround ? 1 : 0, Is.EqualTo((int)num(w[10])), $"{at}: onGround");
                near(num(w[11]), r6(lr.up), $"{at}: up"); near(num(w[12]), r6(lr.cableY), $"{at}: cableY");
                Assert.That(lr.passedTower ? 1 : 0, Is.EqualTo((int)num(w[13])), $"{at}: passedTower");
                Assert.That(lr.riding ? Array.IndexOf(LIFTS, lr.lift) : -1, Is.EqualTo((int)num(w[14])), $"{at}: lift");
                Assert.That(lr.canBoard ? 1 : 0, Is.EqualTo((int)num(w[15])), $"{at}: canBoard");
                Assert.That(lr.blocker, Is.EqualTo((string)w[16]), $"{at}: blocker");
                Assert.That(string.Join(",", lr.choices.Select(l => Array.IndexOf(LIFTS, l))), Is.EqualTo((string)w[17]), $"{at}: choices");
                near(nul(w[18]), r6(lr.nearbyDist), $"{at}: nearbyDist");
            }
            foreach (var (li, sx, sy) in new[] { (0, 0.0, 630.0), (1, 300, 670) })
            {
                var l = LIFTS[li];
                r.Reset(sx, sy, Math.PI);
                for (int i = 0; i < 4000; i++)
                {
                    if (!lr.riding)
                    {
                        double dx = l.bottom[0] - r.X, dy = l.bottom[1] - r.Y;
                        double d = DetMath.orElse(DetMath.hypot(dx, dy), 1), v = i < 30 ? 9 : 3;
                        r.Vx = dx / d * v; r.Vy = dy / d * v; r.Speed = v; r.X += r.Vx * dt; r.Y += r.Vy * dt; r.Z = height(r.X, r.Y);
                    }
                    bool on = lr.update(r, dt, i == 200 || (lr.riding && i == 3000), i >= 300);
                    check(i, on ? "on" : "off");
                    if (!on && i > 200) break;
                }
            }
            Assert.That(row, Is.EqualTo(rows.Count), "rows compared");
            foreach (var w in list(fx["drops"]).Select(list))
            {
                var s = lr.dropSpot(num(w[0]), num(w[1]));
                for (int j = 0; j < 3; j++) near(num(w[2 + j]), r6(s[j]), $"dropSpot({w[0]}, {w[1]})[{j}]");
            }
            var unload = list(fx["unload"]).Select(list).ToList();
            for (int k = 0; k < LIFTS.Length; k++)
            {
                var s = lr.unloadSpot(LIFTS[k]);
                for (int j = 0; j < 3; j++) near(num(unload[k][j]), r6(s[j]), $"unloadSpot lift {k} [{j}]");
            }
            TestContext.WriteLine($"{row} frames; chair unload at ({unload[0][0]}, {unload[0][1]}), gondola at ({unload[1][0]}, {unload[1][1]})");
        }
    }
}
