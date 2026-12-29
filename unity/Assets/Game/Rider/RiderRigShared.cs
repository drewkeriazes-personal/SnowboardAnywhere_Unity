using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace SnowboardAnywhere.Game.RiderBody
{
    /// <summary>
    /// One modelled body for many riders in the same look (a shared mesh, the Flyweight pattern): the menu's dozens of
    /// ghosts, for whom building each a body of 30,000 vertices took seconds of the load. The colours are each rider's own
    /// materials and the hands' keys his own renderers' weights, so only what the look decides is shared. A rider in the
    /// wind keeps a body of his own, since <see cref="FitBillow"/> writes his pose into its meshes.
    /// </summary>
    public sealed partial class RiderRig
    {
        /// <summary>the body this rig shares, or null when its meshes are its own (and while it builds the first of a look)</summary>
        SharedBody sharedBody;

        sealed class SharedBody
        {
            static readonly Dictionary<RiderLook, SharedBody> Made = new Dictionary<RiderLook, SharedBody>();

            readonly RiderLook look;
            /// <summary>the meshes by their renderers' names</summary>
            public readonly Dictionary<string, Mesh> Meshes;
            public readonly Vector3[][] ChainPoints;
            /// <summary>the rigs that wear it</summary>
            public int Rigs;

            SharedBody(RiderRig rig)
            {
                look = rig.Look;
                ChainPoints = rig.chainPoints;
                Meshes = rig.body.GetComponentsInChildren<SkinnedMeshRenderer>(true).ToDictionary(r => r.name, r => r.sharedMesh);
            }

            /// <summary>the look's body, or null when none is made; a scene's unload can take the meshes of one that is</summary>
            public static SharedBody Find(RiderLook look) =>
                Made.TryGetValue(look, out var b) && b.Meshes.Values.All(m => m != null) ? b : null;

            /// <summary>the body <paramref name="rig"/> was just built with, for the next in its look</summary>
            public static SharedBody Keep(RiderRig rig) => Made[rig.Look] = new SharedBody(rig);

            /// <summary>one rig fewer; true for the last, whose meshes to destroy they are</summary>
            public bool LetGo()
            {
                if (--Rigs > 0) return false;
                if (Made.TryGetValue(look, out var b) && b == this) Made.Remove(look);
                return true;
            }
        }
    }
}
