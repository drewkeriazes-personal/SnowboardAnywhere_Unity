using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.Lifts
{
    /// <summary>
    /// FEAT-441 (U-52): the TS world/Lifts.ts scene side (TS class Lifts, which answers the sims' LiftNetwork). One GameObject per lift under <see cref="Root"/>: its towers,
    /// tower heads, footings and terminals in one static mesh, the two ropes as lines, and its carriers, moved by
    /// <see cref="Update"/> and drawn as one instanced mesh (LiftCarriers).
    /// Lifts are built at once on whatever ground is loaded, then rebuilt as better ground arrives
    /// (<see cref="Maintain"/>): level 1 once the coarse, mid and far tiles under the line are in, level 2 once the fine
    /// ones are, for lifts whose bottom is within 400 m of the rider. The gold boarding ring under <see cref="Markers"/>.
    ///
    /// For the rider (U-27 / U-29): <see cref="All"/> are the lines (LiftRuntime carries LiftLine's fields),
    /// <see cref="NearestBoardable"/>, <see cref="BoardableNear"/>, LiftRuntime.SeatAt (the seat `up` m from the loading
    /// point) and LiftRuntime.CarrierAt (any carrier's grip at a time). While riding, pass Update the rider's lift and `up`
    /// (BUG-058: the line keeps step with the rider) and the seat as `hide` (that carrier is not drawn: the rider's own chair
    /// is). It is the sims' <see cref="ILiftNetwork"/>: the ride's LiftRide and Outrun ask it about the lines. This file
    /// is the rules, engine-free; the GameObjects are LiftNetwork.Unity.cs.
    /// </summary>
    public sealed partial class LiftNetwork : ILiftNetwork
    {
        /// <summary>BUG-078: the still tools pin the carriers to this time whatever the sim time; null: the sim time</summary>
        public double? CarrierTime;
        /// <summary>
        /// BUG-150: the ring's outer radius (m), the boarding zone itself (the lift ride's boardRange, TS Lifts.ringRadius)
        /// </summary>
        public readonly double RingRadius;

        readonly PackStream stream;
        readonly LiftTowerRule towerRule;
        readonly List<LiftRuntime> lifts = new List<LiftRuntime>();
        /// <summary>terrain level each lift was built on: 0 none (station heights only), 1 coarse to far, 2 fine (1 m)</summary>
        readonly List<int> level = new List<int>();
        /// <summary>each lift is drawn (the ground under its cable was real once, or nothing is waited for)</summary>
        readonly List<bool> shown = new List<bool>();
        readonly Func<double, double, double, double, bool> groundReady;
        double maintainAcc, time;
        readonly double[] tmp = new double[3];

        public IReadOnlyList<LiftRuntime> All => lifts;
        /// <summary>the carriers' clock (s): where <see cref="LiftRuntime.CarrierAt"/> puts them now</summary>
        public double Clock => time;

        /// <summary>
        /// The lines with nothing drawn. Internal: Unity code takes the public constructor, which parents
        /// <c>Root</c> and then draws every lift (the drawing places lifts in world space, so it can't run in here).
        /// </summary>
        /// <param name="towerRule">the contract's tower spacing, heights and gondola types</param>
        /// <param name="ringRadius">the boarding zone's radius, which the ring draws (m)</param>
        /// <param name="groundReady">
        /// is the terrain drawn over (minX, minY, maxX, maxY) pack metres real (TerrainLod.GroundReady)? Each lift
        /// is hidden until it is under its whole cable; null shows them at once
        /// </param>
        internal LiftNetwork(PackStream stream, LiftTowerRule towerRule, double ringRadius,
            Func<double, double, double, double, bool> groundReady)
        {
            this.stream = stream;
            this.towerRule = towerRule;
            this.groundReady = groundReady;
            RingRadius = ringRadius;
            foreach (var f in stream.Reader.Features.Lifts)
            {
                if (f.Stations == null || f.Stations.Length < 2) continue;
                lifts.Add(LiftRuntime.Build(f, Ground, towerRule));
                level.Add(0);
                shown.Add(groundReady == null);
            }
        }

        double Ground(double x, double y) => LiftRuntime.RealGround(stream.Reader, x, y);

        /// <summary>
        /// Once a frame: rebuild lifts as better ground arrives (TS Lifts.maintain), every 0.5 s, at most `cap` a pass.
        /// Returns how many it rebuilt.
        /// </summary>
        public int Maintain(double dt, double riderX, double riderY, int cap = 2)
        {
            maintainAcc += dt;
            if (maintainAcc < 0.5) return 0;
            maintainAcc = 0;
            return Pass(riderX, riderY, cap, out _);
        }

        /// <summary>
        /// For a still: load the ground under every lift a rider at (x, y) would get (waiting on the tiles), rebuild, and put
        /// the carriers at <see cref="CarrierTime"/> (else 0), as TS cishot polls maintain(1, x, y, Infinity) until settled.
        /// </summary>
        public void Settle(double x, double y, double timeoutS = 600)
        {
            var t0 = DateTime.UtcNow;
            while (true)
            {
                stream.Apply();
                Pass(x, y, int.MaxValue, out bool waiting);
                if (!waiting) break;
                if ((DateTime.UtcNow - t0).TotalSeconds > timeoutS) throw new TimeoutException($"lift ground not loaded after {timeoutS} s");
                Thread.Sleep(2);
            }
            Advance(CarrierTime ?? 0);
            PlaceAllCarriers();
        }

        int Pass(double riderX, double riderY, int cap, out bool waiting)
        {
            waiting = false;
            int rebuilt = 0;
            var r = stream.Reader;
            for (int i = 0; i < lifts.Count && rebuilt < cap; i++)
            {
                var st = lifts[i].feature.Stations;
                double x0 = double.MaxValue, y0 = double.MaxValue, x1 = double.MinValue, y1 = double.MinValue;
                foreach (var p in st) { x0 = Math.Min(x0, p[0]); x1 = Math.Max(x1, p[0]); y0 = Math.Min(y0, p[1]); y1 = Math.Max(y1, p[1]); }
                x0 -= 30; y0 -= 30; x1 += 30; y1 += 30;
                if (level[i] < 1)
                {
                    bool all = true;
                    foreach (var s in r.Sets) if (s != r.Fine && !stream.Request(s, x0, y0, x1, y1)) all = false;
                    if (all) { Rebuild(i, 1); rebuilt++; } else waiting = true;
                    continue;
                }
                if (level[i] < 2 && r.Fine != null)
                {
                    var b = lifts[i].bottom;
                    if (Geom2D.Length(b[0] - riderX, b[1] - riderY) > 400) continue;
                    if ((x1 - x0) * (y1 - y0) > 4e6) continue; // very long lines: level 1 is enough
                    if (stream.Request(r.Fine, x0, y0, x1, y1)) { Rebuild(i, 2); rebuilt++; } else waiting = true;
                }
            }
            return rebuilt;
        }

        /// <summary>rebuild lift i on the ground loaded now; the runtime keeps its identity (a ride in progress goes on)</summary>
        void Rebuild(int i, int lv)
        {
            LiftRuntime.Build(lifts[i].feature, Ground, towerRule, lifts[i]);
            level[i] = lv;
            Redraw(i);
        }

        /// <summary>
        /// The carriers' clock, without moving their objects (Unity's Update does both, TS Lifts.update): the time is
        /// <see cref="CarrierTime"/> when set, else <paramref name="simTime"/>; hidden lifts whose ground is real show;
        /// `carried` / `up`: the lift the rider rides and how far up it (BUG-058: its carriers keep step with the rider).
        /// </summary>
        public void Advance(double simTime, LiftRuntime carried = null, double up = 0)
        {
            time = CarrierTime ?? simTime;
            Reveal();
            carried?.KeepStep(time, up);
        }

        /// <summary>
        /// The runs (start, count) that draw <paramref name="count"/> carriers in draws of at most <paramref name="max"/>,
        /// leaving out <paramref name="hidden"/> (-1: none), into <paramref name="runs"/>, which is cleared first: no
        /// garbage, since it runs per lift and camera every frame.
        /// </summary>
        public static void CarrierRuns(int count, int hidden, int max, List<(int start, int count)> runs)
        {
            runs.Clear();
            bool hides = hidden >= 0 && hidden < count;
            Split(0, hides ? hidden : count);
            if (hides) Split(hidden + 1, count);

            void Split(int from, int to)
            {
                for (int s = from; s < to; s += max) runs.Add((s, Math.Min(max, to - s)));
            }
        }

        /// <summary>lift i was rebuilt: draw it again and put its carriers at the current time (Unity side)</summary>
        partial void Redraw(int i);

        /// <summary>lift i's ground is real now: show its object (Unity side)</summary>
        partial void Revealed(int i);

        /// <summary>every carrier to the current time, none hidden (Unity side)</summary>
        partial void PlaceAllCarriers();

        /// <summary>TS Lifts.reveal: show each lift still hidden once the terrain under its whole cable is real</summary>
        void Reveal()
        {
            for (int i = 0; i < lifts.Count; i++)
            {
                if (shown[i]) continue;
                double x0 = double.MaxValue, y0 = double.MaxValue, x1 = double.MinValue, y1 = double.MinValue;
                foreach (var p in lifts[i].curve)
                {
                    x0 = Math.Min(x0, p[0]); x1 = Math.Max(x1, p[0]); y0 = Math.Min(y0, p[1]); y1 = Math.Max(y1, p[1]);
                }
                if (!groundReady(x0, y0, x1, y1)) continue;
                shown[i] = true;
                Revealed(i);
            }
        }

        /// <summary>lift i is drawn (false while the ground under it is still coming)</summary>
        public bool Shown(int i) => shown[i];

        /// <summary>Nearest lift whose loading point is within `maxDist` m of a point, or null.</summary>
        public LiftRuntime NearestBoardable(double x, double y, double maxDist = 14)
        {
            LiftRuntime best = null;
            double bd = maxDist;
            foreach (var l in lifts)
            {
                double d = Geom2D.Length(l.bottom[0] - x, l.bottom[1] - y);
                if (d < bd) { bd = d; best = l; }
            }
            return best;
        }

        /// <summary>FEAT-323: every lift whose loading point is within `maxDist` m, nearest first (the lift picker's list).</summary>
        public List<LiftRuntime> BoardableNear(double x, double y, double maxDist)
        {
            var o = new List<(double d, LiftRuntime l)>();
            foreach (var l in lifts)
            {
                double d = Geom2D.Length(l.bottom[0] - x, l.bottom[1] - y);
                if (d < maxDist) o.Add((d, l));
            }
            return o.OrderBy(e => e.d).Select(e => e.l).ToList(); // stable, as JS sort: lifts sharing a loading point keep pack order
        }

        // ---------------------------------------------------------------- ILiftNetwork (the lift ride and Outrun)

        LiftLine ILiftNetwork.nearestBoardable(double x, double y, double maxDist) => NearestBoardable(x, y, maxDist);
        IReadOnlyList<LiftLine> ILiftNetwork.boardableNear(double x, double y, double maxDist) => BoardableNear(x, y, maxDist);
        double ILiftNetwork.rideLength(LiftLine l) => LiftLine.rideLength(l);

        Vec3 ILiftNetwork.seatAt(LiftLine l, double up, Vec3 o)
        {
            ((LiftRuntime)l).SeatAt(up, tmp);
            o.x = tmp[0]; o.y = tmp[1]; o.z = tmp[2];
            return o;
        }
    }
}
