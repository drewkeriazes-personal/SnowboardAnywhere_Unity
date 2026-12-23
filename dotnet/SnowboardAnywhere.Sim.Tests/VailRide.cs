using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Pack;

namespace SnowboardAnywhere.Sim.Tests
{
    /// <summary>
    /// The rider on packs/vail as the game rides it, for the checks that ride real spots (SnowCheckTests, AirCheckTests):
    /// DemGround with the baked tree lines, the 1 m heights and the masks loaded round each spot (TS requests 600 to 700 m
    /// round it), the pack's detected trunks in the collider, and the day pushed into the rider's SnowWorld as RideScene
    /// does (DaySnow.SetWorld: zLow the pack's floor, zHigh the highest lift's unloading point). Not in the collider: the
    /// generated stand stems, rocks and shrubs, and no tree wells, which are game-side code (Trees, Rocks) this project
    /// does not reference. Loaded once per run, its ground on the mogul shape the last <see cref="Get"/> asked for; ignored
    /// without the pack (SBA_PACKS, or packs/ beside the checkout).
    /// </summary>
    sealed class VailRide
    {
        /// <summary>TS Settings month 2 (February): Nov 15 to Feb 15, as TerrainMoguls.SeasonCreep counts it</summary>
        const double CreepDays = 92;
        /// <summary>LiftRuntime.LOAD_OFFSET: the unload point stands this far inside the top station</summary>
        const double LoadOffset = 8;

        static VailRide loaded;

        public readonly PackReader Pack;
        public DemGround Ground { get; private set; }
        public readonly Collider Collider = new Collider();
        public readonly double ResortTop;
        readonly HashSet<string> treeCells = new HashSet<string>();
        readonly HashSet<(GridMeta, int, int)> tiles = new HashSet<(GridMeta, int, int)>();
        readonly double[] maskTmp = new double[4];

        VailRide(string dir)
        {
            Pack = PackReader.Load(dir);
            foreach (var s in Pack.Sets) if (s != Pack.Fine) s.LoadAll();
            Pack.Canopy?.Load(); // as RideSession: the snow under the trees reads the canopy grid
            double top = double.NegativeInfinity;
            foreach (var l in Pack.Features.Lifts)
            {
                if (l.Stations == null || l.Stations.Length < 2) continue;
                double[] a = l.Stations[0], b = l.Stations[l.Stations.Length - 1], lo = a[2] <= b[2] ? a : b, hi = lo == a ? b : a;
                double dl = Math.Max(1e-9, Geom2D.Length(hi[0] - lo[0], hi[1] - lo[1]));
                double tx = hi[0] - (hi[0] - lo[0]) / dl * LoadOffset, ty = hi[1] - (hi[1] - lo[1]) / dl * LoadOffset;
                LoadAround(tx, ty, 1);
                top = Math.Max(top, Pack.DemHeight(tx, ty));
            }
            ResortTop = double.IsNegativeInfinity(top) ? Pack.Meta.ZMax : top;
        }

        /// <summary>the loaded pack, its ground a field of <paramref name="mogulShape"/></summary>
        public static VailRide Get(MogulShape mogulShape)
        {
            loaded ??= Load();
            if (loaded.Ground?.mogulShape != mogulShape) loaded.Ground = new DemGround(loaded.Pack, true, mogulShape);
            return loaded;
        }

        static VailRide Load()
        {
            string packs = Environment.GetEnvironmentVariable("SBA_PACKS");
            var dir = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
            for (var d = dir; string.IsNullOrEmpty(packs) && d != null; d = d.Parent)
                if (Directory.Exists(Path.Combine(d.FullName, "fixtures"))) packs = Path.Combine(d.FullName, "..", "packs");
            string vail = packs == null ? null : Path.Combine(packs, "vail");
            if (vail == null || !File.Exists(Path.Combine(vail, "treeLines.json")))
                Assert.Ignore($"no {vail}/treeLines.json (set SBA_PACKS)");
            return new VailRide(vail);
        }

        /// <summary>the 1 m tiles and every mask set within r m of (x, y), and the trunks of the tree cells within r + a cell</summary>
        public void LoadAround(double x, double y, double r)
        {
            if (Pack.Fine != null) LoadTiles(Pack.Fine.Meta, Pack.Fine.Size, x, y, r, (i, j) => Pack.Fine.LoadTile(i, j));
            foreach (var m in Pack.MaskSets()) LoadTiles(m.Meta, m.Size, x, y, r, (i, j) => m.LoadTile(i, j));
            var inst = Pack.Meta.Instances;
            if (inst?.TreeCells == null) return;
            foreach (string cell in inst.TreeCells)
            {
                var c = cell.Split('_');
                double cx = inst.MinX + (double.Parse(c[0]) + 0.5) * inst.CellSize;
                double cy = inst.MinY + (double.Parse(c[1]) + 0.5) * inst.CellSize;
                if (Math.Abs(cx - x) > r + inst.CellSize || Math.Abs(cy - y) > r + inst.CellSize || !treeCells.Add(cell)) continue;
                // Traces.cs's trunk, as TS Vegetation feeds the collider: radius max(0.15, 0.02 h) from z - 1 to z + h
                var d = Pack.ReadRecords("trees", cell);
                for (int i = 0; i < d.Length; i += PackReader.RecordFloats)
                    Collider.add(d[i], d[i + 1], Math.Max(0.15, d[i + 3] * 0.02), d[i + 2] - 1.0, d[i + 2] + (double)d[i + 3],
                            tapers: true);
            }
        }

        /// <summary>each tile once (LoadTile decodes again on every call)</summary>
        void LoadTiles(GridMeta g, double size, double x, double y, double r, Func<int, int, bool> load)
        {
            int i0 = Math.Max(0, (int)Math.Floor((x - r - g.MinX) / size));
            int i1 = Math.Min(g.TilesX - 1, (int)Math.Floor((x + r - g.MinX) / size));
            int j0 = Math.Max(0, (int)Math.Floor((y - r - g.MinY) / size));
            int j1 = Math.Min(g.TilesY - 1, (int)Math.Floor((y + r - g.MinY) / size));
            for (int j = j0; j <= j1; j++)
                for (int i = i0; i <= i1; i++)
                    if (tiles.Add((g, i, j))) load(i, j);
        }

        /// <summary>the surface mask's groomed and canopy shares at (x, y) (0 off the mask)</summary>
        public (double groomed, double canopy) MaskAt(double x, double y)
        {
            var m = Pack.Mask?.Sample(x, y, maskTmp);
            return m == null ? (0, 0) : (m[2], m[3]);
        }

        /// <summary>
        /// The day as the settings set it (RideScene.ApplyConditions): `cover` the New snow setting's share (none 0 .. powder
        /// 1), which also softens the moguls; `storm` 1 in a storm, 0 under clear or scattered sky (DaySnow.Storm).
        /// </summary>
        public void SetDay(Rider r, double hour, SnowDay day, double storm = 0, double cover = 0)
        {
            Ground.setMoguls(1 - 0.6 * cover, Moguls.MOGUL_CREEP_M_PER_DAY * CreepDays);
            var w = r.SnowWorld;
            w.hour = hour; w.storm = storm; w.newSnow = cover; w.day = day; w.zLow = Pack.Meta.ZMin; w.zHigh = ResortTop;
        }

        public Rider NewRider() => new Rider(Ground, Collider);
    }
}
