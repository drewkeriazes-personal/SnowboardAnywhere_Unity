using System;
using SnowboardAnywhere.Pack;

namespace SnowboardAnywhere.Sim
{
    /// <summary>
    /// The terrain the rider queries: what sim/ reads of TS Pack. The surface mask, exposure and rock cover branch of
    /// Rider.step (U-21, U-22) is not here yet, so every ground rides like TS with `pack.mask` null: the surface stays
    /// as set, as on the test planes.
    /// </summary>
    public interface IGround
    {
        /// <summary>best height for physics at (x, y); `z` the rider's height (decks), NaN when there is none</summary>
        double groundHeight(double x, double y, double z = double.NaN);
        /// <summary>the ground normal (x east, y north, z up) written into `o` (a new array when null)</summary>
        double[] groundNormal(double x, double y, double[] o = null, double z = double.NaN);
        /// <summary>FEAT-059: mogul amplitude here (m); `line[0]` gets the tree-line weight</summary>
        double mogulAmp(double x, double y, bool render, double[] line);
        /// <summary>FEAT-333: 0..1 how worn the snow is by a tree line</summary>
        double wornAt(double x, double y);
        /// <summary>BUG-100: height reads that fell back to a coarser set while physicsSampling was on</summary>
        int coarseFallbacks { get; }
        bool physicsSampling { get; set; }
    }

    /// <summary>An exact plane falling toward +y (north) at `deg` degrees: the TS checks' `plane(deg)`.</summary>
    public sealed class PlaneGround : IGround
    {
        readonly double t, k;

        public PlaneGround(double deg)
        {
            t = Math.Tan(deg * Tuning.D2R);
            k = 1 / Js.hypot(t, 1);
        }

        public double groundHeight(double x, double y, double z = double.NaN) => -t * y;

        public double[] groundNormal(double x, double y, double[] o = null, double z = double.NaN)
        {
            o ??= new double[3];
            o[0] = 0; o[1] = t * k; o[2] = k;
            return o;
        }

        public double mogulAmp(double x, double y, bool render, double[] line) => 0;
        public double wornAt(double x, double y) => 0;
        public int coarseFallbacks => 0;
        public bool physicsSampling { get; set; }
    }

    /// <summary>
    /// A pack's bare DEM (PackReader.DemHeight, fine to far), normals by central differences at the finest resolution
    /// with data, as TS Pack.groundNormal does. No moguls, trench, wells or decks yet (U-21, U-22), and fallbacks are not
    /// counted.
    /// </summary>
    public sealed class DemGround : IGround
    {
        readonly PackReader pack;

        public DemGround(PackReader pack) { this.pack = pack; }

        public double groundHeight(double x, double y, double z = double.NaN) => pack.DemHeight(x, y);

        /// <summary>TS Pack.finestRes(x, y): the finest set with data at this point</summary>
        double finestRes(double x, double y)
        {
            foreach (var s in pack.Sets)
                if (s.Contains(x, y) && !double.IsNaN(s.SampleNearest(x, y))) return s.Meta.Res;
            return pack.Far?.Meta.Res ?? 128;
        }

        public double[] groundNormal(double x, double y, double[] o = null, double z = double.NaN)
        {
            o ??= new double[3];
            double d = Math.Max(0.5, finestRes(x, y));
            double hl = pack.DemHeight(x - d, y), hr = pack.DemHeight(x + d, y);
            double hd = pack.DemHeight(x, y - d), hu = pack.DemHeight(x, y + d);
            double nx = -(hr - hl) / (2 * d), ny = -(hu - hd) / (2 * d), nz = 1;
            double len = Js.hypot(nx, ny, nz);
            o[0] = nx / len; o[1] = ny / len; o[2] = nz / len;
            return o;
        }

        public double mogulAmp(double x, double y, bool render, double[] line) => 0;
        public double wornAt(double x, double y) => 0;
        public int coarseFallbacks => 0;
        public bool physicsSampling { get; set; }
    }

    /// <summary>TS Collider's answer to resolve()</summary>
    public sealed class Hit
    {
        public double x, y, nx, ny;
        /// <summary>0 = hard wall (tree trunk, tall boulder), 1 = rampable rock</summary>
        public int kind;
        public double top, radius;
        /// <summary>BUG-141: a rideable rock's snow height at its centre (NaN for everything else)</summary>
        public double ground;
        public bool inside, ledge;
    }

    /// <summary>BUG-141: TS Collider.rockDome's answer</summary>
    public sealed class RockDome
    {
        public double h, gx, gy, H, cx, cy, r;
    }

    /// <summary>What the rider asks of TS Collider (trees, rocks, walls, decks, brush); `Collider` (U-23) is the spatial hash.</summary>
    public interface ICollider
    {
        RockDome rockDome(double x, double y, double span, RockDome @out);
        double floorAt(double x, double y, double z, double reach);
        /// <summary>null when nothing is hit</summary>
        Hit resolve(double x, double y, double z, double r);
        double brushAt(double x, double y, double z, double r);
    }
}
