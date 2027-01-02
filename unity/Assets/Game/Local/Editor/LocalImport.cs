using System.IO;
using UnityEditor;
using UnityEngine;

namespace SnowboardAnywhere.Game.Local.EditorTools
{
    /// <summary>
    /// The import of the local (Model/, written by tools/local_model/build_local.py): a skin with no avatar or clips, the tangents
    /// its normals were baked against, and the textures in the formats the rider's have; the locks keep their cover far off.
    /// </summary>
    public sealed class LocalImport : AssetPostprocessor
    {
        const string Folder = "Assets/Game/Local/Model/";

        public override uint GetVersion() => 1;

        [System.Serializable]
        sealed class Sizes
        {
            [SerializeField] float weaves = 0;
            public float Weaves => weaves;
        }

        /// <summary>-executeMethod SnowboardAnywhere.Game.Local.EditorTools.LocalImport.Collect: Resources/Local_*.asset from what is in
        /// Model/</summary>
        public static void Collect()
        {
            foreach (string scene in new[] { "Cheers", "Desk", "Game", "Tune", "Friend", "Mate" })
            {
                string path = $"Assets/Game/Local/Resources/Local_{scene}.asset", from = Folder + "Local_" + scene;
                var asset = AssetDatabase.LoadAssetAtPath<LocalModel>(path);
                if (asset == null) AssetDatabase.CreateAsset(asset = ScriptableObject.CreateInstance<LocalModel>(), path);
                var o = new SerializedObject(asset);
                void Set<T>(string field, string file) where T : Object
                {
                    var piece = AssetDatabase.LoadAssetAtPath<T>(file);
                    if (piece == null) throw new FileNotFoundException(file);
                    o.FindProperty(field).objectReferenceValue = piece;
                }
                Set<GameObject>("model", from + ".fbx");
                Set<Texture2D>("colour", from + "_Color.png");
                Set<Texture2D>("normal", from + "_Normal.png");
                Set<Texture2D>("mask", from + "_Mask.png");
                Set<Texture2D>("locks", Folder + "Local_Locks.png");
                Set<Texture2D>("weave", AssetDatabase.GUIDToAssetPath("60ce2f50116f4fd5c1a4d1d076a59882")); // the rider's
                Set<Shader>("shader", "Assets/Game/Local/Resources/LocalSkin.shader");
                o.FindProperty("weaves").floatValue = JsonUtility.FromJson<Sizes>(File.ReadAllText(from + ".json")).Weaves;
                o.ApplyModifiedPropertiesWithoutUndo();
            }
            AssetDatabase.SaveAssets();
        }

        void OnPreprocessModel()
        {
            if (!assetPath.StartsWith(Folder)) return;
            var m = (ModelImporter)assetImporter;
            m.isReadable = false;
            m.importBlendShapes = false;
            m.importAnimation = false;
            m.animationType = ModelImporterAnimationType.Generic; // None imports no skin at all: plain MeshRenderers
            m.avatarSetup = ModelImporterAvatarSetup.NoAvatar;
            m.importCameras = false;
            m.importLights = false;
            m.importVisibility = false;
            m.meshCompression = ModelImporterMeshCompression.Off;
            m.importNormals = ModelImporterNormals.Import;
            m.importTangents = ModelImporterTangents.CalculateMikk;
            m.maxBonesPerVertex = 4;
            m.globalScale = 1;
            m.useFileScale = true;
        }

        void OnPreprocessTexture()
        {
            if (!assetPath.StartsWith(Folder)) return;
            var t = (TextureImporter)assetImporter;
            bool normal = assetPath.EndsWith("_Normal.png"), locks = assetPath.EndsWith("_Locks.png");
            t.textureType = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
            t.textureShape = TextureImporterShape.Texture2D; // a new .meta with no importer in it comes in as a cube map
            t.sRGBTexture = assetPath.EndsWith("_Color.png");
            t.alphaIsTransparency = false;
            t.mipmapEnabled = true;
            t.mipMapsPreserveCoverage = locks;
            t.alphaTestReferenceValue = 0.5f;
            t.wrapMode = TextureWrapMode.Clamp;
            t.filterMode = FilterMode.Trilinear;
            t.anisoLevel = 4;
            t.maxTextureSize = 2048;
            var p = t.GetPlatformTextureSettings("Standalone");
            (p.overridden, p.maxTextureSize, p.format) = (true, 2048, normal ? TextureImporterFormat.BC5 : TextureImporterFormat.BC7);
            t.SetPlatformTextureSettings(p);
        }
    }
}
