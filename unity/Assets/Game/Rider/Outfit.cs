using Newtonsoft.Json;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.RiderBody
{
    /// <summary>
    /// The outfit setting: five colours as "#rrggbb", and the pieces once picked (`head`, `hands`, `top`, `bottom`, `onePiece`,
    /// `model`, `face`, `faceColor`, `boardArt`, `boots`), reached by those names. A piece is saved only from the first pick
    /// on, after the colours, so an outfit with none is TS's. <see cref="RiderLook"/> says what the names mean.
    /// </summary>
    public sealed class Outfit : SavedFields
    {
        [JsonProperty("jacket")] public string Jacket { get; set; }
        [JsonProperty("pants")] public string Pants { get; set; }
        [JsonProperty("helmet")] public string Helmet { get; set; }
        [JsonProperty("board")] public string Board { get; set; }
        [JsonProperty("gloves")] public string Gloves { get; set; }

        public Outfit Copy() => (Outfit)ShallowCopy();
    }
}
