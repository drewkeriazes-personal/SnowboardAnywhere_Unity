using System;

namespace SnowboardAnywhere.Sim
{
    /// <summary>
    /// The terrain the rider queries: what sim/ reads of TS Pack (a pack's is Terrain/DemGround.cs). A ground without a
    /// surface mask rides like TS with `pack.mask` null: the surface stays as set, as on the test planes.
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
        /// <summary>the surface mask's channels here into `o` (rock, scree, groomed, canopy), or null without a mask</summary>
        double[] maskSample(double x, double y, double[] o);
        /// <summary>BUG-035: the rock and scree weights the terrain draws here into o[0], o[1] (called only with a mask)</summary>
        double[] exposureAt(double x, double y, double[] o);
        /// <summary>BUG-100: height reads that fell back to a coarser set while physicsSampling was on</summary>
        int coarseFallbacks { get; }
        bool physicsSampling { get; set; }
    }

    /// <summary>
    /// A ground with shapes built into its snow (a park's jumps and pads). Its own interface, as <see cref="IStandGround"/>
    /// is, so a ground without any needs nothing.
    /// </summary>
    public interface IBuiltGround
    {
        /// <summary>the shapes built into the snow, or null for none</summary>
        TerrainEdits Built { get; }
    }

    /// <summary>A groomed run whose snow bumps up through the day (<see cref="AfternoonBumps"/>); other grounds need nothing.</summary>
    public interface ISoftBumpGround
    {
        /// <summary>how bumped up the run is here now, 0..1</summary>
        double SoftBumps(double x, double y);
    }

    /// <summary>
    /// A ground that knows the stand overhead: the pack's 10 m canopy grid (TS Pack.canopyAt), which the snowpack and the
    /// powder depth read for canopy interception. Its own interface, not an IGround member, so the test planes and other
    /// grounds need nothing and read as open ground.
    /// </summary>
    public interface IStandGround
    {
        /// <summary>how closed and tall the canopy is over (x, y), 0..1; 0 without a grid, outside it or before it loads</summary>
        double StandAt(double x, double y);
    }

    /// <summary>An exact plane falling toward +y (north) at `deg` degrees: the TS checks' `plane(deg)`.</summary>
    public sealed class PlaneGround : IGround
    {
        readonly double t, k;

        public PlaneGround(double deg)
        {
            t = Math.Tan(deg * Tuning.D2R);
            k = 1 / Geom2D.Length(t, 1);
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
        public double[] maskSample(double x, double y, double[] o) => null;
        public double[] exposureAt(double x, double y, double[] o) => o;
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
        /// <summary>BUG-141: a rock's snow height at its centre (NaN for everything else)</summary>
        public double ground;
        public bool inside, ledge;
    }

    /// <summary>BUG-141: TS Collider.rockDome's answer</summary>
    public sealed class RockDome
    {
        public double h, gx, gy, H, cx, cy, r;
    }

    /// <summary>What the rider asks of TS Collider (trees, rocks, walls, decks, brush); `Collider` (U-23) is the spatial hash.</summary>
    /// <summary>how a rider asking what he hits is off the snow: not at all, flying, or a crashed body falling</summary>
    public enum Aloft { No, Flying, Falling }

    public interface ICollider
    {
        RockDome rockDome(double x, double y, double span, RockDome @out);
        double floorAt(double x, double y, double z, double reach);
        /// <summary>null when nothing is hit; off the snow a trunk tapers, and a flying rider has no rock in his way</summary>
        Hit resolve(double x, double y, double z, double r, Aloft aloft = Aloft.No);
        double brushAt(double x, double y, double z, double r);
        /// <summary>the first trunk, rock or wall on a -> b padded by `pad`, as a share 0..1 of the way; 1 when clear</summary>
        double segmentHit(double ax, double ay, double az, double bx, double by, double bz, double pad = 0.4);
    }
}
