using System;
using System.Linq;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Sim;
using UnityEngine;

namespace SnowboardAnywhere.Game.Snow
{
    /// <summary>
    /// FEAT-438 (U-49): tracks in the snow as real grooves, TS game/src/world/Tracks.ts. Every 0.5 m on the snow a
    /// cross-section is laid across the travel direction (TrackLane): a pressed floor `depth` below the snow, steep walls
    /// and a feathered lip each side. Its width is the board's footprint across the travel, L |sin slip| + W |cos slip|
    /// (FEAT-065), so a hockey stop scrapes a band about a board length wide with a ridge of pushed snow downhill. On edge
    /// the trench morphs from a wedge into a 1 cm knife cut (FEAT-109). FEAT-044: in soft snow the floor is 0.7 of the
    /// loose snow depth (up to 25 cm) and the knife-cut collapse is held back, so a powder trench is the board's width and
    /// never wider; on a groomer it is the 5 cm groove. Skis cut two lanes (one band when they overlap, BUG-044); on foot
    /// and slipping each boot drags a groove (FEAT-068). No groove on rock the terrain shows (BUG-043). The lanes also
    /// stamp the deformation target (SnowDeform). Sections sit on the snow as drawn (DrawnGround, BUG-065).
    /// The physics does not ride the tracks, in TS or here.
    /// </summary>
    public sealed class SnowTracks : IDisposable
    {
        const double Step = 0.5, AcrossFreeze = 1, HalfGrowPerM = 0.5;
        /// <summary>m: the groomer's groove, and the deepest trench in bottomless powder</summary>
        public const double Depth = 0.05, MaxDepth = 0.25;
        const double RockCut = 0.5, RockFade = 0.3;
        static readonly double DigEdge = 15 * Math.PI / 180, TrackEdgeFull = 55 * Math.PI / 180;
        const double SoftTilt = 0.3;
        /// <summary>FEAT-107: how many times faster tracks fill in while it snows: clear 1, flurries 2, storm 5</summary>
        public float fillRate = 1;
        /// <summary>the deformation window the lanes stamp into, and their stamp material (other drawn-only dents use both)</summary>
        public SnowDeform Deform => deform;
        public Material StampMaterial => stampMaterial;

        readonly DemGround ground;
        readonly DrawnGround drawn;
        readonly Material material, stampMaterial;
        readonly Transform parent;
        readonly SnowDeform deform;
        TrackLane[] lanes = Array.Empty<TrackLane>();
        readonly TrackLane[] bootLanes;
        double[] offsets = { 0 };
        Discipline discipline = Discipline.Board;
        bool merged;
        double dirX = double.NaN, dirY = double.NaN, lastHalf = double.NaN, lastX = double.NaN, lastY = double.NaN, tiltS, bootX = double.NaN, bootY = double.NaN;
        bool dirFromHeading;
        readonly double[] laneHalf = { double.NaN, double.NaN };
        readonly double[] nTmp = new double[3], exTmp = new double[2], coverTmp = new double[2];
        readonly Func<float, float, float> surface;

        /// <param name="deform">the deformation target the lanes stamp (null: none)</param>
        public SnowTracks(DemGround ground, Material material, Material stampMaterial, SnowDeform deform, Transform parent = null)
        {
            this.ground = ground; this.material = material; this.stampMaterial = stampMaterial; this.parent = parent; this.deform = deform;
            drawn = new DrawnGround(ground);
            surface = (x, z) => { var o = WorldFrame.Origin; return (float)(drawn.height(x + o.x, z + o.y) - o.z); };
            bootLanes = new[] { NewLane("boot skid tracks"), NewLane("boot skid tracks") };
            SetDiscipline(Discipline.Board);
        }

        TrackLane NewLane(string name)
        {
            var l = new TrackLane(name, material, stampMaterial, parent);
            deform?.sources.Add(l);
            return l;
        }

        void DropLane(TrackLane l)
        {
            deform?.sources.Remove(l);
            l.Dispose();
        }

        public void SetDiscipline(Discipline d)
        {
            if (d == discipline && lanes.Length > 0) return;
            discipline = d;
            merged = false;
            foreach (var l in lanes) DropLane(l);
            offsets = d == Discipline.Ski ? new[] { -0.12, 0.12 } : new[] { 0.0 };
            lanes = new TrackLane[offsets.Length];
            for (int i = 0; i < lanes.Length; i++) lanes[i] = NewLane("board tracks");
            SnowDeform.MarkDirty();
            lastX = double.NaN;
        }

        /// <summary>
        /// Per frame, on the render pose (TS RideFrame.syncView: rider.applyRenderPose() first, restoreSimPose() after).
        /// `riding` = on a chair or gondola (no track). Uploads the changed vertices at the end.
        /// </summary>
        public void Update(Rider r, float dt, bool riding)
        {
            foreach (var l in lanes) l.Tick(dt * fillRate);
            foreach (var l in bootLanes) l.Tick(dt * fillRate);
            BootSkid(r);
            Lay(r, riding);
            foreach (var l in lanes) l.Flush();
            foreach (var l in bootLanes) l.Flush();
        }

        void Lay(Rider r, bool riding)
        {
            if (!r.OnGround || riding || r.Crashed > 0 || r.Unstrapped) { foreach (var l in lanes) l.Gap(); lastX = double.NaN; return; }
            if (!double.IsNaN(lastX) && Geom2D.Length(r.X - lastX, r.Y - lastY) < Step) return;
            // a jump in position (teleport, restart) starts a new track instead of a long straight groove
            double moved = double.IsNaN(lastX) ? double.PositiveInfinity : Geom2D.Length(r.X - lastX, r.Y - lastY);
            if (moved > 6) foreach (var l in lanes) l.Gap();
            lastX = r.X; lastY = r.Y;
            double sp = Geom2D.Length(r.Vx, r.Vy);
            // BUG-019: below AcrossFreeze the velocity direction is noise: keep the last good one (a fresh stroke takes the heading)
            if (sp > AcrossFreeze || moved > 6 || double.IsNaN(dirX) || (dirFromHeading && sp > 0.3))
            {
                dirFromHeading = sp <= 0.3;
                dirX = sp > 0.3 ? r.Vx / sp : Math.Sin(r.Heading); dirY = sp > 0.3 ? r.Vy / sp : Math.Cos(r.Heading);
            }
            double fx = dirX, fy = dirY, ax = fy, ay = -fx; // right-hand side, pack axes
            double skid = Math.Min(1, r.Skid);
            var sn = r.Snow;
            double powder = Clamp01(sn.powder + 0.6 * sn.slush + 0.3 * sn.chop - 0.9 * sn.ice); // FEAT-053
            double soft = Clamp01((sn.depth - 0.03) / 0.15); // FEAT-044: 0 on a groomer, 1 in powder
            bool ski = discipline == Discipline.Ski;
            double gs = Math.Abs(Math.Sin(r.Slip)), gc = Math.Abs(Math.Cos(r.Slip));
            double L = ski ? 1.7 : 1.55, W = ski ? 0.1 : 0.26;
            double scrape = Math.Max(skid, gs);
            double phi = r.Edge; // + the right-hand edge
            // the edge flips in a couple of sections: smooth the tilt over a few metres so the line slides across the board
            double raw = Math.Sign(phi) * Math.Min(1, Math.Abs(phi) / TrackEdgeFull) * (1 - scrape);
            tiltS = moved > 6 ? raw : tiltS + (raw - tiltS) * (1 - Math.Exp(-moved / 1.2));
            double tilt = tiltS * (1 - (1 - SoftTilt) * soft); // FEAT-044: soft snow keeps the wedge
            double edge = Math.Abs(tilt), ec = TrackLane.EdgeCurve((float)edge);
            double dig = Math.Max(r.BrakeAmt, Math.Min(1, Math.Abs(phi) / DigEdge)); // FEAT-134
            double halfRaw = Math.Max(TrackLane.MinHalf, 0.5 * (L * gs + W * gc * (1 - 0.95 * ec)) + (ski ? 0.05 : 0.15) * skid * dig);
            double half = moved > 6 || double.IsNaN(lastHalf) ? halfRaw : Math.Min(halfRaw, lastHalf + HalfGrowPerM * moved); // BUG-019
            lastHalf = half;
            double depth = Math.Min(MaxDepth, Math.Max(Depth * (1 + 0.3 * powder), 0.7 * sn.depth) * (1 + 0.3 * edge + 0.4 * r.HardCarve * edge))
                * (1 - 0.6 * scrape) * (r.Surface.Rock + r.Surface.Scree > 0.5 ? 0.3 : 1);
            double shift = 0.5 * W * gc * ec * Math.Sign(tilt); // the cut sits under the engaged edge
            double ridge = 0.07 * r.Scrape * (0.4 + 0.6 * Math.Max(0, 1 - sp / 12)) * (0.6 + 0.6 * powder);
            double dn = Geom2D.Length(r.Normal[0], r.Normal[1]);
            double ridgeSide = dn > 0.02 ? (ax * r.Normal[0] + ay * r.Normal[1]) / dn : 0;
            // BUG-044: overlapping ski bands become one band (merge at overlap, split at 80 %)
            double spread = offsets.Length > 1 ? Math.Abs(offsets[1] - offsets[0]) * 0.5 * gc : 0;
            bool was = merged;
            merged = spread > 0 && (merged ? half > spread * 0.8 : half > spread);
            if (merged != was && lanes.Length > 0) lanes[0].Gap();
            for (int i = 0; i < offsets.Length; i++)
            {
                if (merged && i > 0) { lanes[i].Gap(); continue; }
                double o = merged ? shift : offsets[i] * gc + shift;
                double want = merged ? half + spread : half, prev = laneHalf[i];
                double bandHalf = moved > 6 || double.IsNaN(prev) ? want : Math.Min(want, prev + HalfGrowPerM * moved);
                laneHalf[i] = bandHalf;
                double cx = r.X + ax * o, cy = r.Y + ay * o, g = drawn.height(cx, cy);
                double rock = RockAt(cx, cy, g);
                if (rock > RockCut) { lanes[i].Gap(); continue; }
                double fill = rock > RockFade ? 1 - (rock - RockFade) / (RockCut - RockFade) : 1;
                lanes[i].Add(WorldFrame.ToUnity(cx, cy, g), (float)ax, (float)ay, (float)bandHalf, (float)depth, (float)tilt, surface,
                    (float)ridge, (float)ridgeSide, (float)gs, (float)fill, Normal(cx, cy), (float)soft, (float)(gs * dig));
            }
        }

        /// <summary>FEAT-068: on foot and slipping, each boot drags a narrow, shallow, slightly polished groove</summary>
        void BootSkid(Rider r)
        {
            if (!r.Slipping) { foreach (var l in bootLanes) l.Gap(); bootX = double.NaN; return; }
            double moved = double.IsNaN(bootX) ? double.PositiveInfinity : Geom2D.Length(r.X - bootX, r.Y - bootY);
            if (moved < 0.25) return;
            if (moved > 6) foreach (var l in bootLanes) l.Gap();
            bootX = r.X; bootY = r.Y;
            double sp = Geom2D.Length(r.Vx, r.Vy);
            double fx = sp > 0.1 ? r.Vx / sp : -r.Normal[0], fy = sp > 0.1 ? r.Vy / sp : -r.Normal[1], fl = Geom2D.Length(fx, fy);
            if (fl == 0) fl = 1;
            double ax = fy / fl, ay = -fx / fl, rx = Math.Cos(r.Heading), ry = -Math.Sin(r.Heading);
            double depth = Math.Max(0.015, r.Sink * 0.7);
            for (int i = 0; i < 2; i++)
            {
                int side = i == 0 ? -1 : 1;
                double cx = r.X + rx * side * 0.11, cy = r.Y + ry * side * 0.11, g = drawn.height(cx, cy);
                if (double.IsNaN(g)) continue;
                bootLanes[i].Add(WorldFrame.ToUnity(cx, cy, g), (float)ax, (float)ay, 0.07f, (float)depth, 0, surface, 0.01f, 0, 0.4f, 1, Normal(cx, cy), (float)Math.Min(1, r.Sink / 0.2), 0.4f);
            }
        }

        Vector3 Normal(double x, double y) => WorldFrame.Dir(ground.groundNormal(x, y, nTmp));

        /// <summary>rock and scree the terrain shows at (x, y), height z (BUG-035: exposure rock too)</summary>
        double RockAt(double x, double y, double z)
        {
            if (ground.pack.Mask == null) return 0;
            var ex = ground.exposureAt(x, y, exTmp);
            if (ex[0] < 0.15 && ex[1] < 0.05) return 0;
            var n = ground.groundNormal(x, y, nTmp);
            var c = RockCover.rockCover(ex[0], ex[1], x, z, -y, n[2], coverTmp);
            return c[0] + c[1];
        }

        static double Clamp01(double v) => Math.Max(0, Math.Min(1, v));

        /// <summary>sections laid in every lane (board, ski and boot grooves)</summary>
        public int Sections => lanes.Sum(l => l.Count) + bootLanes.Sum(l => l.Count);

        /// <summary>every lane emptied: the snow as before the first track (a time trial's ghost run starts on it)</summary>
        public void Clear()
        {
            foreach (var l in lanes) l.Clear();
            foreach (var l in bootLanes) l.Clear();
            lastX = double.NaN; bootX = double.NaN;
        }

        public void Dispose()
        {
            foreach (var l in lanes) DropLane(l);
            foreach (var l in bootLanes) DropLane(l);
            lanes = Array.Empty<TrackLane>();
        }
    }
}
