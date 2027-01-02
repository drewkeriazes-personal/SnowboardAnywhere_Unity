using System;
using System.Collections.Generic;

namespace SnowboardAnywhere.Game.RiderBody
{
    /// <summary>
    /// One of the gear room's people as a rider: the modelled body below the neck, a head of his own (RiderRigPeople), and the
    /// clothes he rides in. Who he is and what he wears, with no Unity and no settings in it, so a rider who is not the
    /// player is dressed from here too (<see cref="RiderView.Wear"/>).
    /// </summary>
    public sealed class RiderPerson
    {
        public RiderModel Model { get; }
        /// <summary>his name as the player reads it</summary>
        public string Label { get; }
        /// <summary>the goggle lens he wears (a Lenses id)</summary>
        public string Lens { get; }
        readonly Outfit _outfit;

        internal RiderPerson(RiderModel model, string label, string jacket, string pants, string helmet, string gloves, string lens)
        {
            (Model, Label, Lens) = (model, label, lens);
            _outfit = new Outfit { Jacket = jacket, Pants = pants, Helmet = helmet, Gloves = gloves, Board = "#1f2937" };
            _outfit["model"] = RiderLook.Key(model);
        }

        /// <summary>his own colours and pieces, the caller's to change; the board's are for a rider who picks none</summary>
        public Outfit Outfit => _outfit.Copy();

        /// <summary>the pieces a rig of him is built from</summary>
        public RiderLook Look => RiderLook.FromOutfit(_outfit);
    }

    /// <summary>The three people of the gear room, as the settings and the mountain find them.</summary>
    public static class RiderPeople
    {
        /// <summary>their names are only here: every menu reads them from <see cref="RiderPerson.Label"/></summary>
        public static readonly IReadOnlyList<RiderPerson> All = new[]
        {
            new RiderPerson(RiderModel.Local, "Drew", "#176ca2", "#806c4f", "#aac84b", "#16181c", "yellow"),
            new RiderPerson(RiderModel.Friend, "Kyle", "#2b2d31", "#bf6129", "#3f4246", "#141518", "orange"),
            new RiderPerson(RiderModel.Mate, "Max", "#1a4a2b", "#15171b", "#0f1012", "#8a5f33", "blue"),
        };

        /// <summary>the person a body is, or null for the plain bodies</summary>
        public static RiderPerson Of(RiderModel model)
        {
            foreach (var p in All) if (p.Model == model) return p;
            return null;
        }

        /// <summary>the body a crowd takes when you ride as <paramref name="model"/>: never a mountain full of one man</summary>
        public static RiderModel Crowd(RiderModel model) => model.IsPerson() ? RiderModel.V4 : model;
    }
}
