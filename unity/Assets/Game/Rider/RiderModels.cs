using UnityEngine;

namespace SnowboardAnywhere.Game.RiderBody
{
    /// <summary>
    /// The modelled rider's FBX, in Resources/RiderModels.asset so the plain C# rig can load it in a player (the model stays
    /// in Model/, where the Blender build writes it). Written by RiderModelImport.Write in the Editor.
    /// </summary>
    public sealed class RiderModels : ScriptableObject
    {
        public const string Resource = "RiderModels";

        /// <summary>what one of the gear room's people wears over the modelled body's neck, and its texture set</summary>
        [System.Serializable]
        public sealed class PersonHead
        {
            public RiderModel who;
            public GameObject file;
            public Texture2D colour, normal, mask;
            /// <summary>how often the rider's weave repeats across the set</summary>
            public float weaves;
        }

        [SerializeField] GameObject modelled;
        [SerializeField] PersonHead[] people = new PersonHead[0];

        static RiderModels loaded;

        public GameObject Modelled { get => modelled; set => modelled = value; }
        public PersonHead[] People { get => people; set => people = value; }

        /// <summary>
        /// the variant meshes the model carries, worn in place of its helmet, its gloves and its face (RiderRigModel); the
        /// rainbow is a balaclava with its colours in the texture
        /// </summary>
        public const string Beanie = "Rider_Beanie", Mitts = "Rider_Mitts", Balaclava = "Rider_Balaclava", Rainbow = "Rider_Rainbow";

        /// <summary>
        /// the settings list the model's head and hand variants from its own file: at a player's start, and in the Editor at
        /// each script load too, where edit mode (its tests, the settings tools) runs no RuntimeInitializeOnLoadMethod
        /// </summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
#if UNITY_EDITOR
        [UnityEditor.InitializeOnLoadMethod]
#endif
        static void OfferVariants() => RiderPieces.ModelVariants = Variants;

        /// <summary>whether the model's file has its beanie and its mitts (none without a file)</summary>
        public static (bool beanie, bool mitts) Variants(RiderModel model)
        {
            if (variants.TryGetValue(model, out var known)) return known;
            var m = Get(model);
            var meshes = m != null ? m.GetComponentsInChildren<SkinnedMeshRenderer>(true) : new SkinnedMeshRenderer[0];
            bool Has(string n) => System.Array.Exists(meshes, r => r.name == n);
            return variants[model] = (Has(Beanie) && !model.IsPerson(), Has(Mitts)); // a person wears his own helmet
        }

        /// <summary>read once: the settings ask on every redraw</summary>
        static readonly System.Collections.Generic.Dictionary<RiderModel, (bool, bool)> variants =
            new System.Collections.Generic.Dictionary<RiderModel, (bool, bool)>();

        /// <summary>the model for a body, or null for Original (built in code) and in a build without the file</summary>
        public static GameObject Get(RiderModel model)
        {
            if (model == RiderModel.Original) return null;
            return Loaded != null ? Loaded.modelled : null;
        }

        /// <summary>a person's own head, or null for the plain bodies</summary>
        public static PersonHead HeadOf(RiderModel model) =>
            model.IsPerson() && Loaded != null ? System.Array.Find(Loaded.people, p => p.who == model && p.file != null) : null;

        static RiderModels Loaded => loaded != null ? loaded : loaded = Resources.Load<RiderModels>(Resource);
    }
}
