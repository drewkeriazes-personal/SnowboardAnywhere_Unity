using System.Collections.Generic;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Game.World.Built;
using SnowboardAnywhere.Sim;
using UnityEngine;

namespace SnowboardAnywhere.Game.Props
{
    /// <summary>the park's rails and boxes as drawn, each a <see cref="JibKit"/> piece at its uphill end's top</summary>
    public sealed class ParkJibs
    {
        public readonly GameObject root = new GameObject("park jibs");

        public ParkJibs(IReadOnlyList<JibShape> jibs)
        {
            for (int i = 0; i < jibs.Count; i++)
            {
                var j = jibs[i];
                var go = new GameObject($"{j.Type} {i}");
                go.transform.SetParent(root.transform, false);
                var (x, y, z) = JibKit.Origin(j);
                go.transform.localPosition = WorldFrame.ToUnity(x, y, z);
                BuiltLook.Show(go, BuiltLook.ToMeshes(BuiltDetail.Make(f => JibKit.Build(j, f)), go.name));
            }
        }
    }
}
