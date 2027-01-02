using System;
using Newtonsoft.Json.Linq;
using SnowboardAnywhere.Game.RiderBody;
using SnowboardAnywhere.Pack;

namespace SnowboardAnywhere.Game.UI
{
    /// <summary>
    /// Riding as one of the gear room's people: he starts in his own clothes and lens, and the player's outfit is put aside until a
    /// plain body is picked again. The board is the player's whoever rides it.
    /// </summary>
    public static partial class OwnOutfits
    {
        /// <summary>the setting that holds the player's outfit while he rides as one of them</summary>
        internal const string AsideKey = "outfitAside";

        /// <summary>the rider's body picked, by its setting's word</summary>
        public static void Become(Settings s, string model)
        {
            var next = RiderLook.FromOutfit(new Outfit { ["model"] = model }).Model;
            if (RiderPeople.Of(next) is RiderPerson person)
            {
                if (!RiderLook.FromOutfit(s.Outfit).Model.IsPerson()) PutAside(s);
                var own = person.Outfit;
                (own.Board, own["boardArt"]) = (s.Outfit.Board, s.Outfit["boardArt"] ?? Settings.OUTFIT_LOOK["boardArt"]);
                s.Outfit = own;
                s.GoggleLens = person.Lens;
                Unpick(s);
                return;
            }
            TakeBack(s);
            s.Outfit["model"] = model;
        }

        static void PutAside(Settings s)
        {
            var saved = Saved(Wearing(s));
            if (s.str(PickKey) is string pick) saved["pick"] = pick;
            s[AsideKey] = saved;
        }

        /// <summary>the outfit put aside, on again and off a person's head; nothing when there is none</summary>
        public static void TakeBack(Settings s)
        {
            bool person = RiderLook.FromOutfit(s.Outfit).Model.IsPerson();
            if (person && s[AsideKey] is JObject saved && TryRead(GameJson.To<Outfit>(saved), out var mine))
            {
                var (board, art) = (s.Outfit.Board, s.Outfit["boardArt"]);
                PutOn(s, mine);
                (s.Outfit.Board, s.Outfit["boardArt"]) = (board, art ?? Settings.OUTFIT_LOOK["boardArt"]);
                if (GameJson.Str(saved["pick"]) is string pick) s[PickKey] = pick;
            }
            if (person) s.Outfit["model"] = Settings.OUTFIT_LOOK["model"];
            s.Remove(AsideKey);
        }
    }
}
