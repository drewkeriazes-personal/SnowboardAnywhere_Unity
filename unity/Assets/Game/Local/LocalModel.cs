using System.IO;
using UnityEngine;

namespace SnowboardAnywhere.Game.Local
{
    /// <summary>
    /// The local's model for one scene, its textures and shader, in Resources/Local_(Cheers, Desk, Game or Tune).asset, or a
    /// friend's: a scene loads only its own outfit. tools/local_model/build_local.py writes the files in Model/. Loaded with a
    /// clear error when a piece is missing.
    /// </summary>
    public sealed class LocalModel : ScriptableObject
    {
        [SerializeField] GameObject model = null;
        [SerializeField] Texture2D colour = null, normal = null, mask = null, locks = null, weave = null;
        [SerializeField] Shader shader = null;
        /// <summary>how often the weave repeats across the atlas: 1 over its share of a metre, over the weave's 5 cm</summary>
        [SerializeField] float weaves = 20;

        public GameObject Model => model;

        /// <summary>his two friends', the same in every scene: the one at the bar and the one at the game</summary>
        public const string Friend = "Local_Friend", Mate = "Local_Mate";

        /// <summary>the name of the local's for a scene</summary>
        public static string Of(LocalScene scene) => "Local_"
            + (scene < LocalScene.Wax ? scene.ToString() : "Tune");

        public static LocalModel Load(string name)
        {
            var m = Resources.Load<LocalModel>(name);
            if (m == null) throw new InvalidDataException($"Resources/{name}.asset is missing: no local");
            foreach (var (piece, what) in new (Object, string)[]
                { (m.model, "the model"), (m.colour, "the colour"), (m.normal, "the normals"), (m.mask, "the mask"), (m.locks, "the locks"),
                    (m.weave, "the weave"), (m.shader, "the shader") })
                if (piece == null) throw new InvalidDataException($"Resources/{name}.asset has lost {what}");
            return m;
        }

        /// <summary>the material for one of the FBX's slots: Kit (skin and clothes), Hair or Lens</summary>
        public Material Make(string slot)
        {
            var m = new Material(shader) { name = $"local {slot}" };
            m.SetTexture("_Color", colour);
            m.SetTexture("_Normal", normal);
            m.SetTexture("_Mask", mask);
            m.SetTexture("_Weave", weave);
            m.SetTexture("_Locks", locks);
            m.SetFloat("_Weaves", weaves);
            if (slot == "Hair") m.EnableKeyword("_HAIR");
            else if (slot == "Lens") m.SetFloat("_Metallic", 0.92f);
            else if (slot != "Kit") throw new InvalidDataException($"{model.name}: no such slot as {slot}");
            return m;
        }
    }
}
