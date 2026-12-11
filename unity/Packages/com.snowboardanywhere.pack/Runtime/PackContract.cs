using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json;

namespace SnowboardAnywhere.Pack
{
    /// <summary>
    /// The values a pack and the game must agree on: this repo's copy of MapPacker's contract/pack-contract.json
    /// (its docs/pack-format.md > Contract; `node tools/sync_contract.mjs` copies it). The game ships the copy in
    /// StreamingAssets at <see cref="RelativePath"/>; code that needs a value takes this instance, or one of its rules,
    /// as a parameter. Every key is required, so a key MapPacker renames fails at load rather than reading as 0; keys
    /// this game does not know yet are ignored. Port of game/src/pack/contract.json's readers in the TS game.
    /// </summary>
    public sealed class PackContract
    {
        /// <summary>where the copy sits under StreamingAssets (and beside each dotnet test assembly)</summary>
        public const string RelativePath = "pack/contract.json";

        /// <summary>the newest pack format MapPacker writes; the formats this game reads are PackMeta's</summary>
        [JsonProperty("formatVersion", Required = Required.Always)] public int FormatVersion { get; private set; }
        [JsonProperty("species", Required = Required.Always)] public SpeciesRule Species { get; private set; }
        /// <summary>B of a stand image's lower half is the crown width factor times this (0 = none, factor 1)</summary>
        [JsonProperty("widthStep", Required = Required.Always)] public int WidthStep { get; private set; }
        /// <summary>the treeline (m) for a pack whose meta.json has no `treeline` key (Colorado's, tuned on Vail)</summary>
        [JsonProperty("defaultTreeline", Required = Required.Always)] public double DefaultTreeline { get; private set; }
        [JsonProperty("course", Required = Required.Always)] public CourseRule Course { get; private set; }
        [JsonProperty("liftTowers", Required = Required.Always)] public LiftTowerRule LiftTowers { get; private set; }
        [JsonProperty("bigLodge", Required = Required.Always)] public BigLodgeRule BigLodge { get; private set; }
        /// <summary>the tree height (m) the cover's shade raster weights by; no reader here yet (no tree-shadow march)</summary>
        [JsonProperty("shadowH", Required = Required.Always)] public double ShadowHeight { get; private set; }

        public static PackContract Parse(string json) =>
            JsonConvert.DeserializeObject<PackContract>(json) ?? throw new JsonSerializationException("the pack contract is empty");

        /// <summary>the copy under <paramref name="folder"/> (StreamingAssets, or a test assembly's folder)</summary>
        public static PackContract Load(string folder) => Parse(File.ReadAllText(Path.Combine(folder, RelativePath)));

        /// <summary>
        /// The resort's treeline (m): meta.json's `treeline`, else <see cref="DefaultTreeline"/> when the key is absent
        /// (older packs). Null when the pack measured none (`treeline: null`: forest from the bottom of the box to the
        /// top), which means no snow-ghost band.
        /// </summary>
        public double? TreelineOf(PackMeta meta)
        {
            if (meta.Raw == null || !meta.Raw.TryGetValue("treeline", out var v)) return DefaultTreeline;
            return v is double t ? t : (double?)null;
        }
    }

    /// <summary>The ten kit species as the pipeline writes their ids (id = index)</summary>
    public sealed class SpeciesRule
    {
        /// <summary>meta.json's `treeSpecies` version these ids belong to</summary>
        [JsonProperty("version", Required = Required.Always)] public int Version { get; private set; }
        /// <summary>the pipeline's name per id, as in meta.json's vegetation counts</summary>
        [JsonProperty("names", Required = Required.Always)] public IReadOnlyList<string> Names { get; private set; }
        /// <summary>the drawn crown radius over the tree height, per id</summary>
        [JsonProperty("crownRatio", Required = Required.Always)] public IReadOnlyList<double> CrownRatio { get; private set; }
        /// <summary>[min, max]: a pack's drawn crown radius stays within these multiples of the species' own</summary>
        [JsonProperty("drawnClamp", Required = Required.Always)] public IReadOnlyList<double> DrawnClamp { get; private set; }

        public double DrawnMin => DrawnClamp[0];
        public double DrawnMax => DrawnClamp[1];
        /// <summary>the id for a pipeline species name, or -1</summary>
        public int IdOf(string name)
        {
            for (int i = 0; i < Names.Count; i++) if (Names[i] == name) return i;
            return -1;
        }
    }

    /// <summary>The time trial's course rule: the length and drop scale with the resort, down to a floor</summary>
    public sealed class CourseRule
    {
        /// <summary>m: a mountain's course length and drop</summary>
        [JsonProperty("minLength", Required = Required.Always)] public double MinLength { get; private set; }
        [JsonProperty("minDrop", Required = Required.Always)] public double MinDrop { get; private set; }
        /// <summary>m: never a course with less drop than this, however small the hill</summary>
        [JsonProperty("minDropFloor", Required = Required.Always)] public double MinDropFloor { get; private set; }
    }

    /// <summary>Towers stood on an aerial lift with no OSM pylons, as MapPacker's lift_towers.py places them</summary>
    public sealed class LiftTowerRule
    {
        /// <summary>m between towers along the line</summary>
        [JsonProperty("spacing", Required = Required.Always)] public double Spacing { get; private set; }
        /// <summary>m: tower heights on a gondola-kind lift and on a chair</summary>
        [JsonProperty("gondolaHeight", Required = Required.Always)] public double GondolaHeight { get; private set; }
        [JsonProperty("chairHeight", Required = Required.Always)] public double ChairHeight { get; private set; }
        /// <summary>the OSM aerialway types that are gondolas</summary>
        [JsonProperty("gondolaTypes", Required = Required.Always)] public IReadOnlyList<string> GondolaTypes { get; private set; }

        public bool IsGondola(string type)
        {
            foreach (var t in GondolaTypes) if (string.Equals(t, type, StringComparison.Ordinal)) return true;
            return false;
        }
    }

    /// <summary>A big named lodge with no height in OSM (packs without zMax; MapPacker applies it to the rest)</summary>
    public sealed class BigLodgeRule
    {
        /// <summary>m2: footprints over this are big</summary>
        [JsonProperty("minArea", Required = Required.Always)] public double MinArea { get; private set; }
        /// <summary>m: the height such a lodge gets</summary>
        [JsonProperty("height", Required = Required.Always)] public double Height { get; private set; }
    }
}
