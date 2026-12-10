using System;
using System.Collections.Generic;
using NUnit.Framework;
using static SnowboardAnywhere.Sim.Tests.Plane;

namespace SnowboardAnywhere.Sim.Tests
{
    /// <summary>
    /// Port of the TS carve check (game/tools/carvecheck.mjs, BUG-053): high-speed turn rates, radii and the edge-to-edge
    /// crossover on exact planes, same rides and pass criteria.
    /// </summary>
    public class CarveCheckTests
    {
        /// <summary>one step; returns the heading rate (rad/s) over it</summary>
        static double tick(Rider r, Input inp) { double h0 = r.Heading; r.Update(DT, inp); return wrap(r.Heading - h0) / DT; }

        struct Turn { public double peak, radius, vAt, edgeAt, t90; }

        /// <summary>Full steer from `v` m/s down the fall line: the peak turn rate over the first `T` seconds, the speed
        /// and edge there, and the time for the rate to reach 90 % of its peak.</summary>
        static Turn turn(double deg, double v, bool tuck, double steer = 1, double T = 1.2)
        {
            var r = carveStart(deg, v);
            var inp = input(); inp.Steer = steer; inp.Tuck = tuck;
            double peak = 0, vAt = v, edgeAt = 0, t = 0, t90 = double.NaN;
            var rates = new List<(double t, double rate)>();
            while (t < T)
            {
                double rate = Math.Abs(tick(r, inp)); t += DT;
                rates.Add((t, rate));
                if (rate > peak) { peak = rate; vAt = r.Speed; edgeAt = Math.Abs(r.Edge) / D; }
            }
            foreach (var s in rates) if (s.rate >= 0.9 * peak) { t90 = s.t; break; }
            return new Turn { peak = peak, radius = vAt / peak, vAt = vAt, edgeAt = edgeAt, t90 = t90 };
        }

        struct Cross { public double settled, tCross, hang, minRate; }

        /// <summary>Linked carves: hold right until the edge settles, then left; the crossover time and the longest hang
        /// below `dead` rad/s during it.</summary>
        static Cross crossover(double deg, double v, bool tuck, double dead = 0.2)
        {
            var r = carveStart(deg, v);
            var inp = input(); inp.Steer = 1; inp.Tuck = tuck;
            for (int i = 0; i < 120; i++) tick(r, inp);
            double settled = Math.Abs(r.Edge);
            inp.Steer = -1;
            double t = 0, tCross = double.NaN, hang = 0, run = 0, minRate = double.PositiveInfinity;
            while (t < 2)
            {
                double rate = tick(r, inp); t += DT;
                if (double.IsNaN(tCross))
                {
                    if (Math.Abs(rate) < dead) { run += DT; hang = Math.Max(hang, run); } else run = 0;
                    minRate = Math.Min(minRate, Math.Abs(rate));
                }
                if (r.Edge < -0.9 * settled && double.IsNaN(tCross)) tCross = t;
            }
            return new Cross { settled = settled / D, tCross = tCross, hang = hang, minRate = minRate };
        }

        [Test]
        public void FullCarveAtSpeed()
        {
            Turn stand = turn(15, 25, false), tucked = turn(15, 25, true);
            TestContext.WriteLine($"standing: {f(stand.peak)} rad/s, radius {f(stand.radius, 0)} m at {f(stand.vAt, 1)} m/s, edge {f(stand.edgeAt, 0)} deg, 90 % of peak at {f(stand.t90)} s");
            TestContext.WriteLine($"tucked:   {f(tucked.peak)} rad/s, radius {f(tucked.radius, 0)} m at {f(tucked.vAt, 1)} m/s, edge {f(tucked.edgeAt, 0)} deg, 90 % of peak at {f(tucked.t90)} s");
            check("standing full carve at speed comes round at about 1.0 rad/s", stand.peak > 0.9 && stand.peak < 1.25, $"{f(stand.peak)} rad/s");
            check("standing carve radius 20 to 30 m", stand.radius >= 18 && stand.radius <= 32, $"{f(stand.radius, 0)} m");
            check("tucked full carve at speed comes round at about 0.7 rad/s", tucked.peak > 0.6 && tucked.peak < 1.0, $"{f(tucked.peak)} rad/s");
            check("tucked radius a little wider than standing", tucked.radius > stand.radius && tucked.radius < 45, $"{f(tucked.radius, 0)} m vs {f(stand.radius, 0)} m");
        }

        [Test]
        public void EdgeToEdge()
        {
            Cross xs = crossover(15, 25, false), xt = crossover(15, 25, true);
            TestContext.WriteLine($"standing: {f(xs.settled, 0)} deg in {f(xs.tCross)} s, hang {f(xs.hang)} s, slowest {f(xs.minRate)} rad/s");
            TestContext.WriteLine($"tucked:   {f(xt.settled, 0)} deg in {f(xt.tCross)} s, hang {f(xt.hang)} s, slowest {f(xt.minRate)} rad/s");
            check("edge to edge in about 0.3 s standing", xs.tCross > 0.15 && xs.tCross < 0.4, $"{f(xs.tCross)} s");
            check("edge to edge in about 0.3 s tucked", xt.tCross > 0.1 && xt.tCross < 0.4, $"{f(xt.tCross)} s");
            check("no hang at the crossover (board keeps coming round)", xs.hang < 0.12 && xt.hang < 0.12, $"{f(xs.hang)} s standing, {f(xt.hang)} s tucked below 0.2 rad/s");
        }

        [Test]
        public void TurningBackUpAcrossTheHill()
        {
            // both start heading east on a plane falling north: steer -1 turns down into the fall line, +1 up across it
            Rider r1 = carveStart(25, 20, Math.PI / 2), r2 = carveStart(25, 20, Math.PI / 2);
            Input i1 = input(), i2 = input();
            i1.Steer = -1; i2.Steer = 1;
            double pDown = 0, pUp = 0;
            for (int i = 0; i < 144; i++) { pDown = Math.Max(pDown, Math.Abs(tick(r1, i1))); pUp = Math.Max(pUp, Math.Abs(tick(r2, i2))); }
            check("turning back up across the hill keeps most of the turn", pUp > 0.6 * pDown, $"{f(pUp)} vs {f(pDown)} rad/s");
        }

        [Test]
        public void SlowPivotUnchanged()
        {
            var s = turn(10, 3, false, 1, 0.5);
            check("slow pivot turn unchanged (about 1.7 rad/s)", s.peak > 1.5 && s.peak < 1.9, $"{f(s.peak)} rad/s");
        }

        [Test]
        public void NoSteerNoTurn()
        {
            var r = carveStart(15, 20);
            var inp = input();
            double worst = 0;
            for (int i = 0; i < 240; i++) worst = Math.Max(worst, Math.Abs(tick(r, inp)));
            check("no steer: no turn", worst < 1e-6 && Math.Abs(r.Edge) < 1e-6, $"{worst:E1} rad/s");
        }
    }
}
