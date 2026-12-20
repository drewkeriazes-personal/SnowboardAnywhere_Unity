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

    /// <summary>A rectangle in pack metres</summary>
    public sealed class Box
    {
        public double MinX, MinY, MaxX, MaxY;

        internal static Box From(Dictionary<string, object> o) => o == null ? null : new Box { MinX = o.Num("minX"), MinY = o.Num("minY"), MaxX = o.Num("maxX"), MaxY = o.Num("maxY") };
        /// <summary>from [minX, minY, maxX, maxY]</summary>
        internal static Box From(List<object> a) => a == null ? null : new Box { MinX = (double)a[0], MinY = (double)a[1], MaxX = (double)a[2], MaxY = (double)a[3] };
    }

    /// <summary>FEAT-298: instances.crownWidths (TS world/trees/widths.ts CrownWidthsMeta)</summary>
    // The keys read: MapPacker mirrors these (pipeline/tests/test_unity_twins.py): change them with a MapPacker PR.
    public sealed class CrownWidthsMeta
    {
        public double Open, Jitter;
        /// <summary>the neighbours' crown cover at which a tree is fully open, and fully closed</summary>
        public double[] Cover;
        /// <summary>the species ids that widen, and the hand multipliers per species id</summary>
        public double[] Widen, K;
        /// <summary>null in packs that predate it (the TS reads 1)</summary>
        public double? CrownArea;

        internal static CrownWidthsMeta From(Dictionary<string, object> o) => o == null ? null : new CrownWidthsMeta
        {
            Open = o.Num("open"), Jitter = o.Num("jitter"), Cover = o.NumsOrNull("cover"), Widen = o.NumsOrNull("widen"),
            K = o.NumsOrNull("k"), CrownArea = o.NumOrNull("crownArea"),
        };
    }

    /// <summary>meta.json's instance grid: trees/, shrubs/, rocks/ as cx_cy.bin per listed cell, and farTrees/ on the same grid</summary>
    public sealed class InstancesMeta
    {
        public double CellSize, MinX, MinY;
        public int CellsX, CellsY;
        public double? TreeCount, RockCount, ShrubCount, FarTreeCount;
        /// <summary>cells with a file, as "cx_cy"; null in packs built before BUG-036 (every cell is requested)</summary>
        public string[] TreeCells, RockCells, ShrubCells;
        /// <summary>BUG-081: farTrees/ cells (cx, cy may be negative, up to TreeRing cells past the grid); null without a far ring</summary>
        public string[] FarTreeCells;
        public int TreeRing;
        /// <summary>the far ring's extent; null without one</summary>
        public Box FarTreeBox;
        /// <summary>null in older packs (record field 4 is then not the crown radius)</summary>
        public CrownWidthsMeta CrownWidths;

        internal static InstancesMeta From(Dictionary<string, object> o) => o == null ? null : new InstancesMeta
        {
            CellSize = o.Num("cellSize"), MinX = o.Num("minX"), MinY = o.Num("minY"),
            CellsX = (int)o.Num("cellsX"), CellsY = (int)o.Num("cellsY"),
            TreeCount = o.NumOrNull("treeCount"), RockCount = o.NumOrNull("rockCount"), ShrubCount = o.NumOrNull("shrubCount"),
            FarTreeCount = o.NumOrNull("farTreeCount"),
            TreeCells = o.Texts("treeCells"), RockCells = o.Texts("rockCells"), ShrubCells = o.Texts("shrubCells"),
            FarTreeCells = o.Texts("farTreeCells"), TreeRing = (int)o.Num("treeRing"), FarTreeBox = Box.From(o.Arr("farTreeBox")),
            CrownWidths = CrownWidthsMeta.From(o.Obj("crownWidths")),
        };
    }

    /// <summary>FEAT-074: stand density per 4 m cell, stands/cx_cy.png per tree cell (TS pack/types.ts StandsMeta)</summary>
    // The keys read: MapPacker mirrors these (pipeline/tests/test_unity_twins.py): change them with a MapPacker PR.
    public sealed class StandsMeta
    {
        /// <summary>cell size (m) and cells per tree cell side</summary>
        public double Res;
        public int Size;
        /// <summary>ground height = byte pair / ZScale + ZBase (m); stand height = G * HStep (m)</summary>
        public double ZBase, ZScale, HStep, Stems;
        public string[] Cells;

        internal static StandsMeta From(Dictionary<string, object> o) => o == null ? null : new StandsMeta
        {
            Res = o.Num("res"), Size = (int)o.Num("size"), ZBase = o.Num("zBase"), ZScale = o.Num("zScale"), HStep = o.Num("hStep"),
            Stems = o.Num("stems"), Cells = o.Texts("cells"),
        };
    }

    /// <summary>FEAT-334: meta.treeLines, the baked lines file (<see cref="BakedTreeLines"/>)</summary>
    public sealed class TreeLinesMeta
    {
        public string File;
        public int Lines;
        public double Km;

        internal static TreeLinesMeta From(Dictionary<string, object> o) => o == null ? null : new TreeLinesMeta { File = o.Text("file"), Lines = (int)o.Num("lines"), Km = o.Num("km") };
    }

    /// <summary>
    /// meta.json (TS game/src/pack/types.ts PackMeta; the spec is MapPacker's docs/pack-format.md). The fields the game
    /// reads are typed; the rest (landmarks, vegetation, attract, the pipeline's logs) is in <see cref="Raw"/>.
    /// </summary>
    public sealed class PackMeta
    {
        public int Version;
        /// <summary>the pack format it was built in (0 when absent); <see cref="PackFormats"/> says which the game reads</summary>
        public int FormatVersion;
        public string Build, Slug, Name, Crs;
        public double ZMin, ZMax;
        public GridMeta Fine, Coarse, Mid, Far, Mask, Ao, Dir, Moguls, Traffic;
        public InstancesMeta Instances;
        public StandsMeta Stands;
        public CoverMeta Cover;
        public CanopyMeta Canopy;
        public TreeLinesMeta TreeLines;
        public Box Bounds;
        public int TreeSpecies;
        /// <summary>
        /// the default drop-in (pack metres, heading in radians clockwise from north): MapPacker resolves a start landmark,
        /// a placed start or a generated one into it
        /// </summary>
        public double StartX, StartY, StartHeading;
        /// <summary>the start has its x, y and heading (the pack format requires them)</summary>
        public bool HasStart;
        /// <summary>the menu's line for the start ("Starts at The Legendary Back Bowls") and the run it is on; either can be null</summary>
        public string StartLabel, StartRun;
        /// <summary>degrees</summary>
        public double SunAzimuth, SunElevation;
        public Dictionary<string, object> Raw;

        public static PackMeta Parse(string json)
        {
            var o = (Dictionary<string, object>)Json.Parse(json);
            var t = o.Obj("terrain") ?? new Dictionary<string, object>();
            var z = o.Arr("zRange");
            var s = o.Obj("start") ?? new Dictionary<string, object>();
            var sun = o.Obj("sun") ?? new Dictionary<string, object>();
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
                Instances = InstancesMeta.From(o.Obj("instances")), Stands = StandsMeta.From(o.Obj("stands")),
                Cover = CoverMeta.From(o.Obj("cover")), Canopy = CanopyMeta.From(o.Obj("canopy")),
                TreeLines = TreeLinesMeta.From(o.Obj("treeLines")), Bounds = Box.From(o.Obj("bounds")),
                TreeSpecies = (int)o.Num("treeSpecies"),
                StartX = s.Num("x"), StartY = s.Num("y"), StartHeading = s.Num("heading"),
                HasStart = s.NumOrNull("x") != null && s.NumOrNull("y") != null && s.NumOrNull("heading") != null,
                StartLabel = s.Text("label"), StartRun = s.Text("run"),
                SunAzimuth = sun.Num("azimuth"), SunElevation = sun.Num("elevation"),
            };
        }
    }
}
