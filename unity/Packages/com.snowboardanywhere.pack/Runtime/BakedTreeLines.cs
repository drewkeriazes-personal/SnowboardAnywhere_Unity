using System.Collections.Generic;

namespace SnowboardAnywhere.Pack
{
    /// <summary>FEAT-334: one baked tree line</summary>
    public sealed class BakedTreeLine
    {
        /// <summary>x, y (pack metres), half-width (m), strength (0..1) per point, a point every Step m</summary>
        public double[] P;
        /// <summary>the metres from the start the forest gate does not apply (an entrance off a cat track); null: none</summary>
        public double? Open;
    }

    /// <summary>
    /// FEAT-334: treeLines.json (MapPacker pipeline/tree_lines.py; TS pack/types.ts BakedTreeLines), the glade tree lines
    /// traced from the terrain. Only the data: the trench, wear and moguls the TS TreeLines builds from it come with U-22.
    /// </summary>
    public sealed class BakedTreeLines
    {
        /// <summary>the only version the TS game reads</summary>
        public const int Version = 1;

        public double Step;
        public BakedTreeLine[] Lines;

        /// <summary>null for an unknown version or shape (the TS game then plans its lines from the runs)</summary>
        public static BakedTreeLines Parse(string json)
        {
            if (!(Json.Parse(json) is Dictionary<string, object> o) || o.Num("version", -1) != Version || o.Arr("lines") == null) return null;
            var a = o.Arr("lines");
            var lines = new BakedTreeLine[a.Count];
            for (int i = 0; i < lines.Length; i++)
            {
                var l = (Dictionary<string, object>)a[i];
                lines[i] = new BakedTreeLine { P = l.NumsOrNull("p") ?? new double[0], Open = l.NumOrNull("open") };
            }
            return new BakedTreeLines { Step = o.Num("step"), Lines = lines };
        }
    }
}
