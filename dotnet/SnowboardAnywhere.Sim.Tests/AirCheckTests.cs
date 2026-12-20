using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;

namespace SnowboardAnywhere.Sim.Tests
{
    /// <summary>
    /// Port of the TS air time check (game/tools/aircheck.mjs): how often the rider leaves the snow riding ordinary
    /// groomers and cat tracks with no jump input, so a change to the takeoff rule (Jumps' followGround) shows its side
    /// effects. The same seeded spots from features.json (seed 613, 16 groomers, 10 cat tracks; a candidate off the
    /// groomed mask or under trees is skipped in a fixed order), a tuck down the line and linked carves either side of it,
    /// 15 s from 10 m/s, one 1/120 s step at a time so no air is missed. TS only measures (exit 1 only past an optional
    /// --max-takeoffs-per-km); the limits here are set from TS's own numbers on Vail at 10 m/s (SnowboardAnywhere#616:
    /// 0.3 terrain takeoffs per km, and 0 on the carves on every pack). Needs packs/vail, so it runs on the PC.
    /// </summary>
    public class AirCheckTests
    {
        const int Seed = 613, Groomers = 16, Tracks = 10;
        const double Secs = 15, V0 = 10, AirMin = 0.15, Resample = 5;
        const double MaxTerrainPerKm = 1;

        static readonly Regex TrackName = new Regex(
            @"catwalk|cat ?track|road|skiway|traverse|connector|\bway\b|parkway|cut ?-?off|street|run ?out", RegexOptions.IgnoreCase);
        static readonly HashSet<string> EasyOrBlue = new HashSet<string> { "easy", "intermediate", "novice" };
        static readonly Regex NotPiste = new Regex(@"nordic|rail trail|creek trail|5k|10k", RegexOptions.IgnoreCase);

        sealed class Candidate
        {
            public string Name, Difficulty;
            public bool Groomed;
            public List<double[]> Line;
        }

        sealed class Spot
        {
            public bool Groomer;
            public string Name;
            public double X, Y, HeadingDeg;
            public List<double[]> Line;
        }

        sealed class Stats
        {
            public double Dist, Longest, AirTotal;
            public int Takeoffs, Terrain, Ramps, Airs, Crashes;
        }

        sealed class RideRow
        {
            public Spot Spot;
            public bool Carve;
            public Stats St;
        }

        static List<RideRow> rows;

        /// <summary>TS mulberry32: the spot search's seeded stream, in JS 32-bit integer arithmetic so the spots are TS's</summary>
        sealed class Mulberry32
        {
            int a;
            public Mulberry32(int seed) { a = seed; }
            public double Next()
            {
                unchecked
                {
                    a = a + 0x6D2B79F5;
                    int t = DetMath.imul(a ^ (int)((uint)a >> 15), 1 | a);
                    t = (t + DetMath.imul(t ^ (int)((uint)t >> 7), 61 | t)) ^ t;
                    return (uint)(t ^ (int)((uint)t >> 14)) / 4294967296.0;
                }
            }
        }

        /// <summary>the line resampled every 5 m (x, y, z; a point without z reads 0), downhill first</summary>
        static List<double[]> ResampleLine(double[][] pts)
        {
            var p = pts.Select(q => new[] { q[0], q[1], q.Length > 2 ? q[2] : 0 }).ToList();
            if (p[0][2] < p[p.Count - 1][2]) p.Reverse();
            var o = new List<double[]> { p[0] };
            double carry = 0;
            for (int i = 1; i < p.Count; i++)
            {
                double[] a = p[i - 1], b = p[i];
                double L = DetMath.hypot(b[0] - a[0], b[1] - a[1]), s = Resample - carry;
                while (s <= L)
                {
                    double t = s / L;
                    o.Add(new[] { a[0] + (b[0] - a[0]) * t, a[1] + (b[1] - a[1]) * t, a[2] + (b[2] - a[2]) * t });
                    s += Resample;
                }
                carry = L - (s - Resample);
            }
            return o;
        }

        static double ToFixed(double v, int digits) => Math.Round(v, digits, MidpointRounding.AwayFromZero);

        /// <summary>
        /// n spots from a pool: the runs shuffled and taken round-robin (up to 3 a run when the pool is small), each at a
        /// random point with 250 m of line still below it, inside the 1 m set, dropping at the kind's pitch over that 250 m
        /// </summary>
        static List<Spot> Pick(List<Candidate> pool, int n, bool groomer, Mulberry32 rand, Func<double, double, bool> inFine)
        {
            var runs = pool.ToList();
            for (int i = runs.Count - 1; i > 0; i--)
            {
                int j = (int)Math.Floor(rand.Next() * (i + 1));
                (runs[i], runs[j]) = (runs[j], runs[i]);
            }
            var spots = new List<Spot>();
            for (int round = 0; round < 3 && spots.Count < n; round++)
                foreach (var c in runs)
                {
                    if (spots.Count >= n) break;
                    if (round > 0 && runs.Count * round >= n) break;
                    // one road split into many OSM ways is still one road: at most 2 spots a name on the first pass
                    if (round == 0 && spots.Count(s => s.Name == c.Name) >= 2) continue;
                    for (int tries = 0; tries < 8; tries++)
                    {
                        int maxK = Math.Max(0, c.Line.Count - 1 - 50), k = (int)Math.Floor(rand.Next() * (maxK + 1));
                        double x = c.Line[k][0], y = c.Line[k][1];
                        if (!inFine(x, y)) continue;
                        var e = c.Line[Math.Min(c.Line.Count - 1, k + 50)];
                        double drop = Math.Atan2(c.Line[k][2] - e[2], DetMath.hypot(e[0] - x, e[1] - y)) * 180 / Math.PI;
                        if (drop < (groomer ? 6 : 1.5)) continue;
                        if (spots.Any(s => DetMath.hypot(s.X - x, s.Y - y) < 150)) continue;
                        var ahead = c.Line[Math.Min(c.Line.Count - 1, k + 4)];
                        spots.Add(new Spot
                        {
                            Groomer = groomer, Name = c.Name, X = DetMath.round(x), Y = DetMath.round(y),
                            HeadingDeg = ToFixed(Math.Atan2(ahead[0] - x, ahead[1] - y) * 180 / Math.PI, 0),
                            Line = c.Line.Skip(k).Select(q => new[] { ToFixed(q[0], 1), ToFixed(q[1], 1) }).ToList(),
                        });
                        break;
                    }
                }
            return spots;
        }

        [OneTimeSetUp]
        public void RideTheSpots()
        {
            var v = VailRide.Get(MogulShape.Default);
            var fine = v.Pack.Meta.Fine;
            bool inFine(double x, double y) => x > fine.MinX + 50 && x < fine.MaxX - 50 && y > fine.MinY + 50 && y < fine.MaxY - 50;
            var tagged = new List<Candidate>(); var untagged = new List<Candidate>(); var tracks = new List<Candidate>();
            var runs = v.Pack.Features.Runs;
            for (int i = 0; i < runs.Count; i++)
            {
                var r = runs[i];
                if (r.Area || r.Points == null || r.Points.Length < 2 || NotPiste.IsMatch(r.Name ?? "")) continue;
                var line = ResampleLine(r.Points);
                double L = (line.Count - 1) * Resample;
                if (L < 300) continue;
                double grade = Math.Atan2(line[0][2] - line[line.Count - 1][2], L) * 180 / Math.PI;
                bool named = TrackName.IsMatch(r.Name ?? "");
                var c = new Candidate { Name = r.Name ?? $"run {i}", Difficulty = r.Difficulty, Groomed = r.Groomed, Line = line };
                if (named && grade >= 2 && grade <= 10) tracks.Add(c);
                else if (!named && grade >= 8 && grade <= 28 && (r.Groomed || EasyOrBlue.Contains(r.Difficulty ?? "")))
                    (r.Groomed ? tagged : untagged).Add(c);
            }
            // three candidates per spot wanted (a start off the groomed mask or under trees is skipped), runs tagged
            // groomed first, then the untagged easy and intermediate ones (some packs tag few)
            var rand = new Mulberry32(Seed);
            var groomers = Pick(tagged, Groomers * 3, true, rand, inFine);
            var trackSpots = Pick(tracks, Tracks * 3, false, rand, inFine);
            var more = Pick(untagged, Groomers * 3, true, rand, inFine);
            groomers.AddRange(more.Where(s => !groomers.Any(q => DetMath.hypot(q.X - s.X, q.Y - s.Y) < 150)).ToList());
            Assert.That(groomers.Count + trackSpots.Count, Is.GreaterThan(0), "groomer or cat track spots in features.json");

            rows = new List<RideRow>();
            foreach (var (pending, want) in new[] { (groomers, Groomers), (trackSpots, Tracks) })
            {
                // first the candidates on the groomed mask in the open, then the open ones off it to make up the count
                var off = new List<Spot>();
                int have = 0;
                foreach (var sp in pending)
                {
                    if (have >= want) break;
                    v.LoadAround(sp.X, sp.Y, 700);
                    bool ready = v.Pack.Fine.Contains(sp.X, sp.Y) && !double.IsNaN(v.Pack.Fine.Sample(sp.X, sp.Y));
                    var (groomed, canopy) = v.MaskAt(sp.X, sp.Y);
                    if (!ready || groomed < 0.5 || canopy > 0.5) { if (ready && canopy <= 0.5) off.Add(sp); continue; }
                    RideSpot(v, sp); have++;
                }
                foreach (var sp in off)
                {
                    if (have >= want) break;
                    RideSpot(v, sp); have++;
                }
            }
            foreach (var row in rows)
                TestContext.Progress.WriteLine($"{(row.Spot.Groomer ? "G" : "T")} {(row.Carve ? "carve" : "tuck "),-5} {row.Spot.Name,-30}"
                    + $" ({row.Spot.X}, {row.Spot.Y}) {row.St.Dist / 1000:F2} km takeoffs {row.St.Takeoffs} (terrain {row.St.Terrain},"
                    + $" ramp {row.St.Ramps}) airs {row.St.Airs} longest {row.St.Longest:F2} s crashes {row.St.Crashes}");
        }

        void RideSpot(VailRide v, Spot sp)
        {
            foreach (bool carve in new[] { false, true }) rows.Add(new RideRow { Spot = sp, Carve = carve, St = Ride(v, sp, carve) });
        }

        static double Wrap(double a) => Math.Atan2(Math.Sin(a), Math.Cos(a));

        /// <summary>
        /// One ride: a tuck straight down the line (pure pursuit on a point about a second out, the fall line past its end)
        /// or linked carves to 35 deg either side of it. A takeoff is "ramp" (a collider ramp), "wall" (a wall or trunk in the
        /// 0.5 s before) or "terrain" (the ground itself let go): terrain is what a takeoff rule change moves.
        /// </summary>
        static Stats Ride(VailRide v, Spot sp, bool carve)
        {
            var r = v.NewRider();
            v.SetDay(r, 13, SnowDay.mid);
            double h0 = sp.HeadingDeg * Math.PI / 180;
            r.Reset(sp.X, sp.Y, h0);
            // on the snow at V0 along the line, moving with the surface (Reset drops the rider 0.5 m above it)
            var n0 = v.Ground.groundNormal(sp.X, sp.Y);
            r.Z = v.Ground.groundHeight(sp.X, sp.Y);
            r.Vx = Math.Sin(h0) * V0; r.Vy = Math.Cos(h0) * V0; r.Vz = -(r.Vx * n0[0] + r.Vy * n0[1]) / Math.Max(0.2, n0[2]);
            var line = sp.Line;
            int idx = 0, side = 1, steps = 0, lastWall = -1000000000, airSteps = 0;
            double sideT = 0, px = r.X, py = r.Y;
            bool wasGround = r.OnGround, wasCrashed = false, inAir = false;
            var inp = new Input();
            var st = new Stats();
            void closeAir()
            {
                double t = airSteps / 120.0;
                st.AirTotal += t; st.Longest = Math.Max(st.Longest, t);
                if (t > AirMin) st.Airs++;
                inAir = false; airSteps = 0;
            }
            for (int f = 0; f < (int)Math.Round(Secs * 60); f++)
            {
                double best = double.PositiveInfinity;
                for (int k = Math.Max(0, idx - 4); k < Math.Min(line.Count, idx + 60); k++)
                {
                    double d = DetMath.hypot(line[k][0] - r.X, line[k][1] - r.Y);
                    if (d < best) { best = d; idx = k; }
                }
                double spd = Geom2D.Length(r.Vx, r.Vy);
                int la = (int)DetMath.round(Math.Max(12, spd) / Resample);
                double want = idx + la < line.Count
                    ? Math.Atan2(line[idx + la][0] - r.X, line[idx + la][1] - r.Y)
                    : Math.Atan2(r.Normal[0], r.Normal[1]);
                double travel = spd > 1 ? Math.Atan2(r.Vx, r.Vy) : r.Heading;
                if (!carve) { inp.Tuck = true; inp.Steer = Math.Max(-1, Math.Min(1, 2 * Wrap(want - travel))); }
                else
                {
                    double err = Wrap(want + side * 0.6 - travel);
                    inp.Tuck = false; inp.Steer = Math.Max(-1, Math.Min(1, 3 * err));
                    sideT += 1.0 / 60;
                    if ((sideT > 0.5 && Math.Abs(err) < 0.12) || sideT > 2.5) { side = -side; sideT = 0; }
                }
                for (int k = 0; k < 2; k++)
                {
                    r.LastHit = "";
                    r.Update(1.0 / 120, inp);
                    steps++;
                    st.Dist += Geom2D.Length(r.X - px, r.Y - py); px = r.X; py = r.Y;
                    if (r.LastHit == "wall" || r.LastHit == "graze") lastWall = steps;
                    bool crashed = r.Crashed > 0;
                    if (crashed && !wasCrashed) st.Crashes++;
                    wasCrashed = crashed;
                    if (wasGround && !r.OnGround)
                    {
                        st.Takeoffs++;
                        if (r.LastHit == "ramp") st.Ramps++;
                        else if (steps - lastWall >= 60) st.Terrain++;
                        inAir = true;
                    }
                    if (!r.OnGround) airSteps++;
                    if (!wasGround && r.OnGround && inAir) closeAir();
                    wasGround = r.OnGround;
                }
            }
            if (!r.OnGround && inAir) closeAir();
            return st;
        }

        static (double km, int terrain) Sum(IEnumerable<RideRow> rs) => (rs.Sum(r => r.St.Dist) / 1000, rs.Sum(r => r.St.Terrain));

        [Test]
        public void RodeTheSeededSpots()
        {
            Assert.That(rows.Count(r => r.Spot.Groomer) / 2, Is.EqualTo(Groomers), "groomer spots ridden");
            Assert.That(rows.Count(r => !r.Spot.Groomer) / 2, Is.EqualTo(Tracks), "cat track spots ridden");
        }

        [Test]
        public void FewTerrainTakeoffsOnGroomersAndCatTracks()
        {
            var (km, terrain) = Sum(rows);
            TestContext.WriteLine($"{terrain} terrain takeoffs over {km:F2} km in {rows.Count} rides");
            Assert.That(km, Is.GreaterThan(5), "km ridden (an empty or stalled set would pass on its own)");
            Assert.That(terrain / km, Is.LessThanOrEqualTo(MaxTerrainPerKm), "terrain takeoffs per km");
        }

        [Test]
        public void LinkedCarvesNeverLeaveTheSnowOnTheirOwn()
        {
            var (km, terrain) = Sum(rows.Where(r => r.Carve));
            Assert.That(terrain, Is.EqualTo(0), $"terrain takeoffs over {km:F2} km of carves");
        }
    }
}
