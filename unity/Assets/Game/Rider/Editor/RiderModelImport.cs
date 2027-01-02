using UnityEditor;
using UnityEngine;

namespace SnowboardAnywhere.Game.RiderBody.EditorTools
{
    /// <summary>
    /// The import of the modelled rider (Model/Rider_v4.fbx and its texture set, tools/rider_model/README.md), his boards and
    /// boots (Resources/Gear, the same settings), and the asset
    /// the game loads it from. The rig copies each mesh into its own frame at run time, so the meshes are readable; the
    /// FBX's materials name the rig's slots and are only read for their names; the skin (a Generic rig with no avatar) but no
    /// clips, cameras or lights; Mikk tangents, the ones the normal map was baked against (kit_atlas.py).
    /// Batchmode, after the model's file is renamed:
    ///   Unity.exe -batchmode -quit -projectPath unity -executeMethod SnowboardAnywhere.Game.RiderBody.EditorTools.RiderModelImport.Write
    /// </summary>
    public sealed class RiderModelImport : AssetPostprocessor
    {
        public const string Folder = "Assets/Game/Rider/Model", Gear = "Assets/Game/Rider/Resources/Gear";
        const string Asset = "Assets/Game/Rider/Resources/" + RiderModels.Resource + ".asset";

        public override uint GetVersion() => 6;

        void OnPreprocessModel()
        {
            if (!assetPath.StartsWith(Folder + "/") && !assetPath.StartsWith(Gear + "/")) return;
            var m = (ModelImporter)assetImporter;
            m.isReadable = true;
            m.importBlendShapes = true;
            m.importAnimation = false;
            m.animationType = ModelImporterAnimationType.Generic; // None imports no skin at all: plain MeshRenderers
            m.avatarSetup = ModelImporterAvatarSetup.NoAvatar;
            m.importCameras = false;
            m.importLights = false;
            m.importVisibility = false;
            m.meshCompression = ModelImporterMeshCompression.Off;
            m.importNormals = ModelImporterNormals.Import;
            m.importTangents = ModelImporterTangents.CalculateMikk;
            m.globalScale = 1;
            m.useFileScale = true;
        }

        /// <summary>
        /// the texture set: BC7 for the colour (sRGB) and the mask, BC5 for the normal; the tiled detail too, sampled
        /// close to along the cloth at a grazing view, so it and the rest are anisotropic
        /// </summary>
        void OnPreprocessTexture()
        {
            if (!assetPath.StartsWith(Folder + "/RiderKit_") && !assetPath.StartsWith(Heads) && !assetPath.StartsWith(Gear + "/")) return;
            var t = (TextureImporter)assetImporter;
            bool normal = assetPath.EndsWith("_Normal.png"), detail = assetPath.EndsWith("_Detail.png");
            t.textureType = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
            t.textureShape = TextureImporterShape.Texture2D; // a new .meta with no importer in it comes in as a cube map
            t.sRGBTexture = assetPath.EndsWith("_Color.png");
            t.alphaIsTransparency = false;
            t.mipmapEnabled = true;
            t.streamingMipmaps = false;
            t.wrapMode = detail ? TextureWrapMode.Repeat : TextureWrapMode.Clamp;
            t.filterMode = FilterMode.Trilinear;
            t.anisoLevel = 4;
            t.maxTextureSize = 2048;
            var p = t.GetPlatformTextureSettings("Standalone");
            (p.overridden, p.maxTextureSize, p.format) = (true, 2048, normal ? TextureImporterFormat.BC5 : TextureImporterFormat.BC7);
            t.SetPlatformTextureSettings(p);
        }

        public const string Model = Folder + "/Rider_v4.fbx";
        const string Heads = Folder + "/RiderHead_";

        /// <summary>
        /// write a person's Resources asset from his head and its texture set (tools/local_model/build_heads.py), with how often the
        /// rider's weave repeats across the set, which that build prints
        /// </summary>
        static void WriteHead(RiderModel who, float weaves)
        {
            Texture2D Map(string kind) => AssetDatabase.LoadAssetAtPath<Texture2D>($"{Heads}{who}_{kind}.png");
            string at = $"Assets/Game/Rider/Resources/{RiderHead.Resource(who)}.asset";
            var head = AssetDatabase.LoadAssetAtPath<RiderHead>(at);
            if (head == null) AssetDatabase.CreateAsset(head = ScriptableObject.CreateInstance<RiderHead>(), at);
            head.file = AssetDatabase.LoadAssetAtPath<GameObject>($"{Folder}/Rider_{who}.fbx");
            (head.colour, head.normal, head.mask, head.weaves) = (Map("Color"), Map("Normal"), Map("Mask"), weaves);
            EditorUtility.SetDirty(head);
            Debug.Log($"RiderModelImport: {at} loads {(head.file == null ? "(missing)" : head.file.name)}");
        }

        /// <summary>write Resources/RiderModels.asset and the people's heads beside it</summary>
        public static void Write()
        {
            AssetDatabase.Refresh();
            var list = AssetDatabase.LoadAssetAtPath<RiderModels>(Asset);
            bool make = list == null;
            if (make) list = ScriptableObject.CreateInstance<RiderModels>();
            list.Modelled = AssetDatabase.LoadAssetAtPath<GameObject>(Model);
            WriteHead(RiderModel.Local, 29);
            WriteHead(RiderModel.Friend, 30);
            WriteHead(RiderModel.Mate, 29.5f);
            if (make) AssetDatabase.CreateAsset(list, Asset);
            else EditorUtility.SetDirty(list);
            AssetDatabase.SaveAssets();
            Debug.Log($"RiderModelImport: {Asset} loads {(list.Modelled == null ? "(missing)" : list.Modelled.name)}");
        }
    }
}
