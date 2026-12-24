using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Game.Ride;
using SnowboardAnywhere.Game.Trees;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.EngineFree.Tests
{
    /// <summary>
    /// Vail's gladed runs ridden on Realistic with the whole forest solid, counting the trunks met in the air, with those hits
    /// off (how it was) and on. The rider threads the trees as a player does: every tenth of a second he picks the clear way
    /// nearest the run's line. The table it prints is the one to read after a change to what a rider in the air can hit.
    /// </summary>
    public sealed class GladeAirTests
    {
        const double Seconds = 90, Look = 1.4, Decide = 0.1;
        /// <summary>the least time the trunk of a crash in the air was in sight (s)</summary>
        const double InSight = 0.5;

        /// <summary>the closing speed under which a touch in the air is not counted (m/s)</summary>
        const double Touch = 1;

        static readonly List<float[]> Beside = new List<float[]>();

        enum Pop { No, WhenClear, Blind }

        /// <summary>how he rides: the speed he brakes down to (m/s), and whether he pops every few seconds, looking first or not</summary>
        sealed class Style
        {
            public string Name;
            public double Speed;
            public Pop Pop;
        }

        static readonly Style[] Styles =
        {
            new Style { Name = "8 m/s", Speed = 8 }, new Style { Name = "12 m/s", Speed = 12 },
            new Style { Name = "12 m/s, popping when the way is clear", Speed = 12, Pop = Pop.WhenClear },
            new Style { Name = "12 m/s, popping without looking", Speed = 12, Pop = Pop.Blind },
        };

        sealed class Tally
        {
            public int Rides, Airs, Met, Grazes, Bounces, Crashes, SnowHits, SnowCrashes, Falls;
            public double Metres, AirTime;
            /// <summary>per crash in the air: how long before it he left the snow, and how long the trunk had been in sight ahead</summary>
            public readonly List<(double Air, double Seen)> Warning = new List<(double, double)>();

            public void Add(Tally t)
            {
                Rides += t.Rides; Airs += t.Airs; Met += t.Met; Grazes += t.Grazes; Bounces += t.Bounces; Crashes += t.Crashes;
                SnowHits += t.SnowHits; SnowCrashes += t.SnowCrashes; Falls += t.Falls; Metres += t.Metres; AirTime += t.AirTime;
                Warning.AddRange(t.Warning);
            }

            public override string ToString() =>
                $"{Rides} rides, {Metres / 1000:F1} km, {Airs} airs ({AirTime:F0} s) | "
                + $"in the air: met {Met}, grazed {Grazes}, bounced {Bounces}, crashed {Crashes} | on the snow: hit {SnowHits}, crashed {SnowCrashes} | "
                + $"crashed on a tree {Crashes + SnowCrashes} in all, other falls {Falls}";
        }

        /// <summary>the forest as it was: nothing solid to a rider in the air</summary>
        sealed class SolidOnTheSnow : ICollider
        {
            readonly Collider _c;
            public SolidOnTheSnow(Collider c) { _c = c; }
            public RockDome rockDome(double x, double y, double span, RockDome o) => _c.rockDome(x, y, span, o);
            public double floorAt(double x, double y, double z, double reach) => _c.floorAt(x, y, z, reach);
            public Hit resolve(double x, double y, double z, double r, Aloft aloft = Aloft.No) =>
                aloft == Aloft.Flying ? null : _c.resolve(x, y, z, r);
            public double brushAt(double x, double y, double z, double r) => _c.brushAt(x, y, z, r);
            public double segmentHit(double ax, double ay, double az, double bx, double by, double bz, double pad = 0.4) =>
                _c.segmentHit(ax, ay, az, bx, by, bz, pad);
        }

        /// <summary>one of the runs, once each way: no crash in the air is off a trunk he had no time to see</summary>
        [Test]
        public void ATrunkHitInTheAirWasInSight() => RideTheGlades(1, 1);

        [Test, Explicit("the whole count, about four minutes")]
        public void TrunksMetInTheAirOnTheGladedRuns() => RideTheGlades(int.MaxValue, 3);

        static void RideTheGlades(int runs, int lanes)
        {
            var was = Styles.ToDictionary(s => s, _ => new Tally());
            var now = Styles.ToDictionary(s => s, _ => new Tally());
            var pack = PackReader.Load(Repo.PackDir("vail"));
            var session = new RideSession(new PackStream(pack, new ConcurrentQueue<string>().Enqueue));
            var burial = new TreeBurial(pack, Snowpack.snowpackState(2, SnowDay.mid, 0));
            session.Trees.Burial = burial;
            session.Ground.setMoguls(1, Moguls.MOGUL_CREEP_M_PER_DAY * 92); // February, as VailRide
            var generator = new TreeGenerator(pack, Repo.Contract) { Burial = burial };
            var cells = new Dictionary<(int, int), TreeCell>();
            var stems = new StemColliders(() => cells, session.Colliders);
            // one ride after another: the sim's steps share static scratch, so riders on two threads spoil each other
            foreach (var run in pack.Features.Runs.Where(r => r.Gladed && !r.Area).Take(runs))
            {
                var line = Downhill(run.Points);
                Grow(cells, generator, pack.Meta.Instances, line);
                foreach (var style in Styles)
                    for (int lane = 0; lane < lanes; lane++)
                    {
                        was[style].Add(Ride(session, stems, line, style, lane, false));
                        now[style].Add(Ride(session, stems, line, style, lane, true));
                    }
            }
            foreach (var s in Styles)
            {
                TestContext.Out.WriteLine($"{s.Name}\n  before: {was[s]}\n  after:  {now[s]}");
                foreach (var w in now[s].Warning.OrderBy(w => w.Seen))
                    TestContext.Out.WriteLine($"    crashed {w.Air:F2} s off the snow, the trunk in sight ahead for {w.Seen:F2} s");
            }
            Assert.That(now.Values.Sum(t => t.Metres), Is.GreaterThan(1000));
            foreach (var w in now.Values.SelectMany(t => t.Warning)) Assert.That(w.Seen, Is.GreaterThan(InSight));
        }

        static List<double[]> Downhill(double[][] points) =>
            (points[0][2] >= points[points.Length - 1][2] ? points : points.Reverse()).ToList();

        /// <summary>the generated stems of every cell within reach of the line, at the full Forest setting</summary>
        static void Grow(Dictionary<(int, int), TreeCell> cells, TreeGenerator generator, InstancesMeta inst, List<double[]> line)
        {
            double reach = inst.CellSize / 2 + 200;
            var near = generator.Cells().Where(c => !cells.ContainsKey(c) && line.Any(p =>
                Math.Abs(inst.MinX + (c.cx + 0.5) * inst.CellSize - p[0]) < reach
                && Math.Abs(inst.MinY + (c.cy + 0.5) * inst.CellSize - p[1]) < reach)).ToList();
            foreach (var c in near) cells[c] = generator.Build(c.cx, c.cy, 1, false);
        }

        static Tally Ride(RideSession session, StemColliders stems, List<double[]> line, Style style, int lane, bool solid)
        {
            var solids = session.Colliders.Collider;
            var tally = new Tally { Rides = 1 };
            var r = new Rider(session.RiderGround, solid ? (ICollider)solids : new SolidOnTheSnow(solids)) 
            {
                Lines = session.Ground.treeLines,
                FallLine = 0, // as GhostLineBot: Realistic's edge catches throw a bot on traverses, which is no tree's doing
            };
            var w = r.SnowWorld;
            w.hour = 11; w.day = SnowDay.mid; w.zLow = session.Pack.Meta.ZMin; w.zHigh = session.Pack.Meta.ZMax;
            double heading = Math.Atan2(line[1][0] - line[0][0], line[1][1] - line[0][1]);
            double x = line[0][0] + Math.Cos(heading) * (lane - 1) * 6, y = line[0][1] - Math.Sin(heading) * (lane - 1) * 6;
            session.Surround(x, y); stems.Update(x, y);
            r.Reset(x, y, heading, lane + 1);
            int leg = 1;
            double decide = 0, want = heading, air = 0, pop = 2 + lane * 0.7, pinned = 0;
            bool wasAir = false, wasDown = false, wasHit = false;
            var trail = new Queue<(double X, double Y, double Vx, double Vy)>();
            var input = new Input();
            var met = new HashSet<float>();
            for (int step = 0; step < Seconds / Tuning.Step; step++)
            {
                if (step % 60 == 0) { session.Surround(r.X, r.Y); stems.Update(r.X, r.Y); }
                if ((decide -= Tuning.Step) <= 0) { decide = Decide; want = Pick(r, solids, line, ref leg, want); }
                if (leg >= line.Count) break;
                double travel = r.Speed > 1 ? Math.Atan2(r.Vx, r.Vy) : r.Heading;
                double steer = r.OnGround ? Math.Clamp(2 * RiderMath.Wrap(want - travel), -1, 1) : 0;
                input.Steer += (steer - input.Steer) * Math.Min(1, Tuning.Step / 0.1); // a rider rolls onto an edge
                input.Brake = r.OnGround && r.Speed > style.Speed;
                input.Tuck = r.OnGround && r.Speed < 3;
                pop -= Tuning.Step;
                bool pops = style.Pop != Pop.No && r.OnGround;
                input.JumpHeld = pops && pop < 0.6;
                input.JumpReleased = pops && pop <= 0 && (style.Pop == Pop.Blind || Clear(r, solids, travel, Look * r.Speed) >= 1);
                if (input.JumpReleased) { input.JumpHeld = false; pop = 3; }
                r.LastHit = "";
                double px = r.X, py = r.Y;
                bool flying = !r.OnGround && r.Crashed <= 0;
                trail.Enqueue((r.X, r.Y, r.Vx, r.Vy));
                if (trail.Count > 360) trail.Dequeue();
                r.Update(Tuning.Step, input);
                tally.Metres += Geom2D.Length(r.X - px, r.Y - py);
                bool down = r.Crashed > 0, up = !r.OnGround && !down, hit = r.LastHit == "wall" || r.LastHit == "graze";
                if (up && !wasAir) { tally.Airs++; air = 0; met.Clear(); }
                if (up) { air += Tuning.Step; tally.AirTime += Tuning.Step; }
                if (flying && !solid)
                {
                    var through = solids.resolve(r.X, r.Y, r.Z, Tuning.BodyR, Aloft.Flying);
                    if (through != null && r.Vx * through.nx + r.Vy * through.ny < -Touch && met.Add((float)through.top)) tally.Met++;
                }
                if (flying && hit)
                {
                    if (down) { tally.Crashes++; tally.Warning.Add((air, Seen(trail, solids, r))); }
                    else if (r.HitSpeed > Touch && r.LastHit == "graze") tally.Grazes++;
                    else if (r.HitSpeed > Touch) tally.Bounces++;
                    if (down || r.HitSpeed > Touch) tally.Met++;
                }
                else if (!wasDown && !wasHit && hit && (down || r.HitSpeed > Touch)) { tally.SnowHits++; if (down) tally.SnowCrashes++; }
                else if (!wasDown && down) tally.Falls++;
                wasAir = up; wasDown = down; wasHit = hit;
                // pinned against a trunk he can't steer off: on from the next clear snow down the line
                pinned = r.Speed < 1 && !down ? pinned + Tuning.Step : 0;
                if (pinned > 3) { pinned = 0; wasAir = false; trail.Clear(); if (!MoveOn(session, stems, r, line, ref leg)) break; }
            }
            return tally;
        }

        static bool MoveOn(RideSession session, StemColliders stems, Rider r, List<double[]> line, ref int leg)
        {
            var solids = session.Colliders.Collider;
            for (; leg < line.Count; leg++)
            {
                var a = line[leg - 1]; var b = line[leg];
                double l = Geom2D.Length(b[0] - a[0], b[1] - a[1]), ux = (b[0] - a[0]) / l, uy = (b[1] - a[1]) / l;
                for (double d = Math.Max(0, (r.X - a[0]) * ux + (r.Y - a[1]) * uy + 10); d < l; d += 2)
                {
                    double x = a[0] + ux * d, y = a[1] + uy * d;
                    session.Surround(x, y); stems.Update(x, y);
                    if (solids.near(x, y, 2).Count > 0) continue;
                    r.Reset(x, y, Math.Atan2(ux, uy), leg);
                    return true;
                }
            }
            return false;
        }

        /// <summary>
        /// how long before a crash the trunk he hit had been in sight (s, at most the 3 s kept): within 30 deg of the way he was
        /// going, with no other trunk between
        /// </summary>
        static double Seen(Queue<(double X, double Y, double Vx, double Vy)> trail, Collider solids, Rider r)
        {
            int n = 0;
            foreach (var p in trail.Reverse())
            {
                double dx = r.X - p.X, dy = r.Y - p.Y, d = Geom2D.Length(dx, dy), v = Geom2D.Length(p.Vx, p.Vy);
                if (d > 0.5 && ((dx * p.Vx + dy * p.Vy) / Math.Max(1e-6, d * v) < 0.866
                    || solids.segmentHit(p.X, p.Y, r.Pack.groundHeight(p.X, p.Y) + 1.5, r.X, r.Y, r.Z + 1, 0) < 1)) break;
                n++;
            }
            return n * Tuning.Step;
        }

        /// <summary>the share of `reach` m along a heading clear of trunks; the segment test skips one he is already beside</summary>
        static double Clear(Rider r, Collider solids, double heading, double reach)
        {
            foreach (var c in solids.near(r.X, r.Y, 0.7, Beside))
                if ((c[0] - r.X) * Math.Sin(heading) + (c[1] - r.Y) * Math.Cos(heading) > 0.2) return 0;
            double x = r.X + Math.Sin(heading) * reach, y = r.Y + Math.Cos(heading) * reach;
            return solids.segmentHit(r.X, r.Y, r.Z + 0.5, x, y, r.Pack.groundHeight(x, y) + 0.5, 0.7);
        }

        /// <summary>the clear way nearest the line: the first heading out from it with no trunk within `Look` s, else the longest</summary>
        static double Pick(Rider r, Collider solids, List<double[]> line, ref int leg, double was)
        {
            while (leg < line.Count && Passed(line[leg - 1], line[leg], r)) leg++;
            if (leg >= line.Count) return was;
            var a = line[leg - 1]; var b = line[leg];
            double l = Geom2D.Length(b[0] - a[0], b[1] - a[1]), ux = (b[0] - a[0]) / l, uy = (b[1] - a[1]) / l;
            double along = Math.Min(l, (r.X - a[0]) * ux + (r.Y - a[1]) * uy + 20);
            double aim = Math.Atan2(a[0] + ux * along - r.X, a[1] + uy * along - r.Y);
            double reach = Math.Max(6, Look * r.Speed), best = aim, far = -1;
            for (int i = 0; i <= 14; i++)
                foreach (int side in new[] { 1, -1 })
                {
                    double h = aim + side * i * 5 * Tuning.D2R, clear = Clear(r, solids, h, reach);
                    if (clear >= 1) return h;
                    if (clear > far) { far = clear; best = h; }
                }
            return best;
        }

        /// <summary>within a few metres of the end of the leg from a to b, or past it</summary>
        static bool Passed(double[] a, double[] b, Rider r)
        {
            double dx = b[0] - a[0], dy = b[1] - a[1];
            return ((r.X - b[0]) * dx + (r.Y - b[1]) * dy) / Math.Max(1e-6, Geom2D.Length(dx, dy)) > -5;
        }
    }
}
