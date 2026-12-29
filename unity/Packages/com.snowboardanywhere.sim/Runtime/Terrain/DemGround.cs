using System;
using SnowboardAnywhere.Pack;

namespace SnowboardAnywhere.Sim
{
    /// <summary>
    /// A pack's ground as the physics reads it (TS Pack.groundHeight, terrainHeight, height, mogulAmp, groundNormal): the
    /// DEM from the finest loaded set, plus the baked tree lines' trench (FEAT-333) and the mogul bumps (FEAT-059, the
    /// moguls set and the worn lines), normals by central differences of that at the finest resolution, the surface mask
    /// and the exposure the terrain draws, and the tree wells (FEAT-216) when <see cref="wells"/> is set, as TS Pack.wells,
    /// and the park's built shapes when <see cref="edits"/> is (not in the exposure: a kicker is no rock ridge); it is the
    /// wells' <see cref="IWellGround"/> too (fall line and groomed share). Not yet: bridge decks (registered by render
    /// modules, U-29), and the coarse-fallback counts.
    /// </summary>
    public sealed class DemGround : IGround, IWellGround, IBuiltGround, ISoftBumpGround
    {
        /// <summary>chunks at this resolution or finer carry the trench and bumps in their geometry</summary>
        public const double MOGUL_MAX_RES = 2;

        public readonly PackReader pack;
        /// <summary>the worn tree lines, null without them (no baked lines, `treeLines` off, or no cover level to gate them by)</summary>
        public readonly TreeLines treeLines;
        /// <summary>amplitude multiplier (new snow softens the bumps) and uphill creep in metres (season date)</summary>
        public double mogulScale = 1, mogulCreep = 0;
        /// <summary>how far the busy groomers' bumps have grown today, 0 (fresh corduroy) to 1</summary>
        public double Afternoon { get; private set; }
        /// <summary>the mogul field's shape knobs (-mogulShape), fixed for the ground's life as its chunks are built with it</summary>
        public readonly MogulShape mogulShape;
        /// <summary>
        /// the season's snow on the rock the rider meets (<see cref="RockSnow"/>), replaced whole when it changes; null: none,
        /// the rock of the pack's bare ground, as TS
        /// </summary>
        public SnowpackState Snow;
        /// <summary>FEAT-216: the tree wells near the rider (m, &lt;= 0, added to terrainHeight); null: none</summary>
        public TreeWells wells;
        /// <summary>the shapes built into the snow (park jumps), added to terrainHeight with their exact slope; null: none</summary>
        public TerrainEdits edits;
        public TerrainEdits Built => edits;

        readonly double[] mogTmp = new double[4], fallTmp = new double[2], lineTmp = new double[1], coverTmp = new double[4], maskTmp = new double[4];
        readonly Func<double, double, double> baseFn;
        ExposureSampler exposure;

        /// <summary>
        /// `treeLines` false: none (TS `?notreelines`). The lines are gated by the forest share of the pack's cover levels,
        /// fixed from load (BUG-158), so this loads the cover levels when none is loaded yet, as TS Pack.load waits for them;
        /// without a cover level the lines stay off (BUG-159). A pack with no baked lines gets none here (shortcut: TS plans
        /// them from the runs; every current pack bakes them, FEAT-476). `mogulShape` null: <see cref="MogulShape.Default"/>.
        /// </summary>
        public DemGround(PackReader pack, bool treeLines = true, MogulShape mogulShape = null)
        {
            this.pack = pack;
            this.mogulShape = mogulShape ?? MogulShape.Default;
            baseFn = pack.DemHeight;
            var baked = treeLines ? pack.LoadTreeLines() : null;
            var cover = pack.Cover;
            if (baked == null || cover == null) return;
            if (!Array.Exists(cover.Levels, l => l.Loaded)) cover.LoadAll();
            if (!Array.Exists(cover.Levels, l => l.Loaded)) return;
            var tl = new TreeLines(pack.Features.Runs, baked);
            var tmp = coverTmp;
            tl.setCanopy((x, y) => cover.Sample(x, y, tmp) > 0 ? tmp[0] : 0);
            this.treeLines = tl;
        }

        /// <summary>
        /// the pack of <paramref name="other"/> with nothing built on it, as from load; the tree lines, which never change, are
        /// shared, so the two are read on one thread
        /// </summary>
        public DemGround(DemGround other) =>
            (pack, mogulShape, treeLines, baseFn) = (other.pack, other.mogulShape, other.treeLines, other.pack.DemHeight);

        public void setMoguls(double scale, double creepM) { mogulScale = Math.Max(0, Math.Min(1, scale)); mogulCreep = creepM; }

        public void SetAfternoon(double grown) => Afternoon = grown > 0 ? Math.Min(1, grown) : 0; // NaN: none

        public double demHeight(double x, double y) => pack.DemHeight(x, y);

        /// <summary>FEAT-333: how far a tree line has dug the snow down here, m (a little positive on its berm), 0 off them</summary>
        public double trenchAt(double x, double y) => treeLines != null ? treeLines.trenchAt(x, y) : 0;

        public double wornAt(double x, double y) => treeLines != null ? treeLines.wornAt(x, y) : 0;

        /// <summary>
        /// FEAT-059: mogul amplitude (m) from the pack's moguls set; a worn tree line is a mogul line too, LINE_MOGUL at full,
        /// wherever the set is weaker, and `line[0]` gets how much of its irregular pattern applies (FEAT-268). `raw`: before
        /// mogulScale. None in a park's groomed lane.
        /// </summary>
        public double mogulAmp(double x, double y, bool raw, double[] line)
        {
            line[0] = 0;
            if (!raw && mogulScale <= 0) return 0;
            double a = pack.Moguls != null ? pack.Moguls.SampleBilinear(x, y, mogTmp)[0] : 0;
            if (treeLines != null)
            {
                double l = treeLines.wornAt(x, y) * TreeLines.LINE_MOGUL;
                if (l > a) { line[0] = 1 - a / l; a = l; }
            }
            if (a > 0 && edits?.Lanes != null) a *= 1 - edits.Lanes.Share(x, y); // a groomed lane has none
            return a * (raw ? 1 : mogulScale);
        }

        /// <summary>the field's downhill vector here, its length the slope, a 30 m difference of the DEM (BUG-064)</summary>
        public double[] fallAt(double x, double y, double[] o) => Moguls.downhillFrom(baseFn, x, y, o, Moguls.MOGUL_FALL_D);

        /// <summary>the pack's layer by how far the day has grown it; none in a park's groomed lane, as for the moguls</summary>
        public double SoftBumps(double x, double y)
        {
            if (Afternoon <= 0 || pack.AfternoonBumps == null) return 0;
            double a = pack.AfternoonBumps.SampleBilinear(x, y, mogTmp)[0] * Afternoon;
            return a > 0 && edits?.Lanes != null ? a * (1 - edits.Lanes.Share(x, y)) : a;
        }

        double SoftBumpAt(double x, double y)
        {
            double strength = SoftBumps(x, y);
            if (strength <= 0) return 0;
            var f = fallAt(x, y, fallTmp);
            return AfternoonBumps.At(x, y, strength, f[0], f[1]);
        }

        /// <summary>the afternoon bumps' height and slope here, [h, dh/dx, dh/dy] into `o`; false where there are none</summary>
        public bool SoftBumpGrad(double x, double y, double[] o)
        {
            double strength = SoftBumps(x, y);
            if (strength <= 0) return false;
            var f = fallAt(x, y, fallTmp);
            AfternoonBumps.Grad(x, y, strength, f[0], f[1], o);
            return true;
        }

        /// <summary>the bumps' height at a point: the moguls' and, on groomed runs, the afternoon's</summary>
        public double bumpAt(double x, double y) => MogulAt(x, y) + SoftBumpAt(x, y);

        double MogulAt(double x, double y)
        {
            double a = mogulAmp(x, y, true, lineTmp);
            if (mogulScale <= 0) return 0;
            double amp = a * mogulScale;
            if (amp < 0.005) return 0;
            var f = fallAt(x, y, fallTmp);
            return Moguls.mogulHeight(mogulShape, x, y, amp, f[0], f[1], mogulCreep, lineTmp[0]);
        }

        /// <summary>
        /// Height for a chunk at `res` m (TS Pack.height): PackReader.Height, plus the trench at 2 m and finer and, with
        /// `bumps`, the mogul bumps there; the fallback when no set it reads has data leaves both out, as TS does.
        /// </summary>
        public double height(double x, double y, double res, bool bumps = true)
        {
            if (!pack.TryHeight(x, y, res, out double h)) return pack.AnyHeight(x, y);
            if (res > MOGUL_MAX_RES) return h;
            double g = h + trenchAt(x, y);
            return bumps ? g + bumpAt(x, y) : g;
        }

        /// <summary>DEM plus the trench, the bumps, the tree wells and the edits, ignoring bridges; independent of render LOD</summary>
        public double terrainHeight(double x, double y) => edits != null ? naturalHeight(x, y) + edits.At(x, y) : naturalHeight(x, y);

        /// <summary>the snow the built shapes stand on: DEM, trench, bumps and tree wells, groomed smooth in the parks' lanes</summary>
        double naturalHeight(double x, double y)
        {
            double h = pack.DemHeight(x, y) + trenchAt(x, y) + bumpAt(x, y) + (wells != null ? wells.at(x, y) : 0);
            return edits != null ? h + edits.Lift(x, y) : h;
        }

        /// <summary>the DEM and the trench: what no season or storm changes</summary>
        public double bareHeight(double x, double y) => pack.DemHeight(x, y) + trenchAt(x, y);

        /// <summary>the groomed share <see cref="maskSample"/> gives, 0 without a mask</summary>
        public double groomedAt(double x, double y) => maskSample(x, y, maskTmp)?[2] ?? 0;

        public double groundHeight(double x, double y, double z = double.NaN) => terrainHeight(x, y);

        public double[] groundNormal(double x, double y, double[] o = null, double z = double.NaN)
        {
            o ??= new double[3];
            double d = Math.Max(0.5, pack.FinestRes(x, y));
            double hl = naturalHeight(x - d, y), hr = naturalHeight(x + d, y);
            double hd = naturalHeight(x, y - d), hu = naturalHeight(x, y + d);
            double nx = -(hr - hl) / (2 * d), ny = -(hu - hd) / (2 * d), nz = 1;
            double len = Geom2D.Length(nx, ny, nz);
            o[0] = nx / len; o[1] = ny / len; o[2] = nz / len;
            return edits != null ? edits.Tilt(x, y, o) : o;
        }

        /// <summary>
        /// the pack's mask, groomed in the parks' lanes too: the shader draws them so, and a pack's mask may not know of them
        /// </summary>
        public double[] maskSample(double x, double y, double[] o)
        {
            if (pack.Mask == null) return null;
            pack.Mask.Sample(x, y, o);
            if (edits != null) o[2] = Math.Max(o[2], edits.Groomed(x, y));
            return o;
        }

        public double[] exposureAt(double x, double y, double[] o) => (exposure ??= new ExposureSampler(this)).at(x, y, o);

        public double StandAt(double x, double y) => pack.CanopyAt(x, y);

        public int coarseFallbacks => pack.CoarseFallbacks;
        public bool physicsSampling { get => pack.PhysicsSampling; set => pack.PhysicsSampling = value; }
    }
}
