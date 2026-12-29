using System;
using System.Collections.Generic;
using Newtonsoft.Json;
using Newtonsoft.Json.Converters;
using Newtonsoft.Json.Serialization;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.ParkCheck
{
    // The JSON the park check prints; docs/dev/park.md > The park check says what each key means. Metres, m/s and degrees.

    public sealed class Report
    {
        public bool Ok;
        /// <summary>the pack's slug and build stamp</summary>
        public string Pack, Build;
        public List<ParkRow> Parks = new List<ParkRow>();
        public List<PipeRow> Pipes = new List<PipeRow>();

        public string Json(Formatting formatting = Formatting.Indented) => JsonConvert.SerializeObject(this, formatting, Settings);

        /// <summary>the line for a question that can't be answered: why, and nothing that reads as an answer</summary>
        public static string ErrorJson(string error) => JsonConvert.SerializeObject(new { error }, Formatting.None, Settings);

        static readonly JsonSerializerSettings Settings = new JsonSerializerSettings
        {
            ContractResolver = new CamelCasePropertyNamesContractResolver(),
            Converters = { new StringEnumConverter(new CamelCaseNamingStrategy()), new Number() },
            NullValueHandling = NullValueHandling.Ignore,
            // the console's code page would garble a park's accents
            StringEscapeHandling = StringEscapeHandling.EscapeNonAscii,
        };

        /// <summary>to the millimetre; JSON has no NaN or infinity, so those are null</summary>
        sealed class Number : JsonConverter
        {
            public override bool CanRead => false;
            public override bool CanConvert(Type t) => t == typeof(double) || t == typeof(double?);
            public override object ReadJson(JsonReader r, Type t, object old, JsonSerializer s) => throw new NotSupportedException();
            public override void WriteJson(JsonWriter w, object value, JsonSerializer s)
            {
                double v = (double)value;
                if (double.IsNaN(v) || double.IsInfinity(v)) w.WriteNull();
                else w.WriteValue(Math.Round(v, 3));
            }
        }
    }

    public sealed class ParkRow { public string Name; public List<LineRow> Lines = new List<LineRow>(); }

    public sealed class LineRow { public string Name; public List<FeatureRow> Features = new List<FeatureRow>(); }

    /// <summary>whether one thing builds, and for a jump whether it lands</summary>
    public class Answer
    {
        public bool Ok, Built;
        /// <summary>
        /// why it is not ok: a ParkProblemReason or unknownType, or for a jump that is built, noRoom or doesNotLand; the game's own
        /// sentence for one it does not build
        /// </summary>
        public string Reason, Problem;
        public double? HillDeg;
        public JumpRow Jump;
    }

    public sealed class FeatureRow : Answer
    {
        public ParkFeatureType Type;
        /// <summary>a jump's size</summary>
        public ParkSize? Size;
        /// <summary>a rail's or box's profile and length</summary>
        public JibKind? Kind;
        public double? Length;
        public double At, Offset, X, Y, Heading;
        /// <summary>candidates only: the sizes that are ok at this jump's spot, and the answer for each</summary>
        public List<ParkSize> Fits;
        public Dictionary<ParkSize, Answer> Sizes;
    }

    public sealed class JumpRow
    {
        /// <summary>
        /// run-in start to run-out end; the snow there is for it (null: nothing below); the straight landing; the lip's height over
        /// the hill
        /// </summary>
        public double Length, Room, Landing, LipHeight;
        /// <summary>the glide's start above the run-in that gives the sign's speed; null: none</summary>
        public double SpeedMark;
        /// <summary>
        /// ridden at the speed on its sign, at the speed a rider who points it down the line brings, and at the one he brings with every
        /// pump on the way well timed
        /// </summary>
        public RunRow Sign, Pointed, Timed;
    }

    public sealed class RunRow
    {
        /// <summary>the speed over the map at the lip; the distance from the lip to where he comes down (null: he does not)</summary>
        public double Speed, Distance;
        public bool Lands;
        public LandingQuality? Quality;
    }

    public sealed class PipeRow : Answer { public string Name, Park; }
}
