using System.Collections.Generic;
using System.Linq;
using SnowboardAnywhere.Sim;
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
            static readonly Dictionary<(RiderLook, Discipline), SharedBody> Made = new Dictionary<(RiderLook, Discipline), SharedBody>();

            readonly (RiderLook, Discipline) worn;
            /// <summary>the meshes by their renderers' names</summary>
            public readonly Dictionary<string, Mesh> Meshes;
            public readonly Vector3[][] ChainPoints;
            /// <summary>the rigs that wear it</summary>
            public int Rigs;

            SharedBody(RiderRig rig)
            {
                worn = (rig.Look, rig.discipline);
                ChainPoints = rig.chainPoints;
                Meshes = rig.body.GetComponentsInChildren<SkinnedMeshRenderer>(true).ToDictionary(r => r.name, r => r.sharedMesh);
            }

            /// <summary>
            /// the body of a look on a board or skis, or null when none is made; a scene's unload can take the meshes of one that is
            /// </summary>
            public static SharedBody Find((RiderLook, Discipline) worn) =>
                Made.TryGetValue(worn, out var b) && b.Meshes.Values.All(m => m != null) ? b : null;

            /// <summary>the body <paramref name="rig"/> was just built with, for the next in its look</summary>
            public static SharedBody Keep(RiderRig rig) => Made[(rig.Look, rig.discipline)] = new SharedBody(rig);

            /// <summary>one rig fewer; true for the last, whose meshes to destroy they are</summary>
            public bool LetGo()
            {
                if (--Rigs > 0) return false;
                if (Made.TryGetValue(worn, out var b) && b == this) Made.Remove(worn);
                return true;
            }
        }
    }
}
