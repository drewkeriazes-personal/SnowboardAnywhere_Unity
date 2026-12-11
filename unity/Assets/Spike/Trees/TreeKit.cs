using System.Collections.Generic;
using SnowboardAnywhere.Game.Trees;
using SnowboardAnywhere.Game.World;

namespace SnowboardAnywhere.Spike.Trees
{
    /// <summary>
    /// The spike's stand-in mesh forms over the production species table (Game/Trees, TreeSpecies, U-44): crown radius over
    /// height, where the crown starts, the trunk, the colours and a stacked-cone or ellipsoid form per species.
    /// </summary>
    public static class TreeKit
    {
        public enum Form { Cone, Spire, Tuft, Mound, Round, Bare, Snag }

        public struct Species
        {
            public string Name;
            public Form Form;
            /// <summary>natural crown radius / height</summary>
            public float Radius, CrownBase, Trunk;
            public uint Needles, Bark;
        }

        static Form FormOf(TreeForm f) =>
            f == TreeForm.Fir ? Form.Spire : f == TreeForm.Lodgepole ? Form.Tuft : f == TreeForm.Krummholz ? Form.Mound
            : f == TreeForm.Limber ? Form.Round : f == TreeForm.Aspen || f == TreeForm.Hardwood ? Form.Bare : f == TreeForm.Snag ? Form.Snag : Form.Cone;

        public static readonly Species[] All = System.Array.ConvertAll(TreeSpecies.All, s => new Species
        {
            Name = s.Name, Form = FormOf(s.Form), Radius = (float)ShippedContract.Value.Species.CrownRatio[s.Id],
            CrownBase = (float)s.CrownBase, Trunk = (float)s.Trunk,
            Needles = s.Needles[0], Bark = s.Bark,
        });

        public static int Count => All.Length;
    }

    /// <summary>reads of meta.json fields PackMeta keeps only in Raw</summary>
    public static class PackJson
    {
        public static object Get(Dictionary<string, object> o, string k) => o != null && o.TryGetValue(k, out var v) ? v : null;
        public static double Num(Dictionary<string, object> o, string k, double fallback = 0) => Get(o, k) is double d ? d : fallback;
    }
}
