using System.Collections.Generic;
using Newtonsoft.Json;

namespace SnowboardAnywhere.Pack
{
    // features.json `lights` (MapPacker's docs/pack-format.md): the lamp poles beside the runs a source says are lit at night.
    // Null in a pack whose resort has none.

    public sealed class LightsBlock
    {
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
