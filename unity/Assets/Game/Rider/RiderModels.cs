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
