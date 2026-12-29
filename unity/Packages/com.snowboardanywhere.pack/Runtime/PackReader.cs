using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;

namespace SnowboardAnywhere.Pack
{
    /// <summary>
    /// A loaded resort pack from a folder (packs/&lt;slug&gt;/): meta.json, features.json, the height sets finest first,
    /// the mask sets, the cover levels and canopy grid, the baked tree lines and the instance records. A port of the TS game/src/pack/Pack.ts loading and DEM reads; the trench,
    /// mogul bumps, tree wells and bridge decks that TS groundHeight adds on top come with U-22 and U-29.
    /// Tiles load on demand (each set's LoadTile, or <see cref="LoadAllTiles"/>); nothing here touches UnityEngine.
    /// </summary>
    public sealed class PackReader
    {
        public readonly string Dir;
        public readonly PackMeta Meta;
        public readonly Features Features;
        public readonly HeightSet Fine, Coarse, Mid, Far;
        /// <summary>the height sets present, finest first: every height read walks it</summary>
        public readonly HeightSet[] Sets;
        public readonly MaskSet Mask, Ao, DirSet, Moguls, Traffic, AfternoonBumps;
        /// <summary>FEAT-153 forest cover levels and the FEAT-330 canopy score; null when the pack has none</summary>
        public readonly CoverSet Cover;
        public readonly CanopyGrid Canopy;

        PackReader(string dir, PackMeta meta, Features features)
        {
            Dir = dir; Meta = meta; Features = features;
            HeightSet H(GridMeta m, string name) => m == null ? null : new HeightSet(Path.Combine(dir, name), m);
            MaskSet M(GridMeta m, string name, bool single) => m == null ? null : new MaskSet(Path.Combine(dir, name), m, single);
            Fine = H(meta.Fine, "fine"); Coarse = H(meta.Coarse, "coarse"); Mid = H(meta.Mid, "mid"); Far = H(meta.Far, "far");
            var sets = new List<HeightSet>();
            foreach (var s in new[] { Fine, Coarse, Mid, Far }) if (s != null) sets.Add(s);
            Sets = sets.ToArray();
            Mask = M(meta.Mask, "mask", false); Ao = M(meta.Ao, "ao", true); DirSet = M(meta.Dir, "dir", true);
            Moguls = M(meta.Moguls, "moguls", true); Traffic = M(meta.Traffic, "traffic", false);
            AfternoonBumps = M(meta.AfternoonBumps, "afternoonBumps", true);
            Cover = meta.Cover != null && meta.Cover.Levels.Length > 0 ? new CoverSet(dir, meta.Cover) : null;
            Canopy = meta.Canopy != null ? new CanopyGrid(dir, meta.Canopy) : null;
        }

        /// <summary>
        /// meta.json and features.json (none: no features, as the TS game warns and goes on); no tiles yet. A pack whose
        /// format <paramref name="formats"/> does not read throws <see cref="InvalidDataException"/> before anything else
        /// loads; the game always passes its range (PackStream.Open), and only tests reading fixture packs pass none.
        /// </summary>
        public static PackReader Load(string dir, PackFormats formats = null)
        {
            string metaPath = Path.Combine(dir, "meta.json");
            if (!File.Exists(metaPath)) throw new FileNotFoundException($"no pack at {dir} (meta.json missing)", metaPath);
            var meta = PackMeta.Parse(File.ReadAllText(metaPath));
            if (formats?.Problem(meta.Slug ?? Path.GetFileName(dir), meta.FormatVersion) is string problem)
                throw new InvalidDataException(problem);
            string fp = Path.Combine(dir, "features.json");
            var features = File.Exists(fp) ? Features.Parse(File.ReadAllText(fp)) : new Features();
            return new PackReader(dir, meta, features);
        }

        public IEnumerable<MaskSet> MaskSets()
        {
            foreach (var m in new[] { Mask, Ao, DirSet, Moguls, Traffic, AfternoonBumps }) if (m != null) yield return m;
        }

        /// <summary>every tile of every height and mask set, the cover levels and the canopy grid (tests, the sign preview)</summary>
        public void LoadAllTiles()
        {
            foreach (var s in Sets) s.LoadAll();
            foreach (var m in MaskSets()) m.LoadAll();
            Cover?.LoadAll();
            Canopy?.Load();
        }

        /// <summary>
        /// every height and mask tile out, as before the first was loaded, but kept decoded: loading one again reads no file
        /// </summary>
        public void SetTilesAside()
        {
            foreach (var s in Sets) s.SetTilesAside();
            foreach (var m in MaskSets()) m.SetTilesAside();
        }

        /// <summary>FEAT-334: the baked tree lines (meta.treeLines), or null without them or for a file of an unknown version</summary>
        public BakedTreeLines LoadTreeLines() =>
            Meta.TreeLines == null ? null : BakedTreeLines.Parse(File.ReadAllText(Path.Combine(Dir, Meta.TreeLines.File)));

        /// <summary>FEAT-330: canopy score 0..1 at (x, y); 0 without a grid, outside it, or before it loads</summary>
        public double CanopyAt(double x, double y) => Canopy == null ? 0 : Canopy.Sample(x, y);

        int _coarseFallbacks, _otherFallbacks, _physicsThread;

        /// <summary>
        /// <see cref="DemHeight"/> reads on the rider's physics thread, while <see cref="PhysicsSampling"/> is on, that wanted
        /// a finer set (the point is inside it) but read a coarser one because the tile there was not loaded. The rider
        /// diffs it per step to warn that it rode a coarser set than 1 m.
        /// </summary>
        public int CoarseFallbacks => Volatile.Read(ref _coarseFallbacks);

        /// <summary>the same count for every other read: cameras, tracks, the terrain's chunk builds on the workers</summary>
        public int OtherFallbacks => Volatile.Read(ref _otherFallbacks);

        /// <summary>
        /// On while the rider runs its physics steps. It holds for the thread that turned it on only: the terrain builds
        /// chunks on worker threads at the same time, and their reads must not count as the rider's.
        /// </summary>
        public bool PhysicsSampling
        {
            get => Volatile.Read(ref _physicsThread) != 0;
            set => Volatile.Write(ref _physicsThread, value ? Environment.CurrentManagedThreadId : 0);
        }

        /// <summary>
        /// DEM height from the finest loaded set (TS Pack.baseHeight / demHeight): the first set that contains the point and
        /// has data there, fine to far, else the floor of the pack's z range. A read that passed a set with no data there
        /// counts in <see cref="CoarseFallbacks"/> or <see cref="OtherFallbacks"/>.
        /// </summary>
        public double DemHeight(double x, double y) => FirstHeight(x, y, true);

        /// <summary>
        /// <see cref="DemHeight"/> without the count: the chunk path's last resort when no set it reads has data (TS
        /// height()'s any-set loop, which TS does not count either)
        /// </summary>
        public double AnyHeight(double x, double y) => FirstHeight(x, y, false);

        double FirstHeight(double x, double y, bool count)
        {
            bool skipped = false;
            foreach (var s in Sets)
            {
                if (!s.Contains(x, y)) continue;
                double h = s.Sample(x, y);
                if (double.IsNaN(h)) { skipped = true; continue; }
                if (skipped && count) CountFallback();
                return h;
            }
            return Meta.ZMin;
        }

        void CountFallback()
        {
            if (Volatile.Read(ref _physicsThread) == Environment.CurrentManagedThreadId) Interlocked.Increment(ref _coarseFallbacks);
            else Interlocked.Increment(ref _otherFallbacks);
        }

        /// <summary>
        /// FEAT-229: a chunk at <paramref name="res"/> m or coarser leaves the fine set to the coarse one where that has
        /// data, so the ring looks the same whether or not fine tiles are loaded under it.
        /// </summary>
        bool SkipFine(HeightSet s, double x, double y, double res) =>
            s == Fine && Coarse != null && res >= Coarse.Meta.Res && Coarse.Contains(x, y) && !double.IsNaN(Coarse.SampleNearest(x, y));

        /// <summary>
        /// Height for a chunk at <paramref name="res"/> m (TS Pack.height): the finest loaded set not far finer than needed
        /// (Res * 16 &gt;= res, the far set always), the coarse set over fine for 4 m chunks and coarser, falling back
        /// outward, then to any set with data, then the floor of the range. Without the tree lines' trench and the mogul bumps
        /// TS adds at 2 m and finer (U-22).
        /// </summary>
        public double Height(double x, double y, double res) => TryHeight(x, y, res, out double h) ? h : AnyHeight(x, y);

        /// <summary><see cref="Height"/> without its fallback: false when no set it reads at this spacing has data here
        /// (TS height() adds the trench and bumps only on the true path)</summary>
        public bool TryHeight(double x, double y, double res, out double h)
        {
            foreach (var s in Sets)
            {
                if (!s.Contains(x, y)) continue;
                if (s.Meta.Res * 16 < res && s != Sets[Sets.Length - 1]) continue;
                if (SkipFine(s, x, y, res)) continue;
                h = s.Sample(x, y);
                if (!double.IsNaN(h)) return true;
            }
            h = double.NaN;
            return false;
        }

        /// <summary>
        /// The finest resolution with data at (x, y) (TS Pack.finestRes, for normals); with <paramref name="res"/> &gt; 0, the
        /// one <see cref="Height"/> reads for a chunk at that spacing as far as the coarse-over-fine skip goes.
        /// </summary>
        public double FinestRes(double x, double y, double res = 0)
        {
            foreach (var s in Sets)
            {
                if (res > 0 && SkipFine(s, x, y, res)) continue;
                if (s.Contains(x, y) && !double.IsNaN(s.SampleNearest(x, y))) return s.Meta.Res;
            }
            return Far != null ? Far.Meta.Res : 128;
        }

        /// <summary>
        /// Ground normal from central differences at the finest loaded resolution (TS Pack.groundNormal), into o as
        /// nx, ny, nz (pack frame). The DEM's for now: the trench, bumps, tree wells and bridge decks TS adds come with U-22
        /// and U-29.
        /// </summary>
        public double[] GroundNormal(double x, double y, double[] o)
        {
            double d = Math.Max(0.5, FinestRes(x, y));
            double hl = DemHeight(x - d, y), hr = DemHeight(x + d, y);
            double hd = DemHeight(x, y - d), hu = DemHeight(x, y + d);
            double nx = -(hr - hl) / (2 * d), ny = -(hu - hd) / (2 * d);
            double len = Math.Sqrt(nx * nx + ny * ny + 1);
            o[0] = nx / len; o[1] = ny / len; o[2] = 1 / len;
            return o;
        }

        /// <summary>Float32 fields per record in trees/, shrubs/ and rocks/ (x, y, z, height, radius or yaw, kind)</summary>
        public const int RecordFloats = 6;

        /// <summary>
        /// The little-endian Float32 records of one instance cell (<paramref name="kind"/> "trees", "shrubs" or "rocks",
        /// <paramref name="cell"/> "cx_cy"), RecordFloats per record; empty when the cell has no file.
        /// </summary>
        public float[] ReadRecords(string kind, string cell)
        {
            string p = Path.Combine(Dir, kind, cell + ".bin");
            return File.Exists(p) ? Floats(File.ReadAllBytes(p)) : new float[0];
        }

        public static float[] Floats(byte[] b)
        {
            if (!BitConverter.IsLittleEndian) throw new PlatformNotSupportedException("pack records are little-endian");
            if (b.Length % (4 * RecordFloats) != 0) throw new InvalidDataException($"a record file of {b.Length} bytes is not whole records");
            var f = new float[b.Length / 4];
            Buffer.BlockCopy(b, 0, f, 0, b.Length);
            return f;
        }
    }
}
