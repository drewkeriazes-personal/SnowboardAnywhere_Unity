using UnityEngine;

namespace SnowboardAnywhere.Game.RiderBody
{
    /// <summary>
    /// What one of the gear room's people wears over the modelled body's neck, and its texture set. An asset each, loaded when
    /// somebody first rides as him, so a rider on a plain body keeps none of them in memory.
    /// </summary>
    public sealed class RiderHead : ScriptableObject
    {
        public GameObject File;
        public Texture2D Colour, Normal, Mask;
        /// <summary>how often the rider's weave repeats across the set</summary>
        public float Weaves;

        /// <summary>his asset's name in Resources</summary>
        public static string Resource(RiderModel who) => "RiderHead_" + who;
    }
}
