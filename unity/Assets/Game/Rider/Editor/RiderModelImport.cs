using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace SnowboardAnywhere.Game.RiderBody.EditorTools
{
    /// <summary>
    /// The import of the modelled riders (Model/Rider_v*.fbx, tools/rider_model/README.md) and the list the game loads
    /// them from. The rig copies each mesh into its own frame at run time, so the meshes are readable; the FBX's
    /// materials name the rig's slots and are only read for their names; the skin (a Generic rig with no avatar) but no
    /// clips, cameras or lights.
    /// Batchmode, after a new round is added:
    ///   Unity.exe -batchmode -quit -projectPath unity -executeMethod SnowboardAnywhere.Game.RiderBody.EditorTools.RiderModelImport.Write
    /// </summary>
    public sealed class RiderModelImport : AssetPostprocessor
    {
        public const string Folder = "Assets/Game/Rider/Model";
        const string Asset = "Assets/Game/Rider/Resources/" + RiderModels.Resource + ".asset";

        public override uint GetVersion() => 2;

        void OnPreprocessModel()
        {
            if (!assetPath.StartsWith(Folder + "/")) return;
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
            m.importTangents = ModelImporterTangents.None;
            m.globalScale = 1;
            m.useFileScale = true;
        }

        /// <summary>the FBX models in round order, Rider_v1 first; a file not named Rider_v&lt;number&gt;.fbx is skipped</summary>
        public static string[] Rounds() => Directory.GetFiles(Folder, "Rider_v*.fbx")
            .Select(p => p.Replace('\\', '/'))
            .Select(p => (p, ok: int.TryParse(Path.GetFileNameWithoutExtension(p).Substring("Rider_v".Length), out int n), n))
            .Where(x => x.ok).OrderBy(x => x.n).Select(x => x.p)
            .ToArray();

        /// <summary>write Resources/RiderModels.asset from the models in Model/</summary>
        public static void Write()
        {
            AssetDatabase.Refresh();
            var list = AssetDatabase.LoadAssetAtPath<RiderModels>(Asset);
            bool make = list == null;
            if (make) list = ScriptableObject.CreateInstance<RiderModels>();
            list.Rounds = Rounds().Select(AssetDatabase.LoadAssetAtPath<GameObject>).ToArray();
            if (make) AssetDatabase.CreateAsset(list, Asset);
            else EditorUtility.SetDirty(list);
            AssetDatabase.SaveAssets();
            Debug.Log($"RiderModelImport: {Asset} lists {string.Join(", ", list.Rounds.Select(r => r == null ? "(missing)" : r.name))}");
        }
    }
}
