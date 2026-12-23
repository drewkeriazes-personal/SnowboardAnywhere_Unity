using System;
using System.Collections.Generic;
using System.Runtime.Serialization;
using Newtonsoft.Json;
using Newtonsoft.Json.Converters;
using Newtonsoft.Json.Serialization;

namespace SnowboardAnywhere.Pack
{
    // features.json `parks` (MapPacker DATA-018, its docs/pack-format.md > Terrain parks): the terrain parks, their
    // feature lineups and the halfpipes. Every OSM halfpipe the pack has is in `Pipes` too, so the raw `halfpipes` key is
    // not read. An unknown kind reads as Unknown, so a newer pack's new feature kind is skipped, not a load error.

    /// <summary>a park's or a jump's size: the game's three tabletops (Sim's JumpSize, one to one); Unknown when absent</summary>
    [JsonConverter(typeof(KnownOrUnknown))]
    public enum ParkSize { Unknown, Small, Medium, Large }

    [JsonConverter(typeof(KnownOrUnknown))]
    public enum ParkFeatureType { Unknown, Jump, Rail, Box }

    /// <summary>a rail's or a box's profile</summary>
    [JsonConverter(typeof(KnownOrUnknown))]
    public enum JibKind
    {
        Unknown, Flat, Down,
        [EnumMember(Value = "flat-down")] FlatDown,
        [EnumMember(Value = "down-flat-down")] DownFlatDown,
        Rainbow, Kinked,
        [EnumMember(Value = "up-down")] UpDown,
        [EnumMember(Value = "up-flat-down")] UpFlatDown,
    }

    /// <summary>what a rail is made of; Unknown (the plain round one) when absent</summary>
    [JsonConverter(typeof(KnownOrUnknown))]
    public enum RailShape
    {
        Unknown,
        [EnumMember(Value = "flat-bar")] FlatBar,
        Double, Tube,
    }

    public sealed class ParksBlock
    {
        /// <summary>the layout's season ("2025-26"), or null without a hand layout</summary>
        [JsonProperty("season")] public string Season;
        [JsonProperty("parks")] public readonly List<Park> Parks = new List<Park>();
        [JsonProperty("pipes")] public readonly List<ParkPipe> Pipes = new List<ParkPipe>();
    }

    public sealed class Park
    {
        [JsonProperty("name")] public string Name;
        [JsonProperty("osmId"), JsonConverter(typeof(JsText))] public string OsmId;
        /// <summary>Unknown for an OSM snow park no layout describes</summary>
        [JsonProperty("size")] public ParkSize Size;
        /// <summary>metres across</summary>
        [JsonProperty("width")] public double Width;
        /// <summary>the park's run from its higher end, [x, y, z]</summary>
        [JsonProperty("line")] public double[][] Line = new double[0][];
        /// <summary>the park's ground, an open ring of [x, y]</summary>
        [JsonProperty("outline")] public double[][] Outline = new double[0][];
        [JsonProperty("lines")] public readonly List<ParkLine> Lines = new List<ParkLine>();
    }

    /// <summary>a named line of features through a park</summary>
    public sealed class ParkLine
    {
        [JsonProperty("name")] public string Name;
        [JsonProperty("features")] public readonly List<ParkFeature> Features = new List<ParkFeature>();
    }

    public sealed class ParkFeature
    {
        [JsonProperty("type")] public ParkFeatureType Type;
        /// <summary>a jump's size</summary>
        [JsonProperty("size")] public ParkSize Size;
        /// <summary>a rail's or a box's profile and its length in metres</summary>
        [JsonProperty("kind")] public JibKind Kind;
        [JsonProperty("length")] public double Length;
        /// <summary>its top's width in metres, null when the pack does not say, and a rail's make</summary>
        [JsonProperty("width")] public double? Width;
        [JsonProperty("shape")] public RailShape Shape;
        /// <summary>metres along the park's line, and metres to the rider's right facing down it</summary>
        [JsonProperty("at")] public double At;
        [JsonProperty("offset")] public double Offset;
        /// <summary>where it is in pack metres, and the way down it in degrees clockwise from north</summary>
        [JsonProperty("x")] public double X;
        [JsonProperty("y")] public double Y;
        [JsonProperty("heading")] public double Heading;
    }

    public sealed class ParkPipe
    {
        [JsonProperty("name")] public string Name;
        /// <summary>the park whose ground it is in, or null</summary>
        [JsonProperty("park")] public string Park;
        /// <summary>down the pipe from its top, [x, y]</summary>
        [JsonProperty("line")] public double[][] Line = new double[0][];
        [JsonProperty("heading")] public double Heading;
        /// <summary>metres, when the layout or the OSM way gives them</summary>
        [JsonProperty("wall")] public double? Wall;
        [JsonProperty("length")] public double? Length;
        [JsonProperty("width")] public double? Width;
    }

    /// <summary>an enum read from its name or EnumMember value; a string it does not know, or a number, reads as 0 (Unknown)</summary>
    sealed class KnownOrUnknown : StringEnumConverter
    {
        /// <summary>written, a value is the pack's own word</summary>
        public KnownOrUnknown() : base(new CamelCaseNamingStrategy()) { }

        public override object ReadJson(JsonReader reader, Type objectType, object existingValue, JsonSerializer serializer)
        {
            if (reader.TokenType != JsonToken.String)
            {
                reader.Skip();
                return Enum.ToObject(objectType, 0);
            }
            try { return base.ReadJson(reader, objectType, existingValue, serializer); }
            catch (JsonSerializationException) { return Enum.ToObject(objectType, 0); }
        }
    }
}
