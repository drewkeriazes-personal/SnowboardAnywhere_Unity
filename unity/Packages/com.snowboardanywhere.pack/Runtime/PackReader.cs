using System;
using System.Collections.Generic;
using System.IO;

namespace SnowboardAnywhere.Pack
{
    /// <summary>
    /// A loaded resort pack from a folder (packs/&lt;slug&gt;/): meta.json, features.json, the height sets finest first,
    /// the mask sets, and the instance records. A port of the TS game/src/pack/Pack.ts loading and DEM reads; the trench,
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
        public readonly MaskSet Mask, Ao, DirSet, Moguls, Traffic;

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
        }

        /// <summary>meta.json and features.json (none: no features, as the TS game warns and goes on); no tiles yet</summary>
        public static PackReader Load(string dir)
        {
            string metaPath = Path.Combine(dir, "meta.json");
            if (!File.Exists(metaPath)) throw new FileNotFoundException($"no pack at {dir} (meta.json missing)", metaPath);
            var meta = PackMeta.Parse(File.ReadAllText(metaPath));
            string fp = Path.Combine(dir, "features.json");
            var features = File.Exists(fp) ? Features.Parse(File.ReadAllText(fp)) : new Features();
            return new PackReader(dir, meta, features);
        }

        public IEnumerable<MaskSet> MaskSets()
        {
            foreach (var m in new[] { Mask, Ao, DirSet, Moguls, Traffic }) if (m != null) yield return m;
        }

        /// <summary>every tile of every height and mask set (tests, the spike)</summary>
        public void LoadAllTiles()
        {
            foreach (var s in Sets) s.LoadAll();
            foreach (var m in MaskSets()) m.LoadAll();
        }

        /// <summary>
        /// DEM height from the finest loaded set (TS Pack.baseHeight / demHeight): the first set that contains the point and
        /// has data there, fine to far, else the floor of the pack's z range.
        /// </summary>
        public double DemHeight(double x, double y)
        {
            foreach (var s in Sets)
            {
                if (!s.Contains(x, y)) continue;
                double h = s.Sample(x, y);
                if (!double.IsNaN(h)) return h;
            }
            return Meta.ZMin;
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
