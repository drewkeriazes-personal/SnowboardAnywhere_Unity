using System;
using System.Collections.Generic;
using System.Globalization;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace SnowboardAnywhere.Pack
{
    // features.json (TS game/src/pack/types.ts Features). Points are [x, y, z] (or [x, y]) in pack metres; a missing
    // list of points reads empty.

    public sealed class RunFeature
    {
        [JsonProperty("name")] public string Name;
        [JsonProperty("difficulty")] public string Difficulty;
        /// <summary>the OSM way id as JS prints it (a number or a string in the pack), or null (U-55: the SLOW sign hash key)</summary>
        [JsonProperty("osmId"), JsonConverter(typeof(JsText))] public string OsmId;
        [JsonProperty("groomed")] public bool Groomed;
        [JsonProperty("gladed")] public bool Gladed;
        [JsonProperty("area")] public bool Area;
        /// <summary>nordic, skitour, sled or snow_park; null on a downhill run</summary>
        [JsonProperty("pisteType")] public string PisteType;
        /// <summary>people snowboard it: not a cross-country, touring or sled trail</summary>
        [JsonIgnore] public bool Ridden => !(PisteType is "nordic" or "skitour" or "sled");
        [JsonProperty("bridge")] public bool Bridge;
        [JsonProperty("groomNights")] public double? GroomNights;
        [JsonProperty("mogulScore")] public double? MogulScore;
        [JsonProperty("points")] public double[][] Points = new double[0][];
    }

    public sealed class LiftFeature
    {
        [JsonProperty("name")] public string Name;
        [JsonProperty("type")] public string Type;
        [JsonProperty("capacity")] public double? Capacity;
        [JsonProperty("stations")] public double[][] Stations = new double[0][];
        [JsonProperty("cable")] public double[][] Cable = new double[0][];
        /// <summary>x, y, zGround, height</summary>
        [JsonProperty("towers")] public double[][] Towers = new double[0][];
    }

    public sealed class BuildingFeature
    {
        [JsonProperty("name")] public string Name;
        [JsonProperty("kind")] public string Kind;
        [JsonProperty("points")] public double[][] Points = new double[0][];
        [JsonProperty("zBase")] public double ZBase;
        [JsonProperty("height")] public double Height;
        [JsonProperty("zMax")] public double? ZMax;
        [JsonProperty("heightDefault")] public bool HeightDefault;
        /// <summary>the ridge over <see cref="ZMax"/> (m), measured; null when the pack does not know it</summary>
        [JsonProperty("roofHeight")] public double? RoofHeight;
    }

    /// <summary>a raised deck people sit out on; `z` is its level when it was measured</summary>
    public sealed class PatioFeature
    {
        [JsonProperty("id")] public string Id;
        [JsonProperty("name")] public string Name;
        [JsonProperty("points")] public double[][] Points = new double[0][];
        [JsonProperty("zBase")] public double ZBase;
        [JsonProperty("zMax")] public double ZMax;
        [JsonProperty("z")] public double? Z;
    }

    public sealed class RoadFeature
    {
        [JsonProperty("name")] public string Name;
        [JsonProperty("kind")] public string Kind;
        [JsonProperty("points")] public double[][] Points = new double[0][];
        [JsonProperty("width")] public double Width;
        [JsonProperty("bridge")] public bool Bridge;
    }

    public sealed class WaterFeature
    {
        [JsonProperty("name")] public string Name;
        [JsonProperty("points")] public double[][] Points = new double[0][];
        [JsonProperty("z")] public double Z;
    }

    public sealed class PointFeature
    {
        [JsonProperty("name")] public string Name;
        [JsonProperty("kind")] public string Kind;
        [JsonProperty("x")] public double X;
        [JsonProperty("y")] public double Y;
        [JsonProperty("z")] public double Z;
    }

    public sealed class BoundaryFeature
    {
        [JsonProperty("name")] public string Name;
        [JsonProperty("points")] public double[][] Points = new double[0][];
    }

    public sealed class Features
    {
        [JsonProperty("lifts")] public readonly List<LiftFeature> Lifts = new List<LiftFeature>();
        [JsonProperty("runs")] public readonly List<RunFeature> Runs = new List<RunFeature>();
        [JsonProperty("buildings")] public readonly List<BuildingFeature> Buildings = new List<BuildingFeature>();
        [JsonProperty("patios")] public readonly List<PatioFeature> Patios = new List<PatioFeature>();
        [JsonProperty("roads")] public readonly List<RoadFeature> Roads = new List<RoadFeature>();
        [JsonProperty("water")] public readonly List<WaterFeature> Water = new List<WaterFeature>();
        [JsonProperty("peaks")] public readonly List<PointFeature> Peaks = new List<PointFeature>();
        [JsonProperty("labels")] public readonly List<PointFeature> Labels = new List<PointFeature>();
        /// <summary>FEAT-305: the ski area's rings; empty when the pack has none</summary>
        [JsonProperty("boundary")] public readonly List<BoundaryFeature> Boundary = new List<BoundaryFeature>();
        /// <summary>the terrain parks and halfpipes (<see cref="ParksBlock"/>); null when the pack has none</summary>
        [JsonProperty("parks")] public ParksBlock Parks;
        /// <summary>the trail signs and their places; null in a pack built before they were in it</summary>
        [JsonProperty("trailSigns"), JsonConverter(typeof(KnownTrailSigns))] public TrailSignsBlock TrailSigns;
        /// <summary>the runs lit at night and their lamp poles; null when the pack has none</summary>
        [JsonProperty("lights")] public LightsBlock Lights;

        public static Features Parse(string json) => PackJson.Read<Features>(json);
    }

    /// <summary>
    /// A value as JS String() prints it. "R" matches JS for integers below 1e21 (every OSM id), not past 1e21 or
    /// under 1e-6, where .NET writes 1E+21 and 1E-07 for JS 1e+21 and 1e-7. A number goes through double first, as
    /// JS holds it, so an id past 2^53 prints rounded as in TS.
    /// </summary>
    sealed class JsText : JsonConverter
    {
        public override bool CanConvert(Type objectType) => objectType == typeof(string);
        public override bool CanWrite => false;

        public override object ReadJson(JsonReader reader, Type objectType, object existingValue, JsonSerializer serializer)
        {
            switch (reader.TokenType)
            {
                case JsonToken.Integer:
                case JsonToken.Float:
                    return Convert.ToDouble(reader.Value, CultureInfo.InvariantCulture).ToString("R", CultureInfo.InvariantCulture);
                case JsonToken.Null: return null;
                case JsonToken.String: return (string)reader.Value;
                default: return JToken.ReadFrom(reader).ToString(); // true reads "True", as the old reader's ToString
            }
        }

        public override void WriteJson(JsonWriter writer, object value, JsonSerializer serializer) => throw new NotSupportedException();
    }
}
