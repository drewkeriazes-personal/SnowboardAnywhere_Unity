using SnowboardAnywhere.Game.RiderBody;
using UnityEngine;

namespace SnowboardAnywhere.Game.People
{
    /// <summary>Which of the gear room's people each of the three is: his name, his body and his clothes come from there</summary>
    public static class MateLooks
    {
        static RiderModel Model(Mate who) => who switch
        {
            Mate.Smooth => RiderModel.Local,
            Mate.Heavy => RiderModel.Friend,
            _ => RiderModel.Mate,
        };

        public static RiderPerson Person(Mate who) => RiderPeople.Of(Model(who));

        /// <summary>the one of them the player rides as, or null</summary>
        public static Mate? Who(RiderModel ridden)
        {
            foreach (var style in MateStyle.All) if (Model(style.Who) == ridden) return style.Who;
            return null;
        }

        /// <summary>his body under `parent`, dressed</summary>
        public static RiderView Make(Mate who, Transform parent)
        {
            var person = Person(who);
            var view = new RiderView(parent, RiderRig.DefaultMaterials(RiderRig.SNOW_TEMPLATE), person.Look);
            view.Wear(person);
            return view;
        }
    }
}
