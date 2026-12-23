using System;
using System.IO;
using UnityEngine;

namespace SnowboardAnywhere.Game.Monster
{
    /// <summary>
    /// The yeti's model, textures and shader, in Resources/Yeti.asset so plain C# loads them in a player. The model stays in
    /// Model/, where tools/yeti_model/build_yeti.py writes it. Loaded once, with a clear error when a piece is missing.
    /// </summary>
    public sealed class YetiModel : ScriptableObject
    {
        const string Resource = "Yeti";
        /// <summary>the model's distances: near, chase, far</summary>
        public const int Distances = 3;

        [SerializeField] GameObject model = null;
        [SerializeField] Texture2D locks = null, strands = null, skin = null;
        [SerializeField] Shader fur = null;

        static YetiModel loaded;

        public GameObject Model => model;

        public static YetiModel Load()
        {
            if (loaded != null) return loaded;
            var m = Resources.Load<YetiModel>(Resource);
            if (m == null) throw new InvalidDataException($"Resources/{Resource}.asset is missing: no yeti");
            foreach (var (piece, name) in new (UnityEngine.Object, string)[]
                { (m.model, "the model"), (m.locks, "the locks"), (m.strands, "the strands"), (m.skin, "the skin"), (m.fur, "the shader") })
                if (piece == null) throw new InvalidDataException($"Resources/{Resource}.asset has lost {name}");
            return loaded = m;
        }

        /// <summary>the material for one of the FBX's slots: Skin, Coat (the undercoat's shells) or Locks (the long hair)</summary>
        public Material Make(string slot)
        {
            var m = new Material(fur) { name = $"yeti {slot}" };
            m.SetTexture("_Locks", locks);
            m.SetTexture("_Strands", strands);
            m.SetTexture("_Hide", skin);
            if (slot == "Coat") m.EnableKeyword("_COAT");
            else if (slot == "Locks") m.EnableKeyword("_LOCKS");
            else if (slot != "Skin") throw new ArgumentException($"{model.name}: no such slot as {slot}");
            return m;
        }
    }
}
