using System;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.Terrain
{
    /// <summary>
    /// FEAT-432 (U-43): the mogul fields and the tree lines' trench as the terrain draws them (TS Terrain.ts build,
    /// FEAT-059, BUG-062, FEAT-339). Chunks of <see cref="DemGround.MOGUL_MAX_RES"/> m and finer carry the trench and the
    /// bumps in their vertex heights, the very <see cref="DemGround"/> sums the sim rides, so the board sits on the drawn
    /// snow at every vertex (between them <see cref="DrawnGround"/> gives the triangles' height). Chunks up to
    /// <see cref="ShadeMaxRes"/> m carry the field's amplitude, fall line and tree line weight for the shader, which
    /// evaluates the field per pixel (Moguls.hlsl). Vertex normals stay those of the surface without the bumps, as TS:
    /// the shader adds the bump slope.
    ///
    /// Thread safety: each thread gets its own <see cref="DemGround"/> over the shared pack (its tree lines and scratch
    /// are per instance; Moguls and MaskSet.SampleBilinear keep per-thread scratch), so the workers never lock.
    /// </summary>
    public sealed class TerrainMoguls
    {
        /// <summary>chunks this fine or finer are shaded with the field (TS MOGUL_SHADE_MAX_RES)</summary>
        public const double ShadeMaxRes = 16;
        /// <summary>chunks this fine or finer carry the trench depth for the shader's wall shade (TS Terrain.build wornOn)</summary>
        public const double WornMaxRes = 8;
        /// <summary>TS Terrain.setMoguls: a change smaller than this leaves the bump chunks as built</summary>
        const double RebuildScale = 0.05, RebuildCreep = 0.3;

        readonly PackReader pack;
        readonly bool treeLines;
        [ThreadStatic] static DemGround local;
        /// <summary>whose ground <see cref="local"/> is: a thread keeps the last terrain it built for until it builds for
        /// another (it held that terrain's pack before), so a new terrain never gets an old one's lines or shape</summary>
        [ThreadStatic] static TerrainMoguls localOwner;
        [ThreadStatic] static double[] lineTmp, fallTmp;

        /// <summary>the amplitude multiplier (0: TS `?nomoguls`) and uphill creep (m) the bump chunks are built with</summary>
        public double Scale { get; private set; } = 1;
        public double Creep { get; private set; }
        /// <summary>counts the changes that rebuild the bump chunks, so a chunk built across one is built again</summary>
        public int Season { get; private set; }
        /// <summary>the pack has a moguls set or worn tree lines (TS Pack.hasMoguls)</summary>
        public readonly bool Any;
        /// <summary>the main thread's ground: what a sim riding this terrain should read (same lines, shape, scale and creep)</summary>
        public readonly DemGround Ground;
        /// <summary>the field's knobs (-mogulShape) every thread's ground and the shader use</summary>
        public readonly MogulShape Shape;

        /// <summary><paramref name="mogulShape"/> null: <see cref="MogulShape.Default"/></summary>
        public TerrainMoguls(PackReader pack, bool treeLines = true, MogulShape mogulShape = null)
        {
            this.pack = pack;
            this.treeLines = treeLines;
            Shape = mogulShape ?? MogulShape.Default;
            Ground = Local; // the first one loads the cover levels the lines are gated by, before any worker asks
            Any = pack.Moguls != null || Ground.treeLines != null;
        }

        /// <summary>this thread's ground, with the shape and the current scale and creep</summary>
        public DemGround Local
        {
            get
            {
                if (localOwner != this) { local = new DemGround(pack, treeLines, Shape); localOwner = this; }
                if (local == Ground) return local; // the main thread's is the sim's, set live by Set
                local.setMoguls(Scale, Creep);
                local.edits = Ground?.edits; // the first one becomes Ground; no moguls in a park's lanes
                return local;
            }
        }

        /// <summary>
        /// TS RideFrame's creep for a month: 8 cm a day from 15 November to the 15th of `month` (1..12) this season, at
        /// most 150 days. TS's default conditions are February: 7.36 m.
        /// </summary>
        public static double SeasonCreep(int month, int year)
        {
            var d = new DateTime(year, month, 15);
            double days = (d - new DateTime(month >= 11 ? year : year - 1, 11, 15)).TotalDays;
            return Sim.Moguls.MOGUL_CREEP_M_PER_DAY * Math.Max(0, Math.Min(150, days));
        }

        /// <summary>
        /// Set the season (TS Pack.setMoguls then Terrain.setMoguls): the sim's ground takes it at once, every call (a storm
        /// softens the bumps under the board smoothly), while the bump chunks are rebuilt only past the thresholds; true
        /// when they must be.
        /// </summary>
        public bool Set(double scale, double creepM)
        {
            scale = Math.Max(0, Math.Min(1, scale));
            Ground.setMoguls(scale, creepM);
            bool rebuild = Any && (Math.Abs(scale - Scale) > RebuildScale || Math.Abs(creepM - Creep) > RebuildCreep);
            if (!rebuild) return false;
            Scale = scale; Creep = creepM; Season++;
            return true;
        }

        /// <summary>the trench and bumps a chunk of spacing `res` adds to the DEM here (0 on coarser chunks), any thread</summary>
        public double Delta(double x, double y, double res)
        {
            if (!Any || res > DemGround.MOGUL_MAX_RES) return 0;
            var g = Local;
            return g.trenchAt(x, y) + g.bumpAt(x, y);
        }

        /// <summary>
        /// The shader's mogul inputs at a vertex (TS `mogul` and `mogLine` attributes): x the raw amplitude off rock,
        /// y the draw path (0 none, 1 shader only, 2 bumps in the geometry too) plus, in its fraction, how deep in a tree
        /// line's trench this is (0 at the rim .. <see cref="Sim.Moguls.WORN_K"/> on its floor, off rock, on chunks of
        /// <see cref="WornMaxRes"/> m and finer: the shader's wall shade), zw the field's downhill vector (pack east, north;
        /// its length the slope) where there is a field. `rock` the mask's rock weight there.
        /// </summary>
        public Float4 Vertex(double x, double y, double res, double rock, out float line)
        {
            line = 0;
            if (!Any || res > ShadeMaxRes) return default;
            var g = Local;
            var lt = lineTmp ??= new double[1];
            double mog = g.mogulAmp(x, y, true, lt) * (1 - rock);
            line = (float)lt[0];
            double dug = res <= WornMaxRes ? Math.Max(0, Math.Min(1, -g.trenchAt(x, y) / TreeLines.TRENCH_DEPTH)) : 0;
            var v = new Float4((float)mog, (float)((res <= DemGround.MOGUL_MAX_RES ? 2 : 1) + Sim.Moguls.WORN_K * dug * (1 - rock)), 0, 0);
            if (mog > 0.01)
            {
                var f = g.fallAt(x, y, fallTmp ??= new double[2]);
                v.Z = (float)f[0]; v.W = (float)f[1];
            }
            return v;
        }
    }
}
