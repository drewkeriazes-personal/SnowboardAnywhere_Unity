using UnityEditor;

namespace SnowboardAnywhere.Game.Monster.EditorTools
{
    /// <summary>
    /// The import of the yeti (Model/, written by tools/yeti_model/build_yeti.py): a skin with no avatar or clips, tangents
    /// (the hide's creases and the hair's direction need them), and data textures whose cut keeps its cover in the distance.
    /// </summary>
    public sealed class YetiImport : AssetPostprocessor
    {
        const string Folder = "Assets/Game/Monster/Model/";

        public override uint GetVersion() => 1;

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
            bool locks = assetPath.EndsWith("Locks.png");
            t.textureType = TextureImporterType.Default;
            t.sRGBTexture = false;
            t.mipmapEnabled = true;
            t.anisoLevel = 4;
            t.maxTextureSize = 2048;
            t.textureCompression = TextureImporterCompression.CompressedHQ;
            t.alphaSource = locks ? TextureImporterAlphaSource.FromInput : TextureImporterAlphaSource.None;
            t.mipMapsPreserveCoverage = locks; // or his coat thins with every mip
            t.alphaTestReferenceValue = 0.5f;
        }
    }
}
