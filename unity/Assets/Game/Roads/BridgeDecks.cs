using System;
using System.Collections.Generic;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.Roads
{
    /// <summary>A straight bridge deck (pack metres): the surface runs from a to b at the given z, hw either side (TS Deck)</summary>
    public sealed class Deck
    {
        public double ax, ay, az, bx, by, bz, hw;
    }

    /// <summary>
    /// FEAT-443 (U-54): the bridge decks the rider rides, TS Pack.addDeck / deckHeight in a 32 m grid. TS keeps them on
    /// the Pack, whose groundHeight and groundNormal read them; here <see cref="DeckGround"/> lays them over any ground.
    /// </summary>
    public sealed class BridgeDecks
    {
        const double DECK_CELL = 32;
        public readonly List<Deck> all = new List<Deck>();
        readonly Dictionary<long, List<Deck>> grid = new Dictionary<long, List<Deck>>();

        static long Key(double cx, double cy) => ((long)cx << 32) ^ (uint)(int)cy;

        public void Add(Deck d)
        {
            all.Add(d);
            double pad = d.hw + 1;
            double x0 = Math.Floor((Math.Min(d.ax, d.bx) - pad) / DECK_CELL), x1 = Math.Floor((Math.Max(d.ax, d.bx) + pad) / DECK_CELL);
            double y0 = Math.Floor((Math.Min(d.ay, d.by) - pad) / DECK_CELL), y1 = Math.Floor((Math.Max(d.ay, d.by) + pad) / DECK_CELL);
            for (double cy = y0; cy <= y1; cy++)
                for (double cx = x0; cx <= x1; cx++)
                {
                    long k = Key(cx, cy);
                    if (!grid.TryGetValue(k, out var a)) grid[k] = a = new List<Deck>();
                    a.Add(d);
                }
        }

        /// <summary>the highest deck surface over (x, y), or -Infinity; `hit` the deck it is on</summary>
        public double Height(double x, double y, out Deck hit)
        {
            hit = null;
            if (!grid.TryGetValue(Key(Math.Floor(x / DECK_CELL), Math.Floor(y / DECK_CELL)), out var a)) return double.NegativeInfinity;
            double best = double.NegativeInfinity;
            foreach (var d in a)
            {
                double ex = d.bx - d.ax, ey = d.by - d.ay, l2 = ex * ex + ey * ey;
                double t = ((x - d.ax) * ex + (y - d.ay) * ey) / l2;
                if (t < 0 || t > 1) continue;
                double lat = Math.Abs((x - d.ax) * ey - (y - d.ay) * ex) / Math.Sqrt(l2);
                if (lat > d.hw) continue;
                double z = d.az + (d.bz - d.az) * t;
                if (z > best) { best = z; hit = d; }
            }
            return best;
        }

        public double Height(double x, double y) => Height(x, y, out _);

        /// <summary>TS Pack.groundNormal on the pack's DEM: a deck's own plane where it is above the ground (what roads read)</summary>
        public double[] GroundNormal(PackReader pack, double x, double y, double[] o)
        {
            double dz = Height(x, y, out var k);
            return k != null && dz > pack.DemHeight(x, y) ? Plane(k, o) : pack.GroundNormal(x, y, o);
        }

        /// <summary>a deck's normal (pack frame) into o</summary>
        public static double[] Plane(Deck k, double[] o)
        {
            double ex = k.bx - k.ax, ey = k.by - k.ay, l2 = ex * ex + ey * ey, g = (k.bz - k.az) / l2;
            double nx = -g * ex, ny = -g * ey, len = Geom2D.Length(nx, ny, 1);
            o[0] = nx / len; o[1] = ny / len; o[2] = 1 / len;
            return o;
        }
    }

    /// <summary>
    /// A ground with the bridge decks on it (TS Pack.groundHeight and groundNormal): a deck above the terrain is the
    /// ground for a rider no more than 2.5 m below it, and on a deck the normal is the deck's own plane, so the gully
    /// beside it does not tilt the rider. Everything else is the inner ground's.
    /// </summary>
    public sealed class DeckGround : IGround, IStandGround, IBuiltGround, ISoftBumpGround
    {
        readonly IGround inner;
        readonly BridgeDecks decks;

        public DeckGround(IGround inner, BridgeDecks decks) { this.inner = inner; this.decks = decks; }

        public double groundHeight(double x, double y, double z = double.NaN)
        {
            double t = inner.groundHeight(x, y);
            if (decks.all.Count == 0) return t;
            double d = decks.Height(x, y);
            return d > t && (double.IsNaN(z) || z > d - 2.5) ? d : t;
        }

        public double[] groundNormal(double x, double y, double[] o = null, double z = double.NaN)
        {
            if (decks.all.Count > 0)
            {
                double dz = decks.Height(x, y, out var k);
                if (k != null && dz > inner.groundHeight(x, y) && (double.IsNaN(z) || z > dz - 2.5)) return BridgeDecks.Plane(k, o ?? new double[3]);
            }
            return inner.groundNormal(x, y, o);
        }

        public double mogulAmp(double x, double y, bool render, double[] line) => inner.mogulAmp(x, y, render, line);
        public double wornAt(double x, double y) => inner.wornAt(x, y);
        public double SoftBumps(double x, double y) => inner is ISoftBumpGround s ? s.SoftBumps(x, y) : 0;
        public TerrainEdits Built => (inner as IBuiltGround)?.Built;
        public double StandAt(double x, double y) => inner is IStandGround s ? s.StandAt(x, y) : 0;
        public double[] maskSample(double x, double y, double[] o) => inner.maskSample(x, y, o);
        public double[] exposureAt(double x, double y, double[] o) => inner.exposureAt(x, y, o);
        public int coarseFallbacks => inner.coarseFallbacks;
        public bool physicsSampling { get => inner.physicsSampling; set => inner.physicsSampling = value; }
    }
}
