using System.Collections.Generic;

namespace SnowboardAnywhere.Pack
{
    /// <summary>A tile grid's frame (a height set's or a mask's): lower-left corner in pack metres, row 0 of a tile is its north edge.</summary>
    public sealed class GridMeta
    {
        public double Res, MinX, MinY, MaxX, MaxY;
        public int TileSize, TilesX, TilesY;

        internal static GridMeta From(Dictionary<string, object> o) => o == null ? null : new GridMeta
        {
            Res = o.Num("res"), TileSize = (int)o.Num("tileSize"), MinX = o.Num("minX"), MinY = o.Num("minY"),
            MaxX = o.Num("maxX"), MaxY = o.Num("maxY"), TilesX = (int)o.Num("tilesX"), TilesY = (int)o.Num("tilesY"),
        };
    }

    /// <summary>meta.json's instance grid: trees/, shrubs/, rocks/ as cx_cy.bin per listed cell</summary>
    public sealed class InstancesMeta
    {
        public double CellSize, MinX, MinY;
        public int CellsX, CellsY;
        public double? TreeCount, RockCount, ShrubCount;
        /// <summary>cells with a file, as "cx_cy"; null in packs built before BUG-036 (every cell is requested)</summary>
        public string[] TreeCells, RockCells, ShrubCells;

        internal static InstancesMeta From(Dictionary<string, object> o) => o == null ? null : new InstancesMeta
        {
            CellSize = o.Num("cellSize"), MinX = o.Num("minX"), MinY = o.Num("minY"),
            CellsX = (int)o.Num("cellsX"), CellsY = (int)o.Num("cellsY"),
            TreeCount = o.NumOrNull("treeCount"), RockCount = o.NumOrNull("rockCount"), ShrubCount = o.NumOrNull("shrubCount"),
            TreeCells = o.Texts("treeCells"), RockCells = o.Texts("rockCells"), ShrubCells = o.Texts("shrubCells"),
        };
    }

    /// <summary>
    /// meta.json (TS game/src/pack/types.ts PackMeta; the spec is MapPacker's docs/pack-format.md). The fields the reader
    /// uses are typed; everything else (cover, canopy, stands, treeLines, landmarks, vegetation) is in <see cref="Raw"/>.
    /// </summary>
    public sealed class PackMeta
    {
        /// <summary>the pack format this reader reads (TS PACK_FORMAT, MapPacker FORMAT_VERSION)</summary>
        public const int PackFormat = 1;

        public int Version, FormatVersion;
        public string Build, Slug, Name, Crs;
        public double ZMin, ZMax;
        public GridMeta Fine, Coarse, Mid, Far, Mask, Ao, Dir, Moguls, Traffic;
        public InstancesMeta Instances;
        public int TreeSpecies;
        public double StartX, StartY, StartHeading;
        public Dictionary<string, object> Raw;

        public static PackMeta Parse(string json)
        {
            var o = (Dictionary<string, object>)Json.Parse(json);
            var t = o.Obj("terrain") ?? new Dictionary<string, object>();
            var z = o.Arr("zRange");
            var s = o.Obj("start") ?? new Dictionary<string, object>();
            return new PackMeta
            {
                Raw = o,
                Version = (int)o.Num("version"), FormatVersion = (int)o.Num("formatVersion"),
                Build = o.Text("build"), Slug = o.Text("slug"), Name = o.Text("name"), Crs = o.Text("crs"),
                ZMin = (double)z[0], ZMax = (double)z[1],
                Fine = GridMeta.From(t.Obj("fine")), Coarse = GridMeta.From(t.Obj("coarse")),
                Mid = GridMeta.From(t.Obj("mid")), Far = GridMeta.From(t.Obj("far")),
                Mask = GridMeta.From(o.Obj("mask")), Ao = GridMeta.From(o.Obj("ao")), Dir = GridMeta.From(o.Obj("dir")),
                Moguls = GridMeta.From(o.Obj("moguls")), Traffic = GridMeta.From(o.Obj("traffic")),
                Instances = InstancesMeta.From(o.Obj("instances")),
                TreeSpecies = (int)o.Num("treeSpecies"),
                StartX = s.Num("x"), StartY = s.Num("y"), StartHeading = s.Num("heading"),
            };
        }
    }
}
