using System.Linq;
using SnowboardAnywhere.Game.RiderBody;

namespace SnowboardAnywhere.Game.UI
{
    /// <summary>The rider's body: the two plain ones, and the people of the gear room.</summary>
    public static partial class SettingsRows
    {
        static readonly Opt[] RIDER_MODELS = O(("original", "Original"), ("v4", "Rider v4"))
            .Concat(RiderPeople.All.Select(p => new Opt(RiderLook.Key(p.Model), p.Label))).ToArray();

        static Row BodyRow() => new Row
        {
            kind = RowKind.pick, id = "outfit.model", what = "outfit", label = "Rider model", opts = _ => RIDER_MODELS,
            get = s => RiderLook.Key(ModelOf(s)), set = (s, v) => OwnOutfits.Become(s, Str(v)),
            desc = s => RiderPeople.Of(ModelOf(s)) is RiderPerson p
                ? $"{p.Label}, from the gear room, in his own colours and lens: change any of them, and pick him again to have them back. "
                    + "Your own outfit is kept for when you go back to Rider v4 or Original. Meanwhile he isn't in the gear room."
                : "The rider's body. Original is the simple built-in rider and the lightest to draw; Rider v4 is the modelled "
                    + "snowboarder: real cloth folds, stitching and zips, swinging cloth and modelled bindings, in your outfit's colours. "
                    + "Each shows only the pieces and fits it can wear. The names after them are the people of the gear room.",
        };

        /// <summary>why no balaclava can be picked, or null</summary>
        static string FaceOff(Settings s)
        {
            var body = ModelOf(s);
            return body == RiderModel.Original ? "Rider v4 only: pick it under Rider model."
                : body.IsPerson() ? "He rides with his own face: pick Rider v4 under Rider model for a balaclava." : null;
        }
    }
}
