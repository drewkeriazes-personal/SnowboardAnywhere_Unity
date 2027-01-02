using SnowboardAnywhere.Game.RiderBody;
using UnityEngine;

namespace SnowboardAnywhere.Game.People
{
    /// <summary>What each of the three looks like: the one place that knows, and what <see cref="MateView"/> asks</summary>
    static class MateLooks
    {
        /// <summary>a rider's body under `parent`, dressed as him</summary>
        public static RiderView Make(Mate who, Transform parent)
        {
            var look = RiderLook.Default;
            var view = new RiderView(parent, RiderRig.DefaultMaterials(RiderRig.SNOW_TEMPLATE), look);
            var (jacket, pants, helmet, board, gloves) = who switch
            {
                Mate.Smooth => ("#176ca2", "#806c4f", "#aac84b", "#1f2937", "#16181c"),
                Mate.Heavy => ("#2b2d31", "#bf6129", "#3f4246", "#1f2937", "#141518"),
                _ => ("#1a4a2b", "#15171b", "#0f1012", "#1f2937", "#8a5f33"),
            };
            view.SetOutfit(jacket, pants, helmet, board, gloves);
            return view;
        }
    }
}
