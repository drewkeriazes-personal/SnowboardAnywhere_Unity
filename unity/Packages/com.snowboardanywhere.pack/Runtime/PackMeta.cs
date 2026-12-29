using System.Collections.Generic;
using Newtonsoft.Json;

namespace SnowboardAnywhere.Pack
{
    /// <summary>A tile grid's frame (a height set's or a mask's): lower-left corner in pack metres, row 0 of a tile is its north edge.</summary>
    public sealed class GridMeta
    {
        [JsonProperty("res")] public double Res;
        [JsonProperty("minX")] public double MinX;
        [JsonProperty("minY")] public double MinY;
        [JsonProperty("maxX")] public double MaxX;
        [JsonProperty("maxY")] public double MaxY;
        [JsonProperty("tileSize")] public int TileSize;
        [JsonProperty("tilesX")] public int TilesX;
        [JsonProperty("tilesY")] public int TilesY;
    }

    /// <summary>A rectangle in pack metres</summary>
    public sealed class Box
    {
        [JsonProperty("minX")] public double MinX;
        [JsonProperty("minY")] public double MinY;
        [JsonProperty("maxX")] public double MaxX;
        [JsonProperty("maxY")] public double MaxY;

        public bool Contains(double x, double y) => x >= MinX && x <= MaxX && y >= MinY && y <= MaxY;

        /// <summary>from [minX, minY, maxX, maxY]</summary>
        internal static Box FromCorners(double[] a) => new Box { MinX = a[0], MinY = a[1], MaxX = a[2], MaxY = a[3] };
    }

    /// <summary>FEAT-298: instances.crownWidths (TS world/trees/widths.ts CrownWidthsMeta)</summary>
    // The keys read: MapPacker mirrors these (pipeline/tests/test_unity_twins.py): change them with a MapPacker PR.
    public sealed class CrownWidthsMeta
    {
        [JsonProperty("open")] public double Open;
        [JsonProperty("jitter")] public double Jitter;
        /// <summary>the neighbours' crown cover at which a tree is fully open, and fully closed</summary>
        [JsonProperty("cover")] public double[] Cover;
        /// <summary>the species ids that widen, and the hand multipliers per species id</summary>
        [JsonProperty("widen")] public double[] Widen;
        [JsonProperty("k")] public double[] K;
        /// <summary>null in packs that predate it (the TS reads 1)</summary>
        [JsonProperty("crownArea")] public double? CrownArea;
    }

    /// <summary>meta.json's instance grid: trees/, shrubs/, rocks/ as cx_cy.bin per listed cell, and farTrees/ on the same grid</summary>
    public sealed class InstancesMeta
    {
        [JsonProperty("cellSize")] public double CellSize;
        [JsonProperty("minX")] public double MinX;
        [JsonProperty("minY")] public double MinY;
        [JsonProperty("cellsX")] public int CellsX;
        [JsonProperty("cellsY")] public int CellsY;
        [JsonProperty("treeCount")] public double? TreeCount;
        [JsonProperty("rockCount")] public double? RockCount;
        [JsonProperty("shrubCount")] public double? ShrubCount;
        [JsonProperty("farTreeCount")] public double? FarTreeCount;
        /// <summary>cells with a file, as "cx_cy"; null in packs built before BUG-036 (every cell is requested)</summary>
        [JsonProperty("treeCells")] public string[] TreeCells;
        [JsonProperty("rockCells")] public string[] RockCells;
        [JsonProperty("shrubCells")] public string[] ShrubCells;
        /// <summary>BUG-081: farTrees/ cells (cx, cy may be negative, up to TreeRing cells past the grid); null without a far ring</summary>
        [JsonProperty("farTreeCells")] public string[] FarTreeCells;
        [JsonProperty("treeRing")] public int TreeRing;
        /// <summary>the far ring's extent; null without one</summary>
        public Box FarTreeBox;
        /// <summary>null in older packs (record field 4 is then not the crown radius)</summary>
        [JsonProperty("crownWidths")] public CrownWidthsMeta CrownWidths;

        [JsonProperty("farTreeBox")] double[] FarTreeCorners { set => FarTreeBox = Box.FromCorners(value); }
    }

    /// <summary>FEAT-074: stand density per 4 m cell, stands/cx_cy.png per tree cell (TS pack/types.ts StandsMeta)</summary>
    // The keys read: MapPacker mirrors these (pipeline/tests/test_unity_twins.py): change them with a MapPacker PR.
    public sealed class StandsMeta
    {
        /// <summary>cell size (m) and cells per tree cell side</summary>
        [JsonProperty("res")] public double Res;
        [JsonProperty("size")] public int Size;
        /// <summary>ground height = byte pair / ZScale + ZBase (m); stand height = G * HStep (m)</summary>
        [JsonProperty("zBase")] public double ZBase;
        [JsonProperty("zScale")] public double ZScale;
        [JsonProperty("hStep")] public double HStep;
        [JsonProperty("stems")] public double Stems;
        [JsonProperty("cells")] public string[] Cells;
    }

    /// <summary>FEAT-334: meta.treeLines, the baked lines file (<see cref="BakedTreeLines"/>)</summary>
    public sealed class TreeLinesMeta
    {
        [JsonProperty("file")] public string File;
        [JsonProperty("lines")] public int Lines;
        [JsonProperty("km")] public double Km;
    }

    /// <summary>meta.sun, degrees</summary>
    public sealed class SunMeta
    {
        [JsonProperty("azimuth")] public double? Azimuth;
        [JsonProperty("elevation")] public double? Elevation;
    }

    /// <summary>meta.vegetation: the pipeline's species counts the far stands are mixed from (TS world/trees/clumps.ts standMix)</summary>
    public sealed class VegetationMeta
    {
        /// <summary>"east" or "west", or null</summary>
        [JsonProperty("region")] public string Region;
        /// <summary>the share per pipeline species name, of the drawn trees and of the far ring; null when absent</summary>
        [JsonProperty("treeSpecies")] public Dictionary<string, double> TreeSpecies;
        [JsonProperty("farTreeSpecies")] public Dictionary<string, double> FarTreeSpecies;
    }

    /// <summary>
    /// meta.json (TS game/src/pack/types.ts PackMeta; the spec is MapPacker's docs/pack-format.md): the keys the game
    /// reads. Keys it does not name (the pipeline's logs, attract, buildStages) are ignored.
    /// </summary>
    public sealed class PackMeta
    {
        [JsonProperty("version")] public int Version;
        /// <summary>the pack format it was built in (0 when absent); <see cref="PackFormats"/> says which the game reads</summary>
        [JsonProperty("formatVersion")] public int FormatVersion;
        [JsonProperty("build")] public string Build;
        [JsonProperty("slug")] public string Slug;
        [JsonProperty("name")] public string Name;
        [JsonProperty("crs")] public string Crs;
        public double ZMin, ZMax;
        /// <summary>meta.terrain's height sets, fine to far</summary>
        public GridMeta Fine, Coarse, Mid, Far;
        [JsonProperty("mask")] public GridMeta Mask;
        [JsonProperty("ao")] public GridMeta Ao;
        [JsonProperty("dir")] public GridMeta Dir;
        [JsonProperty("moguls")] public GridMeta Moguls;
        [JsonProperty("traffic")] public GridMeta Traffic;
        /// <summary>where groomed runs bump up through the day; null in packs before the layer</summary>
        [JsonProperty("afternoonBumps")] public GridMeta AfternoonBumps;
        [JsonProperty("instances")] public InstancesMeta Instances;
        [JsonProperty("stands")] public StandsMeta Stands;
        [JsonProperty("cover")] public CoverMeta Cover;
        [JsonProperty("canopy")] public CanopyMeta Canopy;
        /// <summary>null in a pack without the layer</summary>
        [JsonProperty("winterRock")] public WinterRockMeta WinterRock;
        [JsonProperty("treeLines")] public TreeLinesMeta TreeLines;
        [JsonProperty("bounds")] public Box Bounds;
        /// <summary>the kit species version of the records' ids; <see cref="HasTreeSpecies"/> is false in older packs (TS: undefined)</summary>
        public int TreeSpecies;
        public bool HasTreeSpecies;
        /// <summary>
        /// the resort's treeline (m), null when the pack measured none (`treeline: null`). Read it through
        /// <see cref="PackContract.TreelineOf"/>, which supplies the default when <see cref="HasTreeline"/> is false (older packs).
        /// </summary>
        public double? Treeline;
        public bool HasTreeline;
        /// <summary>
        /// the default drop-in (pack metres, heading in radians clockwise from north): MapPacker resolves a start landmark,
        /// a placed start or a generated one into it
        /// </summary>
        public double StartX, StartY, StartHeading;
        /// <summary>the start has its x, y and heading (the pack format requires them)</summary>
        public bool HasStart;
        /// <summary>the menu's line for the start ("Starts at The Legendary Back Bowls") and the run it is on; either can be null</summary>
        public string StartLabel, StartRun;
        /// <summary>meta.sun, null when absent; <see cref="SunAzimuth"/> and <see cref="SunElevation"/> read 0 for a missing value</summary>
        public SunMeta Sun;
        /// <summary>degrees</summary>
        public double SunAzimuth, SunElevation;
        /// <summary>the pack origin's longitude and latitude (degrees); null when absent</summary>
        [JsonProperty("lonlat")] public double[] LonLat;
        /// <summary>how the resort's country marks its runs, as the pack says it (Unknown: it does not). Read <see cref="Grading"/></summary>
        [JsonProperty("grading")] public TrailGrading GradingKey;
        /// <summary>the pack's grading, or for a pack from before it had one that of the country it lies in</summary>
        public TrailGrading Grading => GradingKey != TrailGrading.Unknown ? GradingKey : TrailGradings.At(LonLat);
        [JsonProperty("vegetation")] public VegetationMeta Vegetation;
        /// <summary>FEAT-243: the well-formed gateways of meta.landmarks, empty when it has none</summary>
        [JsonProperty("landmarks"), JsonConverter(typeof(Gateway.ListConverter))]
        public IReadOnlyList<Gateway> Gateways = new Gateway[0];

        [JsonProperty("zRange", Required = Required.Always)]
        double[] ZRange { set { ZMin = value[0]; ZMax = value[1]; } }

        [JsonProperty("terrain")]
        TerrainSets Terrain { set { Fine = value.Fine; Coarse = value.Coarse; Mid = value.Mid; Far = value.Far; } }

        // set for the key even when its value is null: absent and null mean different things for these two
        [JsonProperty("treeSpecies", NullValueHandling = NullValueHandling.Include)]
        int? TreeSpeciesKey { set { TreeSpecies = value ?? 0; HasTreeSpecies = true; } }

        [JsonProperty("treeline", NullValueHandling = NullValueHandling.Include)]
        double? TreelineKey { set { Treeline = value; HasTreeline = true; } }

        [JsonProperty("start")]
        StartKey Start
        {
            set
            {
                StartX = value.X ?? 0; StartY = value.Y ?? 0; StartHeading = value.Heading ?? 0;
                HasStart = value.X.HasValue && value.Y.HasValue && value.Heading.HasValue;
                StartLabel = value.Label; StartRun = value.Run;
            }
        }

        [JsonProperty("sun")]
        SunMeta SunKey { set { Sun = value; SunAzimuth = value.Azimuth ?? 0; SunElevation = value.Elevation ?? 0; } }

        public static PackMeta Parse(string json) => PackJson.Read<PackMeta>(json);

        sealed class TerrainSets
        {
            [JsonProperty("fine")] public GridMeta Fine;
            [JsonProperty("coarse")] public GridMeta Coarse;
            [JsonProperty("mid")] public GridMeta Mid;
            [JsonProperty("far")] public GridMeta Far;
        }

        sealed class StartKey
        {
            [JsonProperty("x")] public double? X;
            [JsonProperty("y")] public double? Y;
            [JsonProperty("heading")] public double? Heading;
            [JsonProperty("label")] public string Label;
            [JsonProperty("run")] public string Run;
        }
    }
}
