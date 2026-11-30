using System.Collections.Generic;
using UnityEngine;

namespace SnowboardAnywhere.Game.UI
{
    /// <summary>
    /// FEAT-454 (U-71): a stand-in rider, a capsule on a board in an outfit's jacket and board colours (TS ui/Settings.ts
    /// OUTFIT_PRESETS), for the menu ghosts and the ride until the rider rig lands (U-61). The root sits on the snow
    /// turned to the heading; the board child takes its own turn and edge roll.
    /// </summary>
    public sealed class Figure
    {
        static readonly Dictionary<string, (string jacket, string board)> Outfits = new Dictionary<string, (string, string)>
        {
            { "Classic red", ("#ef4444", "#1d4ed8") }, { "All black", ("#15171c", "#2a2a2a") }, { "Neon 90s", ("#d6ff00", "#ff6a00") },
            { "Powder blue", ("#7dd3fc", "#0ea5e9") }, { "Forest", ("#2f6b3a", "#8b5a2b") }, { "Safety orange", ("#ff7a00", "#111827") },
        };
        static readonly string[] Names = new List<string>(Outfits.Keys).ToArray();

        readonly Transform root, board;

        /// <summary>an outfit by name; an unknown one picks a preset by <paramref name="index"/>, as TS AttractGhosts.build</summary>
        public Figure(string name, string outfit, int index, Transform parent, Material material)
        {
            root = new GameObject(name).transform;
            root.SetParent(parent, false);
            board = new GameObject("Board").transform;
            board.SetParent(root, false);
            if (!Outfits.TryGetValue(outfit ?? "", out var o)) o = Outfits[Names[index % Names.Length]];
            Part(PrimitiveType.Cube, board, new Vector3(0, 0.03f, 0), new Vector3(0.28f, 0.03f, 1.55f), o.board, material);
            Part(PrimitiveType.Capsule, board, new Vector3(0, 0.9f, 0), new Vector3(0.45f, 0.85f, 0.45f), o.jacket, material);
        }

        public void Pose(Vector3 position, Quaternion rotation, Quaternion boardLocal)
        {
            root.SetPositionAndRotation(position, rotation);
            board.localRotation = boardLocal;
        }

        public float scale { set => root.localScale = Vector3.one * value; }

        public bool visible { get => root.gameObject.activeSelf; set { if (root.gameObject.activeSelf != value) root.gameObject.SetActive(value); } }

        static void Part(PrimitiveType type, Transform parent, Vector3 pos, Vector3 scale, string hex, Material material)
        {
            var go = GameObject.CreatePrimitive(type);
            Object.Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localScale = scale;
            ColorUtility.TryParseHtmlString(hex, out var c);
            var mpb = new MaterialPropertyBlock();
            mpb.SetColor("_BaseColor", c);
            var mr = go.GetComponent<MeshRenderer>();
            mr.sharedMaterial = material; // a URP Lit asset: a player build has no shader for the primitives' default material
            mr.SetPropertyBlock(mpb);
        }
    }
}
