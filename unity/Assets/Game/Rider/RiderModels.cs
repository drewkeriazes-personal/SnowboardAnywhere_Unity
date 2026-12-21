using UnityEngine;

namespace SnowboardAnywhere.Game.RiderBody
{
    /// <summary>
    /// The modelled riders' FBX models, one per <see cref="RiderModel"/> round after Original, in
    /// Resources/RiderModels.asset so the plain C# rig can load them in a player (the models stay in Model/, where the
    /// Blender build writes them). Written by RiderModelImport.Write in the Editor from Model/Rider_v*.fbx.
    /// </summary>
    public sealed class RiderModels : ScriptableObject
    {
        public const string Resource = "RiderModels";

        /// <summary>the rounds in order: index 0 is <see cref="RiderModel.V1"/></summary>
        [SerializeField] GameObject[] rounds = new GameObject[0];

        static RiderModels loaded;

        public GameObject[] Rounds { get => rounds; set => rounds = value; }

        /// <summary>the variant meshes a round may carry, worn in place of its helmet and gloves (RiderRigModel)</summary>
        public const string Beanie = "Rider_Beanie", Mitts = "Rider_Mitts";

        /// <summary>
        /// the settings list a round's head and hand variants from its own file: at a player's start, and in the Editor at
        /// each script load too, where edit mode (its tests, the settings tools) runs no RuntimeInitializeOnLoadMethod
        /// </summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
#if UNITY_EDITOR
        [UnityEditor.InitializeOnLoadMethod]
#endif
        static void OfferVariants() => RiderPieces.ModelVariants = Variants;

        /// <summary>whether the round's file has its beanie and its mitts (none without a file)</summary>
        public static (bool beanie, bool mitts) Variants(RiderModel model)
        {
            if (variants.TryGetValue(model, out var known)) return known;
            var m = Get(model);
            var meshes = m != null ? m.GetComponentsInChildren<SkinnedMeshRenderer>(true) : new SkinnedMeshRenderer[0];
            bool Has(string n) => System.Array.Exists(meshes, r => r.name == n);
            return variants[model] = (Has(Beanie), Has(Mitts));
        }

        /// <summary>read once per round: the settings ask on every redraw</summary>
        static readonly System.Collections.Generic.Dictionary<RiderModel, (bool, bool)> variants =
            new System.Collections.Generic.Dictionary<RiderModel, (bool, bool)>();

        /// <summary>the model for a round, or null for Original and for a round this build has no file for</summary>
        public static GameObject Get(RiderModel model)
        {
            if (model == RiderModel.Original) return null;
            if (loaded == null) loaded = Resources.Load<RiderModels>(Resource);
            int i = (int)model - 1;
            return loaded != null && i < loaded.rounds.Length ? loaded.rounds[i] : null;
        }
    }
}
