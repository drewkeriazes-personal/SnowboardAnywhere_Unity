using System;
using System.Collections.Generic;

namespace SnowboardAnywhere.Spike.Trees
{
    /// <summary>
    /// The TS tree kit's species table and per-tree draws (TS game/src/world/trees/species.ts, widths.ts), cut to what the
    /// stand-in meshes need: crown radius over height, where the crown starts, the trunk, the colours and the crown form.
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

        public static readonly Species[] All =
        {
            new Species { Name = "Engelmann spruce", Form = Form.Cone, Radius = 0.13f, CrownBase = 0.02f, Trunk = 0.014f, Needles = 0x2f4a3a, Bark = 0x5a4a40 },
            new Species { Name = "aspen", Form = Form.Bare, Radius = 0.17f, CrownBase = 0.62f, Trunk = 0.012f, Needles = 0x5f5a55, Bark = 0xd9d8cf },
            new Species { Name = "krummholz", Form = Form.Mound, Radius = 1.1f, CrownBase = 0f, Trunk = 0.09f, Needles = 0x29402f, Bark = 0x4e4038 },
            new Species { Name = "subalpine fir", Form = Form.Spire, Radius = 0.1f, CrownBase = 0.03f, Trunk = 0.012f, Needles = 0x2c4a33, Bark = 0x8a8c86 },
            new Species { Name = "lodgepole pine", Form = Form.Tuft, Radius = 0.09f, CrownBase = 0.64f, Trunk = 0.011f, Needles = 0x55613a, Bark = 0x6b5a44 },
            new Species { Name = "Douglas-fir", Form = Form.Cone, Radius = 0.17f, CrownBase = 0.04f, Trunk = 0.016f, Needles = 0x34503e, Bark = 0x5d4637 },
            new Species { Name = "limber pine", Form = Form.Round, Radius = 0.35f, CrownBase = 0.14f, Trunk = 0.022f, Needles = 0x34503a, Bark = 0x8a8278 },
            new Species { Name = "snag", Form = Form.Snag, Radius = 0.05f, CrownBase = 0.3f, Trunk = 0.013f, Needles = 0x8f8a83, Bark = 0x8f8a83 },
            new Species { Name = "bare hardwood", Form = Form.Bare, Radius = 0.26f, CrownBase = 0.36f, Trunk = 0.016f, Needles = 0x6b6056, Bark = 0x6a6159 },
            new Species { Name = "eastern hemlock", Form = Form.Cone, Radius = 0.16f, CrownBase = 0.05f, Trunk = 0.016f, Needles = 0x22362a, Bark = 0x5b463a },
        };

        public static int Count => All.Length;

        /// <summary>TS hash01: a stable 0..1 hash of a position (pack metres) with a salt, bit for bit</summary>
        public static double Hash01(double x, double y, int salt = 0)
        {
            uint a = (uint)(int)Math.Floor(x * 10 + 0.5), b = (uint)(int)Math.Floor(y * 10 + 0.5);
            uint h = (a * 0x27d4eb2du) ^ (b * 0x165667b1u) ^ ((uint)(salt + 1) * 0x9e3779b9u);
            h = (h ^ (h >> 15)) * 0x85ebca6bu;
            h = (h ^ (h >> 13)) * 0xc2b2ae35u;
            return (h ^ (h >> 16)) / 4294967296.0;
        }

        /// <summary>TS speciesFor for packs with treeSpecies (an id past the table draws as spruce)</summary>
        public static int SpeciesFor(double packId)
        {
            int s = (int)Math.Floor(packId + 0.5);
            return s >= 0 && s < Count ? s : 0;
        }

        /// <summary>TS crownRadius: the species' radius nudged by the record's (0.5..3 of it with crown widths, else 0.85..1.25)</summary>
        public static double CrownRadius(int species, double h, double crown, bool drawn)
        {
            double nat = All[species].Radius * h, k = nat > 0 && crown > 0 ? crown / nat : 1;
            return drawn ? nat * Math.Max(0.5, Math.Min(3, k)) : nat * Math.Max(0.85, Math.Min(1.25, k));
        }

        /// <summary>TS yaw: krummholz flag downwind, everything else a hash</summary>
        public static double Yaw(int species, double x, double y) =>
            species == 2 ? (Hash01(x, y, 11) - 0.5) * 0.7 : Hash01(x, y, 5) * Math.PI * 2;
    }

    /// <summary>meta.instances.crownWidths (TS trees/widths.ts), or null when the pack has none</summary>
    public sealed class CrownWidths
    {
        public double Jitter, CrownArea = 1;
        public HashSet<int> Widen = new HashSet<int>();

        public static CrownWidths From(Dictionary<string, object> meta)
        {
            if (!(PackJson.Get(meta, "instances") is Dictionary<string, object> ins) || !(PackJson.Get(ins, "crownWidths") is Dictionary<string, object> w)) return null;
            var c = new CrownWidths { Jitter = PackJson.Num(w, "jitter"), CrownArea = PackJson.Num(w, "crownArea", 1) };
            if (PackJson.Get(w, "widen") is List<object> l) foreach (var v in l) c.Widen.Add((int)(double)v);
            return c;
        }

        /// <summary>a widened tree's own width draw at (x, y)</summary>
        public double Draw(int species, double x, double y) =>
            Widen.Contains(species) ? 1 - Jitter + 2 * Jitter * TreeKit.Hash01(x, y, 29) : 1;

        /// <summary>E[draw^2]</summary>
        public double DrawArea => 1 + Jitter * Jitter / 3;
    }

    /// <summary>reads of meta.json fields PackMeta keeps only in Raw (PackReader's own helpers are internal; follow-up)</summary>
    public static class PackJson
    {
        public static object Get(Dictionary<string, object> o, string k) => o != null && o.TryGetValue(k, out var v) ? v : null;
        public static double Num(Dictionary<string, object> o, string k, double fallback = 0) => Get(o, k) is double d ? d : fallback;
    }
}
