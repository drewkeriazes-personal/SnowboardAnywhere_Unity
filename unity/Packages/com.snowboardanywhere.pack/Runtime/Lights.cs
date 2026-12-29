using System.Collections.Generic;
using Newtonsoft.Json;

namespace SnowboardAnywhere.Pack
{
    // features.json `lights` (MapPacker FEAT-890, its docs/pack-format.md): the runs a source says are lit at night, and the
    // lamp poles beside them. Null in a pack whose resort has none.

    public sealed class LightsBlock
    {
        /// <summary>OpenStreetMap ways of the lit runs</summary>
        [JsonProperty("runs")] public readonly List<long> Runs = new List<long>();
        [JsonProperty("poles")] public readonly List<LampPole> Poles = new List<LampPole>();
    }

    public sealed class LampPole
    {
        /// <summary>where it stands (pack metres); the ground's height is the terrain's</summary>
        [JsonProperty("x")] public double X;
        [JsonProperty("y")] public double Y;
        /// <summary>the lamp over the snow (m)</summary>
        [JsonProperty("height")] public double Height;
        /// <summary>the place on the snow it looks at, [x, y]</summary>
        [JsonProperty("aim")] public double[] Aim = new double[0];
    }
}
